using HeapCare.Application.Facilities;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Facilities;

public sealed partial class FacilityService
{
    public async Task<PagedResult<HospitalDto>> ListHospitals(
        PageRequest page,
        CancellationToken ct)
    {
        var query = ScopedHospitals(TenantPermissions.FacilityRead).AsNoTracking();
        var total = await query.CountAsync(ct);

        var items = await query
            .OrderBy(hospital => hospital.Name)
            .ThenBy(hospital => hospital.Id)
            .Skip(page.Skip)
            .Take(page.SafePageSize)
            .Select(hospital => new HospitalDto(
                hospital.Id,
                hospital.Name,
                hospital.Code))
            .ToListAsync(ct);

        return new(items, page.SafePage, page.SafePageSize, total);
    }

    public async Task<FacilityResult<HospitalDto>> GetHospital(
        Guid id,
        CancellationToken ct)
    {
        var hospital = await ScopedHospitals(TenantPermissions.FacilityRead)
            .AsNoTracking()
            .FirstOrDefaultAsync(hospital => hospital.Id == id, ct);

        return hospital is null
            ? NotFound<HospitalDto>()
            : FacilityResult<HospitalDto>.Success(new(
                hospital.Id,
                hospital.Name,
                hospital.Code));
    }

    public async Task<FacilityResult<HospitalDto>> CreateHospital(
        HospitalInput input,
        CancellationToken ct)
    {
        if (db.CurrentTenantId is null || db.CurrentTenantId == Guid.Empty)
            return FacilityResult<HospitalDto>.Failure("Tenant context required.", 400);
        if (!roleAssignmentContext.CanAccessTenant(TenantPermissions.FacilityWrite))
            return FacilityResult<HospitalDto>.Failure("A tenant-wide organization scope is required to create a hospital.", 403);

        var name = NormalizeText(input.Name);
        var code = NormalizeCode(input.Code);

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return ValidationFailure<HospitalDto>("name", "required, max 200 chars");

        if (code?.Length > 50)
            return ValidationFailure<HospitalDto>("code", "max 50 chars");

        if (await ScopedHospitals(TenantPermissions.FacilityWrite).AnyAsync(
                hospital => hospital.Name == name ||
                    (code != null && hospital.Code == code),
                ct))
        {
            return Conflict<HospitalDto>(
                "Hospital name/code already exists for this tenant.");
        }

        var hospital = new Hospital
        {
            Name = name,
            Code = code
        };

        // Create the compatibility mapping and one primary physical Hospital site
        // in the same transaction as the existing Hospital record. No site scope or
        // patient-sharing grant is created by this mapping.
        var careFacility = new CareFacility
        {
            Name = name,
            Code = code,
            Kind = CareFacilityKinds.Hospital,
            LegacyHospitalId = hospital.Id,
            IsActive = true
        };
        var primarySite = new FacilitySite
        {
            Id = hospital.Id,
            Name = name,
            Code = code,
            SiteKind = FacilitySiteKinds.Hospital,
            IsActive = true
        };
        var careFacilitySite = new CareFacilitySite
        {
            CareFacility = careFacility,
            FacilitySite = primarySite,
            IsPrimary = true
        };

        db.Hospitals.Add(hospital);
        db.CareFacilities.Add(careFacility);
        db.FacilitySites.Add(primarySite);
        db.CareFacilitySites.Add(careFacilitySite);

        try
        {
            await db.SaveChangesAsync(ct);
            return FacilityResult<HospitalDto>.Success(new(
                hospital.Id,
                hospital.Name,
                hospital.Code));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<HospitalDto>(
                "Hospital name/code already exists for this tenant.");
        }
    }

    public async Task<FacilityResult<HospitalDto>> UpdateHospital(
        Guid id,
        HospitalInput input,
        CancellationToken ct)
    {
        if (!roleAssignmentContext.CanManageHospital(TenantPermissions.FacilityWrite, id))
            return NotFound<HospitalDto>();

        var hospital = await ScopedHospitals(TenantPermissions.FacilityWrite).FirstOrDefaultAsync(
            hospital => hospital.Id == id,
            ct);

        if (hospital is null)
            return NotFound<HospitalDto>();

        var name = NormalizeText(input.Name);
        var code = NormalizeCode(input.Code);

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return ValidationFailure<HospitalDto>("name", "required, max 200 chars");

        if (code?.Length > 50)
            return ValidationFailure<HospitalDto>("code", "max 50 chars");

        if (await ScopedHospitals(TenantPermissions.FacilityWrite).AnyAsync(
                candidate => candidate.Id != id &&
                    (candidate.Name == name || (code != null && candidate.Code == code)),
                ct))
        {
            return Conflict<HospitalDto>(
                "Hospital name/code already exists for this tenant.");
        }

        var previousHospitalName = hospital.Name;
        var previousHospitalCode = hospital.Code;
        hospital.Name = name;
        hospital.Code = code;

        // Keep the operational owner synchronized while preserving the primary
        // physical site as a separate concept and identifier.
        var careFacility = await db.CareFacilities.FirstOrDefaultAsync(
            facility => facility.LegacyHospitalId == id,
            ct);
        if (careFacility is not null)
        {
            careFacility.Name = name;
            careFacility.Code = code;

            // Until site management is independently exposed, keep the legacy
            // Hospital's mapped primary physical site aligned as well. Once a
            // CareFacility is re-mapped to another primary site, this compatibility
            // update deliberately leaves that independently managed site untouched.
            var primarySiteLink = await db.CareFacilitySites
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    link => link.CareFacilityId == careFacility.Id && link.IsPrimary,
                    ct);
            if (primarySiteLink?.FacilitySiteId == id)
            {
                var primarySite = await db.FacilitySites.FirstOrDefaultAsync(
                    site => site.Id == id,
                    ct);
                if (primarySite is not null)
                {
                    // Preserve a primary site label/code that has been independently
                    // edited through the site registry. Keep legacy values synchronized
                    // only while the site still mirrors the previous Hospital values.
                    if (string.Equals(primarySite.Name, previousHospitalName, StringComparison.Ordinal))
                        primarySite.Name = name;
                    if (string.Equals(primarySite.Code, previousHospitalCode, StringComparison.Ordinal))
                        primarySite.Code = code;
                }
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
            return FacilityResult<HospitalDto>.Success(new(
                hospital.Id,
                hospital.Name,
                hospital.Code));
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict<HospitalDto>();
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<HospitalDto>(
                "Hospital name/code already exists for this tenant.");
        }
    }

