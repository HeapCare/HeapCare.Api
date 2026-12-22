using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Procurement;

public sealed class GoodsReceiptService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IGoodsReceiptService
{
    private const int MaximumLines = 50;

    public async Task<ProcurementResult<GoodsReceiptDto>> CreateAsync(
        Guid hospitalId,
        GoodsReceiptCreateInput input,
        string? headerIdempotencyKey,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<GoodsReceiptDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<GoodsReceiptDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || input is null ||
            !roleAssignments.CanManageHospital(GoodsReceiptPermissions.Manage, hospitalId))
            return Failure<GoodsReceiptDto>("Goods receipt target not found.", 404);

        if (input.PurchaseOrderId == Guid.Empty ||
            input.Lines is null || input.Lines.Count is < 1 or > MaximumLines)
            return Failure<GoodsReceiptDto>("A purchase order and between 1 and 50 receipt lines are required.", 400);

        var invoiceRef = ProcurementDomainSupport.Normalize(input.SupplierInvoiceOrChallanNumber, 80);
        if (invoiceRef is null)
            return Failure<GoodsReceiptDto>(
                "A supplier invoice or challan reference of 1 to 80 characters is required.", 400);

        var targetStoreCode = string.IsNullOrWhiteSpace(input.TargetStoreCode)
            ? "CENTRAL-STORE"
            : ProcurementDomainSupport.NormalizeUpperCode(input.TargetStoreCode, 64);
        if (targetStoreCode is null)
            return Failure<GoodsReceiptDto>("Target store code must be at most 64 characters.", 400);

        if (!string.IsNullOrWhiteSpace(input.InspectionNotes) &&
            ProcurementDomainSupport.Normalize(input.InspectionNotes, 500) is null)
            return Failure<GoodsReceiptDto>("Inspection notes must be at most 500 characters.", 400);
        var inspectionNotes = ProcurementDomainSupport.NormalizeOptional(input.InspectionNotes, 500);

        var rawIdempotencyKey = !string.IsNullOrWhiteSpace(headerIdempotencyKey)
            ? headerIdempotencyKey
            : input.IdempotencyKey;
        if (!string.IsNullOrWhiteSpace(rawIdempotencyKey) &&
            ProcurementDomainSupport.Normalize(rawIdempotencyKey, 128) is null)
            return Failure<GoodsReceiptDto>("Idempotency key must be at most 128 characters.", 400);
        var idempotencyKey = ProcurementDomainSupport.NormalizeOptional(rawIdempotencyKey, 128);

        if (input.TargetDepartmentId.HasValue)
        {
            if (input.TargetDepartmentId.Value == Guid.Empty)
                return Failure<GoodsReceiptDto>("Target department identifier cannot be empty.", 400);

            var deptExists = await db.Departments.AsNoTracking()
                .AnyAsync(x => x.Id == input.TargetDepartmentId.Value && x.HospitalId == hospitalId, cancellationToken);
            if (!deptExists)
                return Failure<GoodsReceiptDto>("Target department not found in this hospital.", 404);
        }

        if (idempotencyKey is not null)
        {
            await ProcurementDomainSupport.AcquireAdvisoryLockAsync(
                db,
                $"grn-idem:{tenantId}:{hospitalId}:{idempotencyKey}",
                cancellationToken);

            var existing = await db.GoodsReceipts.AsNoTracking()
                .Include(x => x.Lines)
                .Include(x => x.PurchaseOrder)
                .Include(x => x.Vendor)
                .SingleOrDefaultAsync(
                    x => x.HospitalId == hospitalId && x.IdempotencyKey == idempotencyKey,
                    cancellationToken);
            if (existing is not null)
            {
                if (!IsMatchingIdempotentPayload(existing, input, invoiceRef, targetStoreCode))
                    return Failure<GoodsReceiptDto>(
                        "Idempotency key was already used with a different goods receipt payload.", 409);

                return ProcurementResult<GoodsReceiptDto>.Success(
                    ToDto(existing, existing.PurchaseOrder.PurchaseOrderNumber, existing.Vendor.Code, existing.Vendor.Name));
            }
        }

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(
            db,
            $"po:{tenantId}:{input.PurchaseOrderId}",
            cancellationToken);

