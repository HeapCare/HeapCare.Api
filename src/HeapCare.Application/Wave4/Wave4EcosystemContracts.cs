namespace HeapCare.Application.Wave4;

public static class Wave4Permissions
{
    public const string MpiMergeManage = "patient.mpi.merge.manage";
    public const string WaitlistManage = "appointment.waitlist.manage";
    public const string CommunicationManage = "crm.communication.manage";
    public const string TelemedicineManage = "telemedicine.session.manage";
    public const string InteropManage = "interop.exchange.manage";
    public const string HrRosterManage = "hr.roster.manage";
    public const string PortalManage = "portal.link.manage";
    public const string AiAssistManage = "ai.assist.manage";
    public const string IotTelemetryManage = "iot.device.manage";
}

public sealed record MpiMergeRequestDto(Guid Id, Guid HospitalId, Guid SourcePatientId, Guid TargetPatientId, string Status, string Reason, string RequestedBySubject, string? ReviewedBySubject);
public sealed record CreateMpiMergeRequestInput(Guid SourcePatientId, Guid TargetPatientId, string Reason);
public sealed record ReviewMpiMergeRequestInput(string Decision, string Notes);

public sealed record WaitlistEntryDto(Guid Id, Guid HospitalId, Guid PatientId, Guid DepartmentId, DateOnly PreferredDate, string Priority, string Status);
public sealed record CreateWaitlistEntryInput(Guid PatientId, Guid DepartmentId, DateOnly PreferredDate, string Priority);

public sealed record CommunicationLogDto(Guid Id, Guid HospitalId, Guid PatientId, string Channel, string PurposeCode, bool ConsentVerified, string Status, DateTimeOffset LoggedAtUtc);
public sealed record CreateCommunicationLogInput(Guid PatientId, string Channel, string PurposeCode, bool ConsentVerified);

public sealed record TelemedicineSessionDto(Guid Id, Guid HospitalId, Guid PatientId, string ClinicianSubject, DateTimeOffset ScheduledAtUtc, bool ConsentVerified, string Status);
public sealed record CreateTelemedicineSessionInput(Guid PatientId, string ClinicianSubject, DateTimeOffset ScheduledAtUtc, bool ConsentVerified);

public sealed record InteropMessageDto(Guid Id, Guid HospitalId, string Standard, string Direction, string ResourceType, string ExternalRef, string Status, DateTimeOffset CreatedAtUtc);
public sealed record CreateInteropMessageInput(string Standard, string Direction, string ResourceType, string ExternalRef);

public sealed record HrRosterEntryDto(Guid Id, Guid HospitalId, string StaffSubject, string ShiftCode, DateOnly ShiftDate, string Status);
public sealed record CreateHrRosterEntryInput(string StaffSubject, string ShiftCode, DateOnly ShiftDate);
public sealed record UpdateHrRosterStatusInput(string Status);

public sealed record PortalLinkRequestDto(Guid Id, Guid HospitalId, Guid PatientId, string Channel, string Status);
public sealed record CreatePortalLinkRequestInput(Guid PatientId, string Channel);
public sealed record ReviewPortalLinkRequestInput(string Decision);
public sealed record PatientPortalAppointmentSummaryDto(Guid AppointmentId, Guid HospitalId, string DepartmentName, DateTimeOffset StartsAtUtc, string Status);

public sealed record AiAssistSuggestionDto(Guid Id, Guid HospitalId, Guid PatientId, string Category, string SuggestionText, string HumanReviewStatus, string? ReviewedBySubject);
public sealed record CreateAiAssistSuggestionInput(Guid PatientId, string Category, string SuggestionText);
public sealed record ReviewAiAssistSuggestionInput(string Decision, string ReviewNotes);

public sealed record IotDeviceReadingDto(Guid Id, Guid HospitalId, Guid? PatientId, string DeviceCode, string MetricType, decimal Value, string Unit, string ReviewStatus);
public sealed record RecordIotDeviceReadingInput(Guid? PatientId, string DeviceCode, string MetricType, decimal Value, string Unit);

