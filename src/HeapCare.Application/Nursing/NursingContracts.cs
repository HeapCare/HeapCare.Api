namespace HeapCare.Application.Nursing;

public static class NursingPermissions
{
    public const string CareRead = "nursing.care.read";
    public const string CareManage = "nursing.care.manage";
    public const string MarManage = "nursing.mar.manage";
}

public static class NursingShiftNames
{
    public const string Morning = "Morning";
    public const string Afternoon = "Afternoon";
    public const string Night = "Night";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "MORNING" => Morning,
            "AFTERNOON" => Afternoon,
            "NIGHT" => Night,
            _ => null
        };
}

public static class NursingAssessmentTypes
{
    public const string Initial = "Initial";
    public const string Shift = "Shift";
    public const string Focused = "Focused";
    public const string FallRiskReassessment = "FallRiskReassessment";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "INITIAL" => Initial,
            "SHIFT" => Shift,
            "FOCUSED" => Focused,
            "FALLRISKREASSESSMENT" or "FALL_RISK_REASSESSMENT" => FallRiskReassessment,
            _ => null
        };
}

public static class NursingFallRiskLevels
{
    public const string Low = "Low";
    public const string Moderate = "Moderate";
    public const string High = "High";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "LOW" => Low,
            "MODERATE" => Moderate,
            "HIGH" => High,
            _ => null
        };
}

public static class NursingAcuityLevels
{
    public const string Routine = "Routine";
    public const string Moderate = "Moderate";
    public const string High = "High";
    public const string Critical = "Critical";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "ROUTINE" => Routine,
            "MODERATE" => Moderate,
            "HIGH" => High,
            "CRITICAL" => Critical,
            _ => null
        };
}

public static class NursingConsciousnessLevels
{
    public const string Alert = "Alert";
    public const string Verbal = "Verbal";
    public const string Pain = "Pain";
    public const string Unresponsive = "Unresponsive";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            null or "" => null,
            "ALERT" => Alert,
            "VERBAL" => Verbal,
            "PAIN" => Pain,
            "UNRESPONSIVE" => Unresponsive,
            _ => string.Empty
        };
}

public static class NursingCarePlanStatuses
{
    public const string Active = "Active";
    public const string Completed = "Completed";
    public const string Discontinued = "Discontinued";
}

public static class NursingTaskCategories
{
    public const string Vitals = "Vitals";
    public const string MedicationCheck = "MedicationCheck";
    public const string Mobility = "Mobility";
    public const string Hygiene = "Hygiene";
    public const string WoundCare = "WoundCare";
    public const string Observation = "Observation";
    public const string Other = "Other";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "VITALS" => Vitals,
            "MEDICATIONCHECK" or "MEDICATION_CHECK" => MedicationCheck,
            "MOBILITY" => Mobility,
            "HYGIENE" => Hygiene,
            "WOUNDCARE" or "WOUND_CARE" => WoundCare,
            "OBSERVATION" => Observation,
            "OTHER" => Other,
            _ => null
        };
}

public static class NursingTaskPriorities
{
    public const string Routine = "Routine";
    public const string Urgent = "Urgent";
    public const string Stat = "Stat";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "ROUTINE" => Routine,
            "URGENT" => Urgent,
            "STAT" => Stat,
            _ => null
        };
}

public static class NursingTaskStatuses
{
    public const string Open = "Open";
    public const string InProgress = "InProgress";
    public const string Completed = "Completed";
    public const string Escalated = "Escalated";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "OPEN" => Open,
            "INPROGRESS" or "IN_PROGRESS" => InProgress,
            "COMPLETED" => Completed,
            "ESCALATED" => Escalated,
            _ => null
        };
}

public static class NursingHandoverStatuses
{
    public const string PendingAck = "PendingAck";
    public const string Acknowledged = "Acknowledged";
}

public static class NursingMarStatuses
{
    public const string Given = "Given";
    public const string Held = "Held";
    public const string Refused = "Refused";
    public const string Missed = "Missed";
    public const string Delayed = "Delayed";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "GIVEN" => Given,
            "HELD" => Held,
            "REFUSED" => Refused,
            "MISSED" => Missed,
            "DELAYED" => Delayed,
            _ => null
        };
}

public sealed record NursingActor(string Issuer, string Subject);

