namespace HeapCare.Application.Clinical;

public static class ClinicalChartPermissions
{
    public const string Read = "clinical.chart.read";
    public const string Manage = "clinical.chart.manage";
}

public static class PatientAllergyCategories
{
    public const string Medication = "Medication";
    public const string Food = "Food";
    public const string Environment = "Environment";
    public const string Biologic = "Biologic";
    public const string Other = "Other";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "MEDICATION" => Medication,
            "FOOD" => Food,
            "ENVIRONMENT" => Environment,
            "BIOLOGIC" => Biologic,
            "OTHER" => Other,
            _ => null
        };
}

public static class PatientAllergySeverities
{
    public const string Mild = "Mild";
    public const string Moderate = "Moderate";
    public const string Severe = "Severe";
    public const string LifeThreatening = "LifeThreatening";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "MILD" => Mild,
            "MODERATE" => Moderate,
            "SEVERE" => Severe,
            "LIFETHREATENING" or "LIFE_THREATENING" => LifeThreatening,
            _ => null
        };
}

public static class PatientAllergyCriticalities
{
    public const string Low = "Low";
    public const string High = "High";
    public const string UnableToAssess = "UnableToAssess";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "LOW" => Low,
            "HIGH" => High,
            "UNABLETOASSESS" or "UNABLE_TO_ASSESS" => UnableToAssess,
            _ => null
        };
}

public static class PatientAllergyVerificationStatuses
{
    public const string Unconfirmed = "Unconfirmed";
    public const string Confirmed = "Confirmed";
    public const string Refuted = "Refuted";
    public const string EnteredInError = "EnteredInError";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "UNCONFIRMED" => Unconfirmed,
            "CONFIRMED" => Confirmed,
            "REFUTED" => Refuted,
            "ENTEREDINERROR" or "ENTERED_IN_ERROR" => EnteredInError,
            _ => null
        };
}

public static class PatientAllergyClinicalStatuses
{
    public const string Active = "Active";
    public const string Inactive = "Inactive";
    public const string Resolved = "Resolved";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "ACTIVE" => Active,
            "INACTIVE" => Inactive,
            "RESOLVED" => Resolved,
            _ => null
        };
}

public static class PatientProblemClinicalStatuses
{
    public const string Active = "Active";
    public const string Resolved = "Resolved";
    public const string Inactive = "Inactive";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "ACTIVE" => Active,
            "RESOLVED" => Resolved,
            "INACTIVE" => Inactive,
            _ => null
        };
}

public static class PatientProblemVerificationStatuses
{
    public const string Provisional = "Provisional";
    public const string Confirmed = "Confirmed";
    public const string Refuted = "Refuted";
    public const string EnteredInError = "EnteredInError";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "PROVISIONAL" => Provisional,
            "CONFIRMED" => Confirmed,
            "REFUTED" => Refuted,
            "ENTEREDINERROR" or "ENTERED_IN_ERROR" => EnteredInError,
            _ => null
        };
}

/// <summary>
/// Preserves ADR-022 terminology gate: coded ICD/SNOMED diagnosis catalogues remain gated until approved.
/// </summary>
public static class TerminologyGovernanceStatuses
{
    public const string PendingTerminologyApproval = "PendingTerminologyApproval";
    public const string HospitalNarrativeNote = "HospitalNarrativeNote";
    public const string EnteredInError = "EnteredInError";

    public const string Adr022Notice =
        "ADR-022 terminology gate active: structured problem descriptions are recorded as hospital clinical narrative pending approved terminology mapping. Unapproved ICD/SNOMED codes are disabled.";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            null or "" or "PENDINGTERMINOLOGYAPPROVAL" or "PENDING_TERMINOLOGY_APPROVAL" => PendingTerminologyApproval,
            "HOSPITALNARRATIVENOTE" or "HOSPITAL_NARRATIVE_NOTE" => HospitalNarrativeNote,
            "ENTEREDINERROR" or "ENTERED_IN_ERROR" => EnteredInError,
            _ => null
        };
}

public static class MedicationHistorySourceKinds
{
    public const string HomeMedication = "HomeMedication";
    public const string ExternalPrescription = "ExternalPrescription";
    public const string HospitalReconciled = "HospitalReconciled";
    public const string PatientReported = "PatientReported";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "HOMEMEDICATION" or "HOME_MEDICATION" => HomeMedication,
            "EXTERNALPRESCRIPTION" or "EXTERNAL_PRESCRIPTION" => ExternalPrescription,
            "HOSPITALRECONCILED" or "HOSPITAL_RECONCILED" => HospitalReconciled,
            "PATIENTREPORTED" or "PATIENT_REPORTED" => PatientReported,
            _ => null
        };
}

public static class MedicationReconciliationStatuses
{
    public const string Active = "Active";
    public const string Stopped = "Stopped";
    public const string Verified = "Verified";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "ACTIVE" => Active,
            "STOPPED" => Stopped,
            "VERIFIED" => Verified,
            _ => null
        };
}

