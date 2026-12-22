namespace HeapCare.Application.Procurement;

public static class ProcurementVendorPermissions
{
    public const string Read = "procurement.vendor.read";
    public const string Manage = "procurement.vendor.manage";
}

public sealed record HospitalVendorPageRequest(string? Query = null, int Page = 1, int PageSize = 25)
{
    public int SafePageSize => PageSize < 1 ? 25 : Math.Min(PageSize, 100);
    public int SafePage => Page < 1 ? 1 : Math.Min(Page, int.MaxValue / SafePageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

public sealed record HospitalVendorDto(
    Guid Id,
    Guid HospitalId,
    string Code,
    string Name,
    string Category,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record HospitalVendorInput(
    string? Code,
    string? Name,
    string? Category,
    bool IsActive = true);

public sealed record HospitalVendorPage(
    IReadOnlyList<HospitalVendorDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record HospitalVendorResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static HospitalVendorResult<T> Success(T value) => new(value, null, 200);
    public static HospitalVendorResult<T> Created(T value) => new(value, null, 201);
    public static HospitalVendorResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface IHospitalVendorService
{
    Task<HospitalVendorResult<HospitalVendorPage>> ListAsync(
        Guid hospitalId, HospitalVendorPageRequest request, CancellationToken cancellationToken);
    Task<HospitalVendorResult<HospitalVendorDto>> CreateAsync(
        Guid hospitalId, HospitalVendorInput input, CancellationToken cancellationToken);
    Task<HospitalVendorResult<HospitalVendorDto>> UpdateAsync(
        Guid hospitalId, Guid vendorId, HospitalVendorInput input, CancellationToken cancellationToken);
}

public static class ProcurementRequisitionPermissions
{
    public const string Read = "procurement.requisition.read";
    public const string Manage = "procurement.requisition.manage";
    public const string Approve = "procurement.requisition.approve";
}

public static class ProcurementRequisitionStatuses
{
    public const string Draft = "Draft";
    public const string Submitted = "Submitted";
    public const string PendingApproval = "PendingApproval";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}

public sealed record ProcurementActor(string Issuer, string Subject);

public sealed record ProcurementRequisitionLineInput(
    string? Description,
    decimal Quantity,
    string? Unit,
    string? ItemCode = null);

public sealed record ProcurementRequisitionCreateInput(
    string? Title,
    string? Justification,
    IReadOnlyList<ProcurementRequisitionLineInput> Lines);

public sealed record ProcurementRequisitionCancelInput(string? Reason);

public sealed record ProcurementRequisitionDecisionInput(string? Reason = null, string? Notes = null);

public sealed record ProcurementRequisitionDto(
    Guid Id,
    Guid HospitalId,
    string RequisitionNumber,
    string Title,
    string? Justification,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<ProcurementRequisitionLineDto> Lines,
    string? CreatedByIssuer = null,
    string? CreatedBySubject = null,
    string? SubmittedByIssuer = null,
    string? SubmittedBySubject = null,
    DateTimeOffset? SubmittedAtUtc = null,
    string? DecidedByIssuer = null,
    string? DecidedBySubject = null,
    DateTimeOffset? DecidedAtUtc = null,
    string? DecisionNotes = null,
    string? CancelReason = null);

public sealed record ProcurementRequisitionLineDto(
    Guid Id,
    string Description,
    decimal Quantity,
    string Unit,
    int SortOrder,
    string? ItemCode = null);

public sealed record ProcurementRequisitionPage(
    IReadOnlyList<ProcurementRequisitionDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record ProcurementRequisitionResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static ProcurementRequisitionResult<T> Success(T value) => new(value, null, 200);
    public static ProcurementRequisitionResult<T> Created(T value) => new(value, null, 201);
    public static ProcurementRequisitionResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface IProcurementRequisitionService
{
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> CreateAsync(
        Guid hospitalId, ProcurementRequisitionCreateInput input, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionPage>> ListAsync(
        Guid hospitalId, string? status, int page, int pageSize, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> GetAsync(
        Guid hospitalId, Guid requisitionId, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> SubmitAsync(
        Guid hospitalId, Guid requisitionId, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> ApproveAsync(
        Guid hospitalId, Guid requisitionId, ProcurementRequisitionDecisionInput? input, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> RejectAsync(
        Guid hospitalId, Guid requisitionId, ProcurementRequisitionDecisionInput? input, ProcurementActor actor, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> CancelAsync(
        Guid hospitalId, Guid requisitionId, ProcurementRequisitionCancelInput input, ProcurementActor actor, CancellationToken cancellationToken);
}
