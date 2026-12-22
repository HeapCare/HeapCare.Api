using HeapCare.Application.Clinical;
using HeapCare.Application.Pharmacy;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Pharmacy;

public sealed class PharmacyService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IPharmacyService
{
    private const int MaxBatchLength = 64;
    private const int MaxLinesPerOperation = 25;
    private const int DefaultPrescriptionValidityDays = 30;
    private const int ExpiringSoonWindowDays = 30;

    public async Task<PharmacyResult<PharmacyHandoffPage>> ListHandoffsAsync(
        Guid hospitalId, PharmacyHandoffQuery query, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PrescriptionPermissions.PharmacyInboxRead, hospitalId))
            return Fail<PharmacyHandoffPage>("Pharmacy hand-offs not found.", 404);

        var statusFilter = NormalizeOptional(query.Status, 24);
        if (statusFilter is not null && statusFilter is not (
            PrescriptionHandoffStatuses.Pending or
            PrescriptionHandoffStatuses.Acknowledged or
            PrescriptionHandoffStatuses.Rejected))
            return Fail<PharmacyHandoffPage>("The hand-off status filter is invalid.", 400);

        var eventFilter = NormalizeOptional(query.EventType, 40);
        if (eventFilter is not null && eventFilter is not (
            PrescriptionHandoffEvents.Signed or
            PrescriptionHandoffEvents.Cancelled))
            return Fail<PharmacyHandoffPage>("The hand-off event filter is invalid.", 400);

        var page = query.Page < 1 ? 1 : Math.Min(query.Page, 2_000_000);
        var pageSize = query.PageSize < 1 ? 25 : Math.Min(query.PageSize, 100);
        var searchTerm = NormalizeOptional(query.Search, 100);

        var handoffsQuery =
            from handoff in db.PrescriptionPharmacyHandoffs.AsNoTracking()
            join prescription in db.OpdPrescriptions.AsNoTracking()
                on new { handoff.TenantId, handoff.HospitalId, Id = handoff.PrescriptionId }
                equals new { prescription.TenantId, prescription.HospitalId, prescription.Id }
            where handoff.HospitalId == hospitalId
            select new { Handoff = handoff, Prescription = prescription };

        if (statusFilter is not null)
            handoffsQuery = handoffsQuery.Where(row => row.Handoff.Status == statusFilter);

        if (eventFilter is not null)
            handoffsQuery = handoffsQuery.Where(row => row.Handoff.EventType == eventFilter);

        if (searchTerm is not null)
        {
            var pattern = $"%{searchTerm}%";
            handoffsQuery = handoffsQuery.Where(row =>
                EF.Functions.ILike(row.Prescription.PrescriptionNumber, pattern) ||
                db.OpdPrescriptionItems.Any(item =>
                    item.PrescriptionId == row.Prescription.Id &&
                    !item.IsVoided &&
                    (EF.Functions.ILike(item.MedicationCode, pattern) ||
                     EF.Functions.ILike(item.MedicationDisplayName, pattern) ||
                     EF.Functions.ILike(item.GenericName, pattern))));
        }

        var totalCount = await handoffsQuery.CountAsync(cancellationToken);
        var rows = await handoffsQuery
            .OrderByDescending(row => row.Handoff.CreatedAtUtc)
            .ThenByDescending(row => row.Handoff.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
            return PharmacyResult<PharmacyHandoffPage>.Success(new([], page, pageSize, totalCount));

        var prescriptionIds = rows.Select(r => r.Prescription.Id).Distinct().ToArray();

        var itemsByPrescription = (await db.OpdPrescriptionItems.AsNoTracking()
            .Where(item => prescriptionIds.Contains(item.PrescriptionId) && !item.IsVoided)
            .OrderBy(item => item.SortOrder)
            .ToListAsync(cancellationToken))
            .GroupBy(item => item.PrescriptionId)
            .ToDictionary(g => g.Key, g => g.ToArray());

        var allHandoffsByPrescription = (await db.PrescriptionPharmacyHandoffs.AsNoTracking()
            .Where(h => prescriptionIds.Contains(h.PrescriptionId))
            .OrderBy(h => h.CreatedAtUtc)
            .ToListAsync(cancellationToken))
            .GroupBy(h => h.PrescriptionId)
            .ToDictionary(g => g.Key, g => g.ToArray());

        var dispenseTotalsByLine = await db.PharmacyDispenseItems.AsNoTracking()
            .Where(item => item.HospitalId == hospitalId &&
                db.PharmacyDispenses.Any(d => d.Id == item.DispenseId && prescriptionIds.Contains(d.PrescriptionId)))
            .GroupBy(item => item.PrescriptionItemId)
            .Select(g => new
            {
                PrescriptionItemId = g.Key,
                Dispensed = g.Sum(x => x.QuantityDispensed),
                Reversed = g.Sum(x => x.QuantityReversed),
                Returned = g.Sum(x => x.QuantityReturned)
            })
            .ToDictionaryAsync(x => x.PrescriptionItemId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var reservedByLine = await db.PharmacyStockReservations.AsNoTracking()
            .Where(r => r.HospitalId == hospitalId &&
                prescriptionIds.Contains(r.PrescriptionId) &&
                r.Status == PharmacyStockReservationStatuses.Active &&
                (!r.ExpiresAtUtc.HasValue || r.ExpiresAtUtc > now))
            .GroupBy(r => r.PrescriptionItemId)
            .Select(g => new { PrescriptionItemId = g.Key, Reserved = g.Sum(x => x.QuantityReserved) })
            .ToDictionaryAsync(x => x.PrescriptionItemId, x => x.Reserved, cancellationToken);

        var openInterventionsByPrescription = await db.PharmacyInterventions.AsNoTracking()
            .Where(i => i.HospitalId == hospitalId &&
                prescriptionIds.Contains(i.PrescriptionId) &&
                (i.ClarificationStatus == PharmacyInterventionStatuses.Open ||
                 i.ClarificationStatus == PharmacyInterventionStatuses.ClarificationRequested))
            .GroupBy(i => i.PrescriptionId)
            .Select(g => new { PrescriptionId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PrescriptionId, x => x.Count, cancellationToken);

        var results = rows.Select(row =>
        {
            var rx = row.Prescription;
            var rxItems = itemsByPrescription.GetValueOrDefault(rx.Id, []);
            var validUntilUtc = ComputeValidUntilUtc(rx, rxItems);

            var lineDtos = rxItems.Select(item =>
            {
                var totals = dispenseTotalsByLine.GetValueOrDefault(item.Id);
                var dispensed = totals?.Dispensed ?? 0m;
                var reversed = totals?.Reversed ?? 0m;
                var returned = totals?.Returned ?? 0m;
                var reserved = reservedByLine.GetValueOrDefault(item.Id, 0m);
                var activeDispensed = dispensed - reversed;
                var remaining = Math.Max(0m, item.Quantity - activeDispensed);
                return new PharmacyHandoffLineItemDto(
                    item.Id,
                    item.MedicationCatalogueItemId,
                    item.MedicationCode,
                    item.MedicationDisplayName,
                    item.GenericName,
                    item.BrandName,
                    item.DosageForm,
                    item.Strength,
                    item.Dose,
                    item.Route,
                    item.Frequency,
                    item.DurationDays,
                    item.Quantity,
                    dispensed,
                    reversed,
                    returned,
                    reserved,
                    remaining,
                    item.Instructions,
                    item.SortOrder);
            }).ToArray();

            var fulfillmentStatus = ComputeFulfillmentStatus(rx, validUntilUtc, now, lineDtos);
            var rxHandoffs = allHandoffsByPrescription.GetValueOrDefault(rx.Id, [])
                .Select(h => new PrescriptionPharmacyHandoffDto(
                    h.Id, h.EventType, h.Status, h.CreatedAtUtc, h.AcknowledgedAtUtc))
                .ToArray();

            return new PharmacyHandoffQueueItemDto(
                row.Handoff.Id,
                rx.Id,
                rx.HospitalId,
                rx.DepartmentId,
                rx.PatientId,
                rx.EncounterId,
                rx.PrescriptionNumber,
                rx.Status,
                row.Handoff.EventType,
                row.Handoff.Status,
                row.Handoff.CreatedAtUtc,
                rx.SignedAtUtc,
                validUntilUtc,
                row.Handoff.AcknowledgedAtUtc,
                row.Handoff.RejectionReason,
                rx.CancelledAtUtc,
                rx.CancellationReason,
                fulfillmentStatus,
                openInterventionsByPrescription.GetValueOrDefault(rx.Id, 0),
                lineDtos,
                rxHandoffs);
        }).ToArray();

        return PharmacyResult<PharmacyHandoffPage>.Success(new(results, page, pageSize, totalCount));
    }

    public async Task<PharmacyResult<PharmacyStockLotPage>> ListStockLotsAsync(
        Guid hospitalId, PharmacyStockLotQuery query, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PharmacyPermissions.InventoryRead, hospitalId))
            return Fail<PharmacyStockLotPage>("Pharmacy inventory not found.", 404);

        var statusFilter = NormalizeOptional(query.Status, 24);
        if (statusFilter is not null && statusFilter is not (
            PharmacyStockLotStatuses.Active or
            PharmacyStockLotStatuses.Quarantined or
            PharmacyStockLotStatuses.Recalled or
            PharmacyStockLotStatuses.Depleted))
            return Fail<PharmacyStockLotPage>("The stock lot status filter is invalid.", 400);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var page = query.Page < 1 ? 1 : Math.Min(query.Page, 2_000_000);
        var pageSize = query.PageSize < 1 ? 25 : Math.Min(query.PageSize, 100);
        var searchTerm = NormalizeOptional(query.Search, 100);

        var lotsQuery = db.PharmacyStockLots.AsNoTracking()
            .Where(lot => lot.HospitalId == hospitalId);

        if (query.MedicationCatalogueItemId is Guid medId && medId != Guid.Empty)
            lotsQuery = lotsQuery.Where(lot => lot.MedicationCatalogueItemId == medId);

        if (statusFilter is not null)
            lotsQuery = lotsQuery.Where(lot => lot.Status == statusFilter);
        else if (!query.IncludeDepleted)
            lotsQuery = lotsQuery.Where(lot => lot.Status != PharmacyStockLotStatuses.Depleted);

        if (query.ExpiringSoonOnly)
        {
            var horizon = today.AddDays(ExpiringSoonWindowDays);
            lotsQuery = lotsQuery.Where(lot => lot.ExpiryDate >= today && lot.ExpiryDate <= horizon);
        }

        if (searchTerm is not null)
        {
            var pattern = $"%{searchTerm}%";
            lotsQuery = lotsQuery.Where(lot =>
                EF.Functions.ILike(lot.BatchNumber, pattern) ||
                EF.Functions.ILike(lot.MedicationCode, pattern) ||
                EF.Functions.ILike(lot.MedicationDisplayName, pattern) ||
                (lot.GrnReference != null && EF.Functions.ILike(lot.GrnReference, pattern)));
        }

        var total = await lotsQuery.CountAsync(cancellationToken);
        var lots = await lotsQuery
            .OrderBy(lot => lot.ExpiryDate)
            .ThenBy(lot => lot.ReceivedAtUtc)
            .ThenBy(lot => lot.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PharmacyResult<PharmacyStockLotPage>.Success(new(
            lots.Select(l => ToLotDto(l, today)).ToArray(), page, pageSize, total));
    }

    public async Task<PharmacyResult<PharmacyStockLotDto>> ReceiveStockLotAsync(
        Guid hospitalId, PharmacyStockLotCreateInput input, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.InventoryManage, hospitalId))
            return Fail<PharmacyStockLotDto>("Pharmacy inventory not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyStockLotDto>("A valid actor and stock lot receipt input are required.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyStockLotDto>("A validated tenant context is required.", 403);

        var batchNumber = Normalize(input.BatchNumber, MaxBatchLength)?.ToUpperInvariant();
        if (input.MedicationCatalogueItemId == Guid.Empty ||
            batchNumber is null ||
            input.Quantity <= 0 || input.Quantity > 1_000_000 ||
            input.UnitCost < 0 || input.UnitCost > 1_000_000)
            return Fail<PharmacyStockLotDto>(
                "Medication, batch number (1-64 chars), positive quantity and non-negative unit cost are required.", 400);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (input.ExpiryDate < today)
            return Fail<PharmacyStockLotDto>("Cannot receive an already-expired medication batch into active stock.", 400);

        var vendorRef = NormalizeOptional(input.VendorReference, 120);
        var grnRef = NormalizeOptional(input.GrnReference, 80);

        var med = await db.MedicationCatalogueItems.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == input.MedicationCatalogueItemId && x.HospitalId == hospitalId, cancellationToken);
        if (med is null)
            return Fail<PharmacyStockLotDto>("Medication catalogue item not found in this hospital.", 404);
        if (!med.IsActive)
            return Fail<PharmacyStockLotDto>("Cannot receive stock for an inactive medication catalogue item.", 409);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquireStockLockAsync(tenantId, hospitalId, med.Id, cancellationToken);

        var duplicateBatch = await db.PharmacyStockLots.AnyAsync(
            x => x.HospitalId == hospitalId && x.MedicationCatalogueItemId == med.Id && x.BatchNumber == batchNumber,
            cancellationToken);
        if (duplicateBatch)
            return Fail<PharmacyStockLotDto>(
                "A stock lot with this batch number already exists for this medication in the hospital.", 409);

        var qty = decimal.Round(input.Quantity, 3);
        var cost = decimal.Round(input.UnitCost, 2);
        var now = DateTimeOffset.UtcNow;

        var lot = new PharmacyStockLot
        {
            HospitalId = hospitalId,
            MedicationCatalogueItemId = med.Id,
            MedicationCode = med.Code,
            MedicationDisplayName = med.DisplayName,
            GenericName = med.GenericName,
            DosageForm = med.DosageForm,
            Strength = med.Strength,
            BatchNumber = batchNumber,
            ExpiryDate = input.ExpiryDate,
            QuantityOnHand = qty,
            ReservedQuantity = 0m,
            UnitCost = cost,
            VendorReference = vendorRef,
            VendorId = input.VendorId == Guid.Empty ? null : input.VendorId,
            GrnReference = grnRef,
            Status = PharmacyStockLotStatuses.Active,
            IsRecalled = false,
            ReceivedAtUtc = now,
            ReceivedByIssuer = actor.Issuer.Trim(),
            ReceivedBySubject = actor.Subject.Trim()
        };
        db.PharmacyStockLots.Add(lot);
        AddMovement(
            hospitalId,
            lot,
            PharmacyStockMovementTypes.Receipt,
            qty,
            0m,
            "StockLot",
            lot.Id,
            grnRef is not null ? $"GRN receipt: {grnRef}" : "Stock lot receipt",
            actor,
            now);

        await db.SaveChangesAsync(cancellationToken);
        if (tx is not null) await tx.CommitAsync(cancellationToken);
        return PharmacyResult<PharmacyStockLotDto>.Created(ToLotDto(lot, today));
    }

    public async Task<PharmacyResult<PharmacyStockLotDto>> AdjustStockLotAsync(
        Guid hospitalId, Guid lotId, PharmacyStockLotAdjustInput input, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || lotId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.InventoryManage, hospitalId))
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyStockLotDto>("A valid actor and adjustment details are required.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyStockLotDto>("A validated tenant context is required.", 403);

        var reason = Normalize(input.Reason, 500);
        var delta = decimal.Round(input.QuantityDelta, 3);
        if (reason is null || delta == 0m || Math.Abs(delta) > 1_000_000m)
            return Fail<PharmacyStockLotDto>("A non-zero quantity delta and reason (1-500 chars) are required.", 400);

        var lotMetadata = await db.PharmacyStockLots.AsNoTracking()
            .Where(x => x.Id == lotId && x.HospitalId == hospitalId)
            .Select(x => new { x.MedicationCatalogueItemId })
            .SingleOrDefaultAsync(cancellationToken);
        if (lotMetadata is null)
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquireStockLockAsync(tenantId, hospitalId, lotMetadata.MedicationCatalogueItemId, cancellationToken);

        var lot = await db.PharmacyStockLots.SingleOrDefaultAsync(
            x => x.Id == lotId && x.HospitalId == hospitalId, cancellationToken);
        if (lot is null)
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        if (lot.IsRecalled || lot.Status == PharmacyStockLotStatuses.Recalled)
            return Fail<PharmacyStockLotDto>("Recalled stock lots cannot be adjusted.", 409);

        var nextOnHand = lot.QuantityOnHand + delta;
        if (nextOnHand < 0m || nextOnHand < lot.ReservedQuantity)
            return Fail<PharmacyStockLotDto>(
                "Adjustment would result in negative stock or reduce quantity below active reservations.", 409);

        lot.QuantityOnHand = nextOnHand;
        if (lot.Status != PharmacyStockLotStatuses.Quarantined)
            lot.Status = nextOnHand == 0m ? PharmacyStockLotStatuses.Depleted : PharmacyStockLotStatuses.Active;

        var now = DateTimeOffset.UtcNow;
        AddMovement(
            hospitalId,
            lot,
            PharmacyStockMovementTypes.Adjustment,
            delta,
            0m,
            "StockLot",
            lot.Id,
            reason,
            actor,
            now);

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyStockLotDto>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return PharmacyResult<PharmacyStockLotDto>.Success(ToLotDto(lot, today));
    }

    public async Task<PharmacyResult<PharmacyStockLotDto>> QuarantineStockLotAsync(
        Guid hospitalId, Guid lotId, PharmacyStockLotQuarantineInput input, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || lotId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.InventoryManage, hospitalId))
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyStockLotDto>("A valid actor and quarantine details are required.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyStockLotDto>("A validated tenant context is required.", 403);

        var reason = Normalize(input.Reason, 500);
        if (reason is null)
            return Fail<PharmacyStockLotDto>("A reason between one and 500 characters is required.", 400);

        var lotMeta = await db.PharmacyStockLots.AsNoTracking()
            .Where(x => x.Id == lotId && x.HospitalId == hospitalId)
            .Select(x => new { x.MedicationCatalogueItemId })
            .SingleOrDefaultAsync(cancellationToken);
        if (lotMeta is null)
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquireStockLockAsync(tenantId, hospitalId, lotMeta.MedicationCatalogueItemId, cancellationToken);

        var lot = await db.PharmacyStockLots.SingleOrDefaultAsync(
            x => x.Id == lotId && x.HospitalId == hospitalId, cancellationToken);
        if (lot is null)
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        if (lot.IsRecalled || lot.Status == PharmacyStockLotStatuses.Recalled)
            return Fail<PharmacyStockLotDto>("Recalled lots cannot change quarantine state outside recall administration.", 409);

        var now = DateTimeOffset.UtcNow;
        if (input.Quarantine)
        {
            if (lot.Status == PharmacyStockLotStatuses.Quarantined)
                return PharmacyResult<PharmacyStockLotDto>.Success(ToLotDto(lot, DateOnly.FromDateTime(DateTime.UtcNow)));

            await ReleaseLotReservationsAsync(hospitalId, lot, reason, actor, now, cancellationToken);
            lot.Status = PharmacyStockLotStatuses.Quarantined;
            lot.QuarantineReason = reason;
            AddMovement(
                hospitalId,
                lot,
                PharmacyStockMovementTypes.Quarantine,
                0m,
                0m,
                "StockLot",
                lot.Id,
                reason,
                actor,
                now);
        }
        else
        {
            if (lot.Status != PharmacyStockLotStatuses.Quarantined)
                return Fail<PharmacyStockLotDto>("Only a quarantined non-recalled lot can be released.", 409);

            lot.Status = lot.QuantityOnHand > 0m ? PharmacyStockLotStatuses.Active : PharmacyStockLotStatuses.Depleted;
            lot.QuarantineReason = null;
            AddMovement(
                hospitalId,
                lot,
                PharmacyStockMovementTypes.ReleaseQuarantine,
                0m,
                0m,
                "StockLot",
                lot.Id,
                reason,
                actor,
                now);
        }

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyStockLotDto>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        return PharmacyResult<PharmacyStockLotDto>.Success(ToLotDto(lot, DateOnly.FromDateTime(DateTime.UtcNow)));
    }

    public async Task<PharmacyResult<PharmacyStockLotDto>> RecordLotWastageAsync(
        Guid hospitalId, Guid lotId, PharmacyStockLotWastageInput input, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || lotId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.ReturnManage, hospitalId))
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyStockLotDto>("A valid actor and wastage details are required.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyStockLotDto>("A validated tenant context is required.", 403);

        var qty = decimal.Round(input.Quantity, 3);
        var reason = Normalize(input.Reason, 500);
        if (qty <= 0m || qty > 1_000_000m || reason is null)
            return Fail<PharmacyStockLotDto>("A positive wastage quantity and reason (1-500 chars) are required.", 400);

        var lotMeta = await db.PharmacyStockLots.AsNoTracking()
            .Where(x => x.Id == lotId && x.HospitalId == hospitalId)
            .Select(x => new { x.MedicationCatalogueItemId })
            .SingleOrDefaultAsync(cancellationToken);
        if (lotMeta is null)
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquireStockLockAsync(tenantId, hospitalId, lotMeta.MedicationCatalogueItemId, cancellationToken);

        var lot = await db.PharmacyStockLots.SingleOrDefaultAsync(
            x => x.Id == lotId && x.HospitalId == hospitalId, cancellationToken);
        if (lot is null)
            return Fail<PharmacyStockLotDto>("Stock lot not found.", 404);

        var unreserved = lot.QuantityOnHand - lot.ReservedQuantity;
        if (qty > unreserved)
            return Fail<PharmacyStockLotDto>("Wastage quantity exceeds unreserved stock on hand.", 409);

        lot.QuantityOnHand -= qty;
        if (lot.QuantityOnHand == 0m && lot.Status == PharmacyStockLotStatuses.Active)
            lot.Status = PharmacyStockLotStatuses.Depleted;

        var now = DateTimeOffset.UtcNow;
        AddMovement(
            hospitalId,
            lot,
            PharmacyStockMovementTypes.Wastage,
            -qty,
            0m,
            "StockLot",
            lot.Id,
            reason,
            actor,
            now);

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyStockLotDto>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        return PharmacyResult<PharmacyStockLotDto>.Success(ToLotDto(lot, DateOnly.FromDateTime(DateTime.UtcNow)));
    }

    public async Task<PharmacyResult<PharmacyStockMovementPage>> ListStockMovementsAsync(
        Guid hospitalId, PharmacyStockMovementQuery query, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PharmacyPermissions.InventoryRead, hospitalId))
            return Fail<PharmacyStockMovementPage>("Pharmacy inventory not found.", 404);

        var page = query.Page < 1 ? 1 : Math.Min(query.Page, 2_000_000);
        var pageSize = query.PageSize < 1 ? 25 : Math.Min(query.PageSize, 100);
        var movementType = NormalizeOptional(query.MovementType, 32);

        var baseQuery =
            from m in db.PharmacyStockMovements.AsNoTracking()
            join lot in db.PharmacyStockLots.AsNoTracking()
                on new { m.TenantId, m.HospitalId, Id = m.StockLotId }
                equals new { lot.TenantId, lot.HospitalId, lot.Id }
            where m.HospitalId == hospitalId
            select new { Movement = m, Lot = lot };

        if (query.StockLotId is Guid lotId && lotId != Guid.Empty)
            baseQuery = baseQuery.Where(x => x.Movement.StockLotId == lotId);

        if (query.MedicationCatalogueItemId is Guid medId && medId != Guid.Empty)
            baseQuery = baseQuery.Where(x => x.Movement.MedicationCatalogueItemId == medId);

        if (movementType is not null)
            baseQuery = baseQuery.Where(x => x.Movement.MovementType == movementType);

        var total = await baseQuery.CountAsync(cancellationToken);
        var items = await baseQuery
            .OrderByDescending(x => x.Movement.OccurredAtUtc)
            .ThenByDescending(x => x.Movement.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new PharmacyStockMovementDto(
                x.Movement.Id,
                x.Movement.HospitalId,
                x.Movement.StockLotId,
                x.Lot.BatchNumber,
                x.Movement.MedicationCatalogueItemId,
                x.Lot.MedicationCode,
                x.Lot.MedicationDisplayName,
                x.Movement.MovementType,
                x.Movement.QuantityDelta,
                x.Movement.ReservedDelta,
                x.Movement.BalanceOnHandAfter,
                x.Movement.BalanceReservedAfter,
                x.Movement.ReferenceType,
                x.Movement.ReferenceId,
                x.Movement.Reason,
                x.Movement.ActorIssuer,
                x.Movement.ActorSubject,
                x.Movement.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return PharmacyResult<PharmacyStockMovementPage>.Success(new(items, page, pageSize, total));
    }

    public async Task<PharmacyResult<IReadOnlyList<PharmacyStockReservationDto>>> ListPrescriptionReservationsAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PrescriptionPermissions.PharmacyInboxRead, hospitalId))
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>("Prescription not found.", 404);

        var rxExists = await db.OpdPrescriptions.AsNoTracking()
            .AnyAsync(x => x.Id == prescriptionId && x.HospitalId == hospitalId, cancellationToken);
        if (!rxExists)
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>("Prescription not found.", 404);

        var rows = await (
            from r in db.PharmacyStockReservations.AsNoTracking()
            join lot in db.PharmacyStockLots.AsNoTracking()
                on new { r.TenantId, r.HospitalId, Id = r.StockLotId }
                equals new { lot.TenantId, lot.HospitalId, lot.Id }
            where r.HospitalId == hospitalId && r.PrescriptionId == prescriptionId
            orderby r.ReservedAtUtc descending
            select new PharmacyStockReservationDto(
                r.Id, r.HospitalId, r.PrescriptionId, r.PrescriptionItemId,
                r.MedicationCatalogueItemId, r.StockLotId, lot.BatchNumber, lot.ExpiryDate,
                r.QuantityReserved, r.Status, r.ReservedAtUtc, r.ExpiresAtUtc,
                r.ResolvedAtUtc, r.ResolutionReason))
            .ToListAsync(cancellationToken);

        return PharmacyResult<IReadOnlyList<PharmacyStockReservationDto>>.Success(rows);
    }

    public async Task<PharmacyResult<IReadOnlyList<PharmacyStockReservationDto>>> CreateReservationsAsync(
        Guid hospitalId, Guid prescriptionId, PharmacyStockReservationCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.DispenseManage, hospitalId))
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>("Prescription not found.", 404);

        if (input is null || !IsValidActor(actor) || input.Lines is null ||
            input.Lines.Count is < 1 or > MaxLinesPerOperation)
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>(
                "A valid actor and one to twenty-five reservation lines are required.", 400);

        if (input.ExpiresInMinutes is < 1 or > 1440)
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>(
                "Reservation expiry window must be between 1 and 1440 minutes.", 400);

        if (input.Lines.Any(l => l.PrescriptionItemId == Guid.Empty || l.Quantity <= 0 || l.Quantity > 100_000) ||
            input.Lines.Select(l => l.PrescriptionItemId).Distinct().Count() != input.Lines.Count)
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>(
                "Each reservation line must reference a distinct prescription item with positive quantity.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>("A validated tenant context is required.", 403);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquirePrescriptionLockAsync(tenantId, hospitalId, prescriptionId, cancellationToken);

        var gate = await ValidateDispenseEligibilityAsync(hospitalId, prescriptionId, actor, cancellationToken);
        if (!gate.IsSuccess)
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>(gate.Error!, gate.StatusCode);

        var (prescription, rxItems) = gate.Value!;
        var rxItemMap = rxItems.ToDictionary(x => x.Id);

        var medIdsToLoad = new HashSet<Guid>();
        foreach (var line in input.Lines)
        {
            if (!rxItemMap.TryGetValue(line.PrescriptionItemId, out var rxItem))
                return Fail<IReadOnlyList<PharmacyStockReservationDto>>(
                    "One or more prescription items do not belong to this prescription.", 400);
            var targetMedId = line.SubstituteMedicationCatalogueItemId ?? rxItem.MedicationCatalogueItemId;
            medIdsToLoad.Add(targetMedId);
        }

        var meds = await db.MedicationCatalogueItems.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.IsActive && medIdsToLoad.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        if (meds.Count != medIdsToLoad.Count)
            return Fail<IReadOnlyList<PharmacyStockReservationDto>>(
                "One or more medications are inactive or unavailable in this hospital.", 409);

        foreach (var medId in medIdsToLoad.OrderBy(id => id))
            await AcquireStockLockAsync(tenantId, hospitalId, medId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await ExpireStaleReservationsForPrescriptionAsync(hospitalId, prescriptionId, actor, now, cancellationToken);

        var lineBalances = await LoadLineFulfillmentBalancesAsync(hospitalId, prescriptionId, now, cancellationToken);
        foreach (var line in input.Lines)
        {
            var rxItem = rxItemMap[line.PrescriptionItemId];
            var requestedQty = decimal.Round(line.Quantity, 3);
            var bal = lineBalances.GetValueOrDefault(rxItem.Id);
            var unreservedRemaining = rxItem.Quantity - (bal.Dispensed - bal.Reversed) - bal.Reserved;
            if (requestedQty > unreservedRemaining)
                return Fail<IReadOnlyList<PharmacyStockReservationDto>>(
                    $"Cannot reserve more than the remaining unreserved quantity ({unreservedRemaining:0.###}) for {rxItem.MedicationCode}.", 409);
        }

        var expiresAt = input.ExpiresInMinutes.HasValue
            ? now.AddMinutes(input.ExpiresInMinutes.Value)
            : (DateTimeOffset?)null;

        var createdReservations = new List<(PharmacyStockReservation Reservation, PharmacyStockLot Lot)>();
        foreach (var line in input.Lines)
        {
            var rxItem = rxItemMap[line.PrescriptionItemId];
            var targetMedId = line.SubstituteMedicationCatalogueItemId ?? rxItem.MedicationCatalogueItemId;
            var med = meds[targetMedId];
            var needed = decimal.Round(line.Quantity, 3);

            var eligibleLots = await db.PharmacyStockLots
                .Where(l => l.HospitalId == hospitalId &&
                    l.MedicationCatalogueItemId == targetMedId &&
                    l.Status == PharmacyStockLotStatuses.Active &&
                    !l.IsRecalled &&
                    l.ExpiryDate >= today &&
                    l.QuantityOnHand > l.ReservedQuantity)
                .OrderBy(l => l.ExpiryDate)
                .ThenBy(l => l.ReceivedAtUtc)
                .ThenBy(l => l.Id)
                .ToListAsync(cancellationToken);

            foreach (var lot in eligibleLots)
            {
                if (needed <= 0m) break;
                var available = lot.QuantityOnHand - lot.ReservedQuantity;
                if (available <= 0m) continue;
                var take = Math.Min(needed, available);

                lot.ReservedQuantity += take;
                var reservation = new PharmacyStockReservation
                {
                    HospitalId = hospitalId,
                    PrescriptionId = prescription.Id,
                    PrescriptionItemId = rxItem.Id,
                    MedicationCatalogueItemId = targetMedId,
                    StockLotId = lot.Id,
                    QuantityReserved = take,
                    Status = PharmacyStockReservationStatuses.Active,
                    ReservedAtUtc = now,
                    ExpiresAtUtc = expiresAt,
                    ReservedByIssuer = actor.Issuer.Trim(),
                    ReservedBySubject = actor.Subject.Trim()
                };
                db.PharmacyStockReservations.Add(reservation);
                AddMovement(
                    hospitalId,
                    lot,
                    PharmacyStockMovementTypes.Reserve,
                    0m,
                    take,
                    "Reservation",
                    reservation.Id,
                    $"Reserved for {prescription.PrescriptionNumber}",
                    actor,
                    now);
                createdReservations.Add((reservation, lot));
                needed -= take;
            }

            if (needed > 0m)
                return Fail<IReadOnlyList<PharmacyStockReservationDto>>(
                    $"Insufficient non-expired, non-recalled stock available to reserve {med.Code}.", 409);
        }

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<IReadOnlyList<PharmacyStockReservationDto>>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        return PharmacyResult<IReadOnlyList<PharmacyStockReservationDto>>.Created(
            createdReservations.Select(x => new PharmacyStockReservationDto(
                x.Reservation.Id,
                x.Reservation.HospitalId,
                x.Reservation.PrescriptionId,
                x.Reservation.PrescriptionItemId,
                x.Reservation.MedicationCatalogueItemId,
                x.Reservation.StockLotId,
                x.Lot.BatchNumber,
                x.Lot.ExpiryDate,
                x.Reservation.QuantityReserved,
                x.Reservation.Status,
                x.Reservation.ReservedAtUtc,
                x.Reservation.ExpiresAtUtc,
                x.Reservation.ResolvedAtUtc,
                x.Reservation.ResolutionReason)).ToArray());
    }

    public async Task<PharmacyResult<PharmacyStockReservationDto>> ReleaseReservationAsync(
        Guid hospitalId, Guid prescriptionId, Guid reservationId, PharmacyStockReservationReleaseInput? input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty || reservationId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.DispenseManage, hospitalId))
            return Fail<PharmacyStockReservationDto>("Stock reservation not found.", 404);

        if (!IsValidActor(actor))
            return Fail<PharmacyStockReservationDto>("A validated actor is required.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyStockReservationDto>("A validated tenant context is required.", 403);

        var reason = NormalizeOptional(input?.Reason, 250) ?? "Released by pharmacy";

        var meta = await db.PharmacyStockReservations.AsNoTracking()
            .Where(x => x.Id == reservationId && x.HospitalId == hospitalId && x.PrescriptionId == prescriptionId)
            .Select(x => new { x.MedicationCatalogueItemId })
            .SingleOrDefaultAsync(cancellationToken);
        if (meta is null)
            return Fail<PharmacyStockReservationDto>("Stock reservation not found.", 404);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquirePrescriptionLockAsync(tenantId, hospitalId, prescriptionId, cancellationToken);
        await AcquireStockLockAsync(tenantId, hospitalId, meta.MedicationCatalogueItemId, cancellationToken);

        var reservation = await db.PharmacyStockReservations.SingleOrDefaultAsync(
            x => x.Id == reservationId && x.HospitalId == hospitalId && x.PrescriptionId == prescriptionId,
            cancellationToken);
        if (reservation is null)
            return Fail<PharmacyStockReservationDto>("Stock reservation not found.", 404);

        var lot = await db.PharmacyStockLots.SingleAsync(
            x => x.Id == reservation.StockLotId && x.HospitalId == hospitalId, cancellationToken);

        if (reservation.Status == PharmacyStockReservationStatuses.Released)
            return PharmacyResult<PharmacyStockReservationDto>.Success(ToReservationDto(reservation, lot));

        if (reservation.Status != PharmacyStockReservationStatuses.Active)
            return Fail<PharmacyStockReservationDto>("Only an active reservation can be released.", 409);

        var now = DateTimeOffset.UtcNow;
        var releaseQty = Math.Min(reservation.QuantityReserved, lot.ReservedQuantity);
        lot.ReservedQuantity -= releaseQty;
        reservation.Status = PharmacyStockReservationStatuses.Released;
        reservation.ResolvedAtUtc = now;
        reservation.ResolutionReason = reason;

        AddMovement(
            hospitalId,
            lot,
            PharmacyStockMovementTypes.ReleaseReservation,
            0m,
            -releaseQty,
            "Reservation",
            reservation.Id,
            reason,
            actor,
            now);

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyStockReservationDto>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        return PharmacyResult<PharmacyStockReservationDto>.Success(ToReservationDto(reservation, lot));
    }

    public async Task<PharmacyResult<IReadOnlyList<PharmacyInterventionDto>>> ListInterventionsAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PrescriptionPermissions.PharmacyInboxRead, hospitalId))
            return Fail<IReadOnlyList<PharmacyInterventionDto>>("Prescription not found.", 404);

        var rxExists = await db.OpdPrescriptions.AsNoTracking()
            .AnyAsync(x => x.Id == prescriptionId && x.HospitalId == hospitalId, cancellationToken);
        if (!rxExists)
            return Fail<IReadOnlyList<PharmacyInterventionDto>>("Prescription not found.", 404);

        var items = await db.PharmacyInterventions.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PrescriptionId == prescriptionId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .ToListAsync(cancellationToken);

        return PharmacyResult<IReadOnlyList<PharmacyInterventionDto>>.Success(
            items.Select(ToInterventionDto).ToArray());
    }

    public async Task<PharmacyResult<PharmacyInterventionDto>> CreateInterventionAsync(
        Guid hospitalId, Guid prescriptionId, PharmacyInterventionCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.DispenseManage, hospitalId))
            return Fail<PharmacyInterventionDto>("Prescription not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyInterventionDto>("A valid actor and clinical intervention details are required.", 400);

        var reasonCode = Normalize(input.ReasonCode, 64);
        var severity = Normalize(input.Severity, 20);
        var note = Normalize(input.ClinicalNote, 1000);
        if (reasonCode is null || note is null || severity is null || severity is not (
            PharmacyInterventionSeverities.Low or
            PharmacyInterventionSeverities.Moderate or
            PharmacyInterventionSeverities.High or
            PharmacyInterventionSeverities.Critical))
            return Fail<PharmacyInterventionDto>(
                "A reason code, valid severity (Low/Moderate/High/Critical) and clinical note (1-1000 chars) are required.", 400);

        var rx = await db.OpdPrescriptions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == prescriptionId && x.HospitalId == hospitalId, cancellationToken);
        if (rx is null)
            return Fail<PharmacyInterventionDto>("Prescription not found.", 404);
        if (rx.Status != PrescriptionStatuses.Signed)
            return Fail<PharmacyInterventionDto>("Pharmacist interventions can only be logged against signed prescriptions.", 409);

        if (input.PrescriptionItemId is Guid lineId)
        {
            if (lineId == Guid.Empty || !await db.OpdPrescriptionItems.AsNoTracking().AnyAsync(
                x => x.Id == lineId && x.PrescriptionId == prescriptionId && !x.IsVoided, cancellationToken))
                return Fail<PharmacyInterventionDto>("The specified prescription item does not belong to this prescription.", 400);
        }

        var now = DateTimeOffset.UtcNow;
        var entity = new PharmacyIntervention
        {
            HospitalId = hospitalId,
            PrescriptionId = prescriptionId,
            PrescriptionItemId = input.PrescriptionItemId,
            ReasonCode = reasonCode,
            Severity = severity,
            ClarificationStatus = input.ClarificationRequested
                ? PharmacyInterventionStatuses.ClarificationRequested
                : PharmacyInterventionStatuses.Open,
            ClinicalNote = note,
            RecordedByIssuer = actor.Issuer.Trim(),
            RecordedBySubject = actor.Subject.Trim(),
            RecordedAtUtc = now
        };
        db.PharmacyInterventions.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return PharmacyResult<PharmacyInterventionDto>.Created(ToInterventionDto(entity));
    }

    public async Task<PharmacyResult<PharmacyInterventionDto>> ResolveInterventionAsync(
        Guid hospitalId, Guid prescriptionId, Guid interventionId, PharmacyInterventionResolveInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty || interventionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.DispenseManage, hospitalId))
            return Fail<PharmacyInterventionDto>("Intervention not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyInterventionDto>("A valid actor and resolution details are required.", 400);

        var status = Normalize(input.Status, 24);
        var resolutionNote = Normalize(input.ResolutionNote, 1000);
        if (resolutionNote is null || status is not (
            PharmacyInterventionStatuses.Resolved or
            PharmacyInterventionStatuses.Dismissed))
            return Fail<PharmacyInterventionDto>(
                "Resolution status (Resolved or Dismissed) and resolution note (1-1000 chars) are required.", 400);

        var entity = await db.PharmacyInterventions.SingleOrDefaultAsync(
            x => x.Id == interventionId && x.HospitalId == hospitalId && x.PrescriptionId == prescriptionId,
            cancellationToken);
        if (entity is null)
            return Fail<PharmacyInterventionDto>("Intervention not found.", 404);

        if (entity.ClarificationStatus is PharmacyInterventionStatuses.Resolved or PharmacyInterventionStatuses.Dismissed)
            return Fail<PharmacyInterventionDto>("This intervention has already been resolved.", 409);

        entity.ClarificationStatus = status;
        entity.ResolutionNote = resolutionNote;
        entity.ResolvedAtUtc = DateTimeOffset.UtcNow;
        entity.ResolvedByIssuer = actor.Issuer.Trim();
        entity.ResolvedBySubject = actor.Subject.Trim();

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyInterventionDto>(saveResult, 409);
        return PharmacyResult<PharmacyInterventionDto>.Success(ToInterventionDto(entity));
    }

    public async Task<PharmacyResult<PharmacyDispenseDto>> CreateDispenseAsync(
        Guid hospitalId, Guid prescriptionId, PharmacyDispenseCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.DispenseManage, hospitalId))
            return Fail<PharmacyDispenseDto>("Prescription not found.", 404);

        if (input is null || !IsValidActor(actor) || input.Lines is null ||
            input.Lines.Count is < 1 or > MaxLinesPerOperation)
            return Fail<PharmacyDispenseDto>(
                "A valid actor and one to twenty-five dispense lines are required.", 400);

        var idempotencyKey = NormalizeOptional(input.IdempotencyKey, 160);
        if (input.IdempotencyKey is not null && !string.IsNullOrWhiteSpace(input.IdempotencyKey) && idempotencyKey is null)
            return Fail<PharmacyDispenseDto>("Idempotency key must not exceed 160 characters.", 400);

        var notes = NormalizeOptional(input.Notes, 500);
        if (input.Notes is not null && !string.IsNullOrWhiteSpace(input.Notes) && notes is null)
            return Fail<PharmacyDispenseDto>("Notes must not exceed 500 characters.", 400);

        if (input.Lines.Any(l => l.PrescriptionItemId == Guid.Empty || l.Quantity <= 0 || l.Quantity > 100_000) ||
            input.Lines.Select(l => l.PrescriptionItemId).Distinct().Count() != input.Lines.Count)
            return Fail<PharmacyDispenseDto>(
                "Each dispense line must reference a distinct prescription item with positive quantity.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyDispenseDto>("A validated tenant context is required.", 403);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquirePrescriptionLockAsync(tenantId, hospitalId, prescriptionId, cancellationToken);

        if (idempotencyKey is not null)
        {
            var existingDispenseId = await db.PharmacyDispenses.AsNoTracking()
                .Where(d => d.HospitalId == hospitalId &&
                    d.PrescriptionId == prescriptionId &&
                    d.IdempotencyKey == idempotencyKey)
                .Select(d => (Guid?)d.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (existingDispenseId.HasValue)
            {
                var existingDto = await LoadDispenseDtoAsync(hospitalId, existingDispenseId.Value, cancellationToken);
                return existingDto is not null
                    ? PharmacyResult<PharmacyDispenseDto>.Success(existingDto)
                    : Fail<PharmacyDispenseDto>("Dispense not found.", 404);
            }
        }

        var gate = await ValidateDispenseEligibilityAsync(hospitalId, prescriptionId, actor, cancellationToken);
        if (!gate.IsSuccess)
            return Fail<PharmacyDispenseDto>(gate.Error!, gate.StatusCode);

        var (prescription, rxItems) = gate.Value!;
        var rxItemMap = rxItems.ToDictionary(x => x.Id);

        var requiredMedIds = new HashSet<Guid>();
        var interventionIds = new HashSet<Guid>();
        foreach (var line in input.Lines)
        {
            if (!rxItemMap.TryGetValue(line.PrescriptionItemId, out var rxItem))
                return Fail<PharmacyDispenseDto>("One or more prescription items do not belong to this prescription.", 400);

            var isSubstitution = line.SubstituteMedicationCatalogueItemId.HasValue &&
                line.SubstituteMedicationCatalogueItemId.Value != Guid.Empty &&
                line.SubstituteMedicationCatalogueItemId.Value != rxItem.MedicationCatalogueItemId;
            if (isSubstitution)
            {
                if (Normalize(line.SubstitutionReason, 500) is null ||
                    Normalize(line.SubstitutionApprovedBy, 255) is null)
                    return Fail<PharmacyDispenseDto>(
                        "Approved substitution requires both a substitution reason and recorded approver metadata; silent substitution is not permitted.",
                        400);
                requiredMedIds.Add(line.SubstituteMedicationCatalogueItemId!.Value);
            }
            else
            {
                requiredMedIds.Add(rxItem.MedicationCatalogueItemId);
            }

            if (line.InterventionId is Guid intId && intId != Guid.Empty)
                interventionIds.Add(intId);
        }

        var meds = await db.MedicationCatalogueItems.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && requiredMedIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        if (meds.Count != requiredMedIds.Count || meds.Values.Any(m => !m.IsActive))
            return Fail<PharmacyDispenseDto>(
                "One or more target medications (or substitute medications) are inactive or unavailable in this hospital.", 409);

        if (interventionIds.Count > 0)
        {
            var validInterventionCount = await db.PharmacyInterventions.AsNoTracking()
                .CountAsync(x => x.HospitalId == hospitalId &&
                    x.PrescriptionId == prescriptionId &&
                    interventionIds.Contains(x.Id), cancellationToken);
            if (validInterventionCount != interventionIds.Count)
                return Fail<PharmacyDispenseDto>(
                    "One or more referenced interventions do not belong to this prescription.", 400);
        }

        var activeReservationMedIds = await db.PharmacyStockReservations.AsNoTracking()
            .Where(r => r.HospitalId == hospitalId &&
                r.PrescriptionId == prescriptionId &&
                r.Status == PharmacyStockReservationStatuses.Active)
            .Select(r => r.MedicationCatalogueItemId)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var medId in requiredMedIds.Concat(activeReservationMedIds).Distinct().OrderBy(id => id))
            await AcquireStockLockAsync(tenantId, hospitalId, medId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await ExpireStaleReservationsForPrescriptionAsync(hospitalId, prescriptionId, actor, now, cancellationToken);

        var lineBalances = await LoadLineFulfillmentBalancesAsync(hospitalId, prescriptionId, now, cancellationToken);
        foreach (var line in input.Lines)
        {
            var rxItem = rxItemMap[line.PrescriptionItemId];
            var requestedQty = decimal.Round(line.Quantity, 3);
            var bal = lineBalances.GetValueOrDefault(rxItem.Id);
            var remaining = rxItem.Quantity - (bal.Dispensed - bal.Reversed);
            if (requestedQty > remaining)
                return Fail<PharmacyDispenseDto>(
                    $"Dispense quantity ({requestedQty:0.###}) exceeds remaining balance ({remaining:0.###}) for {rxItem.MedicationCode}.",
                    409);
        }

        var dispenseId = Guid.NewGuid();
        var dispense = new PharmacyDispense
        {
            Id = dispenseId,
            HospitalId = hospitalId,
            DepartmentId = prescription.DepartmentId,
            PatientId = prescription.PatientId,
            PrescriptionId = prescription.Id,
            DispenseNumber = $"DSP-{now:yyyyMMdd}-{dispenseId.ToString("N")[..8].ToUpperInvariant()}",
            IdempotencyKey = idempotencyKey,
            Status = PharmacyDispenseStatuses.Completed,
            DispensedByIssuer = actor.Issuer.Trim(),
            DispensedBySubject = actor.Subject.Trim(),
            DispensedAtUtc = now,
            Notes = notes
        };
        db.PharmacyDispenses.Add(dispense);

        var activeReservations = await db.PharmacyStockReservations
            .Where(r => r.HospitalId == hospitalId &&
                r.PrescriptionId == prescriptionId &&
                r.Status == PharmacyStockReservationStatuses.Active)
            .OrderBy(r => r.ReservedAtUtc)
            .ToListAsync(cancellationToken);

        var lineDispensedMap = new Dictionary<Guid, decimal>();
        foreach (var line in input.Lines)
        {
            var rxItem = rxItemMap[line.PrescriptionItemId];
            var isSubstitution = line.SubstituteMedicationCatalogueItemId.HasValue &&
                line.SubstituteMedicationCatalogueItemId.Value != Guid.Empty &&
                line.SubstituteMedicationCatalogueItemId.Value != rxItem.MedicationCatalogueItemId;
            var targetMedId = isSubstitution ? line.SubstituteMedicationCatalogueItemId!.Value : rxItem.MedicationCatalogueItemId;
            var targetMed = meds[targetMedId];
            var qtyToDispense = decimal.Round(line.Quantity, 3);
            lineDispensedMap[rxItem.Id] = qtyToDispense;

            var dispenseItem = new PharmacyDispenseItem
            {
                HospitalId = hospitalId,
                DispenseId = dispense.Id,
                PrescriptionItemId = rxItem.Id,
                PrescribedMedicationCatalogueItemId = rxItem.MedicationCatalogueItemId,
                DispensedMedicationCatalogueItemId = targetMedId,
                DispensedMedicationCode = targetMed.Code,
                DispensedMedicationDisplayName = targetMed.DisplayName,
                QuantityDispensed = qtyToDispense,
                QuantityReturned = 0m,
                QuantityReversed = 0m,
                IsSubstitution = isSubstitution,
                SubstitutionReason = isSubstitution ? Normalize(line.SubstitutionReason, 500) : null,
                SubstitutionApprovedBy = isSubstitution ? Normalize(line.SubstitutionApprovedBy, 255) : null,
                SubstitutionApprovedByIssuer = isSubstitution ? actor.Issuer.Trim() : null,
                SubstitutionApprovedBySubject = isSubstitution ? actor.Subject.Trim() : null,
                SubstitutionApprovedAtUtc = isSubstitution ? now : null,
                InterventionId = line.InterventionId is Guid intId && intId != Guid.Empty ? intId : null
            };
            db.PharmacyDispenseItems.Add(dispenseItem);

            var remainingToAllocate = qtyToDispense;

            // 1. Consume matching active reservations first if the underlying lot is still valid (not recalled/expired/quarantined).
            var lineReservations = activeReservations
                .Where(r => r.PrescriptionItemId == rxItem.Id && r.MedicationCatalogueItemId == targetMedId)
                .ToList();
            var reservedLotIds = lineReservations.Select(r => r.StockLotId).Distinct().ToArray();
            var reservedLots = reservedLotIds.Length == 0
                ? new Dictionary<Guid, PharmacyStockLot>()
                : await db.PharmacyStockLots
                    .Where(l => l.HospitalId == hospitalId && reservedLotIds.Contains(l.Id))
                    .ToDictionaryAsync(l => l.Id, cancellationToken);

            foreach (var res in lineReservations)
            {
                if (remainingToAllocate <= 0m) break;
                if (!reservedLots.TryGetValue(res.StockLotId, out var lot)) continue;
                if (lot.Status != PharmacyStockLotStatuses.Active || lot.IsRecalled || lot.ExpiryDate < today)
                {
                    // Never dispense from a recalled, quarantined or expired reserved lot.
                    continue;
                }

                var take = Math.Min(remainingToAllocate, Math.Min(res.QuantityReserved, Math.Min(lot.ReservedQuantity, lot.QuantityOnHand)));
                if (take <= 0m) continue;

                lot.ReservedQuantity -= take;
                lot.QuantityOnHand -= take;
                if (lot.QuantityOnHand == 0m && lot.ReservedQuantity == 0m)
                    lot.Status = PharmacyStockLotStatuses.Depleted;

                if (take == res.QuantityReserved)
                {
                    res.Status = PharmacyStockReservationStatuses.Consumed;
                    res.ResolvedAtUtc = now;
                    res.ResolutionReason = $"Consumed by {dispense.DispenseNumber}";
                }
                else
                {
                    res.QuantityReserved -= take;
                }

                db.PharmacyDispenseAllocations.Add(new PharmacyDispenseAllocation
                {
                    HospitalId = hospitalId,
                    DispenseId = dispense.Id,
                    DispenseItemId = dispenseItem.Id,
                    StockLotId = lot.Id,
                    BatchNumber = lot.BatchNumber,
                    ExpiryDate = lot.ExpiryDate,
                    QuantityAllocated = take,
                    QuantityReturned = 0m,
                    UnitCost = lot.UnitCost,
                    StockReservationId = res.Id
                });
                AddMovement(
                    hospitalId,
                    lot,
                    PharmacyStockMovementTypes.Dispense,
                    -take,
                    -take,
                    "Dispense",
                    dispense.Id,
                    $"Dispensed (reserved) for {prescription.PrescriptionNumber}",
                    actor,
                    now);
                remainingToAllocate -= take;
            }

            // 2. If a specific preferred lot was requested, validate and allocate from it next.
            if (remainingToAllocate > 0m && line.PreferredStockLotId is Guid preferredLotId && preferredLotId != Guid.Empty)
            {
                var preferredLot = await db.PharmacyStockLots.SingleOrDefaultAsync(
                    l => l.Id == preferredLotId && l.HospitalId == hospitalId, cancellationToken);
                if (preferredLot is null || preferredLot.MedicationCatalogueItemId != targetMedId)
                    return Fail<PharmacyDispenseDto>("The preferred stock lot was not found for the target medication.", 404);
                if (preferredLot.IsRecalled || preferredLot.Status != PharmacyStockLotStatuses.Active || preferredLot.ExpiryDate < today)
                    return Fail<PharmacyDispenseDto>("The preferred stock lot is expired, quarantined, or recalled and cannot be dispensed.", 409);

                var avail = preferredLot.QuantityOnHand - preferredLot.ReservedQuantity;
                if (avail > 0m)
                {
                    var take = Math.Min(remainingToAllocate, avail);
                    preferredLot.QuantityOnHand -= take;
                    if (preferredLot.QuantityOnHand == 0m && preferredLot.ReservedQuantity == 0m)
                        preferredLot.Status = PharmacyStockLotStatuses.Depleted;

                    db.PharmacyDispenseAllocations.Add(new PharmacyDispenseAllocation
                    {
                        HospitalId = hospitalId,
                        DispenseId = dispense.Id,
                        DispenseItemId = dispenseItem.Id,
                        StockLotId = preferredLot.Id,
                        BatchNumber = preferredLot.BatchNumber,
                        ExpiryDate = preferredLot.ExpiryDate,
                        QuantityAllocated = take,
                        QuantityReturned = 0m,
                        UnitCost = preferredLot.UnitCost
                    });
                    AddMovement(
                        hospitalId,
                        preferredLot,
                        PharmacyStockMovementTypes.Dispense,
                        -take,
                        0m,
                        "Dispense",
                        dispense.Id,
                        $"Dispensed for {prescription.PrescriptionNumber}",
                        actor,
                        now);
                    remainingToAllocate -= take;
                }
            }

            // 3. Allocate remaining via strict FEFO (First-Expired, First-Out) excluding expired, recalled, and quarantined lots.
            if (remainingToAllocate > 0m)
            {
                var fefoLots = await db.PharmacyStockLots
                    .Where(l => l.HospitalId == hospitalId &&
                        l.MedicationCatalogueItemId == targetMedId &&
                        l.Status == PharmacyStockLotStatuses.Active &&
                        !l.IsRecalled &&
                        l.ExpiryDate >= today &&
                        l.QuantityOnHand > l.ReservedQuantity)
                    .OrderBy(l => l.ExpiryDate)
                    .ThenBy(l => l.ReceivedAtUtc)
                    .ThenBy(l => l.Id)
                    .ToListAsync(cancellationToken);

                foreach (var lot in fefoLots)
                {
                    if (remainingToAllocate <= 0m) break;
                    var avail = lot.QuantityOnHand - lot.ReservedQuantity;
                    if (avail <= 0m) continue;

                    var take = Math.Min(remainingToAllocate, avail);
                    lot.QuantityOnHand -= take;
                    if (lot.QuantityOnHand == 0m && lot.ReservedQuantity == 0m)
                        lot.Status = PharmacyStockLotStatuses.Depleted;

                    db.PharmacyDispenseAllocations.Add(new PharmacyDispenseAllocation
                    {
                        HospitalId = hospitalId,
                        DispenseId = dispense.Id,
                        DispenseItemId = dispenseItem.Id,
                        StockLotId = lot.Id,
                        BatchNumber = lot.BatchNumber,
                        ExpiryDate = lot.ExpiryDate,
                        QuantityAllocated = take,
                        QuantityReturned = 0m,
                        UnitCost = lot.UnitCost
                    });
                    AddMovement(
                        hospitalId,
                        lot,
                        PharmacyStockMovementTypes.Dispense,
                        -take,
                        0m,
                        "Dispense",
                        dispense.Id,
                        $"Dispensed (FEFO) for {prescription.PrescriptionNumber}",
                        actor,
                        now);
                    remainingToAllocate -= take;
                }
            }

            if (remainingToAllocate > 0m)
            {
                return Fail<PharmacyDispenseDto>(
                    $"Insufficient non-expired, non-recalled stock available for {targetMed.Code}.", 409);
            }
        }

        // Determine if prescription still has remaining balance after this dispense.
        var hasRemainingBalance = rxItems.Any(rxItem =>
        {
            var prev = lineBalances.GetValueOrDefault(rxItem.Id);
            var newlyDispensed = lineDispensedMap.GetValueOrDefault(rxItem.Id, 0m);
            var activeAfter = (prev.Dispensed - prev.Reversed) + newlyDispensed;
            return rxItem.Quantity - activeAfter > 0m;
        });
        dispense.IsPartial = hasRemainingBalance;

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyDispenseDto>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        var createdDto = await LoadDispenseDtoAsync(hospitalId, dispense.Id, cancellationToken);
        return createdDto is not null
            ? PharmacyResult<PharmacyDispenseDto>.Created(createdDto)
            : Fail<PharmacyDispenseDto>("Dispense not found.", 404);
    }

    public async Task<PharmacyResult<IReadOnlyList<PharmacyDispenseDto>>> ListPrescriptionDispensesAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PrescriptionPermissions.PharmacyInboxRead, hospitalId))
            return Fail<IReadOnlyList<PharmacyDispenseDto>>("Prescription not found.", 404);

        var rxExists = await db.OpdPrescriptions.AsNoTracking()
            .AnyAsync(x => x.Id == prescriptionId && x.HospitalId == hospitalId, cancellationToken);
        if (!rxExists)
            return Fail<IReadOnlyList<PharmacyDispenseDto>>("Prescription not found.", 404);

        var dispenseIds = await db.PharmacyDispenses.AsNoTracking()
            .Where(d => d.HospitalId == hospitalId && d.PrescriptionId == prescriptionId)
            .OrderByDescending(d => d.DispensedAtUtc)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);

        var results = await LoadDispenseDtosAsync(hospitalId, dispenseIds, cancellationToken);
        return PharmacyResult<IReadOnlyList<PharmacyDispenseDto>>.Success(results);
    }

    public async Task<PharmacyResult<PharmacyDispensePage>> ListHospitalDispensesAsync(
        Guid hospitalId, string? status, string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PrescriptionPermissions.PharmacyInboxRead, hospitalId))
            return Fail<PharmacyDispensePage>("Dispenses not found.", 404);

        var normalizedStatus = NormalizeOptional(status, 24);
        if (normalizedStatus is not null && normalizedStatus is not (
            PharmacyDispenseStatuses.Completed or
            PharmacyDispenseStatuses.PartiallyReturned or
            PharmacyDispenseStatuses.Returned))
            return Fail<PharmacyDispensePage>("The dispense status filter is invalid.", 400);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);
        var searchTerm = NormalizeOptional(search, 100);

        var baseQuery =
            from d in db.PharmacyDispenses.AsNoTracking()
            join rx in db.OpdPrescriptions.AsNoTracking()
                on new { d.TenantId, d.HospitalId, Id = d.PrescriptionId }
                equals new { rx.TenantId, rx.HospitalId, rx.Id }
            where d.HospitalId == hospitalId
            select new { Dispense = d, PrescriptionNumber = rx.PrescriptionNumber };

        if (normalizedStatus is not null)
            baseQuery = baseQuery.Where(x => x.Dispense.Status == normalizedStatus);

        if (searchTerm is not null)
        {
            var pattern = $"%{searchTerm}%";
            baseQuery = baseQuery.Where(x =>
                EF.Functions.ILike(x.Dispense.DispenseNumber, pattern) ||
                EF.Functions.ILike(x.PrescriptionNumber, pattern));
        }

        var total = await baseQuery.CountAsync(cancellationToken);
        var ids = await baseQuery
            .OrderByDescending(x => x.Dispense.DispensedAtUtc)
            .ThenByDescending(x => x.Dispense.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => x.Dispense.Id)
            .ToListAsync(cancellationToken);

        var dtos = await LoadDispenseDtosAsync(hospitalId, ids, cancellationToken);
        return PharmacyResult<PharmacyDispensePage>.Success(new(dtos, page, pageSize, total));
    }

    public async Task<PharmacyResult<PharmacyDispenseDto>> GetDispenseAsync(
        Guid hospitalId, Guid dispenseId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || dispenseId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PrescriptionPermissions.PharmacyInboxRead, hospitalId))
            return Fail<PharmacyDispenseDto>("Dispense not found.", 404);

        var dto = await LoadDispenseDtoAsync(hospitalId, dispenseId, cancellationToken);
        return dto is not null
            ? PharmacyResult<PharmacyDispenseDto>.Success(dto)
            : Fail<PharmacyDispenseDto>("Dispense not found.", 404);
    }

    public async Task<PharmacyResult<PharmacyDispenseReturnDto>> CreateDispenseReturnAsync(
        Guid hospitalId, Guid dispenseId, PharmacyDispenseReturnCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || dispenseId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.ReturnManage, hospitalId))
            return Fail<PharmacyDispenseReturnDto>("Dispense not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyDispenseReturnDto>("A valid actor and return details are required.", 400);

        var returnMode = Normalize(input.ReturnMode, 24);
        var reason = Normalize(input.Reason, 500);
        if (reason is null || returnMode is null || returnMode is not (
            PharmacyReturnModes.PatientReturn or PharmacyReturnModes.DispenseReversal) ||
            input.Items is null || input.Items.Count is < 1 or > 50)
            return Fail<PharmacyDispenseReturnDto>(
                "ReturnMode (PatientReturn or DispenseReversal), reason (1-500 chars) and one to fifty return items are required.", 400);

        if (input.Items.Any(i =>
                i.DispenseAllocationId == Guid.Empty ||
                i.Quantity <= 0m ||
                i.Quantity > 100_000m ||
                Normalize(i.Disposition, 24) is not (PharmacyReturnDispositions.ReturnRestock or PharmacyReturnDispositions.ReturnWastage)) ||
            input.Items.Select(i => i.DispenseAllocationId).Distinct().Count() != input.Items.Count)
            return Fail<PharmacyDispenseReturnDto>(
                "Each return line must reference a distinct dispense allocation, positive quantity and valid disposition (ReturnRestock or ReturnWastage).",
                400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyDispenseReturnDto>("A validated tenant context is required.", 403);

        var dispenseMeta = await db.PharmacyDispenses.AsNoTracking()
            .Where(d => d.Id == dispenseId && d.HospitalId == hospitalId)
            .Select(d => new { d.PrescriptionId })
            .SingleOrDefaultAsync(cancellationToken);
        if (dispenseMeta is null)
            return Fail<PharmacyDispenseReturnDto>("Dispense not found.", 404);

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);
        await AcquirePrescriptionLockAsync(tenantId, hospitalId, dispenseMeta.PrescriptionId, cancellationToken);

        var allocationIds = input.Items.Select(i => i.DispenseAllocationId).ToArray();
        var allocationsList = await db.PharmacyDispenseAllocations
            .Where(a => a.HospitalId == hospitalId && a.DispenseId == dispenseId && allocationIds.Contains(a.Id))
            .ToListAsync(cancellationToken);
        if (allocationsList.Count != allocationIds.Length)
            return Fail<PharmacyDispenseReturnDto>("One or more dispense allocations were not found for this dispense.", 404);

        var lotIds = allocationsList.Select(a => a.StockLotId).Distinct().ToArray();
        var medIds = await db.PharmacyStockLots.AsNoTracking()
            .Where(l => l.HospitalId == hospitalId && lotIds.Contains(l.Id))
            .Select(l => l.MedicationCatalogueItemId)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var medId in medIds.OrderBy(id => id))
            await AcquireStockLockAsync(tenantId, hospitalId, medId, cancellationToken);

        var dispense = await db.PharmacyDispenses.SingleAsync(
            d => d.Id == dispenseId && d.HospitalId == hospitalId, cancellationToken);
        var allDispenseAllocations = await db.PharmacyDispenseAllocations
            .Where(a => a.HospitalId == hospitalId && a.DispenseId == dispenseId)
            .ToListAsync(cancellationToken);
        var allocationMap = allDispenseAllocations.ToDictionary(a => a.Id);

        var dispenseItems = await db.PharmacyDispenseItems
            .Where(i => i.HospitalId == hospitalId && i.DispenseId == dispenseId)
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var lots = await db.PharmacyStockLots
            .Where(l => l.HospitalId == hospitalId && lotIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var returnId = Guid.NewGuid();
        var dispenseReturn = new PharmacyDispenseReturn
        {
            Id = returnId,
            HospitalId = hospitalId,
            DispenseId = dispense.Id,
            PrescriptionId = dispense.PrescriptionId,
            ReturnNumber = $"RET-{now:yyyyMMdd}-{returnId.ToString("N")[..8].ToUpperInvariant()}",
            ReturnMode = returnMode,
            Reason = reason,
            ProcessedByIssuer = actor.Issuer.Trim(),
            ProcessedBySubject = actor.Subject.Trim(),
            ProcessedAtUtc = now
        };
        db.PharmacyDispenseReturns.Add(dispenseReturn);

        var returnItemDtos = new List<PharmacyDispenseReturnItemDto>(input.Items.Count);
        foreach (var itemInput in input.Items)
        {
            var alloc = allocationMap[itemInput.DispenseAllocationId];
            var dispenseItem = dispenseItems[alloc.DispenseItemId];
            var lot = lots[alloc.StockLotId];
            var qty = decimal.Round(itemInput.Quantity, 3);
            var disposition = Normalize(itemInput.Disposition, 24)!;
            var conditionNote = NormalizeOptional(itemInput.ConditionNote, 250);

            var returnable = alloc.QuantityAllocated - alloc.QuantityReturned;
            if (qty > returnable)
                return Fail<PharmacyDispenseReturnDto>(
                    $"Return quantity ({qty:0.###}) exceeds remaining returnable quantity ({returnable:0.###}) for batch {lot.BatchNumber}.",
                    409);

            if (disposition == PharmacyReturnDispositions.ReturnRestock)
            {
                if (lot.IsRecalled || lot.Status is PharmacyStockLotStatuses.Recalled or PharmacyStockLotStatuses.Quarantined || lot.ExpiryDate < today)
                    return Fail<PharmacyDispenseReturnDto>(
                        $"Batch {lot.BatchNumber} is recalled, quarantined or expired and cannot be restocked. Record as ReturnWastage.",
                        409);

                lot.QuantityOnHand += qty;
                if (lot.Status == PharmacyStockLotStatuses.Depleted)
                    lot.Status = PharmacyStockLotStatuses.Active;

                AddMovement(
                    hospitalId,
                    lot,
                    PharmacyStockMovementTypes.ReturnRestock,
                    qty,
                    0m,
                    "DispenseReturn",
                    dispenseReturn.Id,
                    $"{returnMode}: {reason}",
                    actor,
                    now);
            }
            else
            {
                AddMovement(
                    hospitalId,
                    lot,
                    PharmacyStockMovementTypes.ReturnWastage,
                    0m,
                    0m,
                    "DispenseReturn",
                    dispenseReturn.Id,
                    $"{returnMode} wastage ({qty:0.###}): {reason}",
                    actor,
                    now);
            }

            alloc.QuantityReturned += qty;
            dispenseItem.QuantityReturned += qty;
            if (returnMode == PharmacyReturnModes.DispenseReversal)
                dispenseItem.QuantityReversed += qty;

            var retItem = new PharmacyDispenseReturnItem
            {
                HospitalId = hospitalId,
                ReturnId = dispenseReturn.Id,
                DispenseItemId = dispenseItem.Id,
                DispenseAllocationId = alloc.Id,
                StockLotId = lot.Id,
                Quantity = qty,
                Disposition = disposition,
                ConditionNote = conditionNote
            };
            db.PharmacyDispenseReturnItems.Add(retItem);
            returnItemDtos.Add(new PharmacyDispenseReturnItemDto(
                retItem.Id,
                retItem.DispenseItemId,
                retItem.DispenseAllocationId,
                retItem.StockLotId,
                lot.BatchNumber,
                retItem.Quantity,
                retItem.Disposition,
                retItem.ConditionNote));
        }

        dispense.Status = allDispenseAllocations.All(a => a.QuantityReturned >= a.QuantityAllocated)
            ? PharmacyDispenseStatuses.Returned
            : PharmacyDispenseStatuses.PartiallyReturned;

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyDispenseReturnDto>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        return PharmacyResult<PharmacyDispenseReturnDto>.Created(new PharmacyDispenseReturnDto(
            dispenseReturn.Id,
            dispenseReturn.HospitalId,
            dispenseReturn.DispenseId,
            dispenseReturn.PrescriptionId,
            dispenseReturn.ReturnNumber,
            dispenseReturn.ReturnMode,
            dispenseReturn.Reason,
            dispenseReturn.ProcessedByIssuer,
            dispenseReturn.ProcessedBySubject,
            dispenseReturn.ProcessedAtUtc,
            returnItemDtos));
    }

    public async Task<PharmacyResult<PharmacyBatchRecallPage>> ListRecallsAsync(
        Guid hospitalId, string? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PharmacyPermissions.RecallManage, hospitalId))
            return Fail<PharmacyBatchRecallPage>("Batch recalls not found.", 404);

        var statusFilter = NormalizeOptional(status, 20);
        if (statusFilter is not null && statusFilter is not (PharmacyRecallStatuses.Active or PharmacyRecallStatuses.Closed))
            return Fail<PharmacyBatchRecallPage>("The recall status filter is invalid.", 400);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query =
            from r in db.PharmacyBatchRecalls.AsNoTracking()
            join m in db.MedicationCatalogueItems.AsNoTracking()
                on new { r.TenantId, r.HospitalId, Id = r.MedicationCatalogueItemId }
                equals new { m.TenantId, m.HospitalId, Id = (Guid?)m.Id } into medJoin
            from med in medJoin.DefaultIfEmpty()
            where r.HospitalId == hospitalId
            select new { Recall = r, Med = med };

        if (statusFilter is not null)
            query = query.Where(x => x.Recall.Status == statusFilter);

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(x => x.Recall.InitiatedAtUtc)
            .ThenByDescending(x => x.Recall.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new PharmacyBatchRecallDto(
                x.Recall.Id,
                x.Recall.HospitalId,
                x.Recall.MedicationCatalogueItemId,
                x.Med != null ? x.Med.Code : null,
                x.Med != null ? x.Med.DisplayName : null,
                x.Recall.BatchNumber,
                x.Recall.RecallNumber,
                x.Recall.Reason,
                x.Recall.RegulatoryReference,
                x.Recall.Status,
                x.Recall.LotsQuarantinedCount,
                x.Recall.UnitsQuarantined,
                x.Recall.InitiatedByIssuer,
                x.Recall.InitiatedBySubject,
                x.Recall.InitiatedAtUtc,
                x.Recall.ClosedAtUtc,
                x.Recall.ClosedByIssuer,
                x.Recall.ClosedBySubject,
                x.Recall.ClosureNotes))
            .ToListAsync(cancellationToken);

        return PharmacyResult<PharmacyBatchRecallPage>.Success(new(rows, page, pageSize, total));
    }

    public async Task<PharmacyResult<PharmacyBatchRecallDto>> InitiateRecallAsync(
        Guid hospitalId, PharmacyBatchRecallCreateInput input, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.RecallManage, hospitalId))
            return Fail<PharmacyBatchRecallDto>("Batch recall could not be initiated.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyBatchRecallDto>("A valid actor and recall details are required.", 400);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Fail<PharmacyBatchRecallDto>("A validated tenant context is required.", 403);

        var batchNumber = Normalize(input.BatchNumber, MaxBatchLength)?.ToUpperInvariant();
        var reason = Normalize(input.Reason, 500);
        var regulatoryRef = NormalizeOptional(input.RegulatoryReference, 120);
        if (batchNumber is null || reason is null)
            return Fail<PharmacyBatchRecallDto>("Batch number (1-64 chars) and recall reason (1-500 chars) are required.", 400);

        Guid? medIdFilter = input.MedicationCatalogueItemId is Guid mid && mid != Guid.Empty ? mid : null;
        MedicationCatalogueItem? medInfo = null;
        if (medIdFilter.HasValue)
        {
            medInfo = await db.MedicationCatalogueItems.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == medIdFilter.Value && x.HospitalId == hospitalId, cancellationToken);
            if (medInfo is null)
                return Fail<PharmacyBatchRecallDto>("Medication catalogue item not found in this hospital.", 404);
        }

        await using var tx = await BeginTransactionIfNeededAsync(cancellationToken);

        var candidateMedIds = await db.PharmacyStockLots.AsNoTracking()
            .Where(l => l.HospitalId == hospitalId &&
                l.BatchNumber == batchNumber &&
                (!medIdFilter.HasValue || l.MedicationCatalogueItemId == medIdFilter.Value))
            .Select(l => l.MedicationCatalogueItemId)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);

        if (candidateMedIds.Count == 0)
            return Fail<PharmacyBatchRecallDto>("No matching stock lots were found for this batch in the hospital.", 404);

        foreach (var medId in candidateMedIds)
            await AcquireStockLockAsync(tenantId, hospitalId, medId, cancellationToken);

        var matchingLots = await db.PharmacyStockLots
            .Where(l => l.HospitalId == hospitalId &&
                l.BatchNumber == batchNumber &&
                (!medIdFilter.HasValue || l.MedicationCatalogueItemId == medIdFilter.Value))
            .ToListAsync(cancellationToken);

        if (matchingLots.All(l => l.IsRecalled))
            return Fail<PharmacyBatchRecallDto>("All matching stock lots for this batch are already recalled.", 409);

        var now = DateTimeOffset.UtcNow;
        var recallId = Guid.NewGuid();
        var recall = new PharmacyBatchRecall
        {
            Id = recallId,
            HospitalId = hospitalId,
            MedicationCatalogueItemId = medIdFilter,
            BatchNumber = batchNumber,
            RecallNumber = $"RCL-{now:yyyyMMdd}-{recallId.ToString("N")[..8].ToUpperInvariant()}",
            Reason = reason,
            RegulatoryReference = regulatoryRef,
            Status = PharmacyRecallStatuses.Active,
            InitiatedByIssuer = actor.Issuer.Trim(),
            InitiatedBySubject = actor.Subject.Trim(),
            InitiatedAtUtc = now
        };
        db.PharmacyBatchRecalls.Add(recall);

        var quarantinedCount = 0;
        var unitsQuarantined = 0m;
        foreach (var lot in matchingLots.Where(l => !l.IsRecalled))
        {
            await ReleaseLotReservationsAsync(hospitalId, lot, $"Batch recall {recall.RecallNumber}: {reason}", actor, now, cancellationToken);
            lot.Status = PharmacyStockLotStatuses.Recalled;
            lot.IsRecalled = true;
            lot.RecallId = recall.Id;
            lot.RecallReason = reason;
            lot.RecalledAtUtc = now;
            quarantinedCount++;
            unitsQuarantined += lot.QuantityOnHand;

            AddMovement(
                hospitalId,
                lot,
                PharmacyStockMovementTypes.RecallQuarantine,
                0m,
                0m,
                "BatchRecall",
                recall.Id,
                $"Recall {recall.RecallNumber}: {reason}",
                actor,
                now);
        }

        recall.LotsQuarantinedCount = quarantinedCount;
        recall.UnitsQuarantined = unitsQuarantined;

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyBatchRecallDto>(saveResult, 409);
        if (tx is not null) await tx.CommitAsync(cancellationToken);

        return PharmacyResult<PharmacyBatchRecallDto>.Created(new PharmacyBatchRecallDto(
            recall.Id,
            recall.HospitalId,
            recall.MedicationCatalogueItemId,
            medInfo?.Code,
            medInfo?.DisplayName,
            recall.BatchNumber,
            recall.RecallNumber,
            recall.Reason,
            recall.RegulatoryReference,
            recall.Status,
            recall.LotsQuarantinedCount,
            recall.UnitsQuarantined,
            recall.InitiatedByIssuer,
            recall.InitiatedBySubject,
            recall.InitiatedAtUtc,
            recall.ClosedAtUtc,
            recall.ClosedByIssuer,
            recall.ClosedBySubject,
            recall.ClosureNotes));
    }

    public async Task<PharmacyResult<IReadOnlyList<PharmacyRecallAffectedDispenseDto>>> GetRecallAffectedDispensesAsync(
        Guid hospitalId, Guid recallId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || recallId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(PharmacyPermissions.RecallManage, hospitalId))
            return Fail<IReadOnlyList<PharmacyRecallAffectedDispenseDto>>("Batch recall not found.", 404);

        var recallExists = await db.PharmacyBatchRecalls.AsNoTracking()
            .AnyAsync(r => r.Id == recallId && r.HospitalId == hospitalId, cancellationToken);
        if (!recallExists)
            return Fail<IReadOnlyList<PharmacyRecallAffectedDispenseDto>>("Batch recall not found.", 404);

        var affected = await (
            from lot in db.PharmacyStockLots.AsNoTracking()
            join alloc in db.PharmacyDispenseAllocations.AsNoTracking()
                on new { lot.TenantId, lot.HospitalId, StockLotId = lot.Id }
                equals new { alloc.TenantId, alloc.HospitalId, alloc.StockLotId }
            join dispenseItem in db.PharmacyDispenseItems.AsNoTracking()
                on new { alloc.TenantId, alloc.HospitalId, Id = alloc.DispenseItemId }
                equals new { dispenseItem.TenantId, dispenseItem.HospitalId, dispenseItem.Id }
            join dispense in db.PharmacyDispenses.AsNoTracking()
                on new { alloc.TenantId, alloc.HospitalId, Id = alloc.DispenseId }
                equals new { dispense.TenantId, dispense.HospitalId, dispense.Id }
            join rx in db.OpdPrescriptions.AsNoTracking()
                on new { dispense.TenantId, dispense.HospitalId, Id = dispense.PrescriptionId }
                equals new { rx.TenantId, rx.HospitalId, rx.Id }
            where lot.HospitalId == hospitalId && lot.RecallId == recallId
            orderby dispense.DispensedAtUtc descending
            select new PharmacyRecallAffectedDispenseDto(
                dispense.Id,
                dispense.DispenseNumber,
                dispense.DispensedAtUtc,
                rx.Id,
                rx.PrescriptionNumber,
                dispense.PatientId,
                dispense.DepartmentId,
                lot.Id,
                lot.BatchNumber,
                lot.MedicationCatalogueItemId,
                lot.MedicationCode,
                lot.MedicationDisplayName,
                alloc.QuantityAllocated,
                alloc.QuantityReturned,
                alloc.QuantityAllocated - alloc.QuantityReturned))
            .ToListAsync(cancellationToken);

        return PharmacyResult<IReadOnlyList<PharmacyRecallAffectedDispenseDto>>.Success(affected);
    }

    public async Task<PharmacyResult<PharmacyBatchRecallDto>> CloseRecallAsync(
        Guid hospitalId, Guid recallId, PharmacyBatchRecallCloseInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || recallId == Guid.Empty ||
            !roleAssignments.CanManageHospital(PharmacyPermissions.RecallManage, hospitalId))
            return Fail<PharmacyBatchRecallDto>("Batch recall not found.", 404);

        if (input is null || !IsValidActor(actor))
            return Fail<PharmacyBatchRecallDto>("A valid actor and closure notes are required.", 400);

        var closureNotes = Normalize(input.ClosureNotes, 500);
        if (closureNotes is null)
            return Fail<PharmacyBatchRecallDto>("Closure notes between one and 500 characters are required.", 400);

        var recall = await db.PharmacyBatchRecalls.SingleOrDefaultAsync(
            r => r.Id == recallId && r.HospitalId == hospitalId, cancellationToken);
        if (recall is null)
            return Fail<PharmacyBatchRecallDto>("Batch recall not found.", 404);

        if (recall.Status == PharmacyRecallStatuses.Closed)
            return Fail<PharmacyBatchRecallDto>("This batch recall is already closed.", 409);

        recall.Status = PharmacyRecallStatuses.Closed;
        recall.ClosedAtUtc = DateTimeOffset.UtcNow;
        recall.ClosedByIssuer = actor.Issuer.Trim();
        recall.ClosedBySubject = actor.Subject.Trim();
        recall.ClosureNotes = closureNotes;

        var saveResult = await TrySaveChangesAsync(cancellationToken);
        if (saveResult is not null) return Fail<PharmacyBatchRecallDto>(saveResult, 409);

        MedicationCatalogueItem? medInfo = null;
        if (recall.MedicationCatalogueItemId.HasValue)
        {
            medInfo = await db.MedicationCatalogueItems.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == recall.MedicationCatalogueItemId.Value && x.HospitalId == hospitalId, cancellationToken);
        }

        return PharmacyResult<PharmacyBatchRecallDto>.Success(new PharmacyBatchRecallDto(
            recall.Id,
            recall.HospitalId,
            recall.MedicationCatalogueItemId,
            medInfo?.Code,
            medInfo?.DisplayName,
            recall.BatchNumber,
            recall.RecallNumber,
            recall.Reason,
            recall.RegulatoryReference,
            recall.Status,
            recall.LotsQuarantinedCount,
            recall.UnitsQuarantined,
            recall.InitiatedByIssuer,
            recall.InitiatedBySubject,
            recall.InitiatedAtUtc,
            recall.ClosedAtUtc,
            recall.ClosedByIssuer,
            recall.ClosedBySubject,
            recall.ClosureNotes));
    }

    private async Task<PharmacyResult<(OpdPrescription Prescription, List<OpdPrescriptionItem> Items)>> ValidateDispenseEligibilityAsync(
        Guid hospitalId, Guid prescriptionId, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        var prescription = await db.OpdPrescriptions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == prescriptionId && x.HospitalId == hospitalId, cancellationToken);
        if (prescription is null)
            return Fail<(OpdPrescription, List<OpdPrescriptionItem>)>("Prescription not found.", 404);

        if (prescription.Status != PrescriptionStatuses.Signed)
            return Fail<(OpdPrescription, List<OpdPrescriptionItem>)>(
                "Only a signed prescription can be reserved or dispensed.", 409);

        if (SameActor(actor, prescription.PrescriberIssuer, prescription.PrescriberSubject) ||
            (prescription.SignedByIssuer is not null && prescription.SignedBySubject is not null &&
             SameActor(actor, prescription.SignedByIssuer, prescription.SignedBySubject)))
        {
            return Fail<(OpdPrescription, List<OpdPrescriptionItem>)>(
                "Separation of duties: the prescribing or signing clinician cannot reserve or dispense their own prescription.",
                403);
        }

        var signedHandoff = await db.PrescriptionPharmacyHandoffs.AsNoTracking()
            .SingleOrDefaultAsync(h => h.HospitalId == hospitalId &&
                h.PrescriptionId == prescriptionId &&
                h.EventType == PrescriptionHandoffEvents.Signed, cancellationToken);
        if (signedHandoff is null || signedHandoff.Status != PrescriptionHandoffStatuses.Acknowledged)
            return Fail<(OpdPrescription, List<OpdPrescriptionItem>)>(
                "The signed prescription hand-off must be acknowledged by pharmacy before reserving or dispensing.",
                409);

        var rxItems = await db.OpdPrescriptionItems.AsNoTracking()
            .Where(i => i.PrescriptionId == prescriptionId && !i.IsVoided)
            .OrderBy(i => i.SortOrder)
            .ToListAsync(cancellationToken);
        if (rxItems.Count == 0)
            return Fail<(OpdPrescription, List<OpdPrescriptionItem>)>("Prescription has no active medication items.", 409);

        var validUntil = ComputeValidUntilUtc(prescription, rxItems);
        if (validUntil.HasValue && validUntil.Value < DateTimeOffset.UtcNow)
            return Fail<(OpdPrescription, List<OpdPrescriptionItem>)>(
                "Prescription validity has expired and cannot be reserved or dispensed.", 409);

        return PharmacyResult<(OpdPrescription, List<OpdPrescriptionItem>)>.Success((prescription, rxItems));
    }

    private readonly record struct LineBalance(decimal Dispensed, decimal Reversed, decimal Reserved);

    private async Task<Dictionary<Guid, LineBalance>> LoadLineFulfillmentBalancesAsync(
        Guid hospitalId, Guid prescriptionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var dispensedTotals = await db.PharmacyDispenseItems.AsNoTracking()
            .Where(item => item.HospitalId == hospitalId &&
                db.PharmacyDispenses.Any(d => d.Id == item.DispenseId && d.PrescriptionId == prescriptionId))
            .GroupBy(item => item.PrescriptionItemId)
            .Select(g => new
            {
                LineId = g.Key,
                Dispensed = g.Sum(x => x.QuantityDispensed),
                Reversed = g.Sum(x => x.QuantityReversed)
            })
            .ToDictionaryAsync(x => x.LineId, cancellationToken);

        var reservedTotals = await db.PharmacyStockReservations.AsNoTracking()
            .Where(r => r.HospitalId == hospitalId &&
                r.PrescriptionId == prescriptionId &&
                r.Status == PharmacyStockReservationStatuses.Active &&
                (!r.ExpiresAtUtc.HasValue || r.ExpiresAtUtc > now))
            .GroupBy(r => r.PrescriptionItemId)
            .Select(g => new { LineId = g.Key, Reserved = g.Sum(x => x.QuantityReserved) })
            .ToDictionaryAsync(x => x.LineId, x => x.Reserved, cancellationToken);

        var result = new Dictionary<Guid, LineBalance>();
        foreach (var key in dispensedTotals.Keys.Union(reservedTotals.Keys))
        {
            var disp = dispensedTotals.GetValueOrDefault(key);
            result[key] = new LineBalance(
                disp?.Dispensed ?? 0m,
                disp?.Reversed ?? 0m,
                reservedTotals.GetValueOrDefault(key, 0m));
        }
        return result;
    }

    private async Task ExpireStaleReservationsForPrescriptionAsync(
        Guid hospitalId, Guid prescriptionId, OpdEncounterActor actor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var stale = await db.PharmacyStockReservations
            .Where(r => r.HospitalId == hospitalId &&
                r.PrescriptionId == prescriptionId &&
                r.Status == PharmacyStockReservationStatuses.Active &&
                r.ExpiresAtUtc.HasValue &&
                r.ExpiresAtUtc <= now)
            .ToListAsync(cancellationToken);
        if (stale.Count == 0) return;

        var lotIds = stale.Select(s => s.StockLotId).Distinct().ToArray();
        var lots = await db.PharmacyStockLots
            .Where(l => l.HospitalId == hospitalId && lotIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);

        foreach (var res in stale)
        {
            if (lots.TryGetValue(res.StockLotId, out var lot))
            {
                var releaseQty = Math.Min(res.QuantityReserved, lot.ReservedQuantity);
                lot.ReservedQuantity -= releaseQty;
                AddMovement(
                    hospitalId,
                    lot,
                    PharmacyStockMovementTypes.ReleaseReservation,
                    0m,
                    -releaseQty,
                    "Reservation",
                    res.Id,
                    "Reservation expired",
                    actor,
                    now);
            }
            res.Status = PharmacyStockReservationStatuses.Expired;
            res.ResolvedAtUtc = now;
            res.ResolutionReason = "Reservation expired";
        }
    }

    private async Task ReleaseLotReservationsAsync(
        Guid hospitalId, PharmacyStockLot lot, string reason, OpdEncounterActor actor,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await db.PharmacyStockReservations
            .Where(r => r.HospitalId == hospitalId &&
                r.StockLotId == lot.Id &&
                r.Status == PharmacyStockReservationStatuses.Active)
            .ToListAsync(cancellationToken);

        if (active.Count == 0 && lot.ReservedQuantity == 0m) return;

        foreach (var res in active)
        {
            var releaseQty = Math.Min(res.QuantityReserved, lot.ReservedQuantity);
            lot.ReservedQuantity -= releaseQty;
            res.Status = PharmacyStockReservationStatuses.Released;
            res.ResolvedAtUtc = now;
            res.ResolutionReason = Normalize(reason, 250) ?? "Released";
            AddMovement(
                hospitalId,
                lot,
                PharmacyStockMovementTypes.ReleaseReservation,
                0m,
                -releaseQty,
                "Reservation",
                res.Id,
                reason,
                actor,
                now);
        }

        if (lot.ReservedQuantity > 0m)
            lot.ReservedQuantity = 0m;
    }

    private async Task<PharmacyDispenseDto?> LoadDispenseDtoAsync(
        Guid hospitalId, Guid dispenseId, CancellationToken cancellationToken)
    {
        var list = await LoadDispenseDtosAsync(hospitalId, [dispenseId], cancellationToken);
        return list.Count == 1 ? list[0] : null;
    }

    private async Task<IReadOnlyList<PharmacyDispenseDto>> LoadDispenseDtosAsync(
        Guid hospitalId, IReadOnlyList<Guid> dispenseIds, CancellationToken cancellationToken)
    {
        if (dispenseIds.Count == 0) return [];

        var dispenses = await (
            from d in db.PharmacyDispenses.AsNoTracking()
            join rx in db.OpdPrescriptions.AsNoTracking()
                on new { d.TenantId, d.HospitalId, Id = d.PrescriptionId }
                equals new { rx.TenantId, rx.HospitalId, rx.Id }
            where d.HospitalId == hospitalId && dispenseIds.Contains(d.Id)
            select new { Dispense = d, rx.PrescriptionNumber })
            .ToDictionaryAsync(x => x.Dispense.Id, cancellationToken);

        var items = await db.PharmacyDispenseItems.AsNoTracking()
            .Where(i => i.HospitalId == hospitalId && dispenseIds.Contains(i.DispenseId))
            .OrderBy(i => i.CreatedAtUtc)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

        var allocations = await db.PharmacyDispenseAllocations.AsNoTracking()
            .Where(a => a.HospitalId == hospitalId && dispenseIds.Contains(a.DispenseId))
            .OrderBy(a => a.ExpiryDate)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);

        var allocsByItem = allocations
            .GroupBy(a => a.DispenseItemId)
            .ToDictionary(g => g.Key, g => g.Select(a => new PharmacyDispenseAllocationDto(
                a.Id, a.StockLotId, a.BatchNumber, a.ExpiryDate,
                a.QuantityAllocated, a.QuantityReturned, a.UnitCost, a.StockReservationId)).ToArray());

        var itemsByDispense = items
            .GroupBy(i => i.DispenseId)
            .ToDictionary(g => g.Key, g => g.Select(i => new PharmacyDispenseItemDto(
                i.Id,
                i.PrescriptionItemId,
                i.PrescribedMedicationCatalogueItemId,
                i.DispensedMedicationCatalogueItemId,
                i.DispensedMedicationCode,
                i.DispensedMedicationDisplayName,
                i.QuantityDispensed,
                i.QuantityReturned,
                i.QuantityReversed,
                i.IsSubstitution,
                i.SubstitutionReason,
                i.SubstitutionApprovedBy,
                i.SubstitutionApprovedAtUtc,
                i.InterventionId,
                allocsByItem.GetValueOrDefault(i.Id, []))).ToArray());

        var result = new List<PharmacyDispenseDto>(dispenseIds.Count);
        foreach (var id in dispenseIds)
        {
            if (!dispenses.TryGetValue(id, out var entry)) continue;
            var d = entry.Dispense;
            result.Add(new PharmacyDispenseDto(
                d.Id,
                d.HospitalId,
                d.DepartmentId,
                d.PatientId,
                d.PrescriptionId,
                entry.PrescriptionNumber,
                d.DispenseNumber,
                d.Status,
                d.IsPartial,
                d.DispensedByIssuer,
                d.DispensedBySubject,
                d.DispensedAtUtc,
                d.Notes,
                itemsByDispense.GetValueOrDefault(d.Id, [])));
        }

        return result;
    }

    private void AddMovement(
        Guid hospitalId,
        PharmacyStockLot lot,
        string movementType,
        decimal quantityDelta,
        decimal reservedDelta,
        string? referenceType,
        Guid? referenceId,
        string? reason,
        OpdEncounterActor actor,
        DateTimeOffset occurredAtUtc)
    {
        db.PharmacyStockMovements.Add(new PharmacyStockMovement
        {
            HospitalId = hospitalId,
            StockLotId = lot.Id,
            MedicationCatalogueItemId = lot.MedicationCatalogueItemId,
            MovementType = movementType,
            QuantityDelta = quantityDelta,
            ReservedDelta = reservedDelta,
            BalanceOnHandAfter = lot.QuantityOnHand,
            BalanceReservedAfter = lot.ReservedQuantity,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            Reason = NormalizeOptional(reason, 500),
            ActorIssuer = actor.Issuer.Trim(),
            ActorSubject = actor.Subject.Trim(),
            OccurredAtUtc = occurredAtUtc
        });
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginTransactionIfNeededAsync(
        CancellationToken cancellationToken) =>
        db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

    private async Task AcquirePrescriptionLockAsync(
        Guid tenantId, Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken)
    {
        var lockKey = $"pharmacy:rx:{tenantId:D}:{hospitalId:D}:{prescriptionId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
            cancellationToken);
    }

    private async Task AcquireStockLockAsync(
        Guid tenantId, Guid hospitalId, Guid medicationCatalogueItemId, CancellationToken cancellationToken)
    {
        var lockKey = $"pharmacy:stock:{tenantId:D}:{hospitalId:D}:{medicationCatalogueItemId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
            cancellationToken);
    }

    private async Task<string?> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return "The pharmacy record changed concurrently. Reload and retry.";
        }
    }

    private static DateTimeOffset? ComputeValidUntilUtc(
        OpdPrescription prescription, IReadOnlyList<OpdPrescriptionItem> items)
    {
        if (!prescription.SignedAtUtc.HasValue) return null;
        var maxDuration = items.Count == 0 ? DefaultPrescriptionValidityDays : items.Max(x => x.DurationDays);
        var validityDays = Math.Max(DefaultPrescriptionValidityDays, maxDuration);
        return prescription.SignedAtUtc.Value.AddDays(validityDays);
    }

    private static string ComputeFulfillmentStatus(
        OpdPrescription prescription, DateTimeOffset? validUntilUtc, DateTimeOffset now,
        IReadOnlyList<PharmacyHandoffLineItemDto> lines)
    {
        if (prescription.Status == PrescriptionStatuses.Cancelled)
            return PharmacyFulfillmentStatuses.Cancelled;

        if (lines.Count > 0 && lines.All(l => l.RemainingQuantity <= 0m))
            return PharmacyFulfillmentStatuses.Dispensed;

        if (lines.Any(l => l.DispensedQuantity - l.ReversedQuantity > 0m))
            return PharmacyFulfillmentStatuses.PartiallyDispensed;

        if (validUntilUtc.HasValue && validUntilUtc.Value < now)
            return PharmacyFulfillmentStatuses.Expired;

        return PharmacyFulfillmentStatuses.Pending;
    }

    private static PharmacyStockLotDto ToLotDto(PharmacyStockLot lot, DateOnly today) =>
        new(
            lot.Id,
            lot.HospitalId,
            lot.MedicationCatalogueItemId,
            lot.MedicationCode,
            lot.MedicationDisplayName,
            lot.GenericName,
            lot.DosageForm,
            lot.Strength,
            lot.BatchNumber,
            lot.ExpiryDate,
            lot.QuantityOnHand,
            lot.ReservedQuantity,
            lot.QuantityOnHand - lot.ReservedQuantity,
            lot.UnitCost,
            lot.VendorReference,
            lot.VendorId,
            lot.GrnReference,
            lot.Status,
            lot.IsRecalled,
            lot.ExpiryDate < today,
            lot.RecallId,
            lot.RecallReason,
            lot.RecalledAtUtc,
            lot.QuarantineReason,
            lot.ReceivedAtUtc);

    private static PharmacyStockReservationDto ToReservationDto(PharmacyStockReservation r, PharmacyStockLot lot) =>
        new(
            r.Id, r.HospitalId, r.PrescriptionId, r.PrescriptionItemId,
            r.MedicationCatalogueItemId, r.StockLotId, lot.BatchNumber, lot.ExpiryDate,
            r.QuantityReserved, r.Status, r.ReservedAtUtc, r.ExpiresAtUtc,
            r.ResolvedAtUtc, r.ResolutionReason);

    private static PharmacyInterventionDto ToInterventionDto(PharmacyIntervention i) =>
        new(
            i.Id, i.HospitalId, i.PrescriptionId, i.PrescriptionItemId,
            i.ReasonCode, i.Severity, i.ClarificationStatus, i.ClinicalNote,
            i.ResolutionNote, i.RecordedByIssuer, i.RecordedBySubject,
            i.RecordedAtUtc, i.ResolvedAtUtc, i.ResolvedByIssuer, i.ResolvedBySubject);

    private static bool SameActor(OpdEncounterActor actor, string issuer, string subject) =>
        string.Equals(actor.Issuer?.Trim(), issuer, StringComparison.Ordinal) &&
        string.Equals(actor.Subject?.Trim(), subject, StringComparison.Ordinal);

    private static bool IsValidActor(OpdEncounterActor actor) =>
        !string.IsNullOrWhiteSpace(actor.Issuer) &&
        !string.IsNullOrWhiteSpace(actor.Subject) &&
        actor.Issuer.Length <= 255 &&
        actor.Subject.Length <= 255;

    private static string? Normalize(string? value, int maxLength)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized) || normalized.Length > maxLength ? null : normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized.Length > maxLength ? null : normalized;
    }

    private static PharmacyResult<T> Fail<T>(string error, int statusCode) =>
        PharmacyResult<T>.Failure(error, statusCode);
}