        var po = await db.PurchaseOrders
            .Include(x => x.Lines)
            .Include(x => x.Vendor)
            .SingleOrDefaultAsync(x => x.Id == input.PurchaseOrderId && x.HospitalId == hospitalId, cancellationToken);
        if (po is null)
            return Failure<GoodsReceiptDto>("Purchase order not found.", 404);
        if (po.Status is not (PurchaseOrderStatuses.Approved or PurchaseOrderStatuses.PartiallyReceived))
            return Failure<GoodsReceiptDto>(
                "Goods can only be received against an approved or partially received purchase order.", 409);

        var poLinesById = po.Lines.ToDictionary(x => x.Id);
        var normalizedLines = new List<(
            PurchaseOrderLine PoLine,
            decimal ReceivedQty,
            decimal AcceptedQty,
            decimal RejectedQty,
            string? RejectionReason,
            string BatchNumber,
            string SerialNumber,
            DateOnly? ExpiryDate)>(input.Lines.Count);

        for (var index = 0; index < input.Lines.Count; index++)
        {
            var line = input.Lines[index];
            if (line.PurchaseOrderLineId == Guid.Empty || !poLinesById.TryGetValue(line.PurchaseOrderLineId, out var poLine))
                return Failure<GoodsReceiptDto>(
                    "Each receipt line must reference a line on the target purchase order.", 400);

            var receivedQty = decimal.Round(line.ReceivedQuantity, 3);
            var acceptedQty = decimal.Round(line.AcceptedQuantity, 3);
            var rejectedQty = decimal.Round(line.RejectedQuantity, 3);

            if (receivedQty <= 0 || receivedQty > 1_000_000 ||
                acceptedQty < 0 || rejectedQty < 0 ||
                acceptedQty + rejectedQty != receivedQty)
                return Failure<GoodsReceiptDto>(
                    "Each receipt line requires a positive received quantity equal to accepted plus rejected quantity.", 400);

            if (!string.IsNullOrWhiteSpace(line.BatchNumber) &&
                ProcurementDomainSupport.Normalize(line.BatchNumber, 64) is null)
                return Failure<GoodsReceiptDto>("Batch number must be at most 64 characters.", 400);
            if (!string.IsNullOrWhiteSpace(line.SerialNumber) &&
                ProcurementDomainSupport.Normalize(line.SerialNumber, 64) is null)
                return Failure<GoodsReceiptDto>("Serial number must be at most 64 characters.", 400);

            string? rejectionReason = null;
            if (rejectedQty > 0)
            {
                rejectionReason = ProcurementDomainSupport.Normalize(line.RejectionReason, 300);
                if (rejectionReason is null)
                    return Failure<GoodsReceiptDto>(
                        "A rejection reason of 1 to 300 characters is required whenever rejected quantity is greater than zero.", 400);
            }
            else if (!string.IsNullOrWhiteSpace(line.RejectionReason))
            {
                return Failure<GoodsReceiptDto>(
                    "Rejection reason cannot be provided when rejected quantity is zero.", 400);
            }

            normalizedLines.Add((
                poLine,
                receivedQty,
                acceptedQty,
                rejectedQty,
                rejectionReason,
                ProcurementDomainSupport.NormalizeOptional(line.BatchNumber, 64) ?? string.Empty,
                ProcurementDomainSupport.NormalizeOptional(line.SerialNumber, 64) ?? string.Empty,
                line.ExpiryDate));
        }

        // Prevent over-receipt beyond open PO line balance across all lines in this GRN.
        foreach (var group in normalizedLines.GroupBy(x => x.PoLine.Id))
        {
            var poLine = poLinesById[group.Key];
            var incomingTotal = group.Sum(x => x.ReceivedQty);
            var openBalance = poLine.OrderedQuantity - poLine.ReceivedQuantity;
            if (incomingTotal > openBalance)
                return Failure<GoodsReceiptDto>(
                    $"Receipt quantity ({incomingTotal}) exceeds remaining purchase order balance ({openBalance}) for '{poLine.Description}'.",
                    409);
        }

