using HeapCare.Application.Clinical;

namespace HeapCare.Infrastructure.Persistence;

public sealed class PatientAllergy : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string Allergen { get; set; } = string.Empty;
    public string Category { get; set; } = PatientAllergyCategories.Medication;
    public string Reaction { get; set; } = string.Empty;
    public string Severity { get; set; } = PatientAllergySeverities.Moderate;
    public string Criticality { get; set; } = PatientAllergyCriticalities.Low;
    public string VerificationStatus { get; set; } = PatientAllergyVerificationStatuses.Unconfirmed;
    public string ClinicalStatus { get; set; } = PatientAllergyClinicalStatuses.Active;
    public DateTimeOffset? OnsetAtUtc { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public string RecordedByIssuer { get; set; } = string.Empty;
    public string RecordedBySubject { get; set; } = string.Empty;
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public string? VerifiedByIssuer { get; set; }
    public string? VerifiedBySubject { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public string? StatusTransitionReason { get; set; }
}

public sealed class PatientProblem : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? SourceOpdEncounterId { get; set; }
    public Guid? SourceAdmissionId { get; set; }
    public string ProblemDescription { get; set; } = string.Empty;
    public string ClinicalStatus { get; set; } = PatientProblemClinicalStatuses.Active;
    public string VerificationStatus { get; set; } = PatientProblemVerificationStatuses.Provisional;
    public string TerminologyGovernanceStatus { get; set; } = TerminologyGovernanceStatuses.PendingTerminologyApproval;
    public string? TerminologyGovernanceNote { get; set; }
    public DateOnly? OnsetDate { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public string RecordedByIssuer { get; set; } = string.Empty;
    public string RecordedBySubject { get; set; } = string.Empty;
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public string? VerifiedByIssuer { get; set; }
    public string? VerifiedBySubject { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public string? StatusTransitionReason { get; set; }
}

public sealed class PatientMedicationHistory : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? SourceOpdPrescriptionId { get; set; }
    public string SourceKind { get; set; } = MedicationHistorySourceKinds.HomeMedication;
    public string MedicationName { get; set; } = string.Empty;
    public string? Dosage { get; set; }
    public string? Route { get; set; }
    public string? Frequency { get; set; }
    public string? Instructions { get; set; }
    public string ReconciliationStatus { get; set; } = MedicationReconciliationStatuses.Active;
    public string? ReconciliationNote { get; set; }
    public DateOnly? StartedOn { get; set; }
    public DateOnly? StoppedOn { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public string RecordedByIssuer { get; set; } = string.Empty;
    public string RecordedBySubject { get; set; } = string.Empty;
    public DateTimeOffset? ReconciledAtUtc { get; set; }
    public string? ReconciledByIssuer { get; set; }
    public string? ReconciledBySubject { get; set; }
}

public sealed class StructuredDiagnosis : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? AdmissionId { get; set; }
    public string TerminologySystem { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string DisplayTerm { get; set; } = string.Empty;
    public string DiagnosisRole { get; set; } = "Primary";
    public string ClinicalStatus { get; set; } = "Confirmed";
    public Guid? AmendsDiagnosisId { get; set; }
    public string? CorrectionReason { get; set; }
    public string SignedByIssuer { get; set; } = string.Empty;
    public string SignedBySubject { get; set; } = string.Empty;
    public DateTimeOffset SignedAtUtc { get; set; }
}
