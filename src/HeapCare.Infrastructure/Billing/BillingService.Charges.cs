using HeapCare.Application.Billing;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Billing;

public sealed partial class BillingService
{
    public async Task<BillingResult<PatientBillingChargeDto>> CaptureChargeAsync(
        Guid hospitalId, PatientBillingChargeCreateInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<PatientBillingChargeDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || input is null || input.DepartmentId == Guid.Empty ||
            input.PatientId == Guid.Empty || input.ServiceItemId == Guid.Empty)
            return BillingResult<PatientBillingChargeDto>.Failure("Hospital, department, patient and service item are required.", 400);

        if (!roleAssignmentContext.CanManageDepartment(BillingPermissions.ChargeManage, hospitalId, input.DepartmentId))
            return BillingResult<PatientBillingChargeDto>.Failure("Department not found.", 404);

        var encounterType = input.EncounterType?.Trim() ?? string.Empty;
        if (!BillingChannels.IsSupported(encounterType))
            return BillingResult<PatientBillingChargeDto>.Failure("Encounter type must be OPD or IPD.", 400);

        var chargeCategory = input.ChargeCategory?.Trim() ?? string.Empty;
        if (!BillingChargeCategories.IsSupported(chargeCategory))
            return BillingResult<PatientBillingChargeDto>.Failure("Charge category is invalid.", 400);

        if (input.Quantity is < 1 or > 1000)
            return BillingResult<PatientBillingChargeDto>.Failure("Quantity must be between 1 and 1000.", 400);

        if (input.DiscountAmount < 0m || decimal.Round(input.DiscountAmount, 2) != input.DiscountAmount)
            return BillingResult<PatientBillingChargeDto>.Failure("Discount amount must be non-negative with at most two decimal places.", 400);

        if (input.DescriptionOverride?.Trim().Length > 160)
            return BillingResult<PatientBillingChargeDto>.Failure("Description must be at most 160 characters.", 400);

        if (input.SourceReference?.Trim().Length > 80)
            return BillingResult<PatientBillingChargeDto>.Failure("Source reference must be at most 80 characters.", 400);

        if (input.IdempotencyKey?.Trim().Length > 80)
            return BillingResult<PatientBillingChargeDto>.Failure("Idempotency key must be at most 80 characters.", 400);