        var totalAccepted = normalizedLines.Sum(x => x.AcceptedQty);
        var totalRejected = normalizedLines.Sum(x => x.RejectedQty);
        var derivedInspectionStatus = totalAccepted > 0 && totalRejected == 0
            ? GoodsReceiptInspectionStatuses.Passed
            : totalAccepted > 0 && totalRejected > 0
                ? GoodsReceiptInspectionStatuses.PartialAccept
                : GoodsReceiptInspectionStatuses.Rejected;

        if (!string.IsNullOrWhiteSpace(input.InspectionStatus))
        {
            var requestedStatus = input.InspectionStatus.Trim();
            if (!string.Equals(requestedStatus, derivedInspectionStatus, StringComparison.OrdinalIgnoreCase))
                return Failure<GoodsReceiptDto>(
                    $"Inspection status '{requestedStatus}' does not match line quantities (expected '{derivedInspectionStatus}').",
                    400);
        }

        // Acquire item-level advisory locks in sorted order after the PO lock so concurrent
        // stock mutations for the same item serialize cleanly without deadlocks.
        var acceptedItemCodes = normalizedLines
            .Where(x => x.AcceptedQty > 0)
            .Select(x => x.PoLine.ItemCode)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

        foreach (var itemCode in acceptedItemCodes)
        {
            await ProcurementDomainSupport.AcquireAdvisoryLockAsync(
                db,
                $"inventory-item:{tenantId}:{hospitalId}:{itemCode}",
                cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        var grnId = Guid.NewGuid();
        var grn = new GoodsReceipt
        {
            Id = grnId,
            TenantId = tenantId,
            HospitalId = hospitalId,
            GrnNumber = $"GRN-{now:yyyyMMdd}-{grnId.ToString("N")[..8].ToUpperInvariant()}",
            PurchaseOrderId = po.Id,
            VendorId = po.VendorId,
            TargetStoreCode = targetStoreCode,
            TargetDepartmentId = input.TargetDepartmentId,
            SupplierInvoiceOrChallanNumber = invoiceRef,
            InspectionStatus = derivedInspectionStatus,
            InspectionNotes = inspectionNotes,
            IdempotencyKey = idempotencyKey,
            ReceivedAtUtc = now,
            ReceivedByIssuer = actor.Issuer.Trim(),
            ReceivedBySubject = actor.Subject.Trim()
        };

        var lotCache = new Dictionary<string, InventoryStockLot>(StringComparer.Ordinal);
        var lotFingerprints = normalizedLines
            .Where(x => x.AcceptedQty > 0)
            .Select(x => ProcurementDomainSupport.BuildLotFingerprint(
                targetStoreCode, input.TargetDepartmentId, x.PoLine.ItemCode, x.BatchNumber, x.SerialNumber, x.ExpiryDate))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (lotFingerprints.Length > 0)
        {
            var existingLots = await db.InventoryStockLots
                .Where(x => x.HospitalId == hospitalId && lotFingerprints.Contains(x.LotFingerprint))
                .ToListAsync(cancellationToken);
            foreach (var lot in existingLots)
                lotCache[lot.LotFingerprint] = lot;
        }

        for (var index = 0; index < normalizedLines.Count; index++)
        {
            var item = normalizedLines[index];
            var poLine = item.PoLine;

            poLine.ReceivedQuantity += item.ReceivedQty;
            poLine.AcceptedQuantity += item.AcceptedQty;
            poLine.RejectedQuantity += item.RejectedQty;

            grn.Lines.Add(new GoodsReceiptLine
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                GoodsReceiptId = grn.Id,
                PurchaseOrderLineId = poLine.Id,
                ItemCode = poLine.ItemCode,
                Description = poLine.Description,
                Unit = poLine.Unit,
                UnitPrice = poLine.UnitPrice,
                ReceivedQuantity = item.ReceivedQty,
                AcceptedQuantity = item.AcceptedQty,
                RejectedQuantity = item.RejectedQty,
                RejectionReason = item.RejectionReason,
                BatchNumber = string.IsNullOrEmpty(item.BatchNumber) ? null : item.BatchNumber,
                SerialNumber = string.IsNullOrEmpty(item.SerialNumber) ? null : item.SerialNumber,
                ExpiryDate = item.ExpiryDate,
                SortOrder = index
            });

            if (item.AcceptedQty <= 0)
                continue;

            var fingerprint = ProcurementDomainSupport.BuildLotFingerprint(
                targetStoreCode,
                input.TargetDepartmentId,
                poLine.ItemCode,
                item.BatchNumber,
                item.SerialNumber,
                item.ExpiryDate);

            if (!lotCache.TryGetValue(fingerprint, out var lot))
            {
                lot = new InventoryStockLot
                {
                    TenantId = tenantId,
                    HospitalId = hospitalId,
                    LotFingerprint = fingerprint,
                    StoreCode = targetStoreCode,
                    DepartmentId = input.TargetDepartmentId,
                    ItemCode = poLine.ItemCode,
                    Description = poLine.Description,
                    Unit = poLine.Unit,
                    BatchNumber = item.BatchNumber,
                    SerialNumber = item.SerialNumber,
                    ExpiryDate = item.ExpiryDate,
                    QuantityOnHand = 0m,
                    UnitCost = poLine.UnitPrice,
                    TotalCost = 0m
                };
                db.InventoryStockLots.Add(lot);
                lotCache[fingerprint] = lot;
            }

            var addedCost = decimal.Round(item.AcceptedQty * poLine.UnitPrice, 2, MidpointRounding.AwayFromZero);
            lot.QuantityOnHand += item.AcceptedQty;
            lot.TotalCost += addedCost;
            lot.UnitCost = lot.QuantityOnHand > 0m
                ? decimal.Round(lot.TotalCost / lot.QuantityOnHand, 4, MidpointRounding.AwayFromZero)
                : poLine.UnitPrice;

            db.StoreStockMovements.Add(new StoreStockMovement
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                StockLotId = lot.Id,
                StoreCode = targetStoreCode,
                DepartmentId = input.TargetDepartmentId,
                ItemCode = poLine.ItemCode,
                Description = poLine.Description,
                Unit = poLine.Unit,
                BatchNumber = item.BatchNumber,
                SerialNumber = item.SerialNumber,
                ExpiryDate = item.ExpiryDate,
                MovementType = StoreStockMovementTypes.GrnReceipt,
                QuantityDelta = item.AcceptedQty,
                BalanceAfter = lot.QuantityOnHand,
                UnitCost = poLine.UnitPrice,
                TotalCostDelta = addedCost,
                Reason = $"GRN {grn.GrnNumber} ({invoiceRef})",
                ReferenceType = ProcurementWorkflowEntityTypes.GoodsReceipt,
                ReferenceId = grn.Id,
                VendorId = po.VendorId,
                OccurredAtUtc = now,
                ActorIssuer = actor.Issuer.Trim(),
                ActorSubject = actor.Subject.Trim()
            });
        }

