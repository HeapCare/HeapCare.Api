using HeapCare.Application.Governance;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Governance;

internal sealed class GovernanceAndSecurityService(
    HeapCareDbContext db,
    ITenantContext tenantContext) : IGovernanceAndSecurityService
{
    private static readonly HashSet<string> GatedModules = new(StringComparer.OrdinalIgnoreCase)
    {
        "M22", "M23", "M38", "M39"
    };

    private Guid RequireTenantId() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    public async Task<GovernanceOpResult<IReadOnlyList<TenantEntitlementDto>>> ListEntitlementsAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var items = await db.TenantEntitlements
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.ModuleCode)
            .Select(x => new TenantEntitlementDto(x.Id, x.TenantId, x.ModuleCode, x.IsEnabled, x.ActivationGateStatus, x.GateNotes, x.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOpResult<IReadOnlyList<TenantEntitlementDto>>.Ok(items);
    }

    public async Task<GovernanceOpResult<TenantEntitlementDto>> UpsertEntitlementAsync(
        UpsertTenantEntitlementInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (string.IsNullOrWhiteSpace(input.ModuleCode))
            return GovernanceOpResult<TenantEntitlementDto>.Fail("ModuleCode is required.");
        var code = input.ModuleCode.Trim().ToUpperInvariant();
        var gateStatus = string.IsNullOrWhiteSpace(input.ActivationGateStatus) ? "Gated" : input.ActivationGateStatus.Trim();
        if (GatedModules.Contains(code) && input.IsEnabled && !string.Equals(gateStatus, "Approved", StringComparison.OrdinalIgnoreCase))
            return GovernanceOpResult<TenantEntitlementDto>.Fail($"Module {code} cannot be enabled until ActivationGateStatus is Approved.", 409);

        var entity = await db.TenantEntitlements.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.ModuleCode == code, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (entity is null)
        {
            entity = new TenantEntitlement
            {
                TenantId = tenantId,
                ModuleCode = code,
                IsEnabled = input.IsEnabled,
                ActivationGateStatus = gateStatus,
                GateNotes = input.GateNotes?.Trim(),
                UpdatedBySubject = actorSubject,
                UpdatedAtUtc = now
            };
            db.TenantEntitlements.Add(entity);
        }
        else
        {
            entity.IsEnabled = input.IsEnabled;
            entity.ActivationGateStatus = gateStatus;
            entity.GateNotes = input.GateNotes?.Trim();
            entity.UpdatedBySubject = actorSubject;
            entity.UpdatedAtUtc = now;
        }
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<TenantEntitlementDto>.Ok(new TenantEntitlementDto(
            entity.Id, entity.TenantId, entity.ModuleCode, entity.IsEnabled, entity.ActivationGateStatus, entity.GateNotes, entity.UpdatedAtUtc));
    }

    public async Task<GovernanceOpResult<IReadOnlyList<BreakGlassSessionDto>>> ListBreakGlassSessionsAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var items = await db.BreakGlassAccessSessions
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.StartedAtUtc)
            .Select(x => new BreakGlassSessionDto(
                x.Id, x.TenantId, x.HospitalId, x.PatientId, x.ActorSubject, x.Justification,
                x.Status, x.StartedAtUtc, x.ExpiresAtUtc, x.RevokedAtUtc, x.RevokeReason))
            .ToListAsync(cancellationToken);
        return GovernanceOpResult<IReadOnlyList<BreakGlassSessionDto>>.Ok(items);
    }

    public async Task<GovernanceOpResult<BreakGlassSessionDto>> StartBreakGlassAsync(
        BreakGlassRequestInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (string.IsNullOrWhiteSpace(input.Justification))
            return GovernanceOpResult<BreakGlassSessionDto>.Fail("Emergency justification is required for break-glass access.");
        if (input.DurationMinutes < 5 || input.DurationMinutes > 120)
            return GovernanceOpResult<BreakGlassSessionDto>.Fail("Break-glass duration must be between 5 and 120 minutes.");

        var now = DateTimeOffset.UtcNow;
        var entity = new BreakGlassAccessSession
        {
            TenantId = tenantId,
            HospitalId = input.HospitalId,
            PatientId = input.PatientId,
            ActorSubject = actorSubject,
            Justification = input.Justification.Trim(),
            Status = "Active",
            StartedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(input.DurationMinutes)
        };
        db.BreakGlassAccessSessions.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<BreakGlassSessionDto>.Created(new BreakGlassSessionDto(
            entity.Id, entity.TenantId, entity.HospitalId, entity.PatientId, entity.ActorSubject,
            entity.Justification, entity.Status, entity.StartedAtUtc, entity.ExpiresAtUtc, entity.RevokedAtUtc, entity.RevokeReason));
    }

    public async Task<GovernanceOpResult<BreakGlassSessionDto>> RevokeBreakGlassAsync(
        Guid sessionId, BreakGlassRevokeInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (string.IsNullOrWhiteSpace(input.Reason))
            return GovernanceOpResult<BreakGlassSessionDto>.Fail("Revocation reason is required.");
        var entity = await db.BreakGlassAccessSessions.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == sessionId, cancellationToken);
        if (entity is null)
            return GovernanceOpResult<BreakGlassSessionDto>.Fail("Break-glass session not found.", 404);
        if (entity.Status == "Revoked")
            return GovernanceOpResult<BreakGlassSessionDto>.Ok(new BreakGlassSessionDto(
                entity.Id, entity.TenantId, entity.HospitalId, entity.PatientId, entity.ActorSubject,
                entity.Justification, entity.Status, entity.StartedAtUtc, entity.ExpiresAtUtc, entity.RevokedAtUtc, entity.RevokeReason));

        entity.Status = "Revoked";
        entity.RevokedAtUtc = DateTimeOffset.UtcNow;
        entity.RevokedBySubject = actorSubject;
        entity.RevokeReason = input.Reason.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<BreakGlassSessionDto>.Ok(new BreakGlassSessionDto(
            entity.Id, entity.TenantId, entity.HospitalId, entity.PatientId, entity.ActorSubject,
            entity.Justification, entity.Status, entity.StartedAtUtc, entity.ExpiresAtUtc, entity.RevokedAtUtc, entity.RevokeReason));
    }

    public async Task<GovernanceOpResult<IReadOnlyList<AccessReviewCampaignDto>>> ListAccessReviewCampaignsAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var campaigns = await db.AccessReviewCampaigns
            .AsNoTracking()
            .Include(x => x.Items)
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return GovernanceOpResult<IReadOnlyList<AccessReviewCampaignDto>>.Ok(campaigns.Select(MapCampaign).ToList());
    }

    public async Task<GovernanceOpResult<AccessReviewCampaignDto>> CreateAccessReviewCampaignAsync(
        CreateAccessReviewCampaignInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (string.IsNullOrWhiteSpace(input.Title) || input.Targets.Count == 0)
            return GovernanceOpResult<AccessReviewCampaignDto>.Fail("Campaign title and at least one target are required.");

        var entity = new AccessReviewCampaign
        {
            TenantId = tenantId,
            Title = input.Title.Trim(),
            ScopeSummary = input.ScopeSummary?.Trim() ?? "Tenant role review",
            Status = "Open",
            CreatedBySubject = actorSubject,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            Items = input.Targets.Select(t => new AccessReviewItem
            {
                TenantId = tenantId,
                TargetSubject = t.TargetSubject.Trim(),
                RoleCode = t.RoleCode.Trim(),
                Decision = "Pending"
            }).ToList()
        };
        db.AccessReviewCampaigns.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<AccessReviewCampaignDto>.Created(MapCampaign(entity));
    }

    public async Task<GovernanceOpResult<AccessReviewItemDto>> DecideAccessReviewItemAsync(
        Guid campaignId, Guid itemId, DecideAccessReviewItemInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (input.Decision is not ("Keep" or "Revoke"))
            return GovernanceOpResult<AccessReviewItemDto>.Fail("Decision must be Keep or Revoke.");

        var item = await db.AccessReviewItems.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.CampaignId == campaignId && x.Id == itemId, cancellationToken);
        if (item is null)
            return GovernanceOpResult<AccessReviewItemDto>.Fail("Access review item not found.", 404);
        if (string.Equals(item.TargetSubject, actorSubject, StringComparison.OrdinalIgnoreCase))
            return GovernanceOpResult<AccessReviewItemDto>.Fail("Self-review of own access assignment is prohibited.", 403);

        item.Decision = input.Decision;
        item.ReviewerSubject = actorSubject;
        item.Notes = input.Notes?.Trim();
        item.DecidedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<AccessReviewItemDto>.Ok(new AccessReviewItemDto(
            item.Id, item.CampaignId, item.TargetSubject, item.RoleCode, item.Decision, item.ReviewerSubject, item.Notes, item.DecidedAtUtc));
    }

    public async Task<GovernanceOpResult<IReadOnlyList<PrivacyConsentDto>>> ListConsentsAsync(
        Guid hospitalId, Guid? patientId, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var q = db.PrivacyConsentRecords.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId);
        if (patientId.HasValue) q = q.Where(x => x.PatientId == patientId.Value);
        var items = await q.OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => new PrivacyConsentDto(x.Id, x.TenantId, x.HospitalId, x.PatientId, x.PurposeCode, x.ConsentStatus, x.NoticeVersion, x.Notes, x.RecordedAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOpResult<IReadOnlyList<PrivacyConsentDto>>.Ok(items);
    }

    public async Task<GovernanceOpResult<PrivacyConsentDto>> RecordConsentAsync(
        Guid hospitalId, RecordPrivacyConsentInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (string.IsNullOrWhiteSpace(input.PurposeCode) || string.IsNullOrWhiteSpace(input.NoticeVersion))
            return GovernanceOpResult<PrivacyConsentDto>.Fail("PurposeCode and NoticeVersion are required.");
        if (input.ConsentStatus is not ("Granted" or "Withdrawn"))
            return GovernanceOpResult<PrivacyConsentDto>.Fail("ConsentStatus must be Granted or Withdrawn.");

        var entity = new PrivacyConsentRecord
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            PurposeCode = input.PurposeCode.Trim(),
            ConsentStatus = input.ConsentStatus,
            NoticeVersion = input.NoticeVersion.Trim(),
            Notes = input.Notes?.Trim(),
            RecordedBySubject = actorSubject,
            RecordedAtUtc = DateTimeOffset.UtcNow
        };
        db.PrivacyConsentRecords.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<PrivacyConsentDto>.Created(new PrivacyConsentDto(
            entity.Id, entity.TenantId, entity.HospitalId, entity.PatientId, entity.PurposeCode, entity.ConsentStatus, entity.NoticeVersion, entity.Notes, entity.RecordedAtUtc));
    }

    public async Task<GovernanceOpResult<IReadOnlyList<DataSubjectRequestDto>>> ListDataSubjectRequestsAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var items = await db.DataSubjectRequests.AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.RequestedAtUtc)
            .Select(x => new DataSubjectRequestDto(x.Id, x.TenantId, x.PatientId, x.RequestType, x.Status, x.Details, x.ResolutionNotes, x.RequestedAtUtc, x.ResolvedAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOpResult<IReadOnlyList<DataSubjectRequestDto>>.Ok(items);
    }

    public async Task<GovernanceOpResult<DataSubjectRequestDto>> CreateDataSubjectRequestAsync(
        CreateDataSubjectRequestInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (input.RequestType is not ("Access" or "Correction" or "Erasure" or "Grievance"))
            return GovernanceOpResult<DataSubjectRequestDto>.Fail("RequestType must be Access, Correction, Erasure, or Grievance.");
        if (string.IsNullOrWhiteSpace(input.Details))
            return GovernanceOpResult<DataSubjectRequestDto>.Fail("Request details are required.");

        var entity = new DataSubjectRequest
        {
            TenantId = tenantId,
            PatientId = input.PatientId,
            RequestType = input.RequestType,
            Status = "Pending",
            Details = input.Details.Trim(),
            RequestedBySubject = actorSubject,
            RequestedAtUtc = DateTimeOffset.UtcNow
        };
        db.DataSubjectRequests.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<DataSubjectRequestDto>.Created(new DataSubjectRequestDto(
            entity.Id, entity.TenantId, entity.PatientId, entity.RequestType, entity.Status, entity.Details, entity.ResolutionNotes, entity.RequestedAtUtc, entity.ResolvedAtUtc));
    }

    public async Task<GovernanceOpResult<DataSubjectRequestDto>> DecideDataSubjectRequestAsync(
        Guid requestId, DecideDataSubjectRequestInput input, string actorSubject, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        if (input.Status is not ("Approved" or "Rejected" or "Completed"))
            return GovernanceOpResult<DataSubjectRequestDto>.Fail("Status must be Approved, Rejected, or Completed.");
        if (string.IsNullOrWhiteSpace(input.ResolutionNotes))
            return GovernanceOpResult<DataSubjectRequestDto>.Fail("ResolutionNotes are required.");

        var entity = await db.DataSubjectRequests.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == requestId, cancellationToken);
        if (entity is null)
            return GovernanceOpResult<DataSubjectRequestDto>.Fail("Data subject request not found.", 404);

        entity.Status = input.Status;
        entity.ResolutionNotes = input.ResolutionNotes.Trim();
        entity.ResolvedBySubject = actorSubject;
        entity.ResolvedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<DataSubjectRequestDto>.Ok(new DataSubjectRequestDto(
            entity.Id, entity.TenantId, entity.PatientId, entity.RequestType, entity.Status, entity.Details, entity.ResolutionNotes, entity.RequestedAtUtc, entity.ResolvedAtUtc));
    }

    private static AccessReviewCampaignDto MapCampaign(AccessReviewCampaign c) =>
        new(c.Id, c.TenantId, c.Title, c.ScopeSummary, c.Status, c.CreatedAtUtc,
            c.Items.Select(i => new AccessReviewItemDto(i.Id, i.CampaignId, i.TargetSubject, i.RoleCode, i.Decision, i.ReviewerSubject, i.Notes, i.DecidedAtUtc)).ToList());
}