public sealed record Wave4Result<T>(bool IsSuccess, T? Value, string? Error, int StatusCode)
{
    public static Wave4Result<T> Ok(T value) => new(true, value, null, 200);
    public static Wave4Result<T> Created(T value) => new(true, value, null, 201);
    public static Wave4Result<T> Fail(string error, int statusCode = 400) => new(false, default, error, statusCode);
}

public interface IWave4EcosystemService
{
    Task<Wave4Result<MpiMergeRequestDto>> CreateMpiMergeAsync(Guid hospitalId, CreateMpiMergeRequestInput input, string actor, CancellationToken ct);
    Task<Wave4Result<MpiMergeRequestDto>> ReviewMpiMergeAsync(Guid hospitalId, Guid mergeId, ReviewMpiMergeRequestInput input, string actor, CancellationToken ct);

    Task<Wave4Result<IReadOnlyList<WaitlistEntryDto>>> ListWaitlistAsync(Guid hospitalId, CancellationToken ct);
    Task<Wave4Result<WaitlistEntryDto>> CreateWaitlistAsync(Guid hospitalId, CreateWaitlistEntryInput input, string actor, CancellationToken ct);

    Task<Wave4Result<CommunicationLogDto>> LogCommunicationAsync(Guid hospitalId, CreateCommunicationLogInput input, string actor, CancellationToken ct);
    Task<Wave4Result<TelemedicineSessionDto>> CreateTelemedicineSessionAsync(Guid hospitalId, CreateTelemedicineSessionInput input, string actor, CancellationToken ct);
    Task<Wave4Result<InteropMessageDto>> QueueInteropMessageAsync(Guid hospitalId, CreateInteropMessageInput input, string actor, CancellationToken ct);

    // Gated modules (M22, M23, M38, M39)
    Task<Wave4Result<IReadOnlyList<HrRosterEntryDto>>> ListHrRosterAsync(Guid hospitalId, DateOnly? shiftDate, CancellationToken ct);
    Task<Wave4Result<HrRosterEntryDto>> CreateHrRosterAsync(Guid hospitalId, CreateHrRosterEntryInput input, string actor, CancellationToken ct);
    Task<Wave4Result<HrRosterEntryDto>> UpdateHrRosterStatusAsync(Guid hospitalId, Guid entryId, UpdateHrRosterStatusInput input, string actor, CancellationToken ct);
    Task<Wave4Result<IReadOnlyList<PortalLinkRequestDto>>> ListPortalLinksAsync(Guid hospitalId, CancellationToken ct);
    Task<Wave4Result<PortalLinkRequestDto>> CreatePortalLinkAsync(Guid hospitalId, CreatePortalLinkRequestInput input, string actor, CancellationToken ct);
    Task<Wave4Result<PortalLinkRequestDto>> ReviewPortalLinkAsync(Guid hospitalId, Guid requestId, ReviewPortalLinkRequestInput input, string actor, CancellationToken ct);
    Task<Wave4Result<IReadOnlyList<PatientPortalAppointmentSummaryDto>>> ListPatientPortalAppointmentsAsync(Guid hospitalId, Guid patientId, CancellationToken ct);
    Task<Wave4Result<AiAssistSuggestionDto>> CreateAiSuggestionAsync(Guid hospitalId, CreateAiAssistSuggestionInput input, string actor, CancellationToken ct);
    Task<Wave4Result<AiAssistSuggestionDto>> ReviewAiSuggestionAsync(Guid hospitalId, Guid suggestionId, ReviewAiAssistSuggestionInput input, string actor, CancellationToken ct);
    Task<Wave4Result<IotDeviceReadingDto>> RecordIotReadingAsync(Guid hospitalId, RecordIotDeviceReadingInput input, string actor, CancellationToken ct);
}
