using HeapCare.Application.Facilities;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Facilities;

/// <summary>
/// Tenant-wide physical-site administration. These operations require the dedicated
/// system-only FacilitySite permissions on a Tenant-scoped assignment; legacy
/// facility.read/write permissions do not authorize access to this registry.
/// </summary>
public sealed class FacilitySiteService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IFacilitySiteService
{
    public async Task<FacilityResult<PagedResult<FacilitySiteDto>>> ListAsync(
        PageRequest page,
        CancellationToken ct)
    {
        if (!CanAccessTenant(TenantPermissions.FacilitySiteRead))
            return Failure<PagedResult<FacilitySiteDto>>(
                "A Tenant-scoped FacilitySite read assignment is required.", 403);

        var query = db.FacilitySites.AsNoTracking();
        var total = await query.CountAsync(ct);
        var sites = await query
            .OrderBy(site => site.Name)
            .ThenBy(site => site.Id)
            .Skip(page.Skip)
            .Take(page.SafePageSize)
            .ToListAsync(ct);

        var siteIds = sites.Select(site => site.Id).ToArray();
        var associations = await db.CareFacilitySites
            .AsNoTracking()
            .Where(link => siteIds.Contains(link.FacilitySiteId))
            .OrderBy(link => link.CareFacilityId)
            .ThenBy(link => link.FacilitySiteId)
            .Select(link => new CareFacilitySiteDto(
                link.Id, link.CareFacilityId, link.FacilitySiteId, link.IsPrimary))
            .ToListAsync(ct);

        var bySite = associations
            .GroupBy(link => link.FacilitySiteId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CareFacilitySiteDto>)group.ToArray());

        var items = sites.Select(site => ToDto(
            site,
            bySite.GetValueOrDefault(site.Id) ?? Array.Empty<CareFacilitySiteDto>()))
            .ToArray();

