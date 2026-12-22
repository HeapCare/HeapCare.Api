using HeapCare.Application.Inpatient;

namespace HeapCare.Infrastructure.Persistence;

public static class InpatientAdmissionStatuses
{
    public const string Active = "Active";
    public const string Cancelled = "Cancelled";
    public const string Discharged = "Discharged";
}

public sealed class InpatientAdmission : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? SourceAdmissionRequestId { get; set; }
    public string Status { get; set; } = InpatientAdmissionStatuses.Active;
    public DateTimeOffset AdmittedAtUtc { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledByIssuer { get; set; }
    public string? CancelledBySubject { get; set; }
    public string? CancellationReason { get; set; }
    public DateTimeOffset? DischargedAtUtc { get; set; }
    public string? DischargedByIssuer { get; set; }
    public string? DischargedBySubject { get; set; }
    public string? DischargeDisposition { get; set; }
    public string? DischargeSummary { get; set; }
    public string? BillingSettlementStatus { get; set; }
    public DateTimeOffset? ClinicalDischargeClearedAtUtc { get; set; }

    public ICollection<InpatientBedPlacement> BedPlacements { get; set; } = [];
}

public sealed class InpatientBedPlacement : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid WardId { get; set; }
    public Guid RoomId { get; set; }
    public Guid BedId { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? EndedAtUtc { get; set; }
    public string? EndReason { get; set; }
}


public static class InpatientAdmissionRequestStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}

public static class InpatientAdmissionRequestAuditEvents
{
    public const string Submitted = "RequestSubmitted";
    public const string Approved = "RequestApproved";
    public const string Rejected = "RequestRejected";
    public const string Cancelled = "RequestCancelled";
    public const string AdmissionCreated = "AdmissionCreated";
}

/// <summary>
/// A doctor's admission recommendation linked to the signed source OPD encounter.
/// This is a workflow request only; it is not an inpatient episode or bed placement.
/// </summary>
public sealed class InpatientAdmissionRequest : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid SourceDepartmentId { get; set; }
    public Guid? RequestedDepartmentId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = InpatientAdmissionRequestStatuses.Pending;
    public string RequestedByIssuer { get; set; } = string.Empty;
    public string RequestedBySubject { get; set; } = string.Empty;
    public DateTimeOffset RequestedAtUtc { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedByIssuer { get; set; }
    public string? ApprovedBySubject { get; set; }
    public string? ApprovalReason { get; set; }
    public DateTimeOffset? RejectedAtUtc { get; set; }
    public string? RejectedByIssuer { get; set; }
    public string? RejectedBySubject { get; set; }
    public string? RejectionReason { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledByIssuer { get; set; }
    public string? CancelledBySubject { get; set; }
    public string? CancellationReason { get; set; }
}

/// <summary>
/// Append-only domain evidence for request, decision and admission-creation events.
/// The separate HTTP audit event remains metadata-only.
/// </summary>
public sealed class InpatientAdmissionRequestAudit : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public Guid PatientId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid? AdmissionId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string ActorIssuer { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class InpatientBedReservation : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid WardId { get; set; }
    public Guid RoomId { get; set; }
    public Guid BedId { get; set; }
    public Guid? PatientId { get; set; }
    public Guid? AdmissionId { get; set; }
    public string Status { get; set; } = InpatientBedReservationStatuses.Active;
    public DateTimeOffset ReservedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? ReleasedAtUtc { get; set; }
    public DateTimeOffset? FulfilledAtUtc { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? ReleaseReason { get; set; }
    public string ReservedByIssuer { get; set; } = string.Empty;
    public string ReservedBySubject { get; set; } = string.Empty;
    public string? ReleasedByIssuer { get; set; }
    public string? ReleasedBySubject { get; set; }
}

public sealed class InpatientBedLifecycleAudit : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid WardId { get; set; }
    public Guid RoomId { get; set; }
    public Guid BedId { get; set; }
    public Guid? AdmissionId { get; set; }
    public Guid? ReservationId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string PreviousStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public bool IsBlockedOverride { get; set; }
    public string ActorIssuer { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}
