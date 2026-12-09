using HeapCare.Application.Facilities;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Facilities;

/// <summary>
/// Manages the tenant-owned physical site registry. A site is descriptive location
/// metadata only: this service never creates membership scopes or patient-data grants.
/// </summary>
public sealed class FacilitySiteService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IFacilitySiteService
{
    private static readonly string[] KnownSiteKinds =
    [
        FacilitySiteKinds.Hospital,
        FacilitySiteKinds.Campus,
        FacilitySiteKinds.Branch,
        FacilitySiteKinds.Clinic
    ];

    public async Task<FacilityResult<PagedResult<FacilitySiteDto>>> ListSites(
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (!roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityRead))
            return Forbidden<PagedResult<FacilitySiteDto>>(
                "A tenant-scoped facility-read assignment is required to view the site registry.");

        var query = db.FacilitySites.AsNoTracking();
        var totalCount = await query.CountAsync(cancellationToken);
        var sites = await query
            .OrderBy(site => site.Name)
            .ThenBy(site => site.Id)
            .Skip(page.Skip)
            .Take(page.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = await MapSitesAsync(sites, cancellationToken);
        return FacilityResult<PagedResult<FacilitySiteDto>>.Success(
            new(items, page.SafePage, page.SafePageSize, totalCount));
    }

