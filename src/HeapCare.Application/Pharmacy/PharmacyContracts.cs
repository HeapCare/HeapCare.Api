using HeapCare.Application.Clinical;

namespace HeapCare.Application.Pharmacy;

public static class PharmacyPermissions
{
    public const string DispenseManage = "pharmacy.dispense.manage";
    public const string InventoryRead = "pharmacy.inventory.read";
    public const string InventoryManage = "pharmacy.inventory.manage";
    public const string ReturnManage = "pharmacy.return.manage";
    public const string RecallManage = "pharmacy.recall.manage";
}

public static class PharmacyStockLotStatuses
{
    public const string Active = "Active";
    public const string Quarantined = "Quarantined";
    public const string Recalled = "Recalled";
    public const string Depleted = "Depleted";
}

public static class PharmacyStockMovementTypes
{
    public const string Receipt = "Receipt";
    public const string Reserve = "Reserve";
    public const string ReleaseReservation = "ReleaseReservation";
    public const string Dispense = "Dispense";
    public const string ReturnRestock = "ReturnRestock";
    public const string ReturnWastage = "ReturnWastage";
    public const string RecallQuarantine = "RecallQuarantine";
    public const string Quarantine = "Quarantine";
    public const string ReleaseQuarantine = "ReleaseQuarantine";
    public const string Adjustment = "Adjustment";
    public const string Wastage = "Wastage";
}

public static class PharmacyStockReservationStatuses
{
    public const string Active = "Active";
    public const string Consumed = "Consumed";
    public const string Released = "Released";
    public const string Expired = "Expired";
}

public static class PharmacyInterventionReasonCodes
{
    public const string DosageClarification = "DosageClarification";
    public const string DrugInteraction = "DrugInteraction";
    public const string AllergyAlert = "AllergyAlert";
    public const string DuplicateTherapy = "DuplicateTherapy";
    public const string StockOutSubstitution = "StockOutSubstitution";
    public const string RenalDosing = "RenalDosing";
    public const string Other = "Other";
}

public static class PharmacyInterventionSeverities
{
    public const string Low = "Low";
    public const string Moderate = "Moderate";
    public const string High = "High";
    public const string Critical = "Critical";
}

public static class PharmacyInterventionStatuses
{
    public const string Open = "Open";
    public const string ClarificationRequested = "ClarificationRequested";
    public const string Resolved = "Resolved";
    public const string Dismissed = "Dismissed";
}

public static class PharmacyDispenseStatuses
{
    public const string Completed = "Completed";
    public const string PartiallyReturned = "PartiallyReturned";
    public const string Returned = "Returned";
}

public static class PharmacyReturnModes
{
    public const string PatientReturn = "PatientReturn";
    public const string DispenseReversal = "DispenseReversal";
}

public static class PharmacyReturnDispositions
{
    public const string ReturnRestock = "ReturnRestock";
    public const string ReturnWastage = "ReturnWastage";
}

public static class PharmacyRecallStatuses
{
    public const string Active = "Active";
    public const string Closed = "Closed";
}

public static class PharmacyFulfillmentStatuses
{
    public const string Pending = "Pending";
    public const string PartiallyDispensed = "PartiallyDispensed";
    public const string Dispensed = "Dispensed";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
}

public sealed record PharmacyHandoffQuery(
    string? Status = null,
    string? EventType = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 25);

public sealed record PharmacyHandoffLineItemDto(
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
    decimal PrescribedQuantity,
    decimal DispensedQuantity,
    decimal ReversedQuantity,
    decimal ReturnedQuantity,
    decimal ReservedQuantity,
    decimal RemainingQuantity,
    string? Instructions,
    int SortOrder);

public sealed record PharmacyHandoffQueueItemDto(
    Guid HandoffId,
    Guid PrescriptionId,
    Guid HospitalId,
    Guid DepartmentId,
    Guid PatientId,
    Guid EncounterId,
    string PrescriptionNumber,
    string PrescriptionStatus,
    string EventType,
    string HandoffStatus,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SignedAtUtc,
    DateTimeOffset? ValidUntilUtc,
    DateTimeOffset? AcknowledgedAtUtc,
    string? RejectionReason,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    string FulfillmentStatus,
    int OpenInterventionCount,
    IReadOnlyList<PharmacyHandoffLineItemDto> Items,
    IReadOnlyList<PrescriptionPharmacyHandoffDto> PharmacyHandoffs);

