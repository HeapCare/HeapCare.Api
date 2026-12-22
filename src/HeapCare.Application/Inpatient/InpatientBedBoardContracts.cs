namespace HeapCare.Application.Inpatient;

public sealed record InpatientBedBoardPageRequest(int Page = 1, int PageSize = 100)
{
    public const int DefaultPageSize = 100;
    public const int MaxPageSize = 100;
    public int SafePageSize => PageSize < 1 ? DefaultPageSize : Math.Min(PageSize, MaxPageSize);
    public int SafePage => Page < 1 ? 1 : Math.Min(Page, int.MaxValue / SafePageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

/// <summary>
/// Read-only facility occupancy information. No admission, patient, or encounter
/// identifiers are returned by the bed board.
/// </summary>
public sealed record InpatientBedBoardItem(
    Guid DepartmentId,
    string DepartmentName,
    Guid WardId,
    string WardName,
    Guid RoomId,
    string RoomName,
    Guid BedId,
    string BedNumber,
    bool IsActive,
    bool IsOccupied)
{
    public string OperationalStatus { get; init; } = "Available";
    public DateTimeOffset? ReservedUntilUtc { get; init; }
}

public sealed record InpatientBedBoardPage(
    IReadOnlyList<InpatientBedBoardItem> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public interface IInpatientBedBoardService
{
    Task<InpatientOperationResult<InpatientBedBoardPage>> ListAsync(
        Guid hospitalId,
        InpatientBedBoardPageRequest request,
        CancellationToken cancellationToken);
}