public sealed record PatientChartActor(string Issuer, string Subject);

public sealed record PatientAllergyCreateInput(
    string Allergen,
    string Category,
    string Reaction,
    string Severity,
    string Criticality,
    bool VerifyNow = false,
    DateTimeOffset? OnsetAtUtc = null);

public sealed record PatientAllergyStatusInput(
    string ClinicalStatus,
    string VerificationStatus,
    string Reason);

public sealed record PatientProblemCreateInput(
    string ProblemDescription,
    string VerificationStatus,
    string? TerminologyGovernanceStatus,
    string? TerminologyGovernanceNote,
    DateOnly? OnsetDate = null,
    Guid? SourceOpdEncounterId = null,
    Guid? SourceAdmissionId = null);

public sealed record PatientProblemStatusInput(
    string ClinicalStatus,
    string VerificationStatus,
    string Reason);

public sealed record PatientMedicationHistoryCreateInput(
    string SourceKind,
    string MedicationName,
    string? Dosage,
    string? Route,
    string? Frequency,
    string? Instructions,
    string ReconciliationStatus,
    string? ReconciliationNote,
    DateOnly? StartedOn = null,
    DateOnly? StoppedOn = null,
    Guid? SourceOpdPrescriptionId = null);

public sealed record PatientMedicationReconcileInput(
    string ReconciliationStatus,
    string ReconciliationNote,
    DateOnly? StoppedOn = null);

public sealed record PatientAllergyDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string Allergen,
    string Category,
    string Reaction,
    string Severity,
    string Criticality,
    string VerificationStatus,
    string ClinicalStatus,
    DateTimeOffset? OnsetAtUtc,
    DateTimeOffset RecordedAtUtc,
    string RecordedByIssuer,
    string RecordedBySubject,
    DateTimeOffset? VerifiedAtUtc,
    string? VerifiedByIssuer,
    string? VerifiedBySubject,
    DateTimeOffset? ResolvedAtUtc,
    string? StatusTransitionReason);

public sealed record PatientProblemDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    Guid? SourceOpdEncounterId,
    Guid? SourceAdmissionId,
    string ProblemDescription,
    string ClinicalStatus,
    string VerificationStatus,
    string TerminologyGovernanceStatus,
    string? TerminologyGovernanceNote,
    DateOnly? OnsetDate,
    DateTimeOffset RecordedAtUtc,
    string RecordedByIssuer,
    string RecordedBySubject,
    DateTimeOffset? VerifiedAtUtc,
    string? VerifiedByIssuer,
    string? VerifiedBySubject,
    DateTimeOffset? ResolvedAtUtc,
    string? StatusTransitionReason);

public sealed record PatientMedicationHistoryDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    Guid? SourceOpdPrescriptionId,
    string SourceKind,
    string MedicationName,
    string? Dosage,
    string? Route,
    string? Frequency,
    string? Instructions,
    string ReconciliationStatus,
    string? ReconciliationNote,
    DateOnly? StartedOn,
    DateOnly? StoppedOn,
    DateTimeOffset RecordedAtUtc,
    string RecordedByIssuer,
    string RecordedBySubject,
    DateTimeOffset? ReconciledAtUtc,
    string? ReconciledByIssuer,
    string? ReconciledBySubject);

public sealed record PatientChartVitalSummaryDto(
    Guid Id,
    Guid AdmissionId,
    DateTimeOffset ObservedAtUtc,
    decimal? TemperatureCelsius,
    int? SystolicBpMmHg,
    int? DiastolicBpMmHg,
    int? HeartRateBpm,
    int? RespiratoryRatePerMin,
    int? SpO2Percent,
    int? PainScore,
    int? FluidIntakeMl,
    int? FluidOutputMl,
    bool EscalatedToClinician);

public sealed record PatientChartAdmissionSummaryDto(
    Guid Id,
    string Status,
    DateTimeOffset AdmittedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset? DischargedAtUtc,
    string? DischargeDisposition,
    string? DischargeSummary,
    string? BillingSettlementStatus,
    Guid? CurrentDepartmentId,
    string? CurrentDepartmentName,
    string? CurrentWardName,
    string? CurrentBedNumber);

public sealed record PatientChartOpdNoteSummaryDto(
    Guid Id,
    Guid DepartmentId,
    string DepartmentName,
    string Status,
    string? ChiefComplaint,
    string? Assessment,
    string? Plan,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? SignedAtUtc,
    int AmendmentCount);

public sealed record PatientChartPrescriptionSummaryDto(
    Guid Id,
    Guid DepartmentId,
    string PrescriptionNumber,
    string Status,
    DateTimeOffset? SignedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    IReadOnlyList<OpdPrescriptionHistoryLineDto> Items);

