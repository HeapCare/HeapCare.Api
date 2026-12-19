namespace HeapCare.Application.Assets;

public static class AssetPermissions
{
    public const string Read = "asset.read";
    public const string Manage = "asset.manage";
    public const string ServiceRead = "asset.service.read";
    public const string ServiceRecord = "asset.service.record";
}

public sealed record HospitalAssetPageRequest(string? Query = null, int Page = 1, int PageSize = 25)
{
    public int SafePageSize => PageSize < 1 ? 25 : Math.Min(PageSize, 100);
    public int SafePage => Page < 1 ? 1 : Math.Min(Page, int.MaxValue / SafePageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

public sealed record HospitalAssetPage(
    IReadOnlyList<HospitalAssetDto> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record HospitalAssetDto(
    Guid Id,
    Guid HospitalId,
    string AssetTag,
    string Name,
    string Category,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    DateOnly? AcquiredOn,
    string? Location,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record HospitalAssetInput(
    string? AssetTag,
    string? Name,
    string? Category,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    DateOnly? AcquiredOn,
    string? Location,
    bool IsActive = true);

public sealed record HospitalAssetServiceRecordDto(
    Guid Id, Guid HospitalId, Guid AssetId, string ActivityType,
    string? ReferenceNumber, string? ProviderName, DateOnly PerformedOn,
    DateOnly? NextDueOn, string Summary, string? Notes,
    DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

public sealed record HospitalAssetServiceRecordInput(
    string? ActivityType, string? ReferenceNumber, string? ProviderName,
    DateOnly PerformedOn, DateOnly? NextDueOn, string? Summary, string? Notes);

/// <summary>
/// Read-only projection of the latest recorded service entry for an asset
/// when that entry contains an informational next-due date.
/// This is not a maintenance schedule, calibration certificate or safety status.
/// </summary>
public sealed record HospitalAssetServiceDueDto(
    Guid HospitalId,
    Guid AssetId,
    string AssetTag,
    string AssetName,
    string Category,
    string? Location,
    bool IsActive,
    Guid ServiceRecordId,
    string ActivityType,
    DateOnly PerformedOn,
    DateOnly NextDueOn,
    string Summary);

public sealed record HospitalAssetServiceDuePage(
    IReadOnlyList<HospitalAssetServiceDueDto> Items,
    int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record HospitalAssetServiceRecordPage(
    IReadOnlyList<HospitalAssetServiceRecordDto> Items,
    int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record HospitalAssetResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static HospitalAssetResult<T> Success(T value) => new(value, null, 200);
    public static HospitalAssetResult<T> Created(T value) => new(value, null, 201);
    public static HospitalAssetResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface IHospitalAssetService
{
    Task<HospitalAssetResult<HospitalAssetPage>> ListAsync(
        Guid hospitalId, HospitalAssetPageRequest request, CancellationToken cancellationToken);
    Task<HospitalAssetResult<HospitalAssetDto>> GetAsync(
        Guid hospitalId, Guid assetId, CancellationToken cancellationToken);
    Task<HospitalAssetResult<HospitalAssetDto>> CreateAsync(
        Guid hospitalId, HospitalAssetInput input, CancellationToken cancellationToken);
    Task<HospitalAssetResult<HospitalAssetDto>> UpdateAsync(
        Guid hospitalId, Guid assetId, HospitalAssetInput input, CancellationToken cancellationToken);
    Task<HospitalAssetResult<HospitalAssetServiceDuePage>> ListServiceDueAsync(
        Guid hospitalId, HospitalAssetPageRequest request, CancellationToken cancellationToken);
    Task<HospitalAssetResult<HospitalAssetServiceRecordPage>> ListServiceRecordsAsync(
        Guid hospitalId, Guid assetId, HospitalAssetPageRequest request, CancellationToken cancellationToken);
    Task<HospitalAssetResult<HospitalAssetServiceRecordDto>> CreateServiceRecordAsync(
        Guid hospitalId, Guid assetId, HospitalAssetServiceRecordInput input, CancellationToken cancellationToken);
}
