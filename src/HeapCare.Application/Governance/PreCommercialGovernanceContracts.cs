namespace HeapCare.Application.Governance;

public static class GovernanceApprovalStatuses
{
    public const string PreparationRequired = "PreparationRequired";
    public const string AwaitingEvidence = "AwaitingEvidence";
    public const string AwaitingApproval = "AwaitingApproval";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Expired = "Expired";
    public const string Blocked = "Blocked";

    public static bool IsValid(string value) =>
        value is PreparationRequired or AwaitingEvidence or AwaitingApproval
            or Approved or Rejected or Expired or Blocked;
}

public static class GovernanceScopes
{
    public const string Platform = "Platform";
    public const string Tenant = "Tenant";
    public const string Hospital = "Hospital";

    public static bool IsValid(string value) => value is Platform or Tenant or Hospital;
}

public static class GovernanceCategories
{
    public const string Terminology = "Terminology";
    public const string ClinicalGovernance = "ClinicalGovernance";
    public const string Privacy = "Privacy";
    public const string Retention = "Retention";
    public const string Security = "Security";
    public const string Kms = "Kms";
    public const string Financial = "Financial";
    public const string DisasterRecovery = "DisasterRecovery";
    public const string Usability = "Usability";
    public const string Activation = "Activation";

    public static bool IsValid(string value) =>
        value is Terminology or ClinicalGovernance or Privacy or Retention
            or Security or Kms or Financial or DisasterRecovery or Usability or Activation;
}

public sealed record GovernanceApprovalRecordDto(
    Guid Id,
    string ApprovalId,
    string ModuleCode,
    string Scope,
    Guid? HospitalId,
    string Category,
    string RequiredEvidence,
    string? ApproverIdentity,
    string? ApproverAuthority,
    string DecisionStatus,
    string? ReferenceLocation,
    DateTimeOffset? EffectiveAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? ReviewAtUtc,
    bool IsCurrentlyValid,
    string? FailureReason,
    DateTimeOffset UpdatedAtUtc);

public sealed record GovernanceApprovalAuditDto(
    Guid Id,
    Guid ApprovalRecordId,
    string ApprovalId,
    string PreviousStatus,
    string NewStatus,
    string ActorSubject,
    string Notes,
    DateTimeOffset OccurredAtUtc);

public sealed record UpsertGovernanceApprovalInput(
    string ApprovalId,
    string ModuleCode,
    string Scope,
    Guid? HospitalId,
    string Category,
    string RequiredEvidence,
    string? ApproverIdentity,
    string? ApproverAuthority,
    string DecisionStatus,
    string? ReferenceLocation,
    DateTimeOffset? EffectiveAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? ReviewAtUtc,
    string? AuditNotes);