        var idemKey = NormalizeOptionalText(input.IdempotencyKey, 80);
        if (idemKey is not null)
        {
            var idemLock = $"billing-charge-idem:{db.CurrentTenantId}:{hospitalId}:{idemKey}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({idemLock}, 0))", ct);
            var existing = await db.PatientBillingCharges.AsNoTracking()
                .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.IdempotencyKey == idemKey, ct);
            if (existing is not null)
                return BillingResult<PatientBillingChargeDto>.Success(ToDto(existing));
        }

        if (!await db.Departments.AsNoTracking().AnyAsync(x => x.Id == input.DepartmentId && x.HospitalId == hospitalId, ct))
            return BillingResult<PatientBillingChargeDto>.Failure("Department not found.", 404);

        if (!await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(
            x => x.HospitalId == hospitalId && x.PatientId == input.PatientId, ct))
            return BillingResult<PatientBillingChargeDto>.Failure("Patient registration not found at this hospital.", 404);

        if (encounterType == BillingChannels.Opd)
        {
            if (input.QueueEntryId is not Guid queueEntryId || queueEntryId == Guid.Empty || input.AdmissionId.HasValue)
                return BillingResult<PatientBillingChargeDto>.Failure("An OPD charge requires QueueEntryId and must not specify AdmissionId.", 400);

            var queue = await db.QueueEntries.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == queueEntryId && x.HospitalId == hospitalId, ct);
            if (queue is null || queue.PatientId != input.PatientId || queue.DepartmentId != input.DepartmentId)
                return BillingResult<PatientBillingChargeDto>.Failure("OPD visit not found for this patient and department.", 404);
            if (queue.Status is not ("InProgress" or "Completed"))
                return BillingResult<PatientBillingChargeDto>.Failure("OPD charges can only be captured for in-progress or completed visits.", 409);
        }
        else
        {
            if (input.AdmissionId is not Guid admissionId || admissionId == Guid.Empty || input.QueueEntryId.HasValue)
                return BillingResult<PatientBillingChargeDto>.Failure("An IPD charge requires AdmissionId and must not specify QueueEntryId.", 400);

            var admission = await db.InpatientAdmissions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == admissionId && x.HospitalId == hospitalId, ct);
            if (admission is null || admission.PatientId != input.PatientId)
                return BillingResult<PatientBillingChargeDto>.Failure("Inpatient admission not found for this patient.", 404);
            if (admission.Status == InpatientAdmissionStatuses.Cancelled)
                return BillingResult<PatientBillingChargeDto>.Failure("Cannot capture charges for a cancelled inpatient admission.", 409);
        }

        var service = await db.BillingServiceItems.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == input.ServiceItemId && x.HospitalId == hospitalId && x.IsActive, ct);
        if (service is null)
            return BillingResult<PatientBillingChargeDto>.Failure("Active service item not found at this hospital.", 409);

        var rate = input.EstimatedTaxRatePercent ?? service.DefaultTaxRatePercent;
        if (rate < 0m || rate > 100m || decimal.Round(rate, 2) != rate)
            return BillingResult<PatientBillingChargeDto>.Failure("Provisional tax rate must be between 0 and 100 with at most two decimal places.", 400);

        var gross = decimal.Round(service.UnitPrice * input.Quantity, 2, MidpointRounding.AwayFromZero);
        if (input.DiscountAmount > gross)
            return BillingResult<PatientBillingChargeDto>.Failure("Discount amount cannot exceed gross charge amount.", 400);

        var calc = BillingCalculations.CalculateLine(service.UnitPrice, input.Quantity, input.DiscountAmount, rate);
        var charge = new PatientBillingCharge
        {
            HospitalId = hospitalId,
            DepartmentId = input.DepartmentId,
            PatientId = input.PatientId,
            EncounterType = encounterType,
            QueueEntryId = input.QueueEntryId,
            AdmissionId = input.AdmissionId,
            ChargeCategory = chargeCategory,
            ServiceItemId = service.Id,
            ServiceCode = service.Code,
            Description = NormalizeOptionalText(input.DescriptionOverride, 160) ?? service.Name,
            Quantity = input.Quantity,
            UnitPrice = service.UnitPrice,
            GrossAmount = calc.GrossAmount,
            DiscountAmount = calc.DiscountAmount,
            ProvisionalTaxRatePercent = calc.ProvisionalTaxRatePercent,
            ProvisionalTaxAmount = calc.ProvisionalTaxAmount,
            NetAmount = calc.NetAmount,
            SourceReference = NormalizeOptionalText(input.SourceReference, 80),
            IdempotencyKey = idemKey,
            Status = BillingChargeStatuses.Pending,
            CapturedByIssuer = ActorIssuer!,
            CapturedBySubject = ActorSubject!,
            CapturedAtUtc = DateTimeOffset.UtcNow
        };

        db.PatientBillingCharges.Add(charge);
        await db.SaveChangesAsync(ct);
        return BillingResult<PatientBillingChargeDto>.Success(ToDto(charge));
    }

    public async Task<BillingResult<PatientBillingChargePage>> ListChargesAsync(
        Guid hospitalId, Guid? departmentId, Guid? patientId, string? encounterType,
        Guid? queueEntryId, Guid? admissionId, string? status, int page, int pageSize, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty)
            return BillingResult<PatientBillingChargePage>.Failure("Hospital not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.InvoiceRead)
            .Concat(roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.ChargeManage))
            .Distinct()
            .ToArray();

        var hasHospitalScope = authorizedScopes.Any(s =>
            s.ScopeType == OrganizationScopeTypes.Tenant ||
            (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId));
        var authorizedDepts = authorizedScopes
            .Where(s => s.ScopeType == OrganizationScopeTypes.Department && s.HospitalId == hospitalId && s.DepartmentId.HasValue)
            .Select(s => s.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalScope && authorizedDepts.Length == 0)
            return BillingResult<PatientBillingChargePage>.Failure("Hospital not found.", 404);

        if (departmentId is Guid reqDept &&
            (reqDept == Guid.Empty || (!hasHospitalScope && !authorizedDepts.Contains(reqDept))))
            return BillingResult<PatientBillingChargePage>.Failure("Department not found.", 404);

        if (!string.IsNullOrWhiteSpace(encounterType) && !BillingChannels.IsSupported(encounterType.Trim()))
            return BillingResult<PatientBillingChargePage>.Failure("Encounter type must be OPD or IPD.", 400);

        if (!string.IsNullOrWhiteSpace(status) && !BillingChargeStatuses.IsSupported(status.Trim()))
            return BillingResult<PatientBillingChargePage>.Failure("Charge status filter is invalid.", 400);

        page = Math.Clamp(page, 1, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.PatientBillingCharges.AsNoTracking().Where(x => x.HospitalId == hospitalId);
        if (departmentId is Guid deptFilter)
            query = query.Where(x => x.DepartmentId == deptFilter);
        else if (!hasHospitalScope)
            query = query.Where(x => authorizedDepts.Contains(x.DepartmentId));

        if (patientId is Guid pid && pid != Guid.Empty)
            query = query.Where(x => x.PatientId == pid);
        if (!string.IsNullOrWhiteSpace(encounterType))
        {
            var et = encounterType.Trim();
            query = query.Where(x => x.EncounterType == et);
        }
        if (queueEntryId is Guid qid && qid != Guid.Empty)
            query = query.Where(x => x.QueueEntryId == qid);
        if (admissionId is Guid aid && aid != Guid.Empty)
            query = query.Where(x => x.AdmissionId == aid);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim();
            query = query.Where(x => x.Status == st);
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.CapturedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return BillingResult<PatientBillingChargePage>.Success(
            new PatientBillingChargePage(rows.Select(ToDto).ToArray(), page, pageSize, total));
    }

    public async Task<BillingResult<PatientBillingChargeDto>> VoidChargeAsync(
        Guid hospitalId, Guid chargeId, PatientBillingChargeVoidInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<PatientBillingChargeDto>.Failure("Validated actor identity is required.", 401);
        if (hospitalId == Guid.Empty || chargeId == Guid.Empty)
            return BillingResult<PatientBillingChargeDto>.Failure("Charge not found.", 404);

        var reason = NormalizeOptionalText(input?.Reason, 240);
        if (reason is null)
            return BillingResult<PatientBillingChargeDto>.Failure("A void reason of 1 to 240 characters is required.", 400);

        var chargeLock = $"billing-charge:{db.CurrentTenantId}:{chargeId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({chargeLock}, 0))", ct);

        var charge = await db.PatientBillingCharges
            .FirstOrDefaultAsync(x => x.Id == chargeId && x.HospitalId == hospitalId, ct);
        if (charge is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.ChargeManage, hospitalId, charge.DepartmentId))
            return BillingResult<PatientBillingChargeDto>.Failure("Charge not found.", 404);

        if (charge.Status != BillingChargeStatuses.Pending)
            return BillingResult<PatientBillingChargeDto>.Failure("Only pending charges can be voided.", 409);

        charge.Status = BillingChargeStatuses.Voided;
        charge.VoidedByIssuer = ActorIssuer;
        charge.VoidedBySubject = ActorSubject;
        charge.VoidedAtUtc = DateTimeOffset.UtcNow;
        charge.VoidReason = reason;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<PatientBillingChargeDto>.Failure("The charge state changed concurrently. Reload and retry.", 409);
        }

        return BillingResult<PatientBillingChargeDto>.Success(ToDto(charge));
    }

    public async Task<BillingResult<InvoiceDto>> PostChargesToInvoiceAsync(
        Guid hospitalId, PostChargesToInvoiceInput input, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || input is null || input.ChargeIds is null || input.ChargeIds.Count is < 1 or > 50)
            return BillingResult<InvoiceDto>.Failure("Between 1 and 50 pending charges are required.", 400);

        if (input.ChargeIds.Any(id => id == Guid.Empty) ||
            input.ChargeIds.Distinct().Count() != input.ChargeIds.Count)
            return BillingResult<InvoiceDto>.Failure("ChargeIds must be distinct non-empty identifiers.", 400);

        var tpaError = ValidateTpaFields(input.TpaHandoffStatus, input.SponsorName, input.TpaReference);
        if (tpaError is not null)
            return BillingResult<InvoiceDto>.Failure(tpaError, 400);

        // Lock charges in deterministic sorted order to prevent deadlocks & duplicate posting.
        var sortedIds = input.ChargeIds.OrderBy(id => id).ToArray();
        foreach (var chargeId in sortedIds)
        {
            var lockKey = $"billing-charge:{db.CurrentTenantId}:{chargeId}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        }

        var charges = await db.PatientBillingCharges
            .Where(x => x.HospitalId == hospitalId && sortedIds.Contains(x.Id))
            .ToListAsync(ct);

        if (charges.Count != sortedIds.Length ||
            charges.Any(c => !roleAssignmentContext.CanManageDepartment(BillingPermissions.ChargeManage, hospitalId, c.DepartmentId)))
            return BillingResult<InvoiceDto>.Failure("One or more charges were not found in your authorized scope.", 404);

        if (charges.Any(c => c.Status != BillingChargeStatuses.Pending))
            return BillingResult<InvoiceDto>.Failure("One or more selected charges have already been posted or voided.", 409);

        var patientId = charges[0].PatientId;
        var encounterType = charges[0].EncounterType;
        var queueEntryId = charges[0].QueueEntryId;
        var admissionId = charges[0].AdmissionId;

        if (charges.Any(c =>
            c.PatientId != patientId ||
            c.EncounterType != encounterType ||
            c.QueueEntryId != queueEntryId ||
            c.AdmissionId != admissionId))
            return BillingResult<InvoiceDto>.Failure("All posted charges on an invoice must belong to the same patient and encounter.", 400);

        var now = DateTimeOffset.UtcNow;
        var tpaStatus = NormalizeTpaStatus(input.TpaHandoffStatus);
        var primaryDepartmentId = charges[0].DepartmentId;
        BillingInvoice invoice;

        if (encounterType == BillingChannels.Opd)
        {
            var visitLockKey = $"billing-invoice:{db.CurrentTenantId}:{queueEntryId}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({visitLockKey}, 0))", ct);

            var primaryExists = await db.BillingInvoices
                .AnyAsync(x => x.QueueEntryId == queueEntryId && !x.IsSupplemental, ct);

            if (primaryExists && !input.CreateSupplementalIfVisitInvoiceExists)
                return BillingResult<InvoiceDto>.Failure("An invoice already exists for this OPD visit. Confirm supplemental billing to create an additional invoice.", 409);

            invoice = new BillingInvoice
            {
                HospitalId = hospitalId,
                DepartmentId = primaryDepartmentId,
                QueueEntryId = primaryExists ? null : queueEntryId,
                SourceQueueEntryId = queueEntryId,
                PatientId = patientId,
                BillingChannel = BillingChannels.Opd,
                IsSupplemental = primaryExists,
                InvoiceNumber = string.Empty,
                IssuedAtUtc = now,
                Status = InvoiceStatuses.Issued,
                IsNonStatutoryEstimate = true,
                SponsorName = NormalizeOptionalText(input.SponsorName, 120),
                TpaHandoffStatus = tpaStatus,
                TpaReference = NormalizeOptionalText(input.TpaReference, 80),
                TpaUpdatedAtUtc = tpaStatus != BillingTpaHandoffStatuses.NotApplicable ? now : null
            };
            var prefix = primaryExists ? "SUP" : "INV";
            invoice.InvoiceNumber = $"{prefix}-{invoice.IssuedAtUtc:yyyyMMdd}-{invoice.Id.ToString("N")[..8].ToUpperInvariant()}";
        }
        else
        {
            var admission = await db.InpatientAdmissions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == admissionId && x.HospitalId == hospitalId, ct);
            if (admission is null || admission.Status == InpatientAdmissionStatuses.Cancelled)
                return BillingResult<InvoiceDto>.Failure("Inpatient admission is unavailable for billing.", 409);

            invoice = new BillingInvoice
            {
                HospitalId = hospitalId,
                DepartmentId = primaryDepartmentId,
                QueueEntryId = null,
                AdmissionId = admissionId,
                PatientId = patientId,
                BillingChannel = BillingChannels.Ipd,
                IsSupplemental = false,
                InvoiceNumber = string.Empty,
                IssuedAtUtc = now,
                Status = InvoiceStatuses.Issued,
                IsNonStatutoryEstimate = true,
                SponsorName = NormalizeOptionalText(input.SponsorName, 120),
                TpaHandoffStatus = tpaStatus,
                TpaReference = NormalizeOptionalText(input.TpaReference, 80),
                TpaUpdatedAtUtc = tpaStatus != BillingTpaHandoffStatuses.NotApplicable ? now : null
            };
            invoice.InvoiceNumber = $"IPD-{invoice.IssuedAtUtc:yyyyMMdd}-{invoice.Id.ToString("N")[..8].ToUpperInvariant()}";
        }

        var lines = new List<BillingInvoiceLine>(charges.Count);
        foreach (var charge in charges.OrderBy(c => c.CapturedAtUtc).ThenBy(c => c.Id))
        {
            var line = new BillingInvoiceLine
            {
                HospitalId = hospitalId,
                InvoiceId = invoice.Id,
                DepartmentId = charge.DepartmentId,
                ServiceItemId = charge.ServiceItemId,
                SourceChargeId = charge.Id,
                ServiceCode = charge.ServiceCode,
                Description = charge.Description,
                Quantity = charge.Quantity,
                UnitPrice = charge.UnitPrice,
                LineTotal = charge.GrossAmount,
                DiscountAmount = charge.DiscountAmount,
                ProvisionalTaxRatePercent = charge.ProvisionalTaxRatePercent,
                ProvisionalTaxAmount = charge.ProvisionalTaxAmount,
                NetLineTotal = charge.NetAmount
            };
            lines.Add(line);

            charge.Status = BillingChargeStatuses.Posted;
            charge.PostedInvoiceId = invoice.Id;
            charge.PostedInvoiceLineId = line.Id;
        }

        ApplyInvoiceTotals(invoice, lines);
        db.BillingInvoices.Add(invoice);
        db.BillingInvoiceLines.AddRange(lines);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<InvoiceDto>.Failure("One or more charges changed concurrently. Reload and retry.", 409);
        }

        return BillingResult<InvoiceDto>.Success(ToInvoiceDto(invoice, lines.Select(ToDto).ToArray(), 0m, 0m, 0m));
    }

    private static PatientBillingChargeDto ToDto(PatientBillingCharge x) =>
        new(x.Id, x.HospitalId, x.DepartmentId, x.PatientId, x.EncounterType, x.QueueEntryId,
            x.AdmissionId, x.ChargeCategory, x.ServiceItemId, x.ServiceCode, x.Description,
            x.Quantity, x.UnitPrice, x.GrossAmount, x.DiscountAmount, x.ProvisionalTaxRatePercent,
            x.ProvisionalTaxAmount, x.NetAmount, x.SourceReference, x.Status,
            x.PostedInvoiceId, x.PostedInvoiceLineId, x.CapturedAtUtc, x.VoidedAtUtc, x.VoidReason);
}
