namespace HeapCare.Application.Inpatient;

public static class BedOperationalStatuses
{
    public const string Available = "Available";
    public const string Reserved = "Reserved";
    public const string Occupied = "Occupied";
    public const string Cleaning = "Cleaning";
    public const string Blocked = "Blocked";
    public const string OutOfService = "OutOfService";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Available,
        Reserved,
        Occupied,
        Cleaning,
        Blocked,
        OutOfService
    };
}

public static class InpatientBedReservationStatuses
{
    public const string Active = "Active";
    public const string Fulfilled = "Fulfilled";
    public const string Released = "Released";
    public const string Expired = "Expired";
}

public static class InpatientBedLifecycleEventTypes
{
    public const string Reserved = "Reserved";
    public const string ReservationReleased = "ReservationReleased";
    public const string ReservationExpired = "ReservationExpired";
    public const string Occupied = "Occupied";
    public const string TransferredOut = "TransferredOut";
    public const string DischargeReleased = "DischargeReleased";
    public const string CancelledReleased = "CancelledReleased";
    public const string CleaningCompleted = "CleaningCompleted";
    public const string Blocked = "Blocked";
    public const string Unblocked = "Unblocked";
    public const string OutOfService = "OutOfService";
    public const string ReturnedToService = "ReturnedToService";
    public const string BlockedOverrideAssigned = "BlockedOverrideAssigned";
}

public static class InpatientDischargeDispositions
{
    public const string Home = "Home";
    public const string TransferOut = "TransferOut";
    public const string AgainstMedicalAdvice = "AgainstMedicalAdvice";
    public const string Deceased = "Deceased";
    public const string StepDownFacility = "StepDownFacility";

    public static string? Normalize(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "HOME" => Home,
            "TRANSFEROUT" or "TRANSFER_OUT" => TransferOut,
            "AGAINSTMEDICALADVICE" or "AGAINST_MEDICAL_ADVICE" or "AMA" => AgainstMedicalAdvice,
            "DECEASED" => Deceased,
            "STEPDOWNFACILITY" or "STEP_DOWN_FACILITY" => StepDownFacility,
            _ => null
        };
}

public static class InpatientBillingSettlementStatuses
{
    public const string PendingSettlement = "PendingSettlement";
    public const string PartiallySettled = "PartiallySettled";
    public const string Settled = "Settled";
    public const string Waived = "Waived";
}

public sealed record InpatientBedReservationInput(
    Guid? PatientId,
    Guid? AdmissionId,
    int HoldMinutes,
    string Reason);

public sealed record InpatientBedReasonInput(string Reason);

public sealed record InpatientBedReservationDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    Guid WardId,
    Guid RoomId,
    Guid BedId,
    Guid? PatientId,
    Guid? AdmissionId,
    string Status,
    DateTimeOffset ReservedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? ReleasedAtUtc,
    DateTimeOffset? FulfilledAtUtc,
    string Reason,
    string? ReleaseReason);

public sealed record InpatientBedOperationalItemDto(
    Guid DepartmentId,
    string DepartmentName,
    Guid WardId,
    string WardName,
    Guid RoomId,
    string RoomName,
    Guid BedId,
    string BedNumber,
    bool IsActive,
    bool IsOccupied,
    string OperationalStatus,
    string? OperationalStatusReason,
    DateTimeOffset? OperationalStatusUpdatedAtUtc,
    Guid? ActiveReservationId,
    DateTimeOffset? ReservedUntilUtc);

public sealed record InpatientBedOperationalPage(
    IReadOnlyList<InpatientBedOperationalItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record WardOccupancySummaryItemDto(
    Guid DepartmentId,
    string DepartmentName,
    Guid WardId,
    string WardName,
    int TotalBeds,
    int AvailableCount,
    int ReservedCount,
    int OccupiedCount,
    int CleaningCount,
    int BlockedCount,
    int OutOfServiceCount);

public sealed record WardOccupancySummaryResponse(
    Guid HospitalId,
    DateTimeOffset GeneratedAtUtc,
    IReadOnlyList<WardOccupancySummaryItemDto> Wards);

public sealed record InpatientBedLifecycleStatusDto(
    Guid BedId,
    Guid HospitalId,
    Guid DepartmentId,
    Guid WardId,
    Guid RoomId,
    string BedNumber,
    bool IsActive,
    string OperationalStatus,
    string? OperationalStatusReason,
    DateTimeOffset? OperationalStatusUpdatedAtUtc,
    InpatientBedReservationDto? ActiveReservation);

public interface IInpatientBedLifecycleService
{
    Task<InpatientOperationResult<WardOccupancySummaryResponse>> GetWardOccupancySummaryAsync(
        Guid hospitalId,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedOperationalPage>> ListOperationalBedsAsync(
        Guid hospitalId,
        Guid? wardId,
        string? operationalStatus,
        InpatientBedBoardPageRequest request,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> ReserveBedAsync(
        Guid hospitalId,
        Guid bedId,
        InpatientBedReservationInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> ReleaseReservationAsync(
        Guid hospitalId,
        Guid bedId,
        InpatientBedReasonInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> CompleteCleaningAsync(
        Guid hospitalId,
        Guid bedId,
        InpatientBedReasonInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> BlockBedAsync(
        Guid hospitalId,
        Guid bedId,
        InpatientBedReasonInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> UnblockBedAsync(
        Guid hospitalId,
        Guid bedId,
        InpatientBedReasonInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> MarkOutOfServiceAsync(
        Guid hospitalId,
        Guid bedId,
        InpatientBedReasonInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);

    Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> ReturnToServiceAsync(
        Guid hospitalId,
        Guid bedId,
        InpatientBedReasonInput input,
        InpatientActor actor,
        CancellationToken cancellationToken);
}
