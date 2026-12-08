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

        var careFacility = await db.CareFacilities.FirstOrDefaultAsync(
            facility => facility.LegacyHospitalId == id,
            ct);
        if (careFacility is not null)
        {
            var siteLinks = await db.CareFacilitySites
                .Where(link => link.CareFacilityId == careFacility.Id)
                .ToListAsync(ct);
            var linkedSiteIds = siteLinks.Select(link => link.FacilitySiteId).Distinct().ToArray();

            foreach (var siteId in linkedSiteIds)
            {
                var siteIsShared = await db.CareFacilitySites.AnyAsync(
                    link => link.FacilitySiteId == siteId && link.CareFacilityId != careFacility.Id,
                    ct);
                var siteHasChildren = await db.FacilitySites.AnyAsync(
                    site => site.ParentSiteId == siteId,
                    ct);

                // A shared physical site or a parent in the site hierarchy survives
                // deletion of this legacy Hospital compatibility mapping.
                if (!siteIsShared && !siteHasChildren)
                {
                    var site = await db.FacilitySites.FirstOrDefaultAsync(
                        value => value.Id == siteId,
                        ct);
                    if (site is not null)
                        db.FacilitySites.Remove(site);
                }
            }

            db.CareFacilitySites.RemoveRange(siteLinks);
            db.CareFacilities.Remove(careFacility);
        }

        db.Hospitals.Remove(hospital);

        try
        {
            await db.SaveChangesAsync(ct);
            return FacilityResult<bool>.Success(true);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrencyConflict<bool>();
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return Conflict<bool>(
                "Hospital, operating facility, or linked site contains dependent records and cannot be deleted.");
        }
    }
}