public sealed record PatientChartTimelineItemDto(
    Guid Id,
    string Category,
    string Title,
    string Summary,
    string Status,
    DateTimeOffset OccurredAtUtc,
    Guid? DepartmentId,
    string? DepartmentName,
    string? GovernanceStatus);

public sealed record PatientLongitudinalChartDto(
    Guid HospitalId,
    Guid PatientId,
    DateTimeOffset GeneratedAtUtc,
    string Adr022TerminologyGateNotice,
    IReadOnlyList<PatientAllergyDto> Allergies,
    IReadOnlyList<PatientProblemDto> Problems,
    IReadOnlyList<PatientMedicationHistoryDto> MedicationHistory,
    IReadOnlyList<PatientChartOpdNoteSummaryDto> OpdVisits,
    IReadOnlyList<PatientChartPrescriptionSummaryDto> Prescriptions,
    IReadOnlyList<PatientChartAdmissionSummaryDto> Admissions,
    IReadOnlyList<PatientChartVitalSummaryDto> Vitals,
    IReadOnlyList<PatientChartTimelineItemDto> Timeline);

public sealed record PatientChartResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static PatientChartResult<T> Success(T value) => new(value, null, 200);
    public static PatientChartResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface IPatientChartService
{
    Task<PatientChartResult<PatientLongitudinalChartDto>> GetLongitudinalChartAsync(
        Guid hospitalId,
        Guid patientId,
        string? categoryFilter,
        CancellationToken cancellationToken);

    Task<PatientChartResult<IReadOnlyList<PatientAllergyDto>>> ListAllergiesAsync(
        Guid hospitalId,
        Guid patientId,
        CancellationToken cancellationToken);

    Task<PatientChartResult<PatientAllergyDto>> CreateAllergyAsync(
        Guid hospitalId,
        Guid patientId,
        PatientAllergyCreateInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);

    Task<PatientChartResult<PatientAllergyDto>> UpdateAllergyStatusAsync(
        Guid hospitalId,
        Guid patientId,
        Guid allergyId,
        PatientAllergyStatusInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);

    Task<PatientChartResult<IReadOnlyList<PatientProblemDto>>> ListProblemsAsync(
        Guid hospitalId,
        Guid patientId,
        CancellationToken cancellationToken);

    Task<PatientChartResult<PatientProblemDto>> CreateProblemAsync(
        Guid hospitalId,
        Guid patientId,
        PatientProblemCreateInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);

    Task<PatientChartResult<PatientProblemDto>> UpdateProblemStatusAsync(
        Guid hospitalId,
        Guid patientId,
        Guid problemId,
        PatientProblemStatusInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);

    Task<PatientChartResult<IReadOnlyList<PatientMedicationHistoryDto>>> ListMedicationHistoryAsync(
        Guid hospitalId,
        Guid patientId,
        CancellationToken cancellationToken);

    Task<PatientChartResult<PatientMedicationHistoryDto>> CreateMedicationHistoryAsync(
        Guid hospitalId,
        Guid patientId,
        PatientMedicationHistoryCreateInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);

    Task<PatientChartResult<PatientMedicationHistoryDto>> ReconcileMedicationHistoryAsync(
        Guid hospitalId,
        Guid patientId,
        Guid entryId,
        PatientMedicationReconcileInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);

    Task<PatientChartResult<IReadOnlyList<StructuredDiagnosisDto>>> ListStructuredDiagnosesAsync(
        Guid hospitalId,
        Guid patientId,
        CancellationToken cancellationToken);

    Task<PatientChartResult<StructuredDiagnosisDto>> CreateStructuredDiagnosisAsync(
        Guid hospitalId,
        Guid patientId,
        CreateStructuredDiagnosisInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);

    Task<PatientChartResult<StructuredDiagnosisDto>> CorrectStructuredDiagnosisAsync(
        Guid hospitalId,
        Guid patientId,
        Guid diagnosisId,
        CorrectStructuredDiagnosisInput input,
        PatientChartActor actor,
        CancellationToken cancellationToken);
}

public sealed record StructuredDiagnosisDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    Guid? EncounterId,
    Guid? AdmissionId,
    string TerminologySystem,
    string Code,
    string DisplayTerm,
    string DiagnosisRole,
    string ClinicalStatus,
    Guid? AmendsDiagnosisId,
    string? CorrectionReason,
    string SignedByIssuer,
    string SignedBySubject,
    DateTimeOffset SignedAtUtc);

public sealed record CreateStructuredDiagnosisInput(
    Guid? EncounterId,
    Guid? AdmissionId,
    string TerminologySystem,
    string Code,
    string DisplayTerm,
    string DiagnosisRole,
    string ClinicalStatus);

public sealed record CorrectStructuredDiagnosisInput(
    string TerminologySystem,
    string Code,
    string DisplayTerm,
    string DiagnosisRole,
    string ClinicalStatus,
    string CorrectionReason);