public sealed record TerminologyReleaseLicenseDto(
    Guid Id,
    string TerminologySystem,
    string ReleaseVersion,
    string SourceProvenance,
    string LicenseStatus,
    string? DeploymentSublicenseRef,
    bool ContentImportAllowed,
    DateTimeOffset? ExpiresAtUtc,
    string UpdatedBySubject,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertTerminologyLicenseInput(
    string TerminologySystem,
    string ReleaseVersion,
    string SourceProvenance,
    string LicenseStatus,
    string? DeploymentSublicenseRef,
    bool RequestContentImport,
    DateTimeOffset? ExpiresAtUtc);

public sealed record HospitalIpdPolicyDto(
    Guid Id,
    Guid HospitalId,
    bool AllowAdmissionBeforeBed,
    bool RequireBlockedBedOverrideReason,
    bool AllowCrossHospitalTransfer,
    bool PolicyApproved,
    string? ApprovedBySubject,
    string PolicyVersion,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertHospitalIpdPolicyInput(
    bool AllowAdmissionBeforeBed,
    bool RequireBlockedBedOverrideReason,
    bool AllowCrossHospitalTransfer,
    bool PolicyApproved,
    string PolicyVersion);

public sealed record PrivacyNoticeTemplateDto(
    Guid Id,
    string NoticeCode,
    string PurposeCode,
    string Version,
    string Title,
    string BodyMarkdown,
    bool IsDraftOnly,
    bool IsApprovedByDataFiduciary,
    string? ApprovedBySubject,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertPrivacyNoticeTemplateInput(
    string NoticeCode,
    string PurposeCode,
    string Version,
    string Title,
    string BodyMarkdown,
    bool IsApprovedByDataFiduciary);

public sealed record RetentionPolicyRuleDto(
    Guid Id,
    string RecordClass,
    string LegalOrContractualSource,
    int RetentionDays,
    string TriggerEvent,
    string PolicyOwner,
    string PolicyVersion,
    DateTimeOffset EffectiveAtUtc,
    DateTimeOffset? ReviewAtUtc,
    bool IsApproved,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertRetentionPolicyRuleInput(
    string RecordClass,
    string LegalOrContractualSource,
    int RetentionDays,
    string TriggerEvent,
    string PolicyOwner,
    string PolicyVersion,
    DateTimeOffset EffectiveAtUtc,
    DateTimeOffset? ReviewAtUtc,
    bool IsApproved);

public sealed record RetentionDryRunItemDto(
    string RecordClass,
    int EligibleCount,
    int HeldByLegalHoldCount,
    DateTimeOffset EvaluatedAtUtc,
    string Summary);

public sealed record RetentionDisposalRequestDto(
    Guid Id,
    Guid HospitalId,
    string RecordClass,
    Guid TargetRecordId,
    string Status,
    bool BlockedByLegalHold,
    string? Reason,
    string RequestedBySubject,
    string? ApprovedBySubject,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? DecidedAtUtc);

public sealed record CreateRetentionDisposalInput(
    string RecordClass,
    Guid TargetRecordId,
    string Reason);

public sealed record DecideRetentionDisposalInput(
    bool Approve,
    string DecisionNotes);

public sealed record HospitalTaxProfileDto(
    Guid Id,
    Guid HospitalId,
    string? LegalEntityName,
    string? Gstin,
    string FinancialYearCode,
    string InvoicePrefix,
    string? PlaceOfSupplyCode,
    string? HsnSacSummary,
    string? TaxComponentsSummary,
    bool IsActive,
    string InvoiceWatermark,
    string? ApprovedBySubject,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertHospitalTaxProfileInput(
    string? LegalEntityName,
    string? Gstin,
    string FinancialYearCode,
    string InvoicePrefix,
    string? PlaceOfSupplyCode,
    string? HsnSacSummary,
    string? TaxComponentsSummary,
    bool ActivateStatutoryInvoicing);

public sealed record KeyEnvelopeMetadataDto(
    string ProviderName,
    string KeyEncryptionKeyId,
    string KeyVersion,
    bool IsLocalDevelopmentOnly,
    string CustodyStatus);

public sealed record KeyCustodyAuditEventDto(
    Guid Id,
    string EventType,
    string KeyId,
    string KeyVersion,
    string ActorSubject,
    string? SecondApproverSubject,
    string Notes,
    DateTimeOffset OccurredAtUtc);

public sealed record RecordKeyCustodyEventInput(
    string EventType,
    string KeyId,
    string KeyVersion,
    string? SecondApproverSubject,
    string Notes);

public sealed record GovernanceOperationResult<T>(
    int StatusCode,
    T? Value,
    string? ErrorCode = null,
    string? ErrorMessage = null)
{
    public static GovernanceOperationResult<T> Ok(T value) => new(200, value);
    public static GovernanceOperationResult<T> Created(T value) => new(201, value);
    public static GovernanceOperationResult<T> BadRequest(string code, string message) => new(400, default, code, message);
    public static GovernanceOperationResult<T> Forbidden(string code, string message) => new(403, default, code, message);
    public static GovernanceOperationResult<T> NotFound(string code, string message) => new(404, default, code, message);
    public static GovernanceOperationResult<T> Conflict(string code, string message) => new(409, default, code, message);
}

public interface IKeyManagementService
{
    KeyEnvelopeMetadataDto GetActiveEnvelopeMetadata();
    Task<GovernanceOperationResult<KeyCustodyAuditEventDto>> RecordKeyEventAsync(
        RecordKeyCustodyEventInput input,
        string actorSubject,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<IReadOnlyList<KeyCustodyAuditEventDto>>> ListKeyEventsAsync(
        CancellationToken cancellationToken);
}

public interface IPreCommercialGovernanceService
{
    Task<GovernanceOperationResult<IReadOnlyList<GovernanceApprovalRecordDto>>> ListApprovalsAsync(
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<GovernanceApprovalRecordDto>> UpsertApprovalAsync(
        UpsertGovernanceApprovalInput input,
        string actorSubject,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<IReadOnlyList<GovernanceApprovalAuditDto>>> ListApprovalAuditsAsync(
        string approvalId,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<GovernanceApprovalRecordDto>> ValidateApprovalActiveAsync(
        string approvalId,
        string expectedScope,
        Guid? expectedHospitalId,
        CancellationToken cancellationToken);

    Task<GovernanceOperationResult<IReadOnlyList<TerminologyReleaseLicenseDto>>> ListTerminologyLicensesAsync(
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<TerminologyReleaseLicenseDto>> UpsertTerminologyLicenseAsync(
        UpsertTerminologyLicenseInput input,
        string actorSubject,
        CancellationToken cancellationToken);

    Task<GovernanceOperationResult<HospitalIpdPolicyDto>> GetHospitalIpdPolicyAsync(
        Guid hospitalId,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<HospitalIpdPolicyDto>> UpsertHospitalIpdPolicyAsync(
        Guid hospitalId,
        UpsertHospitalIpdPolicyInput input,
        string actorSubject,
        CancellationToken cancellationToken);

    Task<GovernanceOperationResult<IReadOnlyList<PrivacyNoticeTemplateDto>>> ListPrivacyNoticesAsync(
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<PrivacyNoticeTemplateDto>> UpsertPrivacyNoticeAsync(
        UpsertPrivacyNoticeTemplateInput input,
        string actorSubject,
        CancellationToken cancellationToken);

    Task<GovernanceOperationResult<IReadOnlyList<RetentionPolicyRuleDto>>> ListRetentionRulesAsync(
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<RetentionPolicyRuleDto>> UpsertRetentionRuleAsync(
        UpsertRetentionPolicyRuleInput input,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<IReadOnlyList<RetentionDryRunItemDto>>> RunRetentionDryRunAsync(
        Guid hospitalId,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<RetentionDisposalRequestDto>> RequestRetentionDisposalAsync(
        Guid hospitalId,
        CreateRetentionDisposalInput input,
        string actorSubject,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<RetentionDisposalRequestDto>> DecideRetentionDisposalAsync(
        Guid hospitalId,
        Guid requestId,
        DecideRetentionDisposalInput input,
        string actorSubject,
        CancellationToken cancellationToken);

    Task<GovernanceOperationResult<HospitalTaxProfileDto>> GetHospitalTaxProfileAsync(
        Guid hospitalId,
        CancellationToken cancellationToken);
    Task<GovernanceOperationResult<HospitalTaxProfileDto>> UpsertHospitalTaxProfileAsync(
        Guid hospitalId,
        UpsertHospitalTaxProfileInput input,
        string actorSubject,
        CancellationToken cancellationToken);
}
