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
}

public static class ProcurementRequisitionStatuses
{
    public const string Draft = "Draft";
    public const string Submitted = "Submitted";
    public const string Cancelled = "Cancelled";
}

public sealed record ProcurementRequisitionLineInput(string? Description, decimal Quantity, string? Unit);

public sealed record ProcurementRequisitionCreateInput(
    string? Title,
    string? Justification,
    IReadOnlyList<ProcurementRequisitionLineInput> Lines);

public sealed record ProcurementRequisitionCancelInput(string? Reason);

public sealed record ProcurementRequisitionDto(
    Guid Id,
    Guid HospitalId,
    string RequisitionNumber,
    string Title,
    string? Justification,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<ProcurementRequisitionLineDto> Lines);

public sealed record ProcurementRequisitionLineDto(
    Guid Id,
    string Description,
    decimal Quantity,
    string Unit,
    int SortOrder);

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
        Guid hospitalId, ProcurementRequisitionCreateInput input, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionPage>> ListAsync(
        Guid hospitalId, string? status, int page, int pageSize, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> SubmitAsync(
        Guid hospitalId, Guid requisitionId, CancellationToken cancellationToken);
    Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> CancelAsync(
        Guid hospitalId, Guid requisitionId, ProcurementRequisitionCancelInput input, CancellationToken cancellationToken);
}