public sealed record PharmacyHandoffPage(
    IReadOnlyList<PharmacyHandoffQueueItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record PharmacyStockLotQuery(
    Guid? MedicationCatalogueItemId = null,
    string? Status = null,
    string? Search = null,
    bool IncludeDepleted = false,
    bool ExpiringSoonOnly = false,
    int Page = 1,
    int PageSize = 25);

public sealed record PharmacyStockLotCreateInput(
    Guid MedicationCatalogueItemId,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal Quantity,
    decimal UnitCost,
    string? VendorReference = null,
    string? GrnReference = null,
    Guid? VendorId = null);

public sealed record PharmacyStockLotAdjustInput(
    decimal QuantityDelta,
    string Reason);

public sealed record PharmacyStockLotQuarantineInput(
    bool Quarantine,
    string Reason);

public sealed record PharmacyStockLotWastageInput(
    decimal Quantity,
    string Reason);

public sealed record PharmacyStockLotDto(
    Guid Id,
    Guid HospitalId,
    Guid MedicationCatalogueItemId,
    string MedicationCode,
    string MedicationDisplayName,
    string GenericName,
    string DosageForm,
    string Strength,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal QuantityOnHand,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    decimal UnitCost,
    string? VendorReference,
    Guid? VendorId,
    string? GrnReference,
    string Status,
    bool IsRecalled,
    bool IsExpired,
    Guid? RecallId,
    string? RecallReason,
    DateTimeOffset? RecalledAtUtc,
    string? QuarantineReason,
    DateTimeOffset ReceivedAtUtc);

public sealed record PharmacyStockLotPage(
    IReadOnlyList<PharmacyStockLotDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record PharmacyStockMovementQuery(
    Guid? StockLotId = null,
    Guid? MedicationCatalogueItemId = null,
    string? MovementType = null,
    int Page = 1,
    int PageSize = 25);

public sealed record PharmacyStockMovementDto(
    Guid Id,
    Guid HospitalId,
    Guid StockLotId,
    string BatchNumber,
    Guid MedicationCatalogueItemId,
    string MedicationCode,
    string MedicationDisplayName,
    string MovementType,
    decimal QuantityDelta,
    decimal ReservedDelta,
    decimal BalanceOnHandAfter,
    decimal BalanceReservedAfter,
    string? ReferenceType,
    Guid? ReferenceId,
    string? Reason,
    string ActorIssuer,
    string ActorSubject,
    DateTimeOffset OccurredAtUtc);

public sealed record PharmacyStockMovementPage(
    IReadOnlyList<PharmacyStockMovementDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record PharmacyStockReservationLineInput(
    Guid PrescriptionItemId,
    decimal Quantity,
    Guid? SubstituteMedicationCatalogueItemId = null);

public sealed record PharmacyStockReservationCreateInput(
    IReadOnlyList<PharmacyStockReservationLineInput> Lines,
    int? ExpiresInMinutes = null);

public sealed record PharmacyStockReservationReleaseInput(string? Reason = null);

public sealed record PharmacyStockReservationDto(
    Guid Id,
    Guid HospitalId,
    Guid PrescriptionId,
    Guid PrescriptionItemId,
    Guid MedicationCatalogueItemId,
    Guid StockLotId,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal QuantityReserved,
    string Status,
    DateTimeOffset ReservedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    string? ResolutionReason);

public sealed record PharmacyInterventionCreateInput(
    Guid? PrescriptionItemId,
    string ReasonCode,
    string Severity,
    string ClinicalNote,
    bool ClarificationRequested = false);

public sealed record PharmacyInterventionResolveInput(
    string Status,
    string ResolutionNote);

public sealed record PharmacyInterventionDto(
    Guid Id,
    Guid HospitalId,
    Guid PrescriptionId,
    Guid? PrescriptionItemId,
    string ReasonCode,
    string Severity,
    string ClarificationStatus,
    string ClinicalNote,
    string? ResolutionNote,
    string RecordedByIssuer,
    string RecordedBySubject,
    DateTimeOffset RecordedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    string? ResolvedByIssuer,
    string? ResolvedBySubject);

public sealed record PharmacyDispenseLineInput(
    Guid PrescriptionItemId,
    decimal Quantity,
    Guid? SubstituteMedicationCatalogueItemId = null,
    string? SubstitutionReason = null,
    string? SubstitutionApprovedBy = null,
    Guid? InterventionId = null,
    Guid? PreferredStockLotId = null);

public sealed record PharmacyDispenseCreateInput(
    IReadOnlyList<PharmacyDispenseLineInput> Lines,
    string? IdempotencyKey = null,
    string? Notes = null);

public sealed record PharmacyDispenseAllocationDto(
    Guid Id,
    Guid StockLotId,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal QuantityAllocated,
    decimal QuantityReturned,
    decimal UnitCost,
    Guid? StockReservationId);

public sealed record PharmacyDispenseItemDto(
    Guid Id,
    Guid PrescriptionItemId,
    Guid PrescribedMedicationCatalogueItemId,
    Guid DispensedMedicationCatalogueItemId,
    string DispensedMedicationCode,
    string DispensedMedicationDisplayName,
    decimal QuantityDispensed,
    decimal QuantityReturned,
    decimal QuantityReversed,
    bool IsSubstitution,
    string? SubstitutionReason,
    string? SubstitutionApprovedBy,
    DateTimeOffset? SubstitutionApprovedAtUtc,
    Guid? InterventionId,
    IReadOnlyList<PharmacyDispenseAllocationDto> Allocations);

public sealed record PharmacyDispenseDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    Guid PatientId,
    Guid PrescriptionId,
    string PrescriptionNumber,
    string DispenseNumber,
    string Status,
    bool IsPartial,
    string DispensedByIssuer,
    string DispensedBySubject,
    DateTimeOffset DispensedAtUtc,
    string? Notes,
    IReadOnlyList<PharmacyDispenseItemDto> Items);

public sealed record PharmacyDispensePage(
    IReadOnlyList<PharmacyDispenseDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record PharmacyDispenseReturnItemInput(
    Guid DispenseAllocationId,
    decimal Quantity,
    string Disposition,
    string? ConditionNote = null);

public sealed record PharmacyDispenseReturnCreateInput(
    string ReturnMode,
    string Reason,
    IReadOnlyList<PharmacyDispenseReturnItemInput> Items);

public sealed record PharmacyDispenseReturnItemDto(
    Guid Id,
    Guid DispenseItemId,
    Guid DispenseAllocationId,
    Guid StockLotId,
    string BatchNumber,
    decimal Quantity,
    string Disposition,
    string? ConditionNote);

public sealed record PharmacyDispenseReturnDto(
    Guid Id,
    Guid HospitalId,
    Guid DispenseId,
    Guid PrescriptionId,
    string ReturnNumber,
    string ReturnMode,
    string Reason,
    string ProcessedByIssuer,
    string ProcessedBySubject,
    DateTimeOffset ProcessedAtUtc,
    IReadOnlyList<PharmacyDispenseReturnItemDto> Items);

public sealed record PharmacyBatchRecallCreateInput(
    Guid? MedicationCatalogueItemId,
    string BatchNumber,
    string Reason,
    string? RegulatoryReference = null);

public sealed record PharmacyBatchRecallCloseInput(string ClosureNotes);

public sealed record PharmacyBatchRecallDto(
    Guid Id,
    Guid HospitalId,
    Guid? MedicationCatalogueItemId,
    string? MedicationCode,
    string? MedicationDisplayName,
    string BatchNumber,
    string RecallNumber,
    string Reason,
    string? RegulatoryReference,
    string Status,
    int LotsQuarantinedCount,
    decimal UnitsQuarantined,
    string InitiatedByIssuer,
    string InitiatedBySubject,
    DateTimeOffset InitiatedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    string? ClosedByIssuer,
    string? ClosedBySubject,
    string? ClosureNotes);

public sealed record PharmacyBatchRecallPage(
    IReadOnlyList<PharmacyBatchRecallDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record PharmacyRecallAffectedDispenseDto(
    Guid DispenseId,
    string DispenseNumber,
    DateTimeOffset DispensedAtUtc,
    Guid PrescriptionId,
    string PrescriptionNumber,
    Guid PatientId,
    Guid DepartmentId,
    Guid StockLotId,
    string BatchNumber,
    Guid MedicationCatalogueItemId,
    string MedicationCode,
    string MedicationDisplayName,
    decimal QuantityAllocated,
    decimal QuantityReturned,
    decimal NetQuantityWithPatient);

public sealed record PharmacyResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static PharmacyResult<T> Success(T value) => new(value, null, 200);
    public static PharmacyResult<T> Created(T value) => new(value, null, 201);
    public static PharmacyResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public interface IPharmacyService
{
    Task<PharmacyResult<PharmacyHandoffPage>> ListHandoffsAsync(
        Guid hospitalId, PharmacyHandoffQuery query, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyStockLotPage>> ListStockLotsAsync(
        Guid hospitalId, PharmacyStockLotQuery query, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyStockLotDto>> ReceiveStockLotAsync(
        Guid hospitalId, PharmacyStockLotCreateInput input, OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyStockLotDto>> AdjustStockLotAsync(
        Guid hospitalId, Guid lotId, PharmacyStockLotAdjustInput input, OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyStockLotDto>> QuarantineStockLotAsync(
        Guid hospitalId, Guid lotId, PharmacyStockLotQuarantineInput input, OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyStockLotDto>> RecordLotWastageAsync(
        Guid hospitalId, Guid lotId, PharmacyStockLotWastageInput input, OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyStockMovementPage>> ListStockMovementsAsync(
        Guid hospitalId, PharmacyStockMovementQuery query, CancellationToken cancellationToken);

    Task<PharmacyResult<IReadOnlyList<PharmacyStockReservationDto>>> ListPrescriptionReservationsAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken);

    Task<PharmacyResult<IReadOnlyList<PharmacyStockReservationDto>>> CreateReservationsAsync(
        Guid hospitalId, Guid prescriptionId, PharmacyStockReservationCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyStockReservationDto>> ReleaseReservationAsync(
        Guid hospitalId, Guid prescriptionId, Guid reservationId, PharmacyStockReservationReleaseInput? input,
        OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<IReadOnlyList<PharmacyInterventionDto>>> ListInterventionsAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyInterventionDto>> CreateInterventionAsync(
        Guid hospitalId, Guid prescriptionId, PharmacyInterventionCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyInterventionDto>> ResolveInterventionAsync(
        Guid hospitalId, Guid prescriptionId, Guid interventionId, PharmacyInterventionResolveInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyDispenseDto>> CreateDispenseAsync(
        Guid hospitalId, Guid prescriptionId, PharmacyDispenseCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<IReadOnlyList<PharmacyDispenseDto>>> ListPrescriptionDispensesAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyDispensePage>> ListHospitalDispensesAsync(
        Guid hospitalId, string? status, string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyDispenseDto>> GetDispenseAsync(
        Guid hospitalId, Guid dispenseId, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyDispenseReturnDto>> CreateDispenseReturnAsync(
        Guid hospitalId, Guid dispenseId, PharmacyDispenseReturnCreateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyBatchRecallPage>> ListRecallsAsync(
        Guid hospitalId, string? status, int page, int pageSize, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyBatchRecallDto>> InitiateRecallAsync(
        Guid hospitalId, PharmacyBatchRecallCreateInput input, OpdEncounterActor actor, CancellationToken cancellationToken);

    Task<PharmacyResult<IReadOnlyList<PharmacyRecallAffectedDispenseDto>>> GetRecallAffectedDispensesAsync(
        Guid hospitalId, Guid recallId, CancellationToken cancellationToken);

    Task<PharmacyResult<PharmacyBatchRecallDto>> CloseRecallAsync(
        Guid hospitalId, Guid recallId, PharmacyBatchRecallCloseInput input, OpdEncounterActor actor, CancellationToken cancellationToken);
}
