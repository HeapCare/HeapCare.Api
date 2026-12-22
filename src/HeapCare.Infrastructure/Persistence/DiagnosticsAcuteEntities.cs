namespace HeapCare.Infrastructure.Persistence;

public sealed class LabOrder : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string TestCode { get; set; } = string.Empty;
    public string TestName { get; set; } = string.Empty;
    public string Priority { get; set; } = "Routine";
    public string Status { get; set; } = "Ordered";
    public string? SpecimenBarcode { get; set; }
    public string? ResultSummary { get; set; }
    public string? AbnormalFlag { get; set; }
    public string OrderedBySubject { get; set; } = string.Empty;
    public string? VerifiedBySubject { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
}

public sealed class ImagingOrder : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string Modality { get; set; } = string.Empty;
    public string StudyDescription { get; set; } = string.Empty;
    public string Status { get; set; } = "Ordered";
    public string? DicomStudyUid { get; set; }
    public string? ReportImpression { get; set; }
    public string OrderedBySubject { get; set; } = string.Empty;
    public string? VerifiedBySubject { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
}

public sealed class BloodBankUnit : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string UnitNumber { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public string AboGroup { get; set; } = string.Empty;
    public string RhFactor { get; set; } = string.Empty;
    public string Status { get; set; } = "Available";
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public Guid? CrossmatchedPatientId { get; set; }
    public Guid? IssuedPatientId { get; set; }
    public string? ReactionNotes { get; set; }
    public string RegisteredBySubject { get; set; } = string.Empty;
}

public sealed class EmergencyVisit : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string TriageAcuity { get; set; } = string.Empty;
    public string ChiefComplaint { get; set; } = string.Empty;
    public string? AssignedBay { get; set; }
    public string Status { get; set; } = "Active";
    public string? Disposition { get; set; }
    public DateTimeOffset ArrivedAtUtc { get; set; }
    public string TriagedBySubject { get; set; } = string.Empty;
}

public sealed class OtBooking : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string TheatreRoom { get; set; } = string.Empty;
    public string ProcedureName { get; set; } = string.Empty;
    public string Status { get; set; } = "Scheduled";
    public bool WhoChecklistCompleted { get; set; }
    public string? ChecklistNotes { get; set; }
    public DateTimeOffset ScheduledStartUtc { get; set; }
    public string? IntraOpNotes { get; set; }
    public string BookedBySubject { get; set; } = string.Empty;
}

public sealed class IcuStay : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string BedCode { get; set; } = string.Empty;
    public string UnitType { get; set; } = "ICU";
    public string Status { get; set; } = "Active";
    public string? VentilatorMode { get; set; }
    public decimal? Fio2Percent { get; set; }
    public int? ApacheOrSofaScore { get; set; }
    public string? LatestNotes { get; set; }
    public DateTimeOffset AdmittedAtUtc { get; set; }
    public string AdmittedBySubject { get; set; } = string.Empty;
}

public sealed class SpecialtySession : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string SpecialtyType { get; set; } = string.Empty;
    public string SessionSummary { get; set; } = string.Empty;
    public string Status { get; set; } = "Completed";
    public DateTimeOffset PerformedAtUtc { get; set; }
    public string PerformedBySubject { get; set; } = string.Empty;
}