        return FacilityResult<PagedResult<FacilitySiteDto>>.Success(
            new(items, page.SafePage, page.SafePageSize, total));
    }

    public async Task<FacilityResult<FacilitySiteDto>> GetAsync(
        Guid siteId,
        CancellationToken ct)
    {
        if (!CanAccessTenant(TenantPermissions.FacilitySiteRead))
            return Failure<FacilitySiteDto>(
                "A Tenant-scoped FacilitySite read assignment is required.", 403);

        var site = await db.FacilitySites.AsNoTracking()
            .FirstOrDefaultAsync(value => value.Id == siteId, ct);
        if (site is null)
            return NotFound<FacilitySiteDto>();

        return FacilityResult<FacilitySiteDto>.Success(
            await ToDtoAsync(site, ct));
    }

    public async Task<FacilityResult<FacilitySiteDto>> CreateAdditionalAsync(
        Guid careFacilityId,
        FacilitySiteCreateInput input,
        CancellationToken ct)
    {
        if (!CanAccessTenant(TenantPermissions.FacilitySiteManage))
            return Failure<FacilitySiteDto>(
                "A Tenant-scoped FacilitySite management assignment is required.", 403);

        if (careFacilityId == Guid.Empty)
            return ValidationFailure<FacilitySiteDto>("careFacilityId", "required");

        var careFacility = await db.CareFacilities.FirstOrDefaultAsync(
            facility => facility.Id == careFacilityId && facility.IsActive,
            ct);
        if (careFacility is null)
            return NotFound<FacilitySiteDto>();

        var siteKind = NormalizeText(input.SiteKind);
        // Hospital primary sites are created by the Hospital compatibility workflow.
        // Independent Clinic operating-facility provisioning is a separate, gated slice.
        if (siteKind is not (FacilitySiteKinds.Campus or FacilitySiteKinds.Branch))
            return ValidationFailure<FacilitySiteDto>(
                "siteKind", "only Campus or Branch locations can be added through this endpoint");

        var name = NormalizeText(input.Name);
        var code = NormalizeCode(input.Code);
        var timeZoneId = NormalizeText(input.TimeZoneId);

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return ValidationFailure<FacilitySiteDto>("name", "required, max 200 chars");
        if (code?.Length > 50)
            return ValidationFailure<FacilitySiteDto>("code", "max 50 chars");
        if (timeZoneId?.Length > 100)
            return ValidationFailure<FacilitySiteDto>("timeZoneId", "max 100 chars");

        if (code is not null && await db.FacilitySites.AnyAsync(site => site.Code == code, ct))
            return Conflict<FacilitySiteDto>("FacilitySite code already exists for this Tenant.");

        if (input.ParentSiteId is Guid parentSiteId)
        {
            if (parentSiteId == Guid.Empty ||
                !await db.FacilitySites.AnyAsync(
                    site => site.Id == parentSiteId && site.IsActive,
                    ct))
                return NotFound<FacilitySiteDto>();
        }

        var site = new FacilitySite
        {
            Name = name,
            Code = code,
            SiteKind = siteKind!,
            ParentSiteId = input.ParentSiteId,
            TimeZoneId = timeZoneId,
            IsActive = true
        };
        var association = new CareFacilitySite
        {
            TenantId = db.CurrentTenantId!.Value,
            CareFacilityId = careFacility.Id,
            FacilitySite = site,
            IsPrimary = false
        };

        db.FacilitySites.Add(site);
        db.CareFacilitySites.Add(association);

        try
        {
            await db.SaveChangesAsync(ct);
            return FacilityResult<FacilitySiteDto>.Success(
                ToDto(site, [new CareFacilitySiteDto(
                    association.Id, association.CareFacilityId, site.Id, false)]));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<FacilitySiteDto>(
                "FacilitySite code or CareFacility association already exists for this Tenant.");
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict<FacilitySiteDto>();
        }
    }

    public async Task<FacilityResult<FacilitySiteDto>> UpdateAsync(
        Guid siteId,
        FacilitySiteUpdateInput input,
        CancellationToken ct)
    {
        if (!CanAccessTenant(TenantPermissions.FacilitySiteManage))
            return Failure<FacilitySiteDto>(
                "A Tenant-scoped FacilitySite management assignment is required.", 403);

        if (siteId == Guid.Empty)
            return NotFound<FacilitySiteDto>();

        var site = await db.FacilitySites.FirstOrDefaultAsync(
            value => value.Id == siteId,
            ct);
        if (site is null)
            return NotFound<FacilitySiteDto>();

        if (site.SiteKind == FacilitySiteKinds.Hospital)
            return Conflict<FacilitySiteDto>(
                "The primary Hospital site is managed through its existing Hospital API to preserve HospitalId compatibility.");

        var name = NormalizeText(input.Name);
        var code = NormalizeCode(input.Code);
        var timeZoneId = NormalizeText(input.TimeZoneId);

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return ValidationFailure<FacilitySiteDto>("name", "required, max 200 chars");
        if (code?.Length > 50)
            return ValidationFailure<FacilitySiteDto>("code", "max 50 chars");
        if (timeZoneId?.Length > 100)
            return ValidationFailure<FacilitySiteDto>("timeZoneId", "max 100 chars");

        if (code is not null && await db.FacilitySites.AnyAsync(
                candidate => candidate.Id != siteId && candidate.Code == code,
                ct))
            return Conflict<FacilitySiteDto>("FacilitySite code already exists for this Tenant.");

        if (input.ParentSiteId is Guid parentSiteId)
        {
            if (parentSiteId == Guid.Empty ||
                !await db.FacilitySites.AnyAsync(
                    candidate => candidate.Id == parentSiteId,
                    ct))
                return NotFound<FacilitySiteDto>();

            if (await WouldCreateParentCycleAsync(siteId, parentSiteId, ct))
                return ValidationFailure<FacilitySiteDto>(
                    "parentSiteId", "the parent relationship cannot create a site hierarchy cycle");
        }

        site.Name = name;
        site.Code = code;
        site.ParentSiteId = input.ParentSiteId;
        site.TimeZoneId = timeZoneId;
        site.IsActive = input.IsActive;

        try
        {
            await db.SaveChangesAsync(ct);
            return FacilityResult<FacilitySiteDto>.Success(
                await ToDtoAsync(site, ct));
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict<FacilitySiteDto>();
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<FacilitySiteDto>("FacilitySite code already exists for this Tenant.");
        }
    }

    public async Task<FacilityResult<CareFacilitySiteDto>> AttachAsync(
        Guid careFacilityId,
        Guid siteId,
        CancellationToken ct)
    {
        if (!CanAccessTenant(TenantPermissions.FacilitySiteManage))
            return Failure<CareFacilitySiteDto>(
                "A Tenant-scoped FacilitySite management assignment is required.", 403);

        var careFacility = await db.CareFacilities.AsNoTracking()
            .FirstOrDefaultAsync(value => value.Id == careFacilityId && value.IsActive, ct);
        var site = await db.FacilitySites.AsNoTracking()
            .FirstOrDefaultAsync(value => value.Id == siteId && value.IsActive, ct);
        if (careFacility is null || site is null)
            return NotFound<CareFacilitySiteDto>();

        if (await db.CareFacilitySites.AnyAsync(
                link => link.CareFacilityId == careFacilityId &&
                        link.FacilitySiteId == siteId,
                ct))
            return Conflict<CareFacilitySiteDto>(
                "This CareFacility is already associated with the selected physical site.");

        // This is an explicit operational/location association only. It does not
        // share patients, staff, clinical records, permissions or billing ownership.
        // Existing primary mappings are never changed by this endpoint.
        var association = new CareFacilitySite
        {
            TenantId = db.CurrentTenantId!.Value,
            CareFacilityId = careFacilityId,
            FacilitySiteId = siteId,
            IsPrimary = false
        };
        db.CareFacilitySites.Add(association);

        try
        {
            await db.SaveChangesAsync(ct);
            return FacilityResult<CareFacilitySiteDto>.Success(
                new(association.Id, association.CareFacilityId, association.FacilitySiteId, false));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<CareFacilitySiteDto>(
                "This CareFacility is already associated with the selected physical site.");
        }
    }

    private bool CanAccessTenant(string permissionCode) =>
        db.CurrentTenantId is not null &&
        db.CurrentTenantId != Guid.Empty &&
        roleAssignmentContext.CanAccessTenant(permissionCode);

    private async Task<FacilitySiteDto> ToDtoAsync(
        FacilitySite site,
        CancellationToken ct)
    {
        var associations = await db.CareFacilitySites
            .AsNoTracking()
            .Where(link => link.FacilitySiteId == site.Id)
            .OrderBy(link => link.CareFacilityId)
            .Select(link => new CareFacilitySiteDto(
                link.Id, link.CareFacilityId, link.FacilitySiteId, link.IsPrimary))
            .ToListAsync(ct);
        return ToDto(site, associations);
    }

    private static FacilitySiteDto ToDto(
        FacilitySite site,
        IReadOnlyList<CareFacilitySiteDto> associations) =>
        new(
            site.Id,
            site.Name,
            site.Code,
            site.SiteKind,
            site.ParentSiteId,
            site.TimeZoneId,
            site.IsActive,
            associations);

    private async Task<bool> WouldCreateParentCycleAsync(
        Guid siteId,
        Guid candidateParentId,
        CancellationToken ct)
    {
        var visited = new HashSet<Guid>();
        Guid? cursor = candidateParentId;
        while (cursor.HasValue)
        {
            if (cursor.Value == siteId || !visited.Add(cursor.Value))
                return true;

            cursor = await db.FacilitySites
                .Where(site => site.Id == cursor.Value)
                .Select(site => site.ParentSiteId)
                .FirstOrDefaultAsync(ct);
        }

        return false;
    }

    private static FacilityResult<T> NotFound<T>() =>
        FacilityResult<T>.Failure("Resource not found.", 404);

    private static FacilityResult<T> ValidationFailure<T>(string field, string message) =>
        FacilityResult<T>.Failure($"{field}: {message}", 400);

    private static FacilityResult<T> Conflict<T>(string message) =>
        FacilityResult<T>.Failure(message, 409);

    private static FacilityResult<T> Failure<T>(string message, int statusCode) =>
        FacilityResult<T>.Failure(message, statusCode);

    private static FacilityResult<T> ConcurrencyConflict<T>() =>
        FacilityResult<T>.Failure("Resource changed concurrently. Reload and retry.", 409);

    private static string? NormalizeText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeCode(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
