namespace HeapCare.Infrastructure.Persistence;

public sealed class PharmacyStockLot : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid MedicationCatalogueItemId { get; set; }
    public string MedicationCode { get; set; } = string.Empty;
    public string MedicationDisplayName { get; set; } = string.Empty;
    public string GenericName { get; set; } = string.Empty;
    public string DosageForm { get; set; } = string.Empty;
    public string Strength { get; set; } = string.Empty;
    public string BatchNumber { get; set; } = string.Empty;
    public DateOnly ExpiryDate { get; set; }
    public decimal QuantityOnHand { get; set; }
    public decimal ReservedQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public string? VendorReference { get; set; }
    public Guid? VendorId { get; set; }
    public string? GrnReference { get; set; }
    public string Status { get; set; } = "Active";
    public bool IsRecalled { get; set; }
    public Guid? RecallId { get; set; }
    public string? RecallReason { get; set; }
    public DateTimeOffset? RecalledAtUtc { get; set; }
    public string? QuarantineReason { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; }
    public string ReceivedByIssuer { get; set; } = string.Empty;
    public string ReceivedBySubject { get; set; } = string.Empty;
}

public sealed class PharmacyStockMovement : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid StockLotId { get; set; }
    public Guid MedicationCatalogueItemId { get; set; }
    public string MovementType { get; set; } = string.Empty;
    public decimal QuantityDelta { get; set; }
    public decimal ReservedDelta { get; set; }
    public decimal BalanceOnHandAfter { get; set; }
    public decimal BalanceReservedAfter { get; set; }
    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }
    public string? Reason { get; set; }
    public string ActorIssuer { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class PharmacyStockReservation : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PrescriptionId { get; set; }
    public Guid PrescriptionItemId { get; set; }
    public Guid MedicationCatalogueItemId { get; set; }
    public Guid StockLotId { get; set; }
    public decimal QuantityReserved { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset ReservedAtUtc { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public string ReservedByIssuer { get; set; } = string.Empty;
    public string ReservedBySubject { get; set; } = string.Empty;
    public string? ResolutionReason { get; set; }
}

public sealed class PharmacyIntervention : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PrescriptionId { get; set; }
    public Guid? PrescriptionItemId { get; set; }
    public string ReasonCode { get; set; } = string.Empty;
    public string Severity { get; set; } = "Moderate";
    public string ClarificationStatus { get; set; } = "Open";
    public string ClinicalNote { get; set; } = string.Empty;
    public string? ResolutionNote { get; set; }
    public string RecordedByIssuer { get; set; } = string.Empty;
    public string RecordedBySubject { get; set; } = string.Empty;
    public DateTimeOffset RecordedAtUtc { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public string? ResolvedByIssuer { get; set; }
    public string? ResolvedBySubject { get; set; }
}

public sealed class PharmacyDispense : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid PatientId { get; set; }
    public Guid PrescriptionId { get; set; }
    public string DispenseNumber { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public string Status { get; set; } = "Completed";
    public bool IsPartial { get; set; }
    public string DispensedByIssuer { get; set; } = string.Empty;
    public string DispensedBySubject { get; set; } = string.Empty;
    public DateTimeOffset DispensedAtUtc { get; set; }
    public string? Notes { get; set; }
}

public sealed class PharmacyDispenseItem : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DispenseId { get; set; }
    public Guid PrescriptionItemId { get; set; }
    public Guid PrescribedMedicationCatalogueItemId { get; set; }
    public Guid DispensedMedicationCatalogueItemId { get; set; }
    public string DispensedMedicationCode { get; set; } = string.Empty;
    public string DispensedMedicationDisplayName { get; set; } = string.Empty;
    public decimal QuantityDispensed { get; set; }
    public decimal QuantityReturned { get; set; }
    public decimal QuantityReversed { get; set; }
    public bool IsSubstitution { get; set; }
    public string? SubstitutionReason { get; set; }
    public string? SubstitutionApprovedBy { get; set; }
    public string? SubstitutionApprovedByIssuer { get; set; }
    public string? SubstitutionApprovedBySubject { get; set; }
    public DateTimeOffset? SubstitutionApprovedAtUtc { get; set; }
    public Guid? InterventionId { get; set; }
}

public sealed class PharmacyDispenseAllocation : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DispenseId { get; set; }
    public Guid DispenseItemId { get; set; }
    public Guid StockLotId { get; set; }
    public string BatchNumber { get; set; } = string.Empty;
    public DateOnly ExpiryDate { get; set; }
    public decimal QuantityAllocated { get; set; }
    public decimal QuantityReturned { get; set; }
    public decimal UnitCost { get; set; }
    public Guid? StockReservationId { get; set; }
}

public sealed class PharmacyDispenseReturn : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DispenseId { get; set; }
    public Guid PrescriptionId { get; set; }
    public string ReturnNumber { get; set; } = string.Empty;
    public string ReturnMode { get; set; } = "PatientReturn";
    public string Reason { get; set; } = string.Empty;
    public string ProcessedByIssuer { get; set; } = string.Empty;
    public string ProcessedBySubject { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAtUtc { get; set; }
}

public sealed class PharmacyDispenseReturnItem : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid ReturnId { get; set; }
    public Guid DispenseItemId { get; set; }
    public Guid DispenseAllocationId { get; set; }
    public Guid StockLotId { get; set; }
    public decimal Quantity { get; set; }
    public string Disposition { get; set; } = "ReturnRestock";
    public string? ConditionNote { get; set; }
}

public sealed class PharmacyBatchRecall : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid? MedicationCatalogueItemId { get; set; }
    public string BatchNumber { get; set; } = string.Empty;
    public string RecallNumber { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string? RegulatoryReference { get; set; }
    public string Status { get; set; } = "Active";
    public int LotsQuarantinedCount { get; set; }
    public decimal UnitsQuarantined { get; set; }
    public string InitiatedByIssuer { get; set; } = string.Empty;
    public string InitiatedBySubject { get; set; } = string.Empty;
    public DateTimeOffset InitiatedAtUtc { get; set; }
    public DateTimeOffset? ClosedAtUtc { get; set; }
    public string? ClosedByIssuer { get; set; }
    public string? ClosedBySubject { get; set; }
    public string? ClosureNotes { get; set; }
}
