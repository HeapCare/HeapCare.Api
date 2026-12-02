namespace HeapCare.Application.Clinical;

public static class OpdEncounterPermissions
{
    public const string Read = "encounter.read";
    public const string Manage = "encounter.manage";
    public const string Sign = "encounter.sign";
    public const string Amend = "encounter.amend";
}

public static class OpdEncounterStatuses
{
    public const string InProgress = "InProgress";
    public const string Signed = "Signed";
    public const string Closed = "Closed";
    public const string Cancelled = "Cancelled";
}

public sealed record OpdEncounterActor(string Issuer, string Subject);

public sealed record OpdEncounterNoteInput(
    string? ChiefComplaint,
    string? History,
    string? Examination,
    string? Assessment,
    string? Plan);

public sealed record OpdEncounterAmendmentInput(string Reason, string Content);
public sealed record OpdEncounterCancelInput(string Reason);

public sealed record OpdEncounterAmendmentDto(
    Guid Id,
    string Reason,
    string Content,
    string AuthorIssuer,
    string AuthorSubject,
    DateTimeOffset CreatedAtUtc);

public sealed record OpdEncounterDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    Guid PatientId,
    Guid QueueEntryId,
    string Status,
    string? ChiefComplaint,
    string? History,
    string? Examination,
    string? Assessment,
    string? Plan,
    string CreatedByIssuer,
    string CreatedBySubject,
    DateTimeOffset StartedAtUtc,
    string? SignedByIssuer,
    string? SignedBySubject,
    DateTimeOffset? SignedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    string? CancellationReason,
    IReadOnlyList<OpdEncounterAmendmentDto> Amendments);

public sealed record OpdEncounterHistoryQuery(
    Guid? DepartmentId = null,
    int Page = 1,
    int PageSize = 25)
{
    public int SafePageSize => PageSize < 1 ? 25 : Math.Min(PageSize, 100);
    public int SafePage => Page < 1 ? 1 : Math.Min(Page, int.MaxValue / SafePageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

/// <summary>
/// A minimum-metadata view of a prior OPD visit for the clinical Patient Chart.
/// Clinical note text, patient demographics, internal patient IDs and author
/// identities are deliberately excluded from this timeline contract.
/// </summary>
public sealed record OpdEncounterHistoryItemDto(
    Guid Id,
    Guid DepartmentId,
    string DepartmentName,
    string Status,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? SignedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    bool HasAmendments);

public sealed record OpdEncounterHistoryPage(
    IReadOnlyList<OpdEncounterHistoryItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

/// <summary>
/// Minimum-data, read-only note payload for an authorized Patient Chart history item.
/// Patient, queue and clinician identity keys are deliberately excluded.
/// </summary>
public sealed record OpdEncounterHistoryNoteAmendmentDto(
    Guid Id,
    string Reason,
    string Content,
    DateTimeOffset CreatedAtUtc);

public sealed record OpdEncounterHistoryNoteDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    string Status,
    string? ChiefComplaint,
    string? History,
    string? Examination,
    string? Assessment,
    string? Plan,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? SignedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    IReadOnlyList<OpdEncounterHistoryNoteAmendmentDto> Amendments);

public sealed record OpdEncounterResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static OpdEncounterResult<T> Success(T value) => new(value, null, 200);
    public static OpdEncounterResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface IOpdEncounterService
{
    Task<OpdEncounterResult<OpdEncounterDto>> CreateFromQueueAsync(
        Guid hospitalId, Guid queueEntryId, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterDto>> GetAsync(
        Guid hospitalId, Guid encounterId, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterDto>> GetByQueueEntryAsync(
        Guid hospitalId, Guid queueEntryId, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterHistoryPage>> ListPatientHistoryAsync(
        Guid hospitalId, Guid patientId, OpdEncounterHistoryQuery query, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterHistoryNoteDto>> GetPatientHistoryNoteAsync(
        Guid hospitalId, Guid patientId, Guid encounterId, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterDto>> UpdateNoteAsync(
        Guid hospitalId, Guid encounterId, OpdEncounterNoteInput input, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterDto>> SignAsync(
        Guid hospitalId, Guid encounterId, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterDto>> AddAmendmentAsync(
        Guid hospitalId, Guid encounterId, OpdEncounterAmendmentInput input, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterDto>> CloseAsync(
        Guid hospitalId, Guid encounterId, CancellationToken cancellationToken);
    Task<OpdEncounterResult<OpdEncounterDto>> CancelAsync(
        Guid hospitalId, Guid encounterId, string reason, CancellationToken cancellationToken);
}
