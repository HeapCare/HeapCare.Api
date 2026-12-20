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
