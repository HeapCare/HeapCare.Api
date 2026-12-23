using HeapCare.Application.Billing;
using HeapCare.Application.Governance;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Governance;

internal sealed class PreCommercialGovernanceService(
    HeapCareDbContext dbContext) : IPreCommercialGovernanceService
{
    public async Task<GovernanceOperationResult<IReadOnlyList<GovernanceApprovalRecordDto>>> ListApprovalsAsync(
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var rows = await dbContext.GovernanceApprovalRecords
            .AsNoTracking()
            .OrderBy(x => x.ApprovalId)
            .ToListAsync(cancellationToken);

        return GovernanceOperationResult<IReadOnlyList<GovernanceApprovalRecordDto>>.Ok(
            rows.Select(r => ToDto(r, now)).ToList());
    }

    public async Task<GovernanceOperationResult<GovernanceApprovalRecordDto>> UpsertApprovalAsync(
        UpsertGovernanceApprovalInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.ApprovalId) || string.IsNullOrWhiteSpace(input.ModuleCode) || string.IsNullOrWhiteSpace(input.RequiredEvidence))
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.BadRequest("governance.invalid_input", "ApprovalId, ModuleCode, and RequiredEvidence are required.");
        if (!GovernanceScopes.IsValid(input.Scope))
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.BadRequest("governance.invalid_scope", "Scope must be Platform, Tenant, or Hospital.");
        if (!GovernanceCategories.IsValid(input.Category))
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.BadRequest("governance.invalid_category", "Invalid governance category.");
        if (!GovernanceApprovalStatuses.IsValid(input.DecisionStatus))
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.BadRequest("governance.invalid_status", "Invalid decision status.");
        if (input.Scope == GovernanceScopes.Hospital && input.HospitalId is null)
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.BadRequest("governance.hospital_required", "HospitalId is required for Hospital scope.");

        if (input.DecisionStatus == GovernanceApprovalStatuses.Approved)
        {
            if (string.IsNullOrWhiteSpace(input.ApproverIdentity) || string.IsNullOrWhiteSpace(input.ApproverAuthority) || string.IsNullOrWhiteSpace(input.ReferenceLocation))
                return GovernanceOperationResult<GovernanceApprovalRecordDto>.Conflict("governance.evidence_required", "Approved status requires ApproverIdentity, ApproverAuthority, and ReferenceLocation.");
            if (input.EffectiveAtUtc is null || input.ExpiresAtUtc is null || input.ExpiresAtUtc <= input.EffectiveAtUtc)
                return GovernanceOperationResult<GovernanceApprovalRecordDto>.Conflict("governance.validity_required", "Approved status requires valid EffectiveAtUtc and ExpiresAtUtc > EffectiveAtUtc.");
        }

        var normalizedId = input.ApprovalId.Trim();
        var existing = await dbContext.GovernanceApprovalRecords
            .FirstOrDefaultAsync(x => x.ApprovalId == normalizedId, cancellationToken);

        var prevStatus = existing?.DecisionStatus ?? "None";
        if (existing is null)
        {
            existing = new GovernanceApprovalRecord { ApprovalId = normalizedId };
            dbContext.GovernanceApprovalRecords.Add(existing);
        }

        existing.ModuleCode = input.ModuleCode.Trim();
        existing.Scope = input.Scope;
        existing.HospitalId = input.HospitalId;
        existing.Category = input.Category;
        existing.RequiredEvidence = input.RequiredEvidence.Trim();
        existing.ApproverIdentity = input.ApproverIdentity?.Trim();
        existing.ApproverAuthority = input.ApproverAuthority?.Trim();
        existing.DecisionStatus = input.DecisionStatus;
        existing.ReferenceLocation = input.ReferenceLocation?.Trim();
        existing.EffectiveAtUtc = input.EffectiveAtUtc;
        existing.ExpiresAtUtc = input.ExpiresAtUtc;
        existing.ReviewAtUtc = input.ReviewAtUtc;

        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.GovernanceApprovalAuditEntries.Add(new GovernanceApprovalAuditEntry
        {
            ApprovalRecordId = existing.Id,
            ApprovalId = existing.ApprovalId,
            PreviousStatus = prevStatus,
            NewStatus = existing.DecisionStatus,
            ActorSubject = actorSubject,
            Notes = input.AuditNotes?.Trim() ?? string.Empty,
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        return GovernanceOperationResult<GovernanceApprovalRecordDto>.Ok(ToDto(existing, DateTimeOffset.UtcNow));
    }

    public async Task<GovernanceOperationResult<IReadOnlyList<GovernanceApprovalAuditDto>>> ListApprovalAuditsAsync(
        string approvalId,
        CancellationToken cancellationToken)
    {
        var list = await dbContext.GovernanceApprovalAuditEntries
            .AsNoTracking()
            .Where(x => x.ApprovalId == approvalId.Trim())
            .OrderByDescending(x => x.OccurredAtUtc)
            .Select(x => new GovernanceApprovalAuditDto(
                x.Id, x.ApprovalRecordId, x.ApprovalId, x.PreviousStatus,
                x.NewStatus, x.ActorSubject, x.Notes, x.OccurredAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOperationResult<IReadOnlyList<GovernanceApprovalAuditDto>>.Ok(list);
    }

    public async Task<GovernanceOperationResult<GovernanceApprovalRecordDto>> ValidateApprovalActiveAsync(
        string approvalId,
        string expectedScope,
        Guid? expectedHospitalId,
        CancellationToken cancellationToken)
    {
        var record = await dbContext.GovernanceApprovalRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ApprovalId == approvalId.Trim(), cancellationToken);

        if (record is null)
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.NotFound("governance.not_found", $"Approval '{approvalId}' not found (fail-closed).");

        var dto = ToDto(record, DateTimeOffset.UtcNow);
        if (!string.Equals(record.Scope, expectedScope, StringComparison.Ordinal))
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.Conflict("governance.scope_mismatch", $"Approval '{approvalId}' scope '{record.Scope}' does not match '{expectedScope}'.");

        if (expectedHospitalId.HasValue && record.HospitalId != expectedHospitalId)
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.Conflict("governance.hospital_mismatch", $"Approval '{approvalId}' does not cover hospital '{expectedHospitalId}'.");

        if (!dto.IsCurrentlyValid)
            return GovernanceOperationResult<GovernanceApprovalRecordDto>.Conflict("governance.approval_inactive", dto.FailureReason ?? "Approval is not active.");

        return GovernanceOperationResult<GovernanceApprovalRecordDto>.Ok(dto);
    }

    public async Task<GovernanceOperationResult<IReadOnlyList<TerminologyReleaseLicenseDto>>> ListTerminologyLicensesAsync(
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.TerminologyReleaseLicenses
            .AsNoTracking()
            .OrderBy(x => x.TerminologySystem)
            .Select(x => new TerminologyReleaseLicenseDto(
                x.Id, x.TerminologySystem, x.ReleaseVersion, x.SourceProvenance,
                x.LicenseStatus, x.DeploymentSublicenseRef, x.ContentImportAllowed,
                x.ExpiresAtUtc, x.UpdatedBySubject, x.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOperationResult<IReadOnlyList<TerminologyReleaseLicenseDto>>.Ok(rows);
    }

    public async Task<GovernanceOperationResult<TerminologyReleaseLicenseDto>> UpsertTerminologyLicenseAsync(
        UpsertTerminologyLicenseInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.TerminologySystem) || string.IsNullOrWhiteSpace(input.ReleaseVersion) || string.IsNullOrWhiteSpace(input.SourceProvenance))
            return GovernanceOperationResult<TerminologyReleaseLicenseDto>.BadRequest("terminology.invalid_input", "TerminologySystem, ReleaseVersion, and SourceProvenance are required.");

        var now = DateTimeOffset.UtcNow;
        if (input.RequestContentImport)
        {
            var hasValidLicense = input.LicenseStatus == GovernanceApprovalStatuses.Approved
                && !string.IsNullOrWhiteSpace(input.DeploymentSublicenseRef)
                && input.ExpiresAtUtc.HasValue
                && input.ExpiresAtUtc.Value > now;
            if (!hasValidLicense)
                return GovernanceOperationResult<TerminologyReleaseLicenseDto>.Conflict("terminology.license_required", "Terminology content import is gated until an approved, non-expired licence and deployment sublicense reference exist.");
        }

        var sys = input.TerminologySystem.Trim();
        var entity = await dbContext.TerminologyReleaseLicenses
            .FirstOrDefaultAsync(x => x.TerminologySystem == sys, cancellationToken);
        if (entity is null)
        {
            entity = new TerminologyReleaseLicense { TerminologySystem = sys };
            dbContext.TerminologyReleaseLicenses.Add(entity);
        }

        entity.ReleaseVersion = input.ReleaseVersion.Trim();
        entity.SourceProvenance = input.SourceProvenance.Trim();
        entity.LicenseStatus = input.LicenseStatus;
        entity.DeploymentSublicenseRef = input.DeploymentSublicenseRef?.Trim();
        entity.ContentImportAllowed = input.RequestContentImport;
        entity.ExpiresAtUtc = input.ExpiresAtUtc;
        entity.UpdatedBySubject = actorSubject;

        await dbContext.SaveChangesAsync(cancellationToken);
        return GovernanceOperationResult<TerminologyReleaseLicenseDto>.Ok(new TerminologyReleaseLicenseDto(
            entity.Id, entity.TerminologySystem, entity.ReleaseVersion, entity.SourceProvenance,
            entity.LicenseStatus, entity.DeploymentSublicenseRef, entity.ContentImportAllowed,
            entity.ExpiresAtUtc, entity.UpdatedBySubject, entity.UpdatedAtUtc));
    }

    public async Task<GovernanceOperationResult<HospitalIpdPolicyDto>> GetHospitalIpdPolicyAsync(
        Guid hospitalId,
        CancellationToken cancellationToken)
    {
        var entity = await dbContext.HospitalIpdPolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId, cancellationToken);
        if (entity is null)
        {
            return GovernanceOperationResult<HospitalIpdPolicyDto>.Ok(new HospitalIpdPolicyDto(
                Guid.Empty, hospitalId, true, true, false, false, null, "1.0-default-unapproved", DateTimeOffset.UtcNow));
        }
        return GovernanceOperationResult<HospitalIpdPolicyDto>.Ok(new HospitalIpdPolicyDto(
            entity.Id, entity.HospitalId, entity.AllowAdmissionBeforeBed,
            entity.RequireBlockedBedOverrideReason, entity.AllowCrossHospitalTransfer,
            entity.PolicyApproved, entity.ApprovedBySubject, entity.PolicyVersion, entity.UpdatedAtUtc));
    }

    public async Task<GovernanceOperationResult<HospitalIpdPolicyDto>> UpsertHospitalIpdPolicyAsync(
        Guid hospitalId,
        UpsertHospitalIpdPolicyInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (input.AllowCrossHospitalTransfer && !input.PolicyApproved)
            return GovernanceOperationResult<HospitalIpdPolicyDto>.Conflict("ipd_policy.approval_required", "Cross-hospital transfers require an approved hospital IPD policy.");

        var entity = await dbContext.HospitalIpdPolicies
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId, cancellationToken);
        if (entity is null)
        {
            entity = new HospitalIpdPolicy { HospitalId = hospitalId };
            dbContext.HospitalIpdPolicies.Add(entity);
        }

        entity.AllowAdmissionBeforeBed = input.AllowAdmissionBeforeBed;
        entity.RequireBlockedBedOverrideReason = input.RequireBlockedBedOverrideReason;
        entity.AllowCrossHospitalTransfer = input.AllowCrossHospitalTransfer;
        entity.PolicyApproved = input.PolicyApproved;
        entity.ApprovedBySubject = input.PolicyApproved ? actorSubject : null;
        entity.PolicyVersion = string.IsNullOrWhiteSpace(input.PolicyVersion) ? "1.0" : input.PolicyVersion.Trim();

        await dbContext.SaveChangesAsync(cancellationToken);
        return GovernanceOperationResult<HospitalIpdPolicyDto>.Ok(new HospitalIpdPolicyDto(
            entity.Id, entity.HospitalId, entity.AllowAdmissionBeforeBed,
            entity.RequireBlockedBedOverrideReason, entity.AllowCrossHospitalTransfer,
            entity.PolicyApproved, entity.ApprovedBySubject, entity.PolicyVersion, entity.UpdatedAtUtc));
    }

    public async Task<GovernanceOperationResult<IReadOnlyList<PrivacyNoticeTemplateDto>>> ListPrivacyNoticesAsync(
        CancellationToken cancellationToken)
    {
        var list = await dbContext.PrivacyNoticeTemplates
            .AsNoTracking()
            .OrderBy(x => x.NoticeCode)
            .Select(x => new PrivacyNoticeTemplateDto(
                x.Id, x.NoticeCode, x.PurposeCode, x.NoticeVersion, x.Title,
                x.BodyMarkdown, x.IsDraftOnly, x.IsApprovedByDataFiduciary,
                x.ApprovedBySubject, x.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOperationResult<IReadOnlyList<PrivacyNoticeTemplateDto>>.Ok(list);
    }

    public async Task<GovernanceOperationResult<PrivacyNoticeTemplateDto>> UpsertPrivacyNoticeAsync(
        UpsertPrivacyNoticeTemplateInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.NoticeCode) || string.IsNullOrWhiteSpace(input.PurposeCode) || string.IsNullOrWhiteSpace(input.Title))
            return GovernanceOperationResult<PrivacyNoticeTemplateDto>.BadRequest("privacy.invalid_notice", "NoticeCode, PurposeCode, and Title are required.");

        var code = input.NoticeCode.Trim();
        var entity = await dbContext.PrivacyNoticeTemplates
            .FirstOrDefaultAsync(x => x.NoticeCode == code && x.NoticeVersion == input.Version.Trim(), cancellationToken);
        if (entity is null)
        {
            entity = new PrivacyNoticeTemplate { NoticeCode = code, NoticeVersion = input.Version.Trim() };
            dbContext.PrivacyNoticeTemplates.Add(entity);
        }

        entity.PurposeCode = input.PurposeCode.Trim();
        entity.Title = input.Title.Trim();
        entity.BodyMarkdown = input.BodyMarkdown?.Trim() ?? string.Empty;
        entity.IsApprovedByDataFiduciary = input.IsApprovedByDataFiduciary;
        entity.IsDraftOnly = !input.IsApprovedByDataFiduciary;
        entity.ApprovedBySubject = input.IsApprovedByDataFiduciary ? actorSubject : null;

        await dbContext.SaveChangesAsync(cancellationToken);
        return GovernanceOperationResult<PrivacyNoticeTemplateDto>.Ok(new PrivacyNoticeTemplateDto(
            entity.Id, entity.NoticeCode, entity.PurposeCode, entity.NoticeVersion, entity.Title,
            entity.BodyMarkdown, entity.IsDraftOnly, entity.IsApprovedByDataFiduciary,
            entity.ApprovedBySubject, entity.UpdatedAtUtc));
    }

    public async Task<GovernanceOperationResult<IReadOnlyList<RetentionPolicyRuleDto>>> ListRetentionRulesAsync(
        CancellationToken cancellationToken)
    {
        var list = await dbContext.RetentionPolicyRules
            .AsNoTracking()
            .OrderBy(x => x.RecordClass)
            .Select(x => new RetentionPolicyRuleDto(
                x.Id, x.RecordClass, x.LegalOrContractualSource, x.RetentionDays,
                x.TriggerEvent, x.PolicyOwner, x.PolicyVersion, x.EffectiveAtUtc,
                x.ReviewAtUtc, x.IsApproved, x.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOperationResult<IReadOnlyList<RetentionPolicyRuleDto>>.Ok(list);
    }

    public async Task<GovernanceOperationResult<RetentionPolicyRuleDto>> UpsertRetentionRuleAsync(
        UpsertRetentionPolicyRuleInput input,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.RecordClass) || string.IsNullOrWhiteSpace(input.LegalOrContractualSource) || input.RetentionDays <= 0)
            return GovernanceOperationResult<RetentionPolicyRuleDto>.BadRequest("retention.invalid_rule", "RecordClass, LegalOrContractualSource, and RetentionDays > 0 are required.");

        var cls = input.RecordClass.Trim();
        var entity = await dbContext.RetentionPolicyRules
            .FirstOrDefaultAsync(x => x.RecordClass == cls, cancellationToken);
        if (entity is null)
        {
            entity = new RetentionPolicyRule { RecordClass = cls };
            dbContext.RetentionPolicyRules.Add(entity);
        }

        entity.LegalOrContractualSource = input.LegalOrContractualSource.Trim();
        entity.RetentionDays = input.RetentionDays;
        entity.TriggerEvent = input.TriggerEvent.Trim();
        entity.PolicyOwner = input.PolicyOwner.Trim();
        entity.PolicyVersion = input.PolicyVersion.Trim();
        entity.EffectiveAtUtc = input.EffectiveAtUtc;
        entity.ReviewAtUtc = input.ReviewAtUtc;
        entity.IsApproved = input.IsApproved;

        await dbContext.SaveChangesAsync(cancellationToken);
        return GovernanceOperationResult<RetentionPolicyRuleDto>.Ok(new RetentionPolicyRuleDto(
            entity.Id, entity.RecordClass, entity.LegalOrContractualSource, entity.RetentionDays,
            entity.TriggerEvent, entity.PolicyOwner, entity.PolicyVersion, entity.EffectiveAtUtc,
            entity.ReviewAtUtc, entity.IsApproved, entity.UpdatedAtUtc));
    }

    public async Task<GovernanceOperationResult<IReadOnlyList<RetentionDryRunItemDto>>> RunRetentionDryRunAsync(
        Guid hospitalId,
        CancellationToken cancellationToken)
    {
        var rules = await dbContext.RetentionPolicyRules.AsNoTracking().ToListAsync(cancellationToken);
        var heldCount = await dbContext.MedicoLegalRecords
            .AsNoTracking()
            .CountAsync(x => x.HospitalId == hospitalId && x.LegalHoldActive, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var items = rules.Select(r => new RetentionDryRunItemDto(
            r.RecordClass,
            EligibleCount: 0,
            HeldByLegalHoldCount: heldCount,
            EvaluatedAtUtc: now,
            Summary: r.IsApproved
                ? $"Dry-run evaluated for {r.RecordClass} ({r.RetentionDays}d); {heldCount} hospital legal hold(s) override disposal."
                : $"Policy {r.RecordClass} is unapproved; disposal blocked (dry-run only)."))
            .ToList();

        return GovernanceOperationResult<IReadOnlyList<RetentionDryRunItemDto>>.Ok(items);
    }

    public async Task<GovernanceOperationResult<RetentionDisposalRequestDto>> RequestRetentionDisposalAsync(
        Guid hospitalId,
        CreateRetentionDisposalInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        var hasLegalHold = await dbContext.MedicoLegalRecords
            .AsNoTracking()
            .AnyAsync(x => x.HospitalId == hospitalId && x.LegalHoldActive && (x.Id == input.TargetRecordId || x.PatientId == input.TargetRecordId), cancellationToken);

        if (hasLegalHold)
            return GovernanceOperationResult<RetentionDisposalRequestDto>.Conflict("retention.legal_hold_active", "Disposal blocked: an active Legal Hold applies to the target record or patient.");

        var entity = new RetentionDisposalRequest
        {
            HospitalId = hospitalId,
            RecordClass = input.RecordClass.Trim(),
            TargetRecordId = input.TargetRecordId,
            Status = "PendingApproval",
            BlockedByLegalHold = false,
            Reason = input.Reason?.Trim(),
            RequestedBySubject = actorSubject,
            RequestedAtUtc = DateTimeOffset.UtcNow
        };
        dbContext.RetentionDisposalRequests.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return GovernanceOperationResult<RetentionDisposalRequestDto>.Created(new RetentionDisposalRequestDto(
            entity.Id, entity.HospitalId, entity.RecordClass, entity.TargetRecordId,
            entity.Status, entity.BlockedByLegalHold, entity.Reason,
            entity.RequestedBySubject, entity.ApprovedBySubject, entity.RequestedAtUtc, entity.DecidedAtUtc));
    }

    public async Task<GovernanceOperationResult<RetentionDisposalRequestDto>> DecideRetentionDisposalAsync(
        Guid hospitalId,
        Guid requestId,
        DecideRetentionDisposalInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        var entity = await dbContext.RetentionDisposalRequests
            .FirstOrDefaultAsync(x => x.Id == requestId && x.HospitalId == hospitalId, cancellationToken);
        if (entity is null)
            return GovernanceOperationResult<RetentionDisposalRequestDto>.NotFound("retention.request_not_found", "Disposal request not found.");

        if (string.Equals(entity.RequestedBySubject, actorSubject, StringComparison.OrdinalIgnoreCase))
            return GovernanceOperationResult<RetentionDisposalRequestDto>.Conflict("retention.self_approval_forbidden", "Retention disposal requires separate human authorization.");

        var hasLegalHold = await dbContext.MedicoLegalRecords
            .AsNoTracking()
            .AnyAsync(x => x.HospitalId == hospitalId && x.LegalHoldActive && (x.Id == entity.TargetRecordId || x.PatientId == entity.TargetRecordId), cancellationToken);
        if (input.Approve && hasLegalHold)
        {
            entity.BlockedByLegalHold = true;
            entity.Status = "BlockedByLegalHold";
            entity.DecidedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            return GovernanceOperationResult<RetentionDisposalRequestDto>.Conflict("retention.legal_hold_active", "Disposal blocked by active Legal Hold.");
        }

        entity.Status = input.Approve ? "ApprovedForDisposal" : "Rejected";
        entity.ApprovedBySubject = actorSubject;
        entity.DecidedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);

        return GovernanceOperationResult<RetentionDisposalRequestDto>.Ok(new RetentionDisposalRequestDto(
            entity.Id, entity.HospitalId, entity.RecordClass, entity.TargetRecordId,
            entity.Status, entity.BlockedByLegalHold, entity.Reason,
            entity.RequestedBySubject, entity.ApprovedBySubject, entity.RequestedAtUtc, entity.DecidedAtUtc));
    }

    public async Task<GovernanceOperationResult<HospitalTaxProfileDto>> GetHospitalTaxProfileAsync(
        Guid hospitalId,
        CancellationToken cancellationToken)
    {
        var entity = await dbContext.HospitalTaxProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId, cancellationToken);
        if (entity is null)
        {
            return GovernanceOperationResult<HospitalTaxProfileDto>.Ok(new HospitalTaxProfileDto(
                Guid.Empty, hospitalId, null, null, "2026-27", "INV", null, null, null,
                false, BillingDocumentNotices.OperationalInvoiceClassification, null, DateTimeOffset.UtcNow));
        }

        return GovernanceOperationResult<HospitalTaxProfileDto>.Ok(new HospitalTaxProfileDto(
            entity.Id, entity.HospitalId, entity.LegalEntityName, entity.Gstin,
            entity.FinancialYearCode, entity.InvoicePrefix, entity.PlaceOfSupplyCode,
            entity.HsnSacSummary, entity.TaxComponentsSummary, entity.IsActive,
            entity.IsActive ? BillingDocumentNotices.StatutoryTaxInvoiceClassification : BillingDocumentNotices.OperationalInvoiceClassification,
            entity.ApprovedBySubject, entity.UpdatedAtUtc));
    }

    public async Task<GovernanceOperationResult<HospitalTaxProfileDto>> UpsertHospitalTaxProfileAsync(
        Guid hospitalId,
        UpsertHospitalTaxProfileInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (input.ActivateStatutoryInvoicing)
        {
            var validGstin = !string.IsNullOrWhiteSpace(input.Gstin) && input.Gstin.Trim().Length == 15;
            if (string.IsNullOrWhiteSpace(input.LegalEntityName) || !validGstin ||
                string.IsNullOrWhiteSpace(input.PlaceOfSupplyCode) || string.IsNullOrWhiteSpace(input.HsnSacSummary) ||
                string.IsNullOrWhiteSpace(input.TaxComponentsSummary))
            {
                return GovernanceOperationResult<HospitalTaxProfileDto>.Conflict(
                    "tax.statutory_prerequisites_missing",
                    "Statutory invoicing remains disabled until verified LegalEntityName, 15-char GSTIN, PlaceOfSupplyCode, HSN/SAC, and TaxComponentsSummary are approved.");
            }
        }

        var entity = await dbContext.HospitalTaxProfiles
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId, cancellationToken);
        if (entity is null)
        {
            entity = new HospitalTaxProfile { HospitalId = hospitalId };
            dbContext.HospitalTaxProfiles.Add(entity);
        }

        entity.LegalEntityName = input.LegalEntityName?.Trim();
        entity.Gstin = input.Gstin?.Trim();
        entity.FinancialYearCode = string.IsNullOrWhiteSpace(input.FinancialYearCode) ? "2026-27" : input.FinancialYearCode.Trim();
        entity.InvoicePrefix = string.IsNullOrWhiteSpace(input.InvoicePrefix) ? "INV" : input.InvoicePrefix.Trim();
        entity.PlaceOfSupplyCode = input.PlaceOfSupplyCode?.Trim();
        entity.HsnSacSummary = input.HsnSacSummary?.Trim();
        entity.TaxComponentsSummary = input.TaxComponentsSummary?.Trim();
        entity.IsActive = input.ActivateStatutoryInvoicing;
        entity.ApprovedBySubject = input.ActivateStatutoryInvoicing ? actorSubject : null;

        await dbContext.SaveChangesAsync(cancellationToken);
        return GovernanceOperationResult<HospitalTaxProfileDto>.Ok(new HospitalTaxProfileDto(
            entity.Id, entity.HospitalId, entity.LegalEntityName, entity.Gstin,
            entity.FinancialYearCode, entity.InvoicePrefix, entity.PlaceOfSupplyCode,
            entity.HsnSacSummary, entity.TaxComponentsSummary, entity.IsActive,
            entity.IsActive ? BillingDocumentNotices.StatutoryTaxInvoiceClassification : BillingDocumentNotices.OperationalInvoiceClassification,
            entity.ApprovedBySubject, entity.UpdatedAtUtc));
    }

    private static GovernanceApprovalRecordDto ToDto(GovernanceApprovalRecord r, DateTimeOffset now)
    {
        string? failure = null;
        if (r.DecisionStatus != GovernanceApprovalStatuses.Approved)
            failure = $"Status is '{r.DecisionStatus}', not Approved.";
        else if (string.IsNullOrWhiteSpace(r.ApproverIdentity) || string.IsNullOrWhiteSpace(r.ReferenceLocation))
            failure = "Required approver identity or evidence reference is missing.";
        else if (r.EffectiveAtUtc is null || r.EffectiveAtUtc > now)
            failure = "Approval is not yet effective.";
        else if (r.ExpiresAtUtc is null || r.ExpiresAtUtc <= now)
            failure = "Approval has expired.";

        return new GovernanceApprovalRecordDto(
            r.Id, r.ApprovalId, r.ModuleCode, r.Scope, r.HospitalId, r.Category,
            r.RequiredEvidence, r.ApproverIdentity, r.ApproverAuthority, r.DecisionStatus,
            r.ReferenceLocation, r.EffectiveAtUtc, r.ExpiresAtUtc, r.ReviewAtUtc,
            IsCurrentlyValid: failure is null,
            FailureReason: failure,
            UpdatedAtUtc: r.UpdatedAtUtc);
    }
}
