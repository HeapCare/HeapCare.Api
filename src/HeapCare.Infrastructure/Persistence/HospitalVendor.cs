namespace HeapCare.Infrastructure.Persistence;

public sealed class HospitalVendor : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}
