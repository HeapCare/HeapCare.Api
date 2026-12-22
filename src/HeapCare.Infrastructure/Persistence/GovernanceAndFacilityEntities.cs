namespace HeapCare.Infrastructure.Persistence;

public sealed class TenantEntitlement : TenantOwnedEntity
{
    public string ModuleCode { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public string ActivationGateStatus { get; set; } = "Gated";
    public string? GateNotes { get; set; }
    public string UpdatedBySubject { get; set; } = string.Empty;
}

public sealed class BreakGlassAccessSession : TenantOwnedEntity
{
    public Guid? HospitalId { get; set; }
    public Guid? PatientId { get; set; }
    public string ActorSubject { get; set; } = string.Empty;
    public string Justification { get; set; } = string.Empty;
    public string Status { get; set; } = "Active";
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public string? RevokedBySubject { get; set; }
    public string? RevokeReason { get; set; }
}

public sealed class AccessReviewCampaign : TenantOwnedEntity
{
    public string Title { get; set; } = string.Empty;
    public string ScopeSummary { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public string CreatedBySubject { get; set; } = string.Empty;
    public ICollection<AccessReviewItem> Items { get; set; } = [];
}

public sealed class AccessReviewItem : TenantOwnedEntity
{
    public Guid CampaignId { get; set; }
    public string TargetSubject { get; set; } = string.Empty;
    public string RoleCode { get; set; } = string.Empty;
    public string Decision { get; set; } = "Pending";
    public string? ReviewerSubject { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset? DecidedAtUtc { get; set; }
}

public sealed class PrivacyConsentRecord : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string PurposeCode { get; set; } = string.Empty;
    public string ConsentStatus { get; set; } = "Granted";
    public string NoticeVersion { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string RecordedBySubject { get; set; } = string.Empty;
    public DateTimeOffset RecordedAtUtc { get; set; }
}

public sealed class DataSubjectRequest : TenantOwnedEntity
{
    public Guid? PatientId { get; set; }
    public string RequestType { get; set; } = "Access";
    public string Status { get; set; } = "Pending";
    public string Details { get; set; } = string.Empty;
    public string? ResolutionNotes { get; set; }
    public string RequestedBySubject { get; set; } = string.Empty;
    public DateTimeOffset RequestedAtUtc { get; set; }
    public string? ResolvedBySubject { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
}

public sealed class AssetMaintenanceWorkOrder : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AssetId { get; set; }
    public string WorkOrderType { get; set; } = "Preventive";
    public string Title { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public DateTimeOffset ScheduledDueUtc { get; set; }
    public string? AssignedTo { get; set; }
    public string CreatedBySubject { get; set; } = string.Empty;
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public string? CompletionNotes { get; set; }
}

public sealed class AssetCalibrationCertificate : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AssetId { get; set; }
    public string CertificateNumber { get; set; } = string.Empty;
    public DateTimeOffset CalibratedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public string VendorName { get; set; } = string.Empty;
    public string Outcome { get; set; } = "Pass";
    public string RecordedBySubject { get; set; } = string.Empty;
}

public sealed class FacilityUtilityInspection : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string UtilityType { get; set; } = string.Empty;
    public string AreaName { get; set; } = string.Empty;
    public string Status { get; set; } = "Pass";
    public string Findings { get; set; } = string.Empty;
    public string InspectedBySubject { get; set; } = string.Empty;
    public DateTimeOffset InspectedAtUtc { get; set; }
}
