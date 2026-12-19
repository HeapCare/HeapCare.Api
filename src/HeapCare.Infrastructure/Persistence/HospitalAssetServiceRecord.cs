namespace HeapCare.Infrastructure.Persistence;

public sealed class HospitalAssetServiceRecord : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid HospitalAssetId { get; set; }
    public HospitalAsset HospitalAsset { get; set; } = null!;
    public string ActivityType { get; set; } = string.Empty;
    public string? ReferenceNumber { get; set; }
    public string? ProviderName { get; set; }
    public DateOnly PerformedOn { get; set; }
    public DateOnly? NextDueOn { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string? Notes { get; set; }
}
