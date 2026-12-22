namespace HeapCare.Application.DiagnosticsAcute;

public static class DiagnosticsAcutePermissions
{
    public const string LisRead = "lis.order.read";
    public const string LisManage = "lis.order.manage";
    public const string RisRead = "ris.order.read";
    public const string RisManage = "ris.order.manage";
    public const string BloodBankRead = "bloodbank.unit.read";
    public const string BloodBankManage = "bloodbank.unit.manage";
    public const string EmergencyRead = "ed.visit.read";
    public const string EmergencyManage = "ed.visit.manage";
    public const string OtRead = "ot.surgery.read";
    public const string OtManage = "ot.surgery.manage";
    public const string IcuRead = "icu.stay.read";
    public const string IcuManage = "icu.stay.manage";
    public const string SpecialtyRead = "specialty.session.read";
    public const string SpecialtyManage = "specialty.session.manage";
}

public sealed record LabOrderDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string OrderNumber,
    string TestCode,
    string TestName,
    string Priority,
    string Status,
    string? SpecimenBarcode,
    string? ResultSummary,
    string? VerifiedBySubject,
    DateTimeOffset? VerifiedAtUtc);

public sealed record CreateLabOrderInput(Guid PatientId, string TestCode, string TestName, string Priority);
public sealed record CollectLabSpecimenInput(string SpecimenBarcode);
public sealed record VerifyLabResultInput(string ResultSummary, string AbnormalFlag);

public sealed record ImagingOrderDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string OrderNumber,
    string Modality,
    string StudyDescription,
    string Status,
    string? DicomStudyUid,
    string? ReportImpression,
    DateTimeOffset? VerifiedAtUtc);

public sealed record CreateImagingOrderInput(Guid PatientId, string Modality, string StudyDescription);
public sealed record CompleteImagingAcquisitionInput(string DicomStudyUid);
public sealed record VerifyRadiologyReportInput(string ReportImpression);

public sealed record BloodBankUnitDto(
    Guid Id,
    Guid HospitalId,
    string UnitNumber,
    string ComponentType,
    string AboGroup,
    string RhFactor,
    string Status,
    DateTimeOffset ExpiresAtUtc,
    Guid? CrossmatchedPatientId,
    Guid? IssuedPatientId,
    string? ReactionNotes);

public sealed record RegisterBloodUnitInput(string UnitNumber, string ComponentType, string AboGroup, string RhFactor, DateTimeOffset ExpiresAtUtc);
public sealed record CrossmatchBloodUnitInput(Guid PatientId, string CompatibilityResult);
public sealed record IssueBloodUnitInput(Guid PatientId, string IssueNotes);
public sealed record TransfusionReactionInput(string ReactionNotes);

public sealed record EmergencyVisitDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string TriageAcuity,
    string ChiefComplaint,
    string? AssignedBay,
    string Status,
    string? Disposition,
    DateTimeOffset ArrivedAtUtc);

public sealed record CreateEmergencyVisitInput(Guid PatientId, string TriageAcuity, string ChiefComplaint, string? AssignedBay);
public sealed record UpdateEmergencyDispositionInput(string Disposition, string? AssignedBay);

public sealed record OtBookingDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string TheatreRoom,
    string ProcedureName,
    string Status,
    bool WhoChecklistCompleted,
    DateTimeOffset ScheduledStartUtc,
    string? IntraOpNotes);

public sealed record CreateOtBookingInput(Guid PatientId, string TheatreRoom, string ProcedureName, DateTimeOffset ScheduledStartUtc);
public sealed record CompleteOtChecklistInput(string ChecklistNotes);
public sealed record CompleteOtSurgeryInput(string IntraOpNotes);

public sealed record IcuStayDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string BedCode,
    string UnitType,
    string Status,
    string? VentilatorMode,
    decimal? Fio2Percent,
    int? ApacheOrSofaScore,
    DateTimeOffset AdmittedAtUtc);

public sealed record CreateIcuStayInput(Guid PatientId, string BedCode, string UnitType);
public sealed record RecordIcuFlowsheetInput(string? VentilatorMode, decimal? Fio2Percent, int? ApacheOrSofaScore, string? Notes);

public sealed record SpecialtySessionDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string SpecialtyType,
    string SessionSummary,
    string Status,
    DateTimeOffset PerformedAtUtc);

public sealed record CreateSpecialtySessionInput(Guid PatientId, string SpecialtyType, string SessionSummary);