public sealed record NursingAssessmentCreateInput(
    string AssessmentType,
    string ShiftName,
    int FallRiskScore,
    string FallRiskLevel,
    int PainScore,
    string AcuityLevel,
    string? ConsciousnessLevel,
    string SummaryNotes,
    bool IsolationRequired,
    string? IsolationType);

public sealed record NursingCarePlanCreateInput(
    string Title,
    string CareGoal,
    string InterventionsSummary);

public sealed record NursingTaskCreateInput(
    Guid? CarePlanId,
    string Title,
    string Category,
    string Priority,
    DateTimeOffset DueWindowStartUtc,
    DateTimeOffset DueWindowEndUtc,
    string? AssignedNurseSubject);

public sealed record NursingTaskTransitionInput(
    string Status,
    string? Note);

public sealed record NursingFlowsheetCreateInput(
    DateTimeOffset? ObservedAtUtc,
    decimal? TemperatureCelsius,
    int? SystolicBpMmHg,
    int? DiastolicBpMmHg,
    int? HeartRateBpm,
    int? RespiratoryRatePerMin,
    int? SpO2Percent,
    int? PainScore,
    int? FluidIntakeMl,
    int? FluidOutputMl,
    string? ShiftNotes,
    bool EscalatedToClinician,
    string? EscalationReason);

public sealed record NursingShiftHandoverCreateInput(
    string FromShift,
    string ToShift,
    string Situation,
    string Background,
    string Assessment,
    string Recommendation);

public sealed record NursingShiftHandoverAckInput(string? AcknowledgementNote);

public sealed record NursingMarCreateInput(
    Guid? SourcePrescriptionId,
    Guid? SourcePrescriptionItemId,
    string OrderReference,
    string MedicationName,
    string Dose,
    string Route,
    string ScheduleSlotKey,
    DateTimeOffset ScheduledForUtc,
    string AdministrationStatus,
    bool IsPrn,
    bool IsHighAlert,
    bool IdentityConfirmed,
    string? ExceptionReason,
    string? WitnessNote,
    string? ClinicalObservationNote);

public sealed record NursingAdmissionCensusItemDto(
    Guid AdmissionId,
    Guid HospitalId,
    Guid PatientId,
    string AdmissionStatus,
    DateTimeOffset AdmittedAtUtc,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? WardId,
    string? WardName,
    Guid? RoomId,
    string? RoomName,
    Guid? BedId,
    string? BedNumber,
    int OpenTaskCount,
    int PendingHandoverCount,
    int ActiveAllergyCount,
    string? PatientDisplayName);

public sealed record NursingAssessmentDto(
    Guid Id,
    Guid HospitalId,
    Guid AdmissionId,
    Guid PatientId,
    Guid? DepartmentId,
    string AssessmentType,
    string ShiftName,
    int FallRiskScore,
    string FallRiskLevel,
    int PainScore,
    string AcuityLevel,
    string? ConsciousnessLevel,
    string SummaryNotes,
    bool IsolationRequired,
    string? IsolationType,
    DateTimeOffset AssessedAtUtc,
    string AssessedByIssuer,
    string AssessedBySubject);

