using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Procurement;

public sealed class PurchaseOrderService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IPurchaseOrderService
{
    private const int MaximumLines = 50;

    public async Task<ProcurementResult<PurchaseOrderDto>> CreateAsync(
        Guid hospitalId,
        PurchaseOrderCreateInput input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<PurchaseOrderDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<PurchaseOrderDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || input is null ||
            !roleAssignments.CanManageHospital(PurchaseOrderPermissions.Manage, hospitalId))
            return Failure<PurchaseOrderDto>("Purchase order target not found.", 404);

        if (input.VendorId == Guid.Empty)
            return Failure<PurchaseOrderDto>("A hospital vendor is required.", 400);
        if (!string.IsNullOrWhiteSpace(input.Notes) &&
            ProcurementDomainSupport.Normalize(input.Notes, 1000) is null)
            return Failure<PurchaseOrderDto>("Notes must be at most 1000 characters.", 400);

        var vendor = await db.HospitalVendors.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == input.VendorId && x.HospitalId == hospitalId, cancellationToken);
        if (vendor is null)
            return Failure<PurchaseOrderDto>("Hospital vendor not found.", 404);
        if (!vendor.IsActive)
            return Failure<PurchaseOrderDto>("Purchase orders can only be created for active vendors.", 409);

        ProcurementQuotation? quotation = null;
        if (input.QuotationId.HasValue)
        {
            if (input.QuotationId.Value == Guid.Empty)
                return Failure<PurchaseOrderDto>("Quotation identifier cannot be empty.", 400);

            quotation = await db.ProcurementQuotations.AsNoTracking()
                .Include(x => x.Lines)
                .SingleOrDefaultAsync(x => x.Id == input.QuotationId.Value && x.HospitalId == hospitalId, cancellationToken);
            if (quotation is null)
                return Failure<PurchaseOrderDto>("Procurement quotation not found.", 404);
            if (quotation.VendorId != vendor.Id)
                return Failure<PurchaseOrderDto>("The quotation vendor does not match the purchase order vendor.", 409);
        }

        Guid? effectiveRequisitionId = input.RequisitionId ?? quotation?.RequisitionId;
        if (effectiveRequisitionId.HasValue)
        {
            if (effectiveRequisitionId.Value == Guid.Empty)
                return Failure<PurchaseOrderDto>("Requisition identifier cannot be empty.", 400);
            if (quotation is not null && quotation.RequisitionId != effectiveRequisitionId.Value)
                return Failure<PurchaseOrderDto>("The quotation does not belong to the specified requisition.", 409);

            var requisition = await db.ProcurementRequisitions.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == effectiveRequisitionId.Value && x.HospitalId == hospitalId, cancellationToken);
            if (requisition is null)
                return Failure<PurchaseOrderDto>("Procurement requisition not found.", 404);
            if (requisition.Status != ProcurementRequisitionStatuses.Approved)
                return Failure<PurchaseOrderDto>(
                    "A purchase order can only be generated from an approved requisition.", 409);
        }

        IReadOnlyList<PurchaseOrderLineInput>? sourceLines = input.Lines;
        if ((sourceLines is null || sourceLines.Count == 0) && quotation is not null)
        {
            sourceLines = quotation.Lines
                .OrderBy(x => x.SortOrder)
                .Select(x => new PurchaseOrderLineInput(
                    x.ItemCode,
                    x.Description,
                    x.Unit,
                    x.Quantity,
                    x.UnitRate,
                    x.TaxPercent))
                .ToArray();
        }

        if (sourceLines is null || sourceLines.Count is < 1 or > MaximumLines)
            return Failure<PurchaseOrderDto>("Between one and fifty purchase order lines are required.", 400);

        var lines = new List<PurchaseOrderLine>(sourceLines.Count);
        for (var index = 0; index < sourceLines.Count; index++)
        {
            var line = sourceLines[index];
            var description = ProcurementDomainSupport.Normalize(line.Description, 300);
            var unit = ProcurementDomainSupport.Normalize(line.Unit, 40);
            if (!string.IsNullOrWhiteSpace(line.ItemCode) &&
                ProcurementDomainSupport.NormalizeUpperCode(line.ItemCode, 64) is null)
                return Failure<PurchaseOrderDto>("Line item code must be at most 64 characters.", 400);

            if (description is null || unit is null ||
                line.OrderedQuantity <= 0 || line.OrderedQuantity > 1_000_000 ||
                line.UnitPrice <= 0 || line.UnitPrice > 100_000_000 ||
                line.TaxPercent < 0 || line.TaxPercent > 100)
                return Failure<PurchaseOrderDto>(
                    "Each purchase order line requires a description, unit, positive quantity, positive unit price and tax percentage between 0 and 100.", 400);

            var qty = decimal.Round(line.OrderedQuantity, 3);
            var price = decimal.Round(line.UnitPrice, 2);
            var taxPct = decimal.Round(line.TaxPercent, 2);
            var pricing = ProcurementDomainSupport.ComputeLinePricing(qty, price, taxPct);
            var itemCode = ProcurementDomainSupport.DeriveItemCode(line.ItemCode, description);

            lines.Add(new PurchaseOrderLine
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                ItemCode = itemCode,
                Description = description,
                Unit = unit,
                OrderedQuantity = qty,
                ReceivedQuantity = 0m,
                AcceptedQuantity = 0m,
                RejectedQuantity = 0m,
                UnitPrice = price,
                TaxPercent = taxPct,
                LineSubtotal = pricing.Subtotal,
                LineTaxAmount = pricing.TaxAmount,
                LineTotal = pricing.Total,
                SortOrder = index
            });
        }

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var po = new PurchaseOrder
        {
            Id = id,
            TenantId = tenantId,
            HospitalId = hospitalId,
            PurchaseOrderNumber = $"PO-{now:yyyyMMdd}-{id.ToString("N")[..8].ToUpperInvariant()}",
            VendorId = vendor.Id,
            RequisitionId = effectiveRequisitionId,
            QuotationId = quotation?.Id,
            Status = PurchaseOrderStatuses.Draft,
            ExpectedDeliveryDate = input.ExpectedDeliveryDate,
            CurrencyCode = "INR",
            SubtotalAmount = lines.Sum(x => x.LineSubtotal),
            TaxAmount = lines.Sum(x => x.LineTaxAmount),
            TotalAmount = lines.Sum(x => x.LineTotal),
            Notes = ProcurementDomainSupport.NormalizeOptional(input.Notes, 1000),
            CreatedByIssuer = actor.Issuer.Trim(),
            CreatedBySubject = actor.Subject.Trim(),
            Lines = lines
        };

        db.PurchaseOrders.Add(po);
        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.PurchaseOrder,
            po.Id,
            "Created",
            null,
            po.Status,
            po.Notes,
            actor,
            now);

        await db.SaveChangesAsync(cancellationToken);
        return ProcurementResult<PurchaseOrderDto>.Created(ToDto(po, vendor.Code, vendor.Name));
    }

    public async Task<ProcurementResult<ProcurementPage<PurchaseOrderDto>>> ListAsync(
        Guid hospitalId,
        string? status,
        Guid? vendorId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PurchaseOrderPermissions.Read, hospitalId))
            return Failure<ProcurementPage<PurchaseOrderDto>>("Purchase orders not found.", 404);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var normalizedStatus = ProcurementDomainSupport.NormalizeOptional(status, 24);
        if (normalizedStatus is not null && normalizedStatus is not (
            PurchaseOrderStatuses.Draft or
            PurchaseOrderStatuses.PendingApproval or
            PurchaseOrderStatuses.Approved or
            PurchaseOrderStatuses.Rejected or
            PurchaseOrderStatuses.PartiallyReceived or
            PurchaseOrderStatuses.Received or
            PurchaseOrderStatuses.Cancelled))
            return Failure<ProcurementPage<PurchaseOrderDto>>("The purchase order status filter is invalid.", 400);

        var query = db.PurchaseOrders.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.Vendor)
            .Where(x => x.HospitalId == hospitalId);

        if (normalizedStatus is not null)
            query = query.Where(x => x.Status == normalizedStatus);
        if (vendorId.HasValue)
            query = query.Where(x => x.VendorId == vendorId.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return ProcurementResult<ProcurementPage<PurchaseOrderDto>>.Success(
            new(items.Select(x => ToDto(x, x.Vendor.Code, x.Vendor.Name)).ToArray(), page, pageSize, total));
    }

    public async Task<ProcurementResult<PurchaseOrderDto>> GetAsync(
        Guid hospitalId,
        Guid purchaseOrderId,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || purchaseOrderId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PurchaseOrderPermissions.Read, hospitalId))
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);

        var po = await db.PurchaseOrders.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.Vendor)
            .SingleOrDefaultAsync(x => x.Id == purchaseOrderId && x.HospitalId == hospitalId, cancellationToken);

        return po is null
            ? Failure<PurchaseOrderDto>("Purchase order not found.", 404)
            : ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
    }

    public async Task<ProcurementResult<PurchaseOrderDto>> SubmitAsync(
        Guid hospitalId,
        Guid purchaseOrderId,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<PurchaseOrderDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<PurchaseOrderDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || purchaseOrderId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PurchaseOrderPermissions.Manage, hospitalId))
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"po:{tenantId}:{purchaseOrderId}", cancellationToken);
        var po = await FindAsync(hospitalId, purchaseOrderId, cancellationToken);
        if (po is null)
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);
        if (po.Status == PurchaseOrderStatuses.PendingApproval)
            return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
        if (po.Status != PurchaseOrderStatuses.Draft)
            return Failure<PurchaseOrderDto>("Only a draft purchase order can be submitted for approval.", 409);
        if (!po.Vendor.IsActive)
            return Failure<PurchaseOrderDto>("Cannot submit a purchase order for an inactive vendor.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = po.Status;
        po.Status = PurchaseOrderStatuses.PendingApproval;
        po.SubmittedByIssuer = actor.Issuer.Trim();
        po.SubmittedBySubject = actor.Subject.Trim();
        po.SubmittedAtUtc = now;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.PurchaseOrder,
            po.Id,
            "Submitted",
            previousStatus,
            po.Status,
            null,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<PurchaseOrderDto>("The purchase order changed concurrently. Reload and retry.", 409); }

        return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
    }

    public async Task<ProcurementResult<PurchaseOrderDto>> ApproveAsync(
        Guid hospitalId,
        Guid purchaseOrderId,
        PurchaseOrderDecisionInput? input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<PurchaseOrderDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<PurchaseOrderDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || purchaseOrderId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PurchaseOrderPermissions.Approve, hospitalId))
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);

        var rawNotes = input?.Notes ?? input?.Reason;
        if (!string.IsNullOrWhiteSpace(rawNotes) &&
            ProcurementDomainSupport.Normalize(rawNotes, 500) is null)
            return Failure<PurchaseOrderDto>("Approval notes must be at most 500 characters.", 400);
        var notes = ProcurementDomainSupport.NormalizeOptional(rawNotes, 500);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"po:{tenantId}:{purchaseOrderId}", cancellationToken);
        var po = await FindAsync(hospitalId, purchaseOrderId, cancellationToken);
        if (po is null)
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);

        if (ProcurementDomainSupport.SameActor(actor, po.CreatedByIssuer, po.CreatedBySubject) ||
            ProcurementDomainSupport.SameActor(actor, po.SubmittedByIssuer, po.SubmittedBySubject))
            return Failure<PurchaseOrderDto>(
                "The purchase order creator or submitter cannot approve their own purchase order.", 403);

        if (po.Status == PurchaseOrderStatuses.Approved)
            return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
        if (po.Status != PurchaseOrderStatuses.PendingApproval)
            return Failure<PurchaseOrderDto>("Only a purchase order pending approval can be approved.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = po.Status;
        po.Status = PurchaseOrderStatuses.Approved;
        po.DecidedByIssuer = actor.Issuer.Trim();
        po.DecidedBySubject = actor.Subject.Trim();
        po.DecidedAtUtc = now;
        po.DecisionReason = notes;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.PurchaseOrder,
            po.Id,
            "Approved",
            previousStatus,
            po.Status,
            notes,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<PurchaseOrderDto>("The purchase order changed concurrently. Reload and retry.", 409); }

        return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
    }

    public async Task<ProcurementResult<PurchaseOrderDto>> RejectAsync(
        Guid hospitalId,
        Guid purchaseOrderId,
        PurchaseOrderDecisionInput? input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<PurchaseOrderDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<PurchaseOrderDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || purchaseOrderId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PurchaseOrderPermissions.Approve, hospitalId))
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);

        var reason = ProcurementDomainSupport.Normalize(input?.Reason ?? input?.Notes, 500);
        if (reason is null)
            return Failure<PurchaseOrderDto>("A rejection reason of one to 500 characters is required.", 400);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"po:{tenantId}:{purchaseOrderId}", cancellationToken);
        var po = await FindAsync(hospitalId, purchaseOrderId, cancellationToken);
        if (po is null)
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);

        if (ProcurementDomainSupport.SameActor(actor, po.CreatedByIssuer, po.CreatedBySubject) ||
            ProcurementDomainSupport.SameActor(actor, po.SubmittedByIssuer, po.SubmittedBySubject))
            return Failure<PurchaseOrderDto>(
                "The purchase order creator or submitter cannot reject their own purchase order.", 403);

        if (po.Status == PurchaseOrderStatuses.Rejected)
            return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
        if (po.Status != PurchaseOrderStatuses.PendingApproval)
            return Failure<PurchaseOrderDto>("Only a purchase order pending approval can be rejected.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = po.Status;
        po.Status = PurchaseOrderStatuses.Rejected;
        po.DecidedByIssuer = actor.Issuer.Trim();
        po.DecidedBySubject = actor.Subject.Trim();
        po.DecidedAtUtc = now;
        po.DecisionReason = reason;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.PurchaseOrder,
            po.Id,
            "Rejected",
            previousStatus,
            po.Status,
            reason,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<PurchaseOrderDto>("The purchase order changed concurrently. Reload and retry.", 409); }

        return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
    }

    public async Task<ProcurementResult<PurchaseOrderDto>> CancelAsync(
        Guid hospitalId,
        Guid purchaseOrderId,
        PurchaseOrderCancelInput input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<PurchaseOrderDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<PurchaseOrderDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || purchaseOrderId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PurchaseOrderPermissions.Manage, hospitalId))
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);

        var reason = ProcurementDomainSupport.Normalize(input?.Reason, 250);
        if (reason is null)
            return Failure<PurchaseOrderDto>("A cancellation reason of one to 250 characters is required.", 400);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"po:{tenantId}:{purchaseOrderId}", cancellationToken);
        var po = await FindAsync(hospitalId, purchaseOrderId, cancellationToken);
        if (po is null)
            return Failure<PurchaseOrderDto>("Purchase order not found.", 404);
        if (po.Status == PurchaseOrderStatuses.Cancelled)
            return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));

        if (po.Status is not (PurchaseOrderStatuses.Draft or PurchaseOrderStatuses.PendingApproval or PurchaseOrderStatuses.Approved) ||
            po.Lines.Any(line => line.ReceivedQuantity > 0))
            return Failure<PurchaseOrderDto>(
                "Only draft, pending-approval, or unreceived approved purchase orders can be cancelled.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = po.Status;
        po.Status = PurchaseOrderStatuses.Cancelled;
        po.CancelledByIssuer = actor.Issuer.Trim();
        po.CancelledBySubject = actor.Subject.Trim();
        po.CancelledAtUtc = now;
        po.CancelReason = reason;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.PurchaseOrder,
            po.Id,
            "Cancelled",
            previousStatus,
            po.Status,
            reason,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<PurchaseOrderDto>("The purchase order changed concurrently. Reload and retry.", 409); }

        return ProcurementResult<PurchaseOrderDto>.Success(ToDto(po, po.Vendor.Code, po.Vendor.Name));
    }

    private Task<PurchaseOrder?> FindAsync(Guid hospitalId, Guid purchaseOrderId, CancellationToken cancellationToken) =>
        db.PurchaseOrders
            .Include(x => x.Lines)
            .Include(x => x.Vendor)
            .SingleOrDefaultAsync(x => x.Id == purchaseOrderId && x.HospitalId == hospitalId, cancellationToken);

    private static PurchaseOrderDto ToDto(PurchaseOrder po, string vendorCode, string vendorName) => new(
        po.Id,
        po.HospitalId,
        po.PurchaseOrderNumber,
        po.VendorId,
        vendorCode,
        vendorName,
        po.RequisitionId,
        po.QuotationId,
        po.Status,
        po.ExpectedDeliveryDate,
        po.CurrencyCode,
        po.SubtotalAmount,
        po.TaxAmount,
        po.TotalAmount,
        po.Notes,
        po.CreatedByIssuer,
        po.CreatedBySubject,
        po.SubmittedByIssuer,
        po.SubmittedBySubject,
        po.SubmittedAtUtc,
        po.DecidedByIssuer,
        po.DecidedBySubject,
        po.DecidedAtUtc,
        po.DecisionReason,
        po.CancelReason,
        po.CreatedAtUtc,
        po.UpdatedAtUtc,
        po.Lines.OrderBy(x => x.SortOrder).Select(line => new PurchaseOrderLineDto(
            line.Id,
            line.ItemCode,
            line.Description,
            line.Unit,
            line.OrderedQuantity,
            line.ReceivedQuantity,
            line.AcceptedQuantity,
            line.RejectedQuantity,
            line.OrderedQuantity - line.ReceivedQuantity,
            line.UnitPrice,
            line.TaxPercent,
            line.LineSubtotal,
            line.LineTaxAmount,
            line.LineTotal,
            line.SortOrder)).ToArray());

    private static ProcurementResult<T> Failure<T>(string message, int statusCode) =>
        ProcurementResult<T>.Failure(message, statusCode);
}
