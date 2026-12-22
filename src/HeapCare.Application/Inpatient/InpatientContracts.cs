namespace HeapCare.Application.Inpatient;

/// <summary>
/// Dedicated inpatient permissions. They are intentionally not mapped to existing
/// OPD, patient-registration, facility-management or billing permissions.
/// Role grants remain closed until the hospital-approved IPD role matrix is accepted.
/// </summary>
public static class InpatientPermissions
{
    public const string Read = "inpatient.read";
    public const string Admit = "inpatient.admit";
    public const string BedAssign = "inpatient.bed.assign";
    public const string BedTransfer = "inpatient.bed.transfer";
    public const string CancelAdmission = "inpatient.admission.cancel";
    public const string Discharge = "inpatient.admission.discharge";
    public const string AdmissionRequest = "inpatient.admission.request";
    public const string AdmissionApprove = "inpatient.admission.approve";

    // Wave 1 M06 bed operational lifecycle permissions (delegable via custom roles, never granted to baseline roles).
    public const string BedBoardRead = "inpatient.bed.board.read";
    public const string BedReserve = "inpatient.bed.reserve";
    public const string BedHousekeeping = "inpatient.bed.housekeeping";
    public const string BedBlockManage = "inpatient.bed.block";
    public const string BedBlockedOverride = "inpatient.bed.override";
}

/// <summary>Validated OIDC actor identity supplied by the authenticated API boundary.</summary>
public sealed record InpatientActor(string Issuer, string Subject);

public sealed record InpatientOperationResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;

    public static InpatientOperationResult<T> Success(T value) =>
        new(value, null, 200);

    public static InpatientOperationResult<T> Failure(string error, int statusCode) =>
        new(default, error, statusCode);
}

/// <summary>Starts an inpatient episode for a patient already registered at the selected hospital.</summary>
public sealed record InpatientAdmissionInput(Guid PatientId);

public sealed record InpatientBedLocation(
    Guid DepartmentId,
    Guid WardId,
    Guid RoomId,
    Guid BedId)
{
    public bool OverrideBlocked { get; init; }
    public string? OverrideReason { get; init; }
}

public sealed record InpatientBedTransferInput(InpatientBedLocation Destination, string Reason)
{
    public bool OverrideBlocked { get; init; }
    public string? OverrideReason { get; init; }
}

public sealed record InpatientAdmissionCancelInput(string Reason);

public sealed record InpatientAdmissionDischargeInput(
    string Disposition,
    string Summary);

public sealed record InpatientAdmissionPageRequest(
    int Page = 1,
    int PageSize = 25,
    string? Status = null)
{
    public int SafePageSize => PageSize < 1 ? 25 : Math.Min(PageSize, 100);
    public int SafePage => Page < 1 ? 1 : Math.Min(Page, int.MaxValue / SafePageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

public sealed record InpatientAdmissionPage(
    IReadOnlyList<InpatientAdmissionDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public interface IInpatientService
{
    Task<InpatientOperationResult<InpatientAdmissionPage>> ListAsync(
        Guid hospitalId, InpatientAdmissionPageRequest request,
        CancellationToken cancellationToken);
    Task<InpatientOperationResult<InpatientAdmissionDto>> CreateAdmissionAsync(
        Guid hospitalId, InpatientAdmissionInput input, InpatientActor actor,
        CancellationToken cancellationToken);
    Task<InpatientOperationResult<InpatientAdmissionDto>> GetAsync(
        Guid hospitalId, Guid admissionId, CancellationToken cancellationToken);
    Task<InpatientOperationResult<InpatientAdmissionDto>> AssignBedAsync(
        Guid hospitalId, Guid admissionId, InpatientBedLocation location,
        InpatientActor actor, CancellationToken cancellationToken);
    Task<InpatientOperationResult<InpatientAdmissionDto>> TransferBedAsync(
        Guid hospitalId, Guid admissionId, InpatientBedTransferInput input,
        InpatientActor actor, CancellationToken cancellationToken);
    Task<InpatientOperationResult<InpatientAdmissionDto>> CancelAdmissionAsync(
        Guid hospitalId, Guid admissionId, InpatientAdmissionCancelInput input,
        InpatientActor actor, CancellationToken cancellationToken);
    Task<InpatientOperationResult<InpatientAdmissionDto>> DischargeAdmissionAsync(
        Guid hospitalId, Guid admissionId, InpatientAdmissionDischargeInput input,
        InpatientActor actor, CancellationToken cancellationToken);
}

public sealed record InpatientBedPlacementDto(
    Guid Id,
    Guid AdmissionId,
    Guid HospitalId,
    InpatientBedLocation Location,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? EndedAtUtc,
    string? EndReason);

public sealed record InpatientAdmissionDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    string Status,
    DateTimeOffset AdmittedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset? DischargedAtUtc,
    InpatientBedPlacementDto? CurrentPlacement,
    IReadOnlyList<InpatientBedPlacementDto> PlacementHistory)
{
    public string? CancellationReason { get; init; }
    public string? DischargeDisposition { get; init; }
    public string? DischargeSummary { get; init; }
    public string? BillingSettlementStatus { get; init; }
    public DateTimeOffset? ClinicalDischargeClearedAtUtc { get; init; }
}