public sealed record NursingTaskDto(
    Guid Id,
    Guid HospitalId,
    Guid AdmissionId,
    Guid PatientId,
    Guid? CarePlanId,
    string Title,
    string Category,
    string Priority,
    DateTimeOffset DueWindowStartUtc,
    DateTimeOffset DueWindowEndUtc,
    string Status,
    string? AssignedNurseSubject,
    string? CompletionNote,
    DateTimeOffset? CompletedAtUtc,
    string? EscalationReason,
    DateTimeOffset? EscalatedAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record NursingCarePlanDto(
    Guid Id,
    Guid HospitalId,
    Guid AdmissionId,
    Guid PatientId,
    string Title,
    string CareGoal,
    string InterventionsSummary,
    string Status,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    string CreatedByIssuer,
    string CreatedBySubject,
    IReadOnlyList<NursingTaskDto> Tasks);

public sealed record NursingFlowsheetDto(
    Guid Id,
    Guid HospitalId,
    Guid AdmissionId,
    Guid PatientId,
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
    string? ShiftNotes,
    bool EscalatedToClinician,
    string? EscalationReason,
    DateTimeOffset? EscalatedAtUtc,
    string RecordedByIssuer,
    string RecordedBySubject);

public sealed record NursingShiftHandoverDto(
    Guid Id,
    Guid HospitalId,
    Guid AdmissionId,
    Guid PatientId,
    string FromShift,
    string ToShift,
    string Situation,
    string Background,
    string Assessment,
    string Recommendation,
    string Status,
    DateTimeOffset HandedOverAtUtc,
    string OutgoingByIssuer,
    string OutgoingBySubject,
    DateTimeOffset? AcknowledgedAtUtc,
    string? AcknowledgedByIssuer,
    string? AcknowledgedBySubject,
    string? AcknowledgementNote);

public sealed record NursingMarEntryDto(
    Guid Id,
    Guid HospitalId,
    Guid AdmissionId,
    Guid PatientId,
    Guid? SourcePrescriptionId,
    Guid? SourcePrescriptionItemId,
    string OrderReference,
    string MedicationName,
    string Dose,
    string Route,
    string ScheduleSlotKey,
    DateTimeOffset ScheduledForUtc,
    string AdministrationStatus,
    bool IsPrn,
    bool IsHighAlert,
    bool IdentityConfirmed,
    string? ExceptionReason,
    string? WitnessNote,
    string? ClinicalObservationNote,
    DateTimeOffset RecordedAtUtc,
    string AdministeredByIssuer,
    string AdministeredBySubject);

public sealed record NursingAdmissionWorkspaceDto(
    NursingAdmissionCensusItemDto Admission,
    IReadOnlyList<NursingAssessmentDto> Assessments,
    IReadOnlyList<NursingCarePlanDto> CarePlans,
    IReadOnlyList<NursingTaskDto> StandaloneTasks,
    IReadOnlyList<NursingFlowsheetDto> Flowsheets,
    IReadOnlyList<NursingShiftHandoverDto> Handovers,
    IReadOnlyList<NursingMarEntryDto> MarEntries);

public sealed record NursingOperationResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static NursingOperationResult<T> Success(T value) => new(value, null, 200);
    public static NursingOperationResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface INursingService
{
    Task<NursingOperationResult<IReadOnlyList<NursingAdmissionCensusItemDto>>> ListAdmissionsCensusAsync(
        Guid hospitalId,
        Guid? wardId,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingAdmissionWorkspaceDto>> GetAdmissionWorkspaceAsync(
        Guid hospitalId,
        Guid admissionId,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<IReadOnlyList<NursingAssessmentDto>>> ListAssessmentsAsync(
        Guid hospitalId,
        Guid admissionId,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingAssessmentDto>> CreateAssessmentAsync(
        Guid hospitalId,
        Guid admissionId,
        NursingAssessmentCreateInput input,
        NursingActor actor,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingCarePlanDto>> CreateCarePlanAsync(
        Guid hospitalId,
        Guid admissionId,
        NursingCarePlanCreateInput input,
        NursingActor actor,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingTaskDto>> CreateTaskAsync(
        Guid hospitalId,
        Guid admissionId,
        NursingTaskCreateInput input,
        NursingActor actor,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingTaskDto>> TransitionTaskAsync(
        Guid hospitalId,
        Guid admissionId,
        Guid taskId,
        NursingTaskTransitionInput input,
        NursingActor actor,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<IReadOnlyList<NursingFlowsheetDto>>> ListFlowsheetsAsync(
        Guid hospitalId,
        Guid admissionId,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingFlowsheetDto>> CreateFlowsheetAsync(
        Guid hospitalId,
        Guid admissionId,
        NursingFlowsheetCreateInput input,
        NursingActor actor,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<IReadOnlyList<NursingShiftHandoverDto>>> ListHandoversAsync(
        Guid hospitalId,
        Guid admissionId,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingShiftHandoverDto>> CreateHandoverAsync(
        Guid hospitalId,
        Guid admissionId,
        NursingShiftHandoverCreateInput input,
        NursingActor actor,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingShiftHandoverDto>> AcknowledgeHandoverAsync(
        Guid hospitalId,
        Guid admissionId,
        Guid handoverId,
        NursingShiftHandoverAckInput input,
        NursingActor actor,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<IReadOnlyList<NursingMarEntryDto>>> ListMarEntriesAsync(
        Guid hospitalId,
        Guid admissionId,
        CancellationToken cancellationToken);

    Task<NursingOperationResult<NursingMarEntryDto>> RecordMarEntryAsync(
        Guid hospitalId,
        Guid admissionId,
        NursingMarCreateInput input,
        NursingActor actor,
        CancellationToken cancellationToken);
}