    public async Task<FacilityResult<bool>> DeleteHospital(
        Guid id,
        CancellationToken ct)
    {
        if (!roleAssignmentContext.CanManageHospital(TenantPermissions.FacilityDelete, id))
            return NotFound<bool>();

        var hospital = await ScopedHospitals(TenantPermissions.FacilityDelete).FirstOrDefaultAsync(
            hospital => hospital.Id == id,
            ct);

        if (hospital is null)
            return NotFound<bool>();

        // Tenant-scoped API requests already run inside AuditEventMiddleware's
        // request transaction. Join it with a savepoint rather than nesting a
        // transaction on the same connection. Direct service calls still receive
        // an owned transaction so the multi-stage delete stays atomic.
        const string savepointName = "hospital_delete";
        var transaction = db.Database.CurrentTransaction;
        var ownsTransaction = transaction is null;
        if (ownsTransaction)
            transaction = await db.Database.BeginTransactionAsync(ct);
        else
            await transaction!.CreateSavepointAsync(savepointName, ct);

        try
        {
            var careFacility = await db.CareFacilities.FirstOrDefaultAsync(
                facility => facility.LegacyHospitalId == id,
                ct);
            if (careFacility is not null)
            {
                var siteLinks = await db.CareFacilitySites
                    .Where(link => link.CareFacilityId == careFacility.Id)
                    .ToListAsync(ct);
                var linkedSiteIds = siteLinks
                    .Select(link => link.FacilitySiteId)
                    .Distinct()
                    .ToArray();
                var orphanSiteIds = new List<Guid>();

                foreach (var siteId in linkedSiteIds)
                {
                    var siteIsShared = await db.CareFacilitySites.AnyAsync(
                        link => link.FacilitySiteId == siteId && link.CareFacilityId != careFacility.Id,
                        ct);
                    var siteHasChildren = await db.FacilitySites.AnyAsync(
                        site => site.ParentSiteId == siteId,
                        ct);

                    // Shared physical sites and parent sites survive removal of this
                    // Hospital compatibility mapping.
                    if (!siteIsShared && !siteHasChildren)
                        orphanSiteIds.Add(siteId);
                }

                // Remove association rows first so both the operational owner and
                // physical site can be removed without relying on client cascade rules.
                db.CareFacilitySites.RemoveRange(siteLinks);
                await db.SaveChangesAsync(ct);

                db.CareFacilities.Remove(careFacility);
                if (orphanSiteIds.Count > 0)
                {
                    var orphanSites = await db.FacilitySites
                        .Where(site => orphanSiteIds.Contains(site.Id))
                        .ToListAsync(ct);
                    db.FacilitySites.RemoveRange(orphanSites);
                }
                await db.SaveChangesAsync(ct);
            }

            // The legacy Hospital remains the last row removed; if departments,
            // registrations or other Hospital-owned data still exist, the restrictive
            // FK fails and the savepoint restores the registry rows above.
            db.Hospitals.Remove(hospital);
            await db.SaveChangesAsync(ct);

            if (ownsTransaction)
                await transaction!.CommitAsync(ct);
            else
                await transaction!.ReleaseSavepointAsync(savepointName, ct);

            return FacilityResult<bool>.Success(true);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (ownsTransaction)
            {
                await transaction!.RollbackAsync(CancellationToken.None);
            }
            else
            {
                await transaction!.RollbackToSavepointAsync(savepointName, CancellationToken.None);
                await transaction!.ReleaseSavepointAsync(savepointName, CancellationToken.None);
            }

            return ConcurrencyConflict<bool>();
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            if (ownsTransaction)
            {
                await transaction!.RollbackAsync(CancellationToken.None);
            }
            else
            {
                await transaction!.RollbackToSavepointAsync(savepointName, CancellationToken.None);
                await transaction!.ReleaseSavepointAsync(savepointName, CancellationToken.None);
            }

            return Conflict<bool>(
                "Hospital, operating facility, or linked site contains dependent records and cannot be deleted.");
        }
        catch
        {
            if (ownsTransaction)
            {
                await transaction!.RollbackAsync(CancellationToken.None);
            }
            else
            {
                await transaction!.RollbackToSavepointAsync(savepointName, CancellationToken.None);
                await transaction!.ReleaseSavepointAsync(savepointName, CancellationToken.None);
            }

            throw;
        }
        finally
        {
            if (ownsTransaction && transaction is not null)
                await transaction.DisposeAsync();
        }
    }
}
