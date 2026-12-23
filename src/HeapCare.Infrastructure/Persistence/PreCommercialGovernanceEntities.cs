using HeapCare.Application.Governance;

namespace HeapCare.Infrastructure.Persistence;

public sealed class GovernanceApprovalRecord : TenantOwnedEntity
{
    public string ApprovalId { get; set; } = string.Empty;
    public string ModuleCode { get; set; } = string.Empty;
    public string Scope { get; set; } = GovernanceScopes.Tenant;
    public Guid? HospitalId { get; set; }
    public string Category { get; set; } = GovernanceCategories.ClinicalGovernance;
    public string RequiredEvidence { get; set; } = string.Empty;
    public string? ApproverIdentity { get; set; }
    public string? ApproverAuthority { get; set; }
    public string DecisionStatus { get; set; } = GovernanceApprovalStatuses.PreparationRequired;
    public string? ReferenceLocation { get; set; }
    public DateTimeOffset? EffectiveAtUtc { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public DateTimeOffset? ReviewAtUtc { get; set; }
}

public sealed class GovernanceApprovalAuditEntry : TenantOwnedEntity
{
    public Guid ApprovalRecordId { get; set; }
    public string ApprovalId { get; set; } = string.Empty;
    public string PreviousStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class TerminologyReleaseLicense : TenantOwnedEntity
{
    public string TerminologySystem { get; set; } = string.Empty;
    public string ReleaseVersion { get; set; } = string.Empty;
    public string SourceProvenance { get; set; } = string.Empty;
    public string LicenseStatus { get; set; } = GovernanceApprovalStatuses.AwaitingEvidence;
    public string? DeploymentSublicenseRef { get; set; }
    public bool ContentImportAllowed { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public string UpdatedBySubject { get; set; } = string.Empty;
}

public sealed class HospitalIpdPolicy : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public bool AllowAdmissionBeforeBed { get; set; } = true;
    public bool RequireBlockedBedOverrideReason { get; set; } = true;
    public bool AllowCrossHospitalTransfer { get; set; }
    public bool PolicyApproved { get; set; }
    public string? ApprovedBySubject { get; set; }
    public string PolicyVersion { get; set; } = "1.0-draft";
}

public sealed class PrivacyNoticeTemplate : TenantOwnedEntity
{
    public string NoticeCode { get; set; } = string.Empty;
    public string PurposeCode { get; set; } = string.Empty;
    public string NoticeVersion { get; set; } = "1.0-draft";
    public string Title { get; set; } = string.Empty;
    public string BodyMarkdown { get; set; } = string.Empty;
    public bool IsDraftOnly { get; set; } = true;
    public bool IsApprovedByDataFiduciary { get; set; }
    public string? ApprovedBySubject { get; set; }
}

public sealed class RetentionPolicyRule : TenantOwnedEntity
{
    public string RecordClass { get; set; } = string.Empty;
    public string LegalOrContractualSource { get; set; } = string.Empty;
    public int RetentionDays { get; set; }
    public string TriggerEvent { get; set; } = string.Empty;
    public string PolicyOwner { get; set; } = string.Empty;
    public string PolicyVersion { get; set; } = "1.0-draft";
    public DateTimeOffset EffectiveAtUtc { get; set; }
    public DateTimeOffset? ReviewAtUtc { get; set; }
    public bool IsApproved { get; set; }
}

public sealed class RetentionDisposalRequest : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string RecordClass { get; set; } = string.Empty;
    public Guid TargetRecordId { get; set; }
    public string Status { get; set; } = "PendingApproval";
    public bool BlockedByLegalHold { get; set; }
    public string? Reason { get; set; }
    public string RequestedBySubject { get; set; } = string.Empty;
    public string? ApprovedBySubject { get; set; }
    public DateTimeOffset RequestedAtUtc { get; set; }
    public DateTimeOffset? DecidedAtUtc { get; set; }
}

public sealed class HospitalTaxProfile : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string? LegalEntityName { get; set; }
    public string? Gstin { get; set; }
    public string FinancialYearCode { get; set; } = "2026-27";
    public string InvoicePrefix { get; set; } = "DEMO";
    public string? PlaceOfSupplyCode { get; set; }
    public string? HsnSacSummary { get; set; }
    public string? TaxComponentsSummary { get; set; }
    public bool IsActive { get; set; }
    public string? ApprovedBySubject { get; set; }
}

public sealed class KeyCustodyAuditEvent : TenantOwnedEntity
{
    public string EventType { get; set; } = string.Empty;
    public string KeyId { get; set; } = string.Empty;
    public string KeyVersion { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
    public string? SecondApproverSubject { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}
