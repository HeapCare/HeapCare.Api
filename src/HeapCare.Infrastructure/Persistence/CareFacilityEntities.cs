namespace HeapCare.Infrastructure.Persistence;

public static class CareFacilityKinds
{
    public const string Hospital = "Hospital";
    public const string Clinic = "Clinic";
}

public static class FacilitySiteKinds
{
    public const string Hospital = "Hospital";
    public const string Campus = "Campus";
    public const string Branch = "Branch";
    public const string Clinic = "Clinic";
}

/// <summary>
/// Operational owner of patient registrations, encounters, appointments, queues and billing.
/// HospitalId-based modules remain on their compatibility contracts until separately migrated.
/// </summary>
public sealed class CareFacility : TenantOwnedEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public string Kind { get; set; } = CareFacilityKinds.Hospital;
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Compatibility link to the existing Hospital aggregate. Required for Hospital kind;
    /// null for an independent outpatient Clinic. It is not the FacilitySite identifier.
    /// </summary>
    public Guid? LegacyHospitalId { get; set; }

    public ICollection<CareFacilitySite> Sites { get; set; } = [];
}

/// <summary>
/// Physical care-delivery location. Site parentage is descriptive and grants no access inheritance.
/// </summary>
public sealed class FacilitySite : TenantOwnedEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public string SiteKind { get; set; } = FacilitySiteKinds.Hospital;
    public Guid? ParentSiteId { get; set; }
    public string? TimeZoneId { get; set; }
    public bool IsActive { get; set; } = true;

    public FacilitySite? ParentSite { get; set; }
    public ICollection<FacilitySite> ChildSites { get; set; } = [];
    public ICollection<CareFacilitySite> CareFacilities { get; set; } = [];
}

/// <summary>
/// Explicit many-to-many relationship. Shared physical locations do not merge the
/// operational, patient, staff, clinical or financial ownership of linked CareFacilities.
/// </summary>
public sealed class CareFacilitySite : TenantOwnedEntity
{
    public Guid CareFacilityId { get; set; }
    public CareFacility CareFacility { get; set; } = null!;

    public Guid FacilitySiteId { get; set; }
    public FacilitySite FacilitySite { get; set; } = null!;

    public bool IsPrimary { get; set; }
}
