namespace HeapCare.Infrastructure.Persistence;

public sealed class MedicationCatalogueItem : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string GenericName { get; set; } = string.Empty;
    public string? BrandName { get; set; }
    public string DosageForm { get; set; } = string.Empty;
    public string Strength { get; set; } = string.Empty;
    public string DefaultRoute { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class OpdPrescription : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid PatientId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid? PrescriberStaffProfileId { get; set; }
    public string PrescriptionNumber { get; set; } = string.Empty;
    public string Status { get; set; } = "Draft";
    public Guid? ReissueOfPrescriptionId { get; set; }
    public string PrescriberIssuer { get; set; } = string.Empty;
    public string PrescriberSubject { get; set; } = string.Empty;
    public DateTimeOffset? SignedAtUtc { get; set; }
    public string? SignedByIssuer { get; set; }
    public string? SignedBySubject { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledByIssuer { get; set; }
    public string? CancelledBySubject { get; set; }
    public string? CancellationReason { get; set; }
}

public sealed class OpdPrescriptionItem : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PrescriptionId { get; set; }
    public Guid MedicationCatalogueItemId { get; set; }
    public string MedicationCode { get; set; } = string.Empty;
    public string MedicationDisplayName { get; set; } = string.Empty;
    public string GenericName { get; set; } = string.Empty;
    public string? BrandName { get; set; }
    public string DosageForm { get; set; } = string.Empty;
    public string Strength { get; set; } = string.Empty;
    public string Dose { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public string Frequency { get; set; } = string.Empty;
    public int DurationDays { get; set; }
    public decimal Quantity { get; set; }
    public string? Instructions { get; set; }
    public int SortOrder { get; set; }
    public bool IsVoided { get; set; }
}

public sealed class PrescriptionPharmacyHandoff : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid PrescriptionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid EncounterId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public DateTimeOffset? AcknowledgedAtUtc { get; set; }
    public string? AcknowledgedByIssuer { get; set; }
    public string? AcknowledgedBySubject { get; set; }
    public string? RejectionReason { get; set; }
}