        var previousPoStatus = po.Status;
        po.Status = po.Lines.All(x => x.ReceivedQuantity == x.OrderedQuantity)
            ? PurchaseOrderStatuses.Received
            : PurchaseOrderStatuses.PartiallyReceived;

        db.GoodsReceipts.Add(grn);
        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.GoodsReceipt,
            grn.Id,
            "GoodsReceived",
            null,
            grn.InspectionStatus,
            $"PO {po.PurchaseOrderNumber} · {invoiceRef}",
            actor,
            now);
        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.PurchaseOrder,
            po.Id,
            po.Status == PurchaseOrderStatuses.Received ? "FullyReceived" : "PartiallyReceived",
            previousPoStatus,
            po.Status,
            $"GRN {grn.GrnNumber}",
            actor,
            now);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<GoodsReceiptDto>(
                "The purchase order or stock lot changed concurrently. Reload and retry.", 409);
        }
        catch (DbUpdateException exception) when (ProcurementDomainSupport.IsUniqueViolation(exception))
        {
            return Failure<GoodsReceiptDto>(
                "A duplicate goods receipt or idempotency conflict occurred. Reload and retry.", 409);
        }

        return ProcurementResult<GoodsReceiptDto>.Created(
            ToDto(grn, po.PurchaseOrderNumber, po.Vendor.Code, po.Vendor.Name));
    }

    public async Task<ProcurementResult<ProcurementPage<GoodsReceiptDto>>> ListAsync(
        Guid hospitalId,
        Guid? purchaseOrderId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(GoodsReceiptPermissions.Read, hospitalId))
            return Failure<ProcurementPage<GoodsReceiptDto>>("Goods receipts not found.", 404);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.GoodsReceipts.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.PurchaseOrder)
            .Include(x => x.Vendor)
            .Where(x => x.HospitalId == hospitalId);

        if (purchaseOrderId.HasValue)
            query = query.Where(x => x.PurchaseOrderId == purchaseOrderId.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.ReceivedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return ProcurementResult<ProcurementPage<GoodsReceiptDto>>.Success(new(
            items.Select(x => ToDto(x, x.PurchaseOrder.PurchaseOrderNumber, x.Vendor.Code, x.Vendor.Name)).ToArray(),
            page, pageSize, total));
    }

    public async Task<ProcurementResult<GoodsReceiptDto>> GetAsync(
        Guid hospitalId,
        Guid goodsReceiptId,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || goodsReceiptId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(GoodsReceiptPermissions.Read, hospitalId))
            return Failure<GoodsReceiptDto>("Goods receipt not found.", 404);

        var item = await db.GoodsReceipts.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.PurchaseOrder)
            .Include(x => x.Vendor)
            .SingleOrDefaultAsync(x => x.Id == goodsReceiptId && x.HospitalId == hospitalId, cancellationToken);

        return item is null
            ? Failure<GoodsReceiptDto>("Goods receipt not found.", 404)
            : ProcurementResult<GoodsReceiptDto>.Success(
                ToDto(item, item.PurchaseOrder.PurchaseOrderNumber, item.Vendor.Code, item.Vendor.Name));
    }

    private static bool IsMatchingIdempotentPayload(
        GoodsReceipt existing,
        GoodsReceiptCreateInput incoming,
        string invoiceRef,
        string targetStoreCode)
    {
        if (existing.PurchaseOrderId != incoming.PurchaseOrderId ||
            !string.Equals(existing.SupplierInvoiceOrChallanNumber, invoiceRef, StringComparison.Ordinal) ||
            !string.Equals(existing.TargetStoreCode, targetStoreCode, StringComparison.Ordinal) ||
            existing.TargetDepartmentId != incoming.TargetDepartmentId ||
            existing.Lines.Count != incoming.Lines.Count)
            return false;

        var existingLines = existing.Lines.OrderBy(x => x.SortOrder).ToArray();
        for (var index = 0; index < existingLines.Length; index++)
        {
            var e = existingLines[index];
            var n = incoming.Lines[index];
            if (e.PurchaseOrderLineId != n.PurchaseOrderLineId ||
                e.ReceivedQuantity != decimal.Round(n.ReceivedQuantity, 3) ||
                e.AcceptedQuantity != decimal.Round(n.AcceptedQuantity, 3) ||
                e.RejectedQuantity != decimal.Round(n.RejectedQuantity, 3))
                return false;
        }
        return true;
    }

    private static GoodsReceiptDto ToDto(
        GoodsReceipt grn,
        string poNumber,
        string vendorCode,
        string vendorName) => new(
        grn.Id,
        grn.HospitalId,
        grn.GrnNumber,
        grn.PurchaseOrderId,
        poNumber,
        grn.VendorId,
        vendorCode,
        vendorName,
        grn.TargetStoreCode,
        grn.TargetDepartmentId,
        grn.SupplierInvoiceOrChallanNumber,
        grn.InspectionStatus,
        grn.InspectionNotes,
        grn.IdempotencyKey,
        grn.ReceivedAtUtc,
        grn.ReceivedByIssuer,
        grn.ReceivedBySubject,
        grn.CreatedAtUtc,
        grn.Lines.OrderBy(x => x.SortOrder).Select(line => new GoodsReceiptLineDto(
            line.Id,
            line.PurchaseOrderLineId,
            line.ItemCode,
            line.Description,
            line.Unit,
            line.UnitPrice,
            line.ReceivedQuantity,
            line.AcceptedQuantity,
            line.RejectedQuantity,
            line.RejectionReason,
            line.BatchNumber,
            line.SerialNumber,
            line.ExpiryDate,
            line.SortOrder)).ToArray());

    private static ProcurementResult<T> Failure<T>(string message, int statusCode) =>
        ProcurementResult<T>.Failure(message, statusCode);
}
