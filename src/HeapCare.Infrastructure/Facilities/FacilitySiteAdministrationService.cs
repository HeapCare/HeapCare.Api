using Microsoft.AspNetCore.Http;
using HeapCare.Application.Facilities;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace HeapCare.Infrastructure.Facilities;

/// <summary>
/// Manages tenant-owned physical site metadata. Tenant scope is required on the
/// same active assignment as the relevant facility permission. Site hierarchy
/// and CareFacility associations are descriptive and do not grant data access.
/// </summary>
public sealed class FacilitySiteAdministrationService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IFacilitySiteAdministrationService
{
    private const string SavepointName = "facility_site_primary_link";

    private bool CanReadTenant =>
        db.CurrentTenantId is Guid tenantId &&
        tenantId != Guid.Empty &&
        roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityRead);

    private bool CanWriteTenant =>
        db.CurrentTenantId is Guid tenantId &&
        tenantId != Guid.Empty &&
        roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityWrite);

    public async Task<FacilityResult<PagedResult<FacilitySiteDto>>> ListAsync(
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (!CanReadTenant)
            return AccessDenied<PagedResult<FacilitySiteDto>>();

        var query = db.FacilitySites
            .AsNoTracking()
            .Include(site => site.CareFacilities)
            .ThenInclude(link => link.CareFacility);

        var totalCount = await query.CountAsync(cancellationToken);
        var sites = await query
            .OrderBy(site => site.Name)
            .ThenBy(site => site.Id)
            .Skip(page.Skip)
            .Take(page.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = sites.Select(ToDto).ToArray();
        return FacilityResult<PagedResult<FacilitySiteDto>>.Success(
            new(items, page.SafePage, page.SafePageSize, totalCount));
    }

    public async Task<FacilityResult<FacilitySiteDto>> GetAsync(
        Guid siteId,
        CancellationToken cancellationToken)
    {
        if (!CanReadTenant)
            return AccessDenied<FacilitySiteDto>();

        var site = await LoadSiteAsync(siteId, cancellationToken);
        return site is null
            ? NotFound<FacilitySiteDto>()
            : FacilityResult<FacilitySiteDto>.Success(ToDto(site));
    }

    public async Task<FacilityResult<FacilitySiteDto>> CreateAsync(
        FacilitySiteInput input,
        CancellationToken cancellationToken)
    {
        if (!CanWriteTenant)
            return AccessDenied<FacilitySiteDto>();

        var normalized = Normalize(input);
        if (!normalized.IsSuccess || normalized.Value is null)
            return FacilityResult<FacilitySiteDto>.Failure(normalized.Error!, normalized.StatusCode);

        var siteId = Guid.NewGuid();
        var parentValidation = await ValidateParentAsync(
            normalized.Value.ParentSiteId,
            siteId,
            cancellationToken);
        if (!parentValidation.IsSuccess)
            return FacilityResult<FacilitySiteDto>.Failure(
                parentValidation.Error!,
                parentValidation.StatusCode);

        if (await CodeExistsAsync(normalized.Value.Code, null, cancellationToken))
            return Conflict<FacilitySiteDto>("A site with this code already exists for the tenant.");

        var site = new FacilitySite
        {
            Id = siteId,
            TenantId = db.CurrentTenantId!.Value,
            Name = normalized.Value.Name,
            Code = normalized.Value.Code,
            SiteKind = normalized.Value.SiteKind,
            ParentSiteId = normalized.Value.ParentSiteId,
            TimeZoneId = normalized.Value.TimeZoneId,
            IsActive = normalized.Value.IsActive
        };

        db.FacilitySites.Add(site);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            var created = await LoadSiteAsync(siteId, cancellationToken);
            return created is null
                ? NotFound<FacilitySiteDto>()
                : FacilityResult<FacilitySiteDto>.Success(ToDto(created));
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict<FacilitySiteDto>();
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

    public async Task<FacilityResult<FacilitySiteDto>> UpdateAsync(
        Guid siteId,
        FacilitySiteInput input,
        CancellationToken cancellationToken)
    {
        if (!CanWriteTenant)
            return AccessDenied<FacilitySiteDto>();

        var site = await db.FacilitySites.FirstOrDefaultAsync(
            candidate => candidate.Id == siteId,
            cancellationToken);
        if (site is null)
            return NotFound<FacilitySiteDto>();

        var normalized = Normalize(input);
        if (!normalized.IsSuccess || normalized.Value is null)
            return FacilityResult<FacilitySiteDto>.Failure(normalized.Error!, normalized.StatusCode);

        var parentValidation = await ValidateParentAsync(
            normalized.Value.ParentSiteId,
            siteId,
            cancellationToken);
        if (!parentValidation.IsSuccess)
            return FacilityResult<FacilitySiteDto>.Failure(
                parentValidation.Error!,
                parentValidation.StatusCode);

        if (await CodeExistsAsync(normalized.Value.Code, siteId, cancellationToken))
            return Conflict<FacilitySiteDto>("A site with this code already exists for the tenant.");

        site.Name = normalized.Value.Name;
        site.Code = normalized.Value.Code;
        site.SiteKind = normalized.Value.SiteKind;
        site.ParentSiteId = normalized.Value.ParentSiteId;
        site.TimeZoneId = normalized.Value.TimeZoneId;
        site.IsActive = normalized.Value.IsActive;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            var updated = await LoadSiteAsync(siteId, cancellationToken);
            return updated is null
                ? NotFound<FacilitySiteDto>()
                : FacilityResult<FacilitySiteDto>.Success(ToDto(updated));
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict<FacilitySiteDto>();
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<FacilitySiteDto>("A site with this code already exists for the tenant.");
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return Conflict<FacilitySiteDto>("The site parent or association changed while the site was being updated.");
        }
    }

    public async Task<FacilityResult<FacilitySiteDto>> LinkCareFacilityAsync(
        Guid siteId,
        Guid careFacilityId,
        FacilitySiteCareFacilityInput input,
        CancellationToken cancellationToken)
    {
        if (!CanWriteTenant)
            return AccessDenied<FacilitySiteDto>();

        var site = await db.FacilitySites
            .Include(candidate => candidate.CareFacilities)
            .ThenInclude(link => link.CareFacility)
            .FirstOrDefaultAsync(candidate => candidate.Id == siteId, cancellationToken);
        if (site is null)
            return NotFound<FacilitySiteDto>();

        var careFacility = await db.CareFacilities.FirstOrDefaultAsync(
            candidate => candidate.Id == careFacilityId,
            cancellationToken);
        if (careFacility is null)
            return NotFound<FacilitySiteDto>();

        var existingLink = site.CareFacilities.SingleOrDefault(
            link => link.CareFacilityId == careFacilityId);
        var currentPrimary = await db.CareFacilitySites.FirstOrDefaultAsync(
            link => link.CareFacilityId == careFacilityId && link.IsPrimary,
            cancellationToken);

        var ownsTransaction = db.Database.CurrentTransaction is null;
        IDbContextTransaction? transaction = null;
        try
        {
            if (ownsTransaction)
                transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            else
            {
                transaction = db.Database.CurrentTransaction;
                await transaction!.CreateSavepointAsync(SavepointName, cancellationToken);
            }

            if (input.IsPrimary &&
                currentPrimary is not null &&
                currentPrimary.FacilitySiteId != siteId)
            {
                currentPrimary.IsPrimary = false;
                await db.SaveChangesAsync(cancellationToken);
            }

            var makePrimary = input.IsPrimary ||
                              existingLink?.IsPrimary == true ||
                              currentPrimary is null;

            if (existingLink is null)
            {
                existingLink = new CareFacilitySite
                {
                    TenantId = db.CurrentTenantId!.Value,
                    CareFacilityId = careFacilityId,
                    CareFacility = careFacility,
                    FacilitySiteId = siteId,
                    FacilitySite = site,
                    IsPrimary = makePrimary
                };
                site.CareFacilities.Add(existingLink);
                db.CareFacilitySites.Add(existingLink);
            }
            else if (makePrimary)
            {
                existingLink.IsPrimary = true;
            }

            await db.SaveChangesAsync(cancellationToken);

            if (ownsTransaction)
                await transaction!.CommitAsync(cancellationToken);
            else
                await transaction!.ReleaseSavepointAsync(SavepointName, cancellationToken);

            return FacilityResult<FacilitySiteDto>.Success(ToDto(site));
        }
        catch (DbUpdateConcurrencyException)
        {
            await RollbackLinkTransactionAsync(transaction, ownsTransaction);
            return ConcurrencyConflict<FacilitySiteDto>();
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await RollbackLinkTransactionAsync(transaction, ownsTransaction);
            return Conflict<FacilitySiteDto>(
                "The CareFacility already has a conflicting primary site association.");
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            await RollbackLinkTransactionAsync(transaction, ownsTransaction);
            return NotFound<FacilitySiteDto>();
        }
        catch
        {
            await RollbackLinkTransactionAsync(transaction, ownsTransaction);
            throw;
        }
        finally
        {
            if (ownsTransaction && transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    private async Task RollbackLinkTransactionAsync(
        IDbContextTransaction? transaction,
        bool ownsTransaction)
    {
        if (transaction is null)
            return;

        if (ownsTransaction)
            await transaction.RollbackAsync(CancellationToken.None);
        else
        {
            await transaction.RollbackToSavepointAsync(SavepointName, CancellationToken.None);
            await transaction.ReleaseSavepointAsync(SavepointName, CancellationToken.None);
        }

        db.ChangeTracker.Clear();
    }

    private Task<FacilitySite?> LoadSiteAsync(Guid siteId, CancellationToken cancellationToken) =>
        db.FacilitySites
            .Include(site => site.CareFacilities)
            .ThenInclude(link => link.CareFacility)
            .FirstOrDefaultAsync(site => site.Id == siteId, cancellationToken);

    private async Task<bool> CodeExistsAsync(
        string? code,
        Guid? excludingSiteId,
        CancellationToken cancellationToken)
    {
        if (code is null)
            return false;

        return await db.FacilitySites.AnyAsync(
            site => site.Code == code &&
                    (excludingSiteId == null || site.Id != excludingSiteId),
            cancellationToken);
    }

    private async Task<FacilityResult<bool>> ValidateParentAsync(
        Guid? parentSiteId,
        Guid siteId,
        CancellationToken cancellationToken)
    {
        if (parentSiteId is null)
            return FacilityResult<bool>.Success(true);

        if (parentSiteId == Guid.Empty)
            return ValidationFailure<bool>("parentSiteId", "must be a valid site identifier");

        var hierarchy = await db.FacilitySites
            .AsNoTracking()
            .Select(site => new { site.Id, site.ParentSiteId })
            .ToDictionaryAsync(site => site.Id, site => site.ParentSiteId, cancellationToken);

        if (!hierarchy.ContainsKey(parentSiteId.Value))
            return NotFound<bool>();

        var visited = new HashSet<Guid>();
        Guid? currentSiteId = parentSiteId;
        while (currentSiteId is Guid ancestorId)
        {
            if (ancestorId == siteId)
                return ValidationFailure<bool>(
                    "parentSiteId",
                    "cannot be the site itself or one of its descendants");

            if (!visited.Add(ancestorId))
                return Conflict<bool>("The existing site hierarchy contains a cycle and cannot be changed.");

            if (!hierarchy.TryGetValue(ancestorId, out currentSiteId))
                return NotFound<bool>();
        }

        return FacilityResult<bool>.Success(true);
    }

    private static FacilityResult<NormalizedSiteInput> Normalize(FacilitySiteInput input)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return ValidationFailure<NormalizedSiteInput>("name", "required, max 200 chars");

        var siteKind = input.SiteKind?.Trim();
        if (siteKind is not (FacilitySiteKinds.Hospital or
            FacilitySiteKinds.Campus or
            FacilitySiteKinds.Branch or
            FacilitySiteKinds.Clinic))
            return ValidationFailure<NormalizedSiteInput>(
                "siteKind",
                "must be Hospital, Campus, Branch or Clinic");

        var code = string.IsNullOrWhiteSpace(input.Code)
            ? null
            : input.Code.Trim().ToUpperInvariant();
        if (code?.Length > 50)
            return ValidationFailure<NormalizedSiteInput>("code", "max 50 chars");

        var timeZoneId = string.IsNullOrWhiteSpace(input.TimeZoneId)
            ? null
            : input.TimeZoneId.Trim();
        if (timeZoneId?.Length > 100)
            return ValidationFailure<NormalizedSiteInput>("timeZoneId", "max 100 chars");

        return FacilityResult<NormalizedSiteInput>.Success(new(
            name,
            code,
            siteKind,
            input.ParentSiteId,
            timeZoneId,
            input.IsActive));
    }

    private static FacilitySiteDto ToDto(FacilitySite site) =>
        new(
            site.Id,
            site.Name,
            site.Code,
            site.SiteKind,
            site.ParentSiteId,
            site.TimeZoneId,
            site.IsActive,
            site.CareFacilities
                .OrderBy(link => link.CareFacility.Name)
                .ThenBy(link => link.CareFacilityId)
                .Select(link => new CareFacilitySiteDto(
                    link.CareFacilityId,
                    link.CareFacility.Name,
                    link.CareFacility.Kind,
                    link.IsPrimary))
                .ToArray());

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static bool IsForeignKeyViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

    private static FacilityResult<T> AccessDenied<T>() =>
        FacilityResult<T>.Failure(
            "A Tenant-scoped facility permission is required for site administration.",
            StatusCodes.Status403Forbidden);

    private static FacilityResult<T> NotFound<T>() =>
        FacilityResult<T>.Failure("Resource not found.", StatusCodes.Status404NotFound);

    private static FacilityResult<T> Conflict<T>(string message) =>
        FacilityResult<T>.Failure(message, StatusCodes.Status409Conflict);

    private static FacilityResult<T> ValidationFailure<T>(string field, string message) =>
        FacilityResult<T>.Failure($"{field}: {message}", StatusCodes.Status400BadRequest);

    private static FacilityResult<T> ConcurrencyConflict<T>() =>
        FacilityResult<T>.Failure(
            "Resource changed concurrently. Reload and retry.",
            StatusCodes.Status409Conflict);

    private sealed record NormalizedSiteInput(
        string Name,
        string? Code,
        string SiteKind,
        Guid? ParentSiteId,
        string? TimeZoneId,
        bool IsActive);
}
