namespace HeapCare.Application.Facilities;

public sealed record FacilitySiteDto(
    Guid Id,
    string Name,
    string? Code,
    string SiteKind,
    Guid? ParentSiteId,
    string? TimeZoneId,
    bool IsActive,
    IReadOnlyList<CareFacilitySiteDto> CareFacilities);

public sealed record CareFacilitySiteDto(
    Guid CareFacilityId,
    string Name,
    string Kind,
    bool IsPrimary);

public sealed record FacilitySiteInput(
    string? Name,
    string? Code,
    string? SiteKind,
    Guid? ParentSiteId,
    string? TimeZoneId,
    bool IsActive = true);

public sealed record FacilitySiteCareFacilityInput(bool IsPrimary = false);

public interface IFacilitySiteAdministrationService
{
    Task<FacilityResult<PagedResult<FacilitySiteDto>>> ListAsync(
        PageRequest page,
        CancellationToken cancellationToken);

    Task<FacilityResult<FacilitySiteDto>> GetAsync(
        Guid siteId,
        CancellationToken cancellationToken);

    Task<FacilityResult<FacilitySiteDto>> CreateAsync(
        FacilitySiteInput input,
        CancellationToken cancellationToken);

    Task<FacilityResult<FacilitySiteDto>> UpdateAsync(
        Guid siteId,
        FacilitySiteInput input,
        CancellationToken cancellationToken);

    Task<FacilityResult<FacilitySiteDto>> LinkCareFacilityAsync(
        Guid siteId,
        Guid careFacilityId,
        FacilitySiteCareFacilityInput input,
        CancellationToken cancellationToken);
}
