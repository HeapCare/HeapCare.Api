namespace HeapCare.Application.Inpatient;

/// <summary>
/// Submits an admission recommendation against an already signed OPD encounter.
/// The reason is the clinical justification; the optional department is an
/// intended inpatient service, not a bed reservation.
/// </summary>
public sealed record InpatientAdmissionRequestInput(
    Guid EncounterId,
    string Reason,
    Guid? RequestedDepartmentId = null);

/// <summary>A reason is required for each reviewer or requester decision.</summary>
public sealed record InpatientAdmissionRequestDecisionInput(string Reason);

public sealed record InpatientAdmissionRequestPageRequest(
    int Page = 1,
    int PageSize = 25,
    string? Status = null,
    Guid? EncounterId = null)
{
    public int SafePageSize => PageSize < 1 ? 25 : Math.Min(PageSize, 100);
    public int SafePage => Page < 1 ? 1 : Math.Min(Page, int.MaxValue / SafePageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

public sealed record InpatientAdmissionRequestDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    Guid EncounterId,
    Guid SourceDepartmentId,
    Guid? RequestedDepartmentId,
    string Reason,
    string Status,
    string RequestedByIssuer,
    string RequestedBySubject,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedByIssuer,
    string? ApprovedBySubject,
    string? ApprovalReason,
    DateTimeOffset? RejectedAtUtc,
    string? RejectedByIssuer,
    string? RejectedBySubject,
    string? RejectionReason,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByIssuer,
    string? CancelledBySubject,
    string? CancellationReason,
    Guid? AdmissionId);

public sealed record InpatientAdmissionRequestPage(
    IReadOnlyList<InpatientAdmissionRequestDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record InpatientAdmissionRequestResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;

    public static InpatientAdmissionRequestResult<T> Success(T value) =>
        new(value, null, 200);

    public static InpatientAdmissionRequestResult<T> Failure(string error, int statusCode) =>
        new(default, error, statusCode);
}

/// <summary>
/// Admission-request application contract. Request submission requires both
/// the hospital's API permission and the shared verified-clinician capability;
/// approval/rejection requires its own hospital-scoped permission.
/// </summary>
public interface IInpatientAdmissionRequestService
{
    Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> CreateAsync(
        Guid hospitalId,
        InpatientAdmissionRequestInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestPage>> ListAsync(
        Guid hospitalId,
        InpatientAdmissionRequestPageRequest request,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> GetAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> ApproveAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientAdmissionRequestDecisionInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> RejectAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientAdmissionRequestDecisionInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> CancelAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientAdmissionRequestDecisionInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);
}
