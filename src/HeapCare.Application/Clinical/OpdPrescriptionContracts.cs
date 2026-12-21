namespace HeapCare.Application.Clinical;

public static class PrescriptionPermissions
{
    public const string Read = "prescription.read";
    public const string Manage = "prescription.manage";
    public const string Sign = "prescription.sign";
    public const string Cancel = "prescription.cancel";
    public const string CatalogueRead = "medication.catalogue.read";
    public const string CatalogueManage = "medication.catalogue.manage";
    public const string PharmacyInboxRead = "pharmacy.prescription.read";
    public const string PharmacyInboxManage = "pharmacy.prescription.manage";
}

public static class PrescriptionPrivilegeCodes
{
    public const string Sign = "opd.prescription.sign";
    public const string Cancel = "opd.prescription.cancel";
}

public static class PrescriptionStatuses
{
    public const string Draft = "Draft";
    public const string Signed = "Signed";
    public const string Cancelled = "Cancelled";
}

public static class PrescriptionHandoffStatuses
{
    public const string Pending = "Pending";
    public const string Acknowledged = "Acknowledged";
    public const string Rejected = "Rejected";
}

public static class PrescriptionHandoffEvents
{
    public const string Signed = "PrescriptionSigned";
    public const string Cancelled = "PrescriptionCancelled";
}

public sealed record MedicationCatalogueCreateInput(
    string Code,
    string DisplayName,
    string GenericName,
    string? BrandName,
    string DosageForm,
    string Strength,
    string DefaultRoute);

public sealed record MedicationCatalogueItemDto(
    Guid Id,
    Guid HospitalId,
    string Code,
    string DisplayName,
    string GenericName,
    string? BrandName,
    string DosageForm,
    string Strength,
    string DefaultRoute,
    bool IsActive);

public sealed record MedicationCataloguePage(
    IReadOnlyList<MedicationCatalogueItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record OpdPrescriptionItemInput(
    Guid MedicationCatalogueItemId,
    string Dose,
    string Route,
    string Frequency,
    int DurationDays,
    decimal Quantity,
    string? Instructions);

public sealed record OpdPrescriptionCreateInput(
    Guid EncounterId,
    Guid? ReissueOfPrescriptionId,
    IReadOnlyList<OpdPrescriptionItemInput> Items);

public sealed record OpdPrescriptionDraftUpdateInput(
    IReadOnlyList<OpdPrescriptionItemInput> Items);

public sealed record OpdPrescriptionCancelInput(string Reason);

public sealed record OpdPrescriptionHandoffDecisionInput(string? Reason = null);

public sealed record OpdPrescriptionItemDto(
    Guid Id,
    Guid MedicationCatalogueItemId,
    string MedicationCode,
    string MedicationDisplayName,
    string GenericName,
    string? BrandName,
    string DosageForm,
    string Strength,
    string Dose,
    string Route,
    string Frequency,
    int DurationDays,
    decimal Quantity,
    string? Instructions,
    int SortOrder);

public sealed record PrescriptionPharmacyHandoffDto(
    Guid Id,
    string EventType,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? AcknowledgedAtUtc);

public sealed record OpdPrescriptionDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    Guid PatientId,
    Guid EncounterId,
    string PrescriptionNumber,
    string Status,
    Guid? ReissueOfPrescriptionId,
    string PrescriberIssuer,
    string PrescriberSubject,
    Guid? PrescriberStaffProfileId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SignedAtUtc,
    string? SignedByIssuer,
    string? SignedBySubject,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByIssuer,
    string? CancelledBySubject,
    string? CancellationReason,
    IReadOnlyList<OpdPrescriptionItemDto> Items,
    IReadOnlyList<PrescriptionPharmacyHandoffDto> PharmacyHandoffs);

public sealed record OpdPrescriptionHistoryQuery(
    Guid? DepartmentId = null,
    int Page = 1,
    int PageSize = 25)
{
    public int SafePageSize => PageSize < 1 ? 25 : Math.Min(PageSize, 100);
    public int SafePage => Page < 1 ? 1 : Math.Min(Page, int.MaxValue / SafePageSize);
    public int Skip => (SafePage - 1) * SafePageSize;
}

/// <summary>
/// Minimum-data read-only Patient Chart view. Patient, encounter, hospital,
/// department and prescriber identity keys are deliberately excluded.
/// Only signed and cancelled prescription snapshots are returned.
/// </summary>
public sealed record OpdPrescriptionHistoryLineDto(
    Guid Id,
    string MedicationDisplayName,
    string GenericName,
    string? BrandName,
    string DosageForm,
    string Strength,
    string Dose,
    string Route,
    string Frequency,
    int DurationDays,
    decimal Quantity,
    string? Instructions);

public sealed record OpdPrescriptionHistoryItemDto(
    Guid Id,
    string Status,
    DateTimeOffset? SignedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    Guid? ReissueOfPrescriptionId,
    IReadOnlyList<OpdPrescriptionHistoryLineDto> Items);

public sealed record OpdPrescriptionHistoryPage(
    IReadOnlyList<OpdPrescriptionHistoryItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record OpdPrescriptionResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static OpdPrescriptionResult<T> Success(T value) => new(value, null, 200);
    public static OpdPrescriptionResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface IOpdPrescriptionService
{
    Task<OpdPrescriptionResult<MedicationCataloguePage>> ListMedicationCatalogueAsync(
        Guid hospitalId, string? search, int page, int pageSize, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<MedicationCatalogueItemDto>> CreateMedicationCatalogueItemAsync(
        Guid hospitalId, MedicationCatalogueCreateInput input, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<MedicationCatalogueItemDto>> DeactivateMedicationCatalogueItemAsync(
        Guid hospitalId, Guid itemId, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionDto>> CreateDraftAsync(
        Guid hospitalId, OpdPrescriptionCreateInput input, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionDto>> GetAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<IReadOnlyList<OpdPrescriptionDto>>> ListForEncounterAsync(
        Guid hospitalId, Guid encounterId, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionHistoryPage>> ListPatientHistoryAsync(
        Guid hospitalId, Guid patientId, OpdPrescriptionHistoryQuery query, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionDto>> UpdateDraftAsync(
        Guid hospitalId, Guid prescriptionId, OpdPrescriptionDraftUpdateInput input, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionDto>> SignAsync(
        Guid hospitalId, Guid prescriptionId, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionDto>> CancelAsync(
        Guid hospitalId, Guid prescriptionId, OpdPrescriptionCancelInput input, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionDto>> AcknowledgePharmacyHandoffAsync(
        Guid hospitalId, Guid prescriptionId, Guid handoffId, OpdEncounterActor actor, CancellationToken cancellationToken);
    Task<OpdPrescriptionResult<OpdPrescriptionDto>> RejectPharmacyHandoffAsync(
        Guid hospitalId, Guid prescriptionId, Guid handoffId, OpdPrescriptionHandoffDecisionInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken);
}
