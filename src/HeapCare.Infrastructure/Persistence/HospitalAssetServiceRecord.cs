namespace HeapCare.Infrastructure.Persistence;

/// <summary>
/// Immutable inventory-only record of a service activity performed against one hospital asset.
/// It is not a calibration certificate, maintenance approval, safety state or device-use authorization.
/// </summary>
public sealed class HospitalAssetServiceRecord : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid HospitalAssetId { get; set; }
    public HospitalAsset HospitalAsset { get; set; } = null!;
    public string ActivityType { get; set; } = string.Empty;
    public string? ReferenceNumber { get; set; }
    public string? ProviderName { get; set; }
    // Dates describe an inventory history entry only; they do not enforce equipment-use or clinical safety policy.
    public DateOnly PerformedOn { get; set; }
    // A next-due date is informational only and never changes the asset's operational state.
    public DateOnly? NextDueOn { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string? Notes { get; set; }
}
