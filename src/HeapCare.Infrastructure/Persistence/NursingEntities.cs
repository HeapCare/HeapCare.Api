using HeapCare.Application.Nursing;

namespace HeapCare.Infrastructure.Persistence;

public sealed class NursingAssessment : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string AssessmentType { get; set; } = NursingAssessmentTypes.Initial;
    public string ShiftName { get; set; } = NursingShiftNames.Morning;
    public int FallRiskScore { get; set; }
    public string FallRiskLevel { get; set; } = NursingFallRiskLevels.Low;
    public int PainScore { get; set; }
    public string AcuityLevel { get; set; } = NursingAcuityLevels.Routine;
    public string? ConsciousnessLevel { get; set; }
    public string SummaryNotes { get; set; } = string.Empty;
    public bool IsolationRequired { get; set; }
    public string? IsolationType { get; set; }
    public DateTimeOffset AssessedAtUtc { get; set; }
    public string AssessedByIssuer { get; set; } = string.Empty;
    public string AssessedBySubject { get; set; } = string.Empty;
}

public sealed class NursingCarePlan : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string CareGoal { get; set; } = string.Empty;
    public string InterventionsSummary { get; set; } = string.Empty;
    public string Status { get; set; } = NursingCarePlanStatuses.Active;
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? ClosedAtUtc { get; set; }
    public string CreatedByIssuer { get; set; } = string.Empty;
    public string CreatedBySubject { get; set; } = string.Empty;

    public ICollection<NursingTask> Tasks { get; set; } = [];
}

public sealed class NursingTask : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? CarePlanId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = NursingTaskCategories.Vitals;
    public string Priority { get; set; } = NursingTaskPriorities.Routine;
    public DateTimeOffset DueWindowStartUtc { get; set; }
    public DateTimeOffset DueWindowEndUtc { get; set; }
    public string Status { get; set; } = NursingTaskStatuses.Open;
    public string? AssignedNurseSubject { get; set; }
    public string? CompletionNote { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public string? CompletedByIssuer { get; set; }
    public string? CompletedBySubject { get; set; }
    public string? EscalationReason { get; set; }
    public DateTimeOffset? EscalatedAtUtc { get; set; }
    public string? EscalatedByIssuer { get; set; }
    public string? EscalatedBySubject { get; set; }
    public string CreatedByIssuer { get; set; } = string.Empty;
    public string CreatedBySubject { get; set; } = string.Empty;
}

public sealed class NursingObservationFlowsheet : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? DepartmentId { get; set; }
    public DateTimeOffset ObservedAtUtc { get; set; }
    public decimal? TemperatureCelsius { get; set; }
    public int? SystolicBpMmHg { get; set; }
    public int? DiastolicBpMmHg { get; set; }
    public int? HeartRateBpm { get; set; }
    public int? RespiratoryRatePerMin { get; set; }
    public int? SpO2Percent { get; set; }
    public int? PainScore { get; set; }
    public int? FluidIntakeMl { get; set; }
    public int? FluidOutputMl { get; set; }
    public string? ShiftNotes { get; set; }
    public bool EscalatedToClinician { get; set; }
    public string? EscalationReason { get; set; }
    public DateTimeOffset? EscalatedAtUtc { get; set; }
    public string RecordedByIssuer { get; set; } = string.Empty;
    public string RecordedBySubject { get; set; } = string.Empty;
}

public sealed class NursingShiftHandover : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string FromShift { get; set; } = NursingShiftNames.Morning;
    public string ToShift { get; set; } = NursingShiftNames.Afternoon;
    public string Situation { get; set; } = string.Empty;
    public string Background { get; set; } = string.Empty;
    public string Assessment { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public string Status { get; set; } = NursingHandoverStatuses.PendingAck;
    public DateTimeOffset HandedOverAtUtc { get; set; }
    public string OutgoingByIssuer { get; set; } = string.Empty;
    public string OutgoingBySubject { get; set; } = string.Empty;
    public DateTimeOffset? AcknowledgedAtUtc { get; set; }
    public string? AcknowledgedByIssuer { get; set; }
    public string? AcknowledgedBySubject { get; set; }
    public string? AcknowledgementNote { get; set; }
}

public sealed class MedicationAdministrationRecord : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? SourcePrescriptionId { get; set; }
    public Guid? SourcePrescriptionItemId { get; set; }
    public string OrderReference { get; set; } = string.Empty;
    public string MedicationName { get; set; } = string.Empty;
    public string Dose { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public string ScheduleSlotKey { get; set; } = string.Empty;
    public DateTimeOffset ScheduledForUtc { get; set; }
    public string AdministrationStatus { get; set; } = NursingMarStatuses.Given;
    public bool IsPrn { get; set; }
    public bool IsHighAlert { get; set; }
    public bool IdentityConfirmed { get; set; }
    public string? ExceptionReason { get; set; }
    public string? WitnessNote { get; set; }
    public string? ClinicalObservationNote { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public string AdministeredByIssuer { get; set; } = string.Empty;
    public string AdministeredBySubject { get; set; } = string.Empty;
}