public sealed record DiagOpResult<T>(bool IsSuccess, T? Value, string? Error, int StatusCode)
{
    public static DiagOpResult<T> Ok(T value) => new(true, value, null, 200);
    public static DiagOpResult<T> Created(T value) => new(true, value, null, 201);
    public static DiagOpResult<T> Fail(string error, int statusCode = 400) => new(false, default, error, statusCode);
}

public interface IDiagnosticsAndAcuteService
{
    Task<DiagOpResult<IReadOnlyList<LabOrderDto>>> ListLabOrdersAsync(Guid hospitalId, CancellationToken ct);
    Task<DiagOpResult<LabOrderDto>> CreateLabOrderAsync(Guid hospitalId, CreateLabOrderInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<LabOrderDto>> CollectLabSpecimenAsync(Guid hospitalId, Guid orderId, CollectLabSpecimenInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<LabOrderDto>> VerifyLabResultAsync(Guid hospitalId, Guid orderId, VerifyLabResultInput input, string actor, CancellationToken ct);

    Task<DiagOpResult<IReadOnlyList<ImagingOrderDto>>> ListImagingOrdersAsync(Guid hospitalId, CancellationToken ct);
    Task<DiagOpResult<ImagingOrderDto>> CreateImagingOrderAsync(Guid hospitalId, CreateImagingOrderInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<ImagingOrderDto>> CompleteImagingAcquisitionAsync(Guid hospitalId, Guid orderId, CompleteImagingAcquisitionInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<ImagingOrderDto>> VerifyRadiologyReportAsync(Guid hospitalId, Guid orderId, VerifyRadiologyReportInput input, string actor, CancellationToken ct);

    Task<DiagOpResult<IReadOnlyList<BloodBankUnitDto>>> ListBloodUnitsAsync(Guid hospitalId, CancellationToken ct);
    Task<DiagOpResult<BloodBankUnitDto>> RegisterBloodUnitAsync(Guid hospitalId, RegisterBloodUnitInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<BloodBankUnitDto>> CrossmatchBloodUnitAsync(Guid hospitalId, Guid unitId, CrossmatchBloodUnitInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<BloodBankUnitDto>> IssueBloodUnitAsync(Guid hospitalId, Guid unitId, IssueBloodUnitInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<BloodBankUnitDto>> RecordTransfusionReactionAsync(Guid hospitalId, Guid unitId, TransfusionReactionInput input, string actor, CancellationToken ct);

    Task<DiagOpResult<IReadOnlyList<EmergencyVisitDto>>> ListEmergencyVisitsAsync(Guid hospitalId, CancellationToken ct);
    Task<DiagOpResult<EmergencyVisitDto>> CreateEmergencyVisitAsync(Guid hospitalId, CreateEmergencyVisitInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<EmergencyVisitDto>> UpdateEmergencyDispositionAsync(Guid hospitalId, Guid visitId, UpdateEmergencyDispositionInput input, string actor, CancellationToken ct);

    Task<DiagOpResult<IReadOnlyList<OtBookingDto>>> ListOtBookingsAsync(Guid hospitalId, CancellationToken ct);
    Task<DiagOpResult<OtBookingDto>> CreateOtBookingAsync(Guid hospitalId, CreateOtBookingInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<OtBookingDto>> CompleteOtChecklistAsync(Guid hospitalId, Guid bookingId, CompleteOtChecklistInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<OtBookingDto>> CompleteOtSurgeryAsync(Guid hospitalId, Guid bookingId, CompleteOtSurgeryInput input, string actor, CancellationToken ct);

    Task<DiagOpResult<IReadOnlyList<IcuStayDto>>> ListIcuStaysAsync(Guid hospitalId, CancellationToken ct);
    Task<DiagOpResult<IcuStayDto>> CreateIcuStayAsync(Guid hospitalId, CreateIcuStayInput input, string actor, CancellationToken ct);
    Task<DiagOpResult<IcuStayDto>> RecordIcuFlowsheetAsync(Guid hospitalId, Guid stayId, RecordIcuFlowsheetInput input, string actor, CancellationToken ct);

    Task<DiagOpResult<IReadOnlyList<SpecialtySessionDto>>> ListSpecialtySessionsAsync(Guid hospitalId, CancellationToken ct);
    Task<DiagOpResult<SpecialtySessionDto>> CreateSpecialtySessionAsync(Guid hospitalId, CreateSpecialtySessionInput input, string actor, CancellationToken ct);
}
