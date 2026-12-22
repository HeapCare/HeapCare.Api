namespace HeapCare.Application.Governance;

public static class GovernancePermissions
{
    public const string EntitlementRead = "platform.entitlement.read";
    public const string EntitlementManage = "platform.entitlement.manage";
    public const string BreakGlassManage = "security.breakglass.manage";
    public const string AccessReviewManage = "security.access_review.manage";
    public const string PrivacyConsentManage = "privacy.consent.manage";
    public const string PrivacyDsrManage = "privacy.dsr.manage";
    public const string AssetWorkOrderManage = "asset.workorder.manage";
    public const string AssetCalibrationManage = "asset.calibration.manage";
    public const string FacilityInspectionManage = "facility.inspection.manage";
}

public sealed record TenantEntitlementDto(
    Guid Id,
    Guid TenantId,
    string ModuleCode,
    bool IsEnabled,
    string ActivationGateStatus,
    string? GateNotes,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertTenantEntitlementInput(
    string ModuleCode,
    bool IsEnabled,
    string ActivationGateStatus,
    string? GateNotes);

public sealed record BreakGlassSessionDto(
    Guid Id,
    Guid TenantId,
    Guid? HospitalId,
    Guid? PatientId,
    string ActorSubject,
    string Justification,
    string Status,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc,
    string? RevokeReason);

public sealed record BreakGlassRequestInput(
    Guid? HospitalId,
    Guid? PatientId,
    string Justification,
    int DurationMinutes);

public sealed record BreakGlassRevokeInput(string Reason);

public sealed record AccessReviewCampaignDto(
    Guid Id,
    Guid TenantId,
    string Title,
    string ScopeSummary,
    string Status,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<AccessReviewItemDto> Items);

public sealed record AccessReviewItemDto(
    Guid Id,
    Guid CampaignId,
    string TargetSubject,
    string RoleCode,
    string Decision,
    string? ReviewerSubject,
    string? Notes,
    DateTimeOffset? DecidedAtUtc);

public sealed record CreateAccessReviewCampaignInput(
    string Title,
    string ScopeSummary,
    IReadOnlyList<CreateAccessReviewTargetInput> Targets);

public sealed record CreateAccessReviewTargetInput(string TargetSubject, string RoleCode);

public sealed record DecideAccessReviewItemInput(string Decision, string? Notes);

public sealed record PrivacyConsentDto(
    Guid Id,
    Guid TenantId,
    Guid HospitalId,
    Guid PatientId,
    string PurposeCode,
    string ConsentStatus,
    string NoticeVersion,
    string? Notes,
    DateTimeOffset RecordedAtUtc);

public sealed record RecordPrivacyConsentInput(
    Guid PatientId,
    string PurposeCode,
    string ConsentStatus,
    string NoticeVersion,
    string? Notes);

public sealed record DataSubjectRequestDto(
    Guid Id,
    Guid TenantId,
    Guid? PatientId,
    string RequestType,
    string Status,
    string Details,
    string? ResolutionNotes,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ResolvedAtUtc);

public sealed record CreateDataSubjectRequestInput(
    Guid? PatientId,
    string RequestType,
    string Details);

public sealed record DecideDataSubjectRequestInput(
    string Status,
    string ResolutionNotes);

public sealed record AssetMaintenanceWorkOrderDto(
    Guid Id,
    Guid HospitalId,
    Guid AssetId,
    string WorkOrderType,
    string Title,
    string Status,
    DateTimeOffset ScheduledDueUtc,
    string? AssignedTo,
    DateTimeOffset? CompletedAtUtc,
    string? CompletionNotes);

public sealed record CreateAssetWorkOrderInput(
    Guid AssetId,
    string WorkOrderType,
    string Title,
    DateTimeOffset ScheduledDueUtc,
    string? AssignedTo);

public sealed record CompleteAssetWorkOrderInput(string CompletionNotes);

public sealed record AssetCalibrationCertificateDto(
    Guid Id,
    Guid HospitalId,
    Guid AssetId,
    string CertificateNumber,
    DateTimeOffset CalibratedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string VendorName,
    string Outcome);

public sealed record RecordAssetCalibrationInput(
    Guid AssetId,
    string CertificateNumber,
    DateTimeOffset CalibratedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string VendorName,
    string Outcome);

public sealed record FacilityUtilityInspectionDto(
    Guid Id,
    Guid HospitalId,
    string UtilityType,
    string AreaName,
    string Status,
    string Findings,
    DateTimeOffset InspectedAtUtc);

public sealed record RecordFacilityUtilityInspectionInput(
    string UtilityType,
    string AreaName,
    string Status,
    string Findings);

public sealed record GovernanceOpResult<T>(bool IsSuccess, T? Value, string? Error, int StatusCode)
{
    public static GovernanceOpResult<T> Ok(T value) => new(true, value, null, 200);
    public static GovernanceOpResult<T> Created(T value) => new(true, value, null, 201);
    public static GovernanceOpResult<T> Fail(string error, int statusCode = 400) => new(false, default, error, statusCode);
}

public interface IGovernanceAndSecurityService
{
    Task<GovernanceOpResult<IReadOnlyList<TenantEntitlementDto>>> ListEntitlementsAsync(CancellationToken cancellationToken);
    Task<GovernanceOpResult<TenantEntitlementDto>> UpsertEntitlementAsync(UpsertTenantEntitlementInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<IReadOnlyList<BreakGlassSessionDto>>> ListBreakGlassSessionsAsync(CancellationToken cancellationToken);
    Task<GovernanceOpResult<BreakGlassSessionDto>> StartBreakGlassAsync(BreakGlassRequestInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<BreakGlassSessionDto>> RevokeBreakGlassAsync(Guid sessionId, BreakGlassRevokeInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<IReadOnlyList<AccessReviewCampaignDto>>> ListAccessReviewCampaignsAsync(CancellationToken cancellationToken);
    Task<GovernanceOpResult<AccessReviewCampaignDto>> CreateAccessReviewCampaignAsync(CreateAccessReviewCampaignInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<AccessReviewItemDto>> DecideAccessReviewItemAsync(Guid campaignId, Guid itemId, DecideAccessReviewItemInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<IReadOnlyList<PrivacyConsentDto>>> ListConsentsAsync(Guid hospitalId, Guid? patientId, CancellationToken cancellationToken);
    Task<GovernanceOpResult<PrivacyConsentDto>> RecordConsentAsync(Guid hospitalId, RecordPrivacyConsentInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<IReadOnlyList<DataSubjectRequestDto>>> ListDataSubjectRequestsAsync(CancellationToken cancellationToken);
    Task<GovernanceOpResult<DataSubjectRequestDto>> CreateDataSubjectRequestAsync(CreateDataSubjectRequestInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<DataSubjectRequestDto>> DecideDataSubjectRequestAsync(Guid requestId, DecideDataSubjectRequestInput input, string actorSubject, CancellationToken cancellationToken);
}

public interface IFacilityOpsService
{
    Task<GovernanceOpResult<IReadOnlyList<AssetMaintenanceWorkOrderDto>>> ListWorkOrdersAsync(Guid hospitalId, CancellationToken cancellationToken);
    Task<GovernanceOpResult<AssetMaintenanceWorkOrderDto>> CreateWorkOrderAsync(Guid hospitalId, CreateAssetWorkOrderInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<AssetMaintenanceWorkOrderDto>> CompleteWorkOrderAsync(Guid hospitalId, Guid workOrderId, CompleteAssetWorkOrderInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<IReadOnlyList<AssetCalibrationCertificateDto>>> ListCalibrationsAsync(Guid hospitalId, Guid? assetId, CancellationToken cancellationToken);
    Task<GovernanceOpResult<AssetCalibrationCertificateDto>> RecordCalibrationAsync(Guid hospitalId, RecordAssetCalibrationInput input, string actorSubject, CancellationToken cancellationToken);
    Task<GovernanceOpResult<IReadOnlyList<FacilityUtilityInspectionDto>>> ListUtilityInspectionsAsync(Guid hospitalId, CancellationToken cancellationToken);
    Task<GovernanceOpResult<FacilityUtilityInspectionDto>> RecordUtilityInspectionAsync(Guid hospitalId, RecordFacilityUtilityInspectionInput input, string actorSubject, CancellationToken cancellationToken);
}