    public async Task<FacilityResult<FacilitySiteDto>> GetSite(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityRead))
            return Forbidden<FacilitySiteDto>(
                "A tenant-scoped facility-read assignment is required to view the site registry.");

        var site = await db.FacilitySites
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (site is null)
            return NotFound<FacilitySiteDto>();

        var mapped = await MapSitesAsync([site], cancellationToken);
        return FacilityResult<FacilitySiteDto>.Success(mapped[0]);
    }

    public async Task<FacilityResult<FacilitySiteDto>> CreateSite(
        FacilitySiteInput input,
        CancellationToken cancellationToken)
    {
        if (!HasTenantContext())
            return FacilityResult<FacilitySiteDto>.Failure("Tenant context required.", 400);
        if (!roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityWrite))
            return Forbidden<FacilitySiteDto>(
                "A tenant-scoped facility-write assignment is required to manage the site registry.");

        var normalized = Normalize(input);
        if (normalized.Error is { } validationError)
            return ValidationFailure<FacilitySiteDto>(validationError.Field, validationError.Message);

        if (input.ParentSiteId is { } parentId &&
            !await db.FacilitySites.AnyAsync(site => site.Id == parentId, cancellationToken))
            return NotFound<FacilitySiteDto>();

        if (normalized.Value!.Code is not null &&
            await db.FacilitySites.AnyAsync(
                site => site.Code == normalized.Value.Code,
                cancellationToken))
            return Conflict<FacilitySiteDto>("A site with this code already exists for the tenant.");

        var site = new FacilitySite
        {
            Name = normalized.Value.Name,
            Code = normalized.Value.Code,
            SiteKind = normalized.Value.SiteKind,
            ParentSiteId = input.ParentSiteId,
            TimeZoneId = normalized.Value.TimeZoneId,
            IsActive = input.IsActive ?? true
        };

        db.FacilitySites.Add(site);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return FacilityResult<FacilitySiteDto>.Success(
                new(site.Id, site.Name, site.Code, site.SiteKind,
                    site.ParentSiteId, site.TimeZoneId, site.IsActive,
                    Array.Empty<CareFacilitySiteDto>()));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<FacilitySiteDto>("A site with this code already exists for the tenant.");
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            // The parent may have been removed after the existence check.
            return NotFound<FacilitySiteDto>();
        }
    }

    public async Task<FacilityResult<FacilitySiteDto>> UpdateSite(
        Guid id,
        FacilitySiteInput input,
        CancellationToken cancellationToken)
    {
        if (!HasTenantContext())
            return FacilityResult<FacilitySiteDto>.Failure("Tenant context required.", 400);
        if (!roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityWrite))
            return Forbidden<FacilitySiteDto>(
                "A tenant-scoped facility-write assignment is required to manage the site registry.");

        var site = await db.FacilitySites.FirstOrDefaultAsync(
            candidate => candidate.Id == id,
            cancellationToken);
        if (site is null)
            return NotFound<FacilitySiteDto>();

        var normalized = Normalize(input);
        if (normalized.Error is { } validationError)
            return ValidationFailure<FacilitySiteDto>(validationError.Field, validationError.Message);

        if (input.ParentSiteId is { } parentId)
        {
            if (!await db.FacilitySites.AnyAsync(
                    candidate => candidate.Id == parentId,
                    cancellationToken))
                return NotFound<FacilitySiteDto>();

            if (await ParentChainContainsAsync(parentId, id, cancellationToken))
                return Conflict<FacilitySiteDto>(
                    "A site cannot be its own parent or be moved beneath one of its descendants.");
        }

        var isPrimarySite = await db.CareFacilitySites.AnyAsync(
            link => link.FacilitySiteId == id && link.IsPrimary,
            cancellationToken);
        if (isPrimarySite && normalized.Value!.SiteKind != site.SiteKind)
            return Conflict<FacilitySiteDto>(
                "The site kind of a CareFacility's primary compatibility site cannot be changed.");

        var isActive = input.IsActive ?? site.IsActive;
        if (isPrimarySite && !isActive)
            return Conflict<FacilitySiteDto>(
                "A primary CareFacility site cannot be deactivated until a separately approved primary-site transition exists.");

        if (normalized.Value!.Code is not null &&
            await db.FacilitySites.AnyAsync(
                candidate => candidate.Id != id && candidate.Code == normalized.Value.Code,
                cancellationToken))
            return Conflict<FacilitySiteDto>("A site with this code already exists for the tenant.");

        site.Name = normalized.Value.Name;
        site.Code = normalized.Value.Code;
        site.SiteKind = normalized.Value.SiteKind;
        site.ParentSiteId = input.ParentSiteId;
        site.TimeZoneId = normalized.Value.TimeZoneId;
        site.IsActive = isActive;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            var mapped = await MapSitesAsync([site], cancellationToken);
            return FacilityResult<FacilitySiteDto>.Success(mapped[0]);
        }
        catch (DbUpdateConcurrencyException)
        {
            return FacilityResult<FacilitySiteDto>.Failure(
                "The site changed concurrently. Reload and retry.", 409);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<FacilitySiteDto>("A site with this code already exists for the tenant.");
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return NotFound<FacilitySiteDto>();
        }
    }

    public async Task<FacilityResult<CareFacilitySiteDto>> LinkCareFacility(
        Guid siteId,
        FacilitySiteCareFacilityLinkInput input,
        CancellationToken cancellationToken)
    {
        if (!HasTenantContext())
            return FacilityResult<CareFacilitySiteDto>.Failure("Tenant context required.", 400);
        if (!roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityWrite))
            return Forbidden<CareFacilitySiteDto>(
                "A tenant-scoped facility-write assignment is required to manage site associations.");

        if (input.CareFacilityId == Guid.Empty)
            return ValidationFailure<CareFacilitySiteDto>(
                "careFacilityId", "a non-empty identifier is required");

        var site = await db.FacilitySites.FirstOrDefaultAsync(
            candidate => candidate.Id == siteId,
            cancellationToken);
        var careFacility = await db.CareFacilities.FirstOrDefaultAsync(
            candidate => candidate.Id == input.CareFacilityId,
            cancellationToken);

        // Tenant query filters deliberately make cross-tenant references indistinguishable
        // from missing resources.
        if (site is null || careFacility is null)
            return NotFound<CareFacilitySiteDto>();
        if (!site.IsActive || !careFacility.IsActive)
            return Conflict<CareFacilitySiteDto>(
                "Only active sites and operating facilities can be associated.");

        if (await db.CareFacilitySites.AnyAsync(
                link => link.FacilitySiteId == siteId &&
                        link.CareFacilityId == input.CareFacilityId,
                cancellationToken))
            return Conflict<CareFacilitySiteDto>(
                "This operating facility is already associated with the site.");

        // A newly created association is never primary. Primary-site reassignment is
        // intentionally excluded until its compatibility and rollback contract is approved.
        var association = new CareFacilitySite
        {
            CareFacilityId = careFacility.Id,
            FacilitySiteId = site.Id,
            IsPrimary = false
        };
        db.CareFacilitySites.Add(association);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return FacilityResult<CareFacilitySiteDto>.Success(
                new(association.Id, careFacility.Id, careFacility.Name,
                    careFacility.Kind, association.IsPrimary));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<CareFacilitySiteDto>(
                "This operating facility is already associated with the site.");
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return NotFound<CareFacilitySiteDto>();
        }
    }

    private async Task<bool> ParentChainContainsAsync(
        Guid proposedParentId,
        Guid siteId,
        CancellationToken cancellationToken)
    {
        var visited = new HashSet<Guid>();
        Guid? currentId = proposedParentId;

        // The database already rejects self-parenting. This additionally rejects longer
        // cycles and bounds traversal if legacy/corrupt data is encountered.
        for (var depth = 0; currentId.HasValue && depth < 128; depth++)
        {
            if (currentId.Value == siteId || !visited.Add(currentId.Value))
                return true;

            currentId = await db.FacilitySites
                .Where(site => site.Id == currentId.Value)
                .Select(site => site.ParentSiteId)
                .SingleOrDefaultAsync(cancellationToken);
        }

        return currentId.HasValue;
    }

    private async Task<IReadOnlyList<FacilitySiteDto>> MapSitesAsync(
        IReadOnlyList<FacilitySite> sites,
        CancellationToken cancellationToken)
    {
        if (sites.Count == 0)
            return Array.Empty<FacilitySiteDto>();

        var siteIds = sites.Select(site => site.Id).ToArray();
        var associations = await db.CareFacilitySites
            .AsNoTracking()
            .Where(link => siteIds.Contains(link.FacilitySiteId))
            .OrderBy(link => link.CareFacility.Name)
            .ThenBy(link => link.Id)
            .Select(link => new
            {
                link.FacilitySiteId,
                Dto = new CareFacilitySiteDto(
                    link.Id,
                    link.CareFacilityId,
                    link.CareFacility.Name,
                    link.CareFacility.Kind,
                    link.IsPrimary)
            })
            .ToListAsync(cancellationToken);

        var linksBySite = associations
            .GroupBy(link => link.FacilitySiteId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CareFacilitySiteDto>)group.Select(link => link.Dto).ToArray());

        return sites.Select(site => new FacilitySiteDto(
            site.Id,
            site.Name,
            site.Code,
            site.SiteKind,
            site.ParentSiteId,
            site.TimeZoneId,
            site.IsActive,
            linksBySite.GetValueOrDefault(site.Id) ?? Array.Empty<CareFacilitySiteDto>()))
            .ToArray();
    }

    private static NormalizedSiteInputResult Normalize(FacilitySiteInput input)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return NormalizedSiteInputResult.Invalid("name", "required, max 200 chars");

        var code = string.IsNullOrWhiteSpace(input.Code)
            ? null
            : input.Code.Trim().ToUpperInvariant();
        if (code?.Length > 50)
            return NormalizedSiteInputResult.Invalid("code", "max 50 chars");

        var siteKind = input.SiteKind?.Trim().ToUpperInvariant() switch
        {
            "HOSPITAL" => FacilitySiteKinds.Hospital,
            "CAMPUS" => FacilitySiteKinds.Campus,
            "BRANCH" => FacilitySiteKinds.Branch,
            "CLINIC" => FacilitySiteKinds.Clinic,
            _ => null
        };
        if (siteKind is null)
            return NormalizedSiteInputResult.Invalid(
                "siteKind",
                $"must be one of: {string.Join(", ", KnownSiteKinds)}");

        var timeZoneId = string.IsNullOrWhiteSpace(input.TimeZoneId)
            ? null
            : input.TimeZoneId.Trim();
        if (timeZoneId?.Length > 100)
            return NormalizedSiteInputResult.Invalid("timeZoneId", "max 100 chars");

        return NormalizedSiteInputResult.Valid(
            new(name, code, siteKind, timeZoneId));
    }

    private bool HasTenantContext() =>
        db.CurrentTenantId is { } tenantId && tenantId != Guid.Empty;

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        };

    private static bool IsForeignKeyViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation
        };

    private static FacilityResult<T> NotFound<T>() =>
        FacilityResult<T>.Failure("Resource not found.", 404);

    private static FacilityResult<T> Forbidden<T>(string detail) =>
        FacilityResult<T>.Failure(detail, 403);

    private static FacilityResult<T> Conflict<T>(string detail) =>
        FacilityResult<T>.Failure(detail, 409);

    private static FacilityResult<T> ValidationFailure<T>(string field, string message) =>
        FacilityResult<T>.Failure($"{field}: {message}", 400);

    private sealed record NormalizedSiteInput(
        string Name,
        string? Code,
        string SiteKind,
        string? TimeZoneId);

    private sealed record NormalizedSiteInputResult(
        NormalizedSiteInput? Value,
        (string Field, string Message)? Error)
    {
        public static NormalizedSiteInputResult Valid(NormalizedSiteInput value) => new(value, null);
        public static NormalizedSiteInputResult Invalid(string field, string message) =>
            new(null, (field, message));
    }
}
