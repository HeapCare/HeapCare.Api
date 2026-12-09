namespace HeapCare.Application.Facilities;

public sealed record CareFacilitySiteDto(
    Guid Id,
    Guid CareFacilityId,
    string CareFacilityName,
    string CareFacilityKind,
    bool IsPrimary);

public sealed record FacilitySiteDto(
    Guid Id,
    string Name,
    string? Code,
    string SiteKind,
    Guid? ParentSiteId,
    string? TimeZoneId,
    bool IsActive,
    IReadOnlyList<CareFacilitySiteDto> CareFacilities);

public sealed record FacilitySiteInput(
    string? Name,
    string? Code,
    string? SiteKind,
    Guid? ParentSiteId = null,
    string? TimeZoneId = null,
    bool? IsActive = null);

public sealed record FacilitySiteCareFacilityLinkInput(Guid CareFacilityId);

/// <summary>
/// Tenant-wide organization-registry operations for physical care-delivery sites.
/// These operations do not grant access to records associated with a site.
/// </summary>
public interface IFacilitySiteService
{
    Task<FacilityResult<PagedResult<FacilitySiteDto>>> ListSites(
        PageRequest page,
        CancellationToken cancellationToken);

    Task<FacilityResult<FacilitySiteDto>> GetSite(
        Guid id,
        CancellationToken cancellationToken);

    Task<FacilityResult<FacilitySiteDto>> CreateSite(
        FacilitySiteInput input,
        CancellationToken cancellationToken);

    Task<FacilityResult<FacilitySiteDto>> UpdateSite(
        Guid id,
        FacilitySiteInput input,
        CancellationToken cancellationToken);

    Task<FacilityResult<CareFacilitySiteDto>> LinkCareFacility(
        Guid siteId,
        FacilitySiteCareFacilityLinkInput input,
        CancellationToken cancellationToken);
}
