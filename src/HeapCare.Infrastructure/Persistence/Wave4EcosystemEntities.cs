namespace HeapCare.Infrastructure.Persistence;

public sealed class MpiMergeRequest : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid SourcePatientId { get; set; }
    public Guid TargetPatientId { get; set; }
    public string Status { get; set; } = "PendingReview";
    public string Reason { get; set; } = string.Empty;
    public string RequestedBySubject { get; set; } = string.Empty;
    public string? ReviewedBySubject { get; set; }
    public string? ReviewNotes { get; set; }
}

public sealed class AppointmentWaitlistEntry : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public Guid DepartmentId { get; set; }
    public DateOnly PreferredDate { get; set; }
    public string Priority { get; set; } = "Routine";
    public string Status { get; set; } = "Waiting";
    public string CreatedBySubject { get; set; } = string.Empty;
}

public sealed class PatientCommunicationLog : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string PurposeCode { get; set; } = string.Empty;
    public bool ConsentVerified { get; set; }
    public string Status { get; set; } = "Queued";
    public DateTimeOffset LoggedAtUtc { get; set; }
    public string LoggedBySubject { get; set; } = string.Empty;
}

public sealed class TelemedicineSession : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string ClinicianSubject { get; set; } = string.Empty;
    public DateTimeOffset ScheduledAtUtc { get; set; }
    public bool ConsentVerified { get; set; }
    public string Status { get; set; } = "Scheduled";
    public string CreatedBySubject { get; set; } = string.Empty;
}

public sealed class InteroperabilityExchangeMessage : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string Standard { get; set; } = string.Empty;
    public string Direction { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
    public string ExternalRef { get; set; } = string.Empty;
    public string Status { get; set; } = "Queued";
    public string CreatedBySubject { get; set; } = string.Empty;
}

public sealed class HrRosterEntry : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string StaffSubject { get; set; } = string.Empty;
    public string ShiftCode { get; set; } = string.Empty;
    public DateOnly ShiftDate { get; set; }
    public string Status { get; set; } = "Scheduled";
    public string CreatedBySubject { get; set; } = string.Empty;
}

public sealed class PatientPortalLinkRequest : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string Status { get; set; } = "PendingApproval";
    public string RequestedBySubject { get; set; } = string.Empty;
}

public sealed class AiAssistSuggestion : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string Category { get; set; } = string.Empty;
    public string SuggestionText { get; set; } = string.Empty;
    public string HumanReviewStatus { get; set; } = "PendingReview";
    public string? ReviewedBySubject { get; set; }
    public string? ReviewNotes { get; set; }
    public string CreatedBySubject { get; set; } = string.Empty;
}

public sealed class IotDeviceReading : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid? PatientId { get; set; }
    public string DeviceCode { get; set; } = string.Empty;
    public string MetricType { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public string Unit { get; set; } = string.Empty;
    public string ReviewStatus { get; set; } = "PendingHumanReview";
    public string RecordedBySubject { get; set; } = string.Empty;
}
