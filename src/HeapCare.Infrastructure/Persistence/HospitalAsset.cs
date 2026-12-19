namespace HeapCare.Infrastructure.Persistence;

public sealed class HospitalAsset : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string AssetTag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public DateOnly? AcquiredOn { get; set; }
    public string? Location { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<HospitalAssetServiceRecord> ServiceRecords { get; set; } = [];
}
