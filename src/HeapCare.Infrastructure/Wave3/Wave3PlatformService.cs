using HeapCare.Application.Tenancy;
using HeapCare.Application.Wave3;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Wave3;

internal sealed class Wave3PlatformService(
    HeapCareDbContext db,
    ITenantContext tenantContext,
    ITenantRoleAssignmentContext roleAssignmentContext) : IWave3PlatformService
{
    private Guid RequireTenantId() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private bool HasPerm(Guid hospitalId, string perm) =>
        roleAssignmentContext.Assignments.Any(a =>
            a.Permissions.Contains(perm, StringComparer.Ordinal) &&
            a.Scopes.Any(s => s.ScopeType == OrganizationScopeTypes.Tenant ||
                              (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId)));

    public async Task<Wave3Result<IReadOnlyList<InsuranceClaimDto>>> ListClaimsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.InsuranceManage)) return Wave3Result<IReadOnlyList<InsuranceClaimDto>>.Fail("Insurance permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.InsuranceClaims.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new InsuranceClaimDto(x.Id, x.HospitalId, x.PatientId, x.PayerName, x.SchemeType, x.Status, x.ClaimedAmount, x.ApprovedAmount, x.PreAuthNumber))
            .ToListAsync(ct);
        return Wave3Result<IReadOnlyList<InsuranceClaimDto>>.Ok(items);
    }

    public async Task<Wave3Result<InsuranceClaimDto>> CreateClaimAsync(Guid hospitalId, CreateInsuranceClaimInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.InsuranceManage)) return Wave3Result<InsuranceClaimDto>.Fail("Insurance permission required.", 403);
        if (input.ClaimedAmount <= 0 || string.IsNullOrWhiteSpace(input.PayerName))
            return Wave3Result<InsuranceClaimDto>.Fail("PayerName and positive ClaimedAmount are required.");
        var tenantId = RequireTenantId();
        var entity = new InsuranceClaim
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId,
            PayerName = input.PayerName.Trim(), SchemeType = input.SchemeType.Trim(),
            Status = "Submitted", ClaimedAmount = input.ClaimedAmount, PreAuthNumber = input.PreAuthNumber?.Trim(),
            SubmittedBySubject = actor
        };
        db.InsuranceClaims.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave3Result<InsuranceClaimDto>.Created(new InsuranceClaimDto(entity.Id, entity.HospitalId, entity.PatientId, entity.PayerName, entity.SchemeType, entity.Status, entity.ClaimedAmount, entity.ApprovedAmount, entity.PreAuthNumber));
    }

    public async Task<Wave3Result<InsuranceClaimDto>> DecideClaimAsync(Guid hospitalId, Guid claimId, DecideInsuranceClaimInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.InsuranceManage)) return Wave3Result<InsuranceClaimDto>.Fail("Insurance permission required.", 403);
        if (input.Status is not ("Approved" or "Rejected" or "Settled"))
            return Wave3Result<InsuranceClaimDto>.Fail("Status must be Approved, Rejected, or Settled.");
        var tenantId = RequireTenantId();
        var entity = await db.InsuranceClaims.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == claimId, ct);
        if (entity is null) return Wave3Result<InsuranceClaimDto>.Fail("Claim not found.", 404);
        if (input.ApprovedAmount < 0 || input.ApprovedAmount > entity.ClaimedAmount)
            return Wave3Result<InsuranceClaimDto>.Fail("ApprovedAmount cannot exceed ClaimedAmount.");
        entity.Status = input.Status;
        entity.ApprovedAmount = input.ApprovedAmount;
        entity.DecisionNotes = input.Notes?.Trim();
        await db.SaveChangesAsync(ct);
        return Wave3Result<InsuranceClaimDto>.Ok(new InsuranceClaimDto(entity.Id, entity.HospitalId, entity.PatientId, entity.PayerName, entity.SchemeType, entity.Status, entity.ClaimedAmount, entity.ApprovedAmount, entity.PreAuthNumber));
    }

    public async Task<Wave3Result<IReadOnlyList<GlJournalEntryDto>>> ListJournalEntriesAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.AccountingManage)) return Wave3Result<IReadOnlyList<GlJournalEntryDto>>.Fail("Accounting permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.GlJournalEntries.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.PostedAtUtc)
            .Select(x => new GlJournalEntryDto(x.Id, x.HospitalId, x.JournalNumber, x.AccountCode, x.DebitAmount, x.CreditAmount, x.Narration, x.PostedAtUtc))
            .ToListAsync(ct);
        return Wave3Result<IReadOnlyList<GlJournalEntryDto>>.Ok(items);
    }

    public async Task<Wave3Result<GlJournalEntryDto>> PostJournalEntryAsync(Guid hospitalId, PostGlJournalInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.AccountingManage)) return Wave3Result<GlJournalEntryDto>.Fail("Accounting permission required.", 403);
        if (input.DebitAmount <= 0 || input.DebitAmount != input.CreditAmount)
            return Wave3Result<GlJournalEntryDto>.Fail("Double-entry journal requires DebitAmount == CreditAmount > 0.");
        var tenantId = RequireTenantId();
        var entity = new GlJournalEntry
        {
            TenantId = tenantId, HospitalId = hospitalId,
            JournalNumber = $"JV-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            AccountCode = input.AccountCode.Trim(),
            DebitAmount = input.DebitAmount, CreditAmount = input.CreditAmount,
            Narration = input.Narration.Trim(), PostedAtUtc = DateTimeOffset.UtcNow, PostedBySubject = actor
        };
        db.GlJournalEntries.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave3Result<GlJournalEntryDto>.Created(new GlJournalEntryDto(entity.Id, entity.HospitalId, entity.JournalNumber, entity.AccountCode, entity.DebitAmount, entity.CreditAmount, entity.Narration, entity.PostedAtUtc));
    }

    public async Task<Wave3Result<IReadOnlyList<QualityIndicatorDto>>> ListQualityIndicatorsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.QualityManage)) return Wave3Result<IReadOnlyList<QualityIndicatorDto>>.Fail("Quality permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.QualityAuditIndicators.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => new QualityIndicatorDto(x.Id, x.HospitalId, x.StandardCode, x.IndicatorName, x.CompliancePercent, x.Findings, x.RecordedAtUtc))
            .ToListAsync(ct);
        return Wave3Result<IReadOnlyList<QualityIndicatorDto>>.Ok(items);
    }

    public async Task<Wave3Result<QualityIndicatorDto>> RecordQualityIndicatorAsync(Guid hospitalId, RecordQualityIndicatorInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.QualityManage)) return Wave3Result<QualityIndicatorDto>.Fail("Quality permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new QualityAuditIndicator
        {
            TenantId = tenantId, HospitalId = hospitalId,
            StandardCode = input.StandardCode.Trim(), IndicatorName = input.IndicatorName.Trim(),
            CompliancePercent = input.CompliancePercent, Findings = input.Findings.Trim(),
            RecordedAtUtc = DateTimeOffset.UtcNow, RecordedBySubject = actor
        };
        db.QualityAuditIndicators.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave3Result<QualityIndicatorDto>.Created(new QualityIndicatorDto(entity.Id, entity.HospitalId, entity.StandardCode, entity.IndicatorName, entity.CompliancePercent, entity.Findings, entity.RecordedAtUtc));
    }

    public async Task<Wave3Result<IReadOnlyList<SafetyEventDto>>> ListSafetyEventsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.SafetyManage)) return Wave3Result<IReadOnlyList<SafetyEventDto>>.Fail("Safety permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.SafetyInfectionEvents.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.ReportedAtUtc)
            .Select(x => new SafetyEventDto(x.Id, x.HospitalId, x.Category, x.Severity, x.Description, x.Status, x.ReportedAtUtc))
            .ToListAsync(ct);
        return Wave3Result<IReadOnlyList<SafetyEventDto>>.Ok(items);
    }

    public async Task<Wave3Result<SafetyEventDto>> ReportSafetyEventAsync(Guid hospitalId, ReportSafetyEventInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.SafetyManage)) return Wave3Result<SafetyEventDto>.Fail("Safety permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new SafetyInfectionEvent
        {
            TenantId = tenantId, HospitalId = hospitalId,
            Category = input.Category.Trim(), Severity = input.Severity.Trim(),
            Description = input.Description.Trim(), Status = "Open",
            ReportedAtUtc = DateTimeOffset.UtcNow, ReportedBySubject = actor
        };
        db.SafetyInfectionEvents.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave3Result<SafetyEventDto>.Created(new SafetyEventDto(entity.Id, entity.HospitalId, entity.Category, entity.Severity, entity.Description, entity.Status, entity.ReportedAtUtc));
    }

    public async Task<Wave3Result<IReadOnlyList<MedicoLegalRecordDto>>> ListMedicoLegalRecordsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.LegalManage)) return Wave3Result<IReadOnlyList<MedicoLegalRecordDto>>.Fail("Legal permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.MedicoLegalRecords.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => new MedicoLegalRecordDto(x.Id, x.HospitalId, x.PatientId, x.RecordType, x.ReferenceNumber, x.Summary, x.LegalHoldActive, x.RecordedAtUtc))
            .ToListAsync(ct);
        return Wave3Result<IReadOnlyList<MedicoLegalRecordDto>>.Ok(items);
    }

    public async Task<Wave3Result<MedicoLegalRecordDto>> CreateMedicoLegalRecordAsync(Guid hospitalId, CreateMedicoLegalRecordInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.LegalManage)) return Wave3Result<MedicoLegalRecordDto>.Fail("Legal permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new MedicoLegalRecord
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId,
            RecordType = input.RecordType.Trim(), ReferenceNumber = input.ReferenceNumber.Trim(),
            Summary = input.Summary.Trim(), LegalHoldActive = input.LegalHoldActive,
            RecordedAtUtc = DateTimeOffset.UtcNow, RecordedBySubject = actor
        };
        db.MedicoLegalRecords.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave3Result<MedicoLegalRecordDto>.Created(new MedicoLegalRecordDto(entity.Id, entity.HospitalId, entity.PatientId, entity.RecordType, entity.ReferenceNumber, entity.Summary, entity.LegalHoldActive, entity.RecordedAtUtc));
    }

    public async Task<Wave3Result<HospitalKpiSummaryDto>> GetHospitalKpiSummaryAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave3Permissions.AnalyticsRead)) return Wave3Result<HospitalKpiSummaryDto>.Fail("Analytics permission required.", 403);
        var tenantId = RequireTenantId();
        var patients = await db.HospitalPatientRegistrations.CountAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId, ct);
        var admissions = await db.InpatientAdmissions.CountAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Status == InpatientAdmissionStatuses.Active, ct);
        var labs = await db.LabOrders.CountAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Status != "Verified", ct);
        var claims = await db.InsuranceClaims.CountAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Status == "Submitted", ct);
        var safety = await db.SafetyInfectionEvents.CountAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Status == "Open", ct);
        return Wave3Result<HospitalKpiSummaryDto>.Ok(new HospitalKpiSummaryDto(hospitalId, patients, admissions, labs, claims, safety));
    }

    public async Task<Wave3Result<IReadOnlyList<WorkflowSlaRuleDto>>> ListSlaRulesAsync(CancellationToken ct)
    {
        var tenantId = RequireTenantId();
        var items = await db.WorkflowSlaRules.AsNoTracking().Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.ModuleCode)
            .Select(x => new WorkflowSlaRuleDto(x.Id, x.ModuleCode, x.TriggerEvent, x.SlaMinutes, x.EscalationRole, x.IsActive))
            .ToListAsync(ct);
        return Wave3Result<IReadOnlyList<WorkflowSlaRuleDto>>.Ok(items);
    }

    public async Task<Wave3Result<WorkflowSlaRuleDto>> CreateSlaRuleAsync(CreateWorkflowSlaRuleInput input, string actor, CancellationToken ct)
    {
        var tenantId = RequireTenantId();
        if (input.SlaMinutes <= 0) return Wave3Result<WorkflowSlaRuleDto>.Fail("SlaMinutes must be positive.");
        var entity = new WorkflowSlaRule
        {
            TenantId = tenantId, ModuleCode = input.ModuleCode.Trim(), TriggerEvent = input.TriggerEvent.Trim(),
            SlaMinutes = input.SlaMinutes, EscalationRole = input.EscalationRole.Trim(), IsActive = true, CreatedBySubject = actor
        };
        db.WorkflowSlaRules.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave3Result<WorkflowSlaRuleDto>.Created(new WorkflowSlaRuleDto(entity.Id, entity.ModuleCode, entity.TriggerEvent, entity.SlaMinutes, entity.EscalationRole, entity.IsActive));
    }

    public async Task<Wave3Result<IReadOnlyList<DocumentTemplateDto>>> ListTemplatesAsync(CancellationToken ct)
    {
        var tenantId = RequireTenantId();
        var items = await db.DocumentTemplateRecords.AsNoTracking().Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.TemplateCode).ThenByDescending(x => x.VersionNumber)
            .Select(x => new DocumentTemplateDto(x.Id, x.TemplateCode, x.Title, x.Locale, x.VersionNumber, x.BodyMarkdown, x.IsPublished))
            .ToListAsync(ct);
        return Wave3Result<IReadOnlyList<DocumentTemplateDto>>.Ok(items);
    }

    public async Task<Wave3Result<DocumentTemplateDto>> CreateTemplateAsync(CreateDocumentTemplateInput input, string actor, CancellationToken ct)
    {
        var tenantId = RequireTenantId();
        var code = input.TemplateCode.Trim();
        var locale = string.IsNullOrWhiteSpace(input.Locale) ? "en-IN" : input.Locale.Trim();
        var maxVer = await db.DocumentTemplateRecords.Where(x => x.TenantId == tenantId && x.TemplateCode == code && x.Locale == locale)
            .Select(x => (int?)x.VersionNumber).MaxAsync(ct) ?? 0;
        var entity = new DocumentTemplateRecord
        {
            TenantId = tenantId, TemplateCode = code, Title = input.Title.Trim(), Locale = locale,
            VersionNumber = maxVer + 1, BodyMarkdown = input.BodyMarkdown, IsPublished = input.PublishNow, AuthorSubject = actor
        };
        db.DocumentTemplateRecords.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave3Result<DocumentTemplateDto>.Created(new DocumentTemplateDto(entity.Id, entity.TemplateCode, entity.Title, entity.Locale, entity.VersionNumber, entity.BodyMarkdown, entity.IsPublished));
    }

    public async Task<Wave3Result<TenantSubscriptionDto?>> GetSubscriptionAsync(CancellationToken ct)
    {
        var tenantId = RequireTenantId();
        var sub = await db.TenantSubscriptionPlans.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
        return Wave3Result<TenantSubscriptionDto?>.Ok(sub is null ? null : new TenantSubscriptionDto(sub.Id, sub.TenantId, sub.PlanCode, sub.BillingCycle, sub.MaxHospitals, sub.MaxUsers, sub.CommercialStatus));
    }

    public async Task<Wave3Result<TenantSubscriptionDto>> UpsertSubscriptionAsync(UpsertTenantSubscriptionInput input, string actor, CancellationToken ct)
    {
        var tenantId = RequireTenantId();
        var entity = await db.TenantSubscriptionPlans.SingleOrDefaultAsync(x => x.TenantId == tenantId, ct);
        if (entity is null)
        {
            entity = new TenantSubscriptionPlan
            {
                TenantId = tenantId, PlanCode = input.PlanCode.Trim(), BillingCycle = input.BillingCycle.Trim(),
                MaxHospitals = input.MaxHospitals, MaxUsers = input.MaxUsers, CommercialStatus = input.CommercialStatus.Trim(),
                UpdatedBySubject = actor
            };
            db.TenantSubscriptionPlans.Add(entity);
        }
        else
        {
            entity.PlanCode = input.PlanCode.Trim();
            entity.BillingCycle = input.BillingCycle.Trim();
            entity.MaxHospitals = input.MaxHospitals;
            entity.MaxUsers = input.MaxUsers;
            entity.CommercialStatus = input.CommercialStatus.Trim();
            entity.UpdatedBySubject = actor;
        }
        await db.SaveChangesAsync(ct);
        return Wave3Result<TenantSubscriptionDto>.Ok(new TenantSubscriptionDto(entity.Id, entity.TenantId, entity.PlanCode, entity.BillingCycle, entity.MaxHospitals, entity.MaxUsers, entity.CommercialStatus));
    }
}
