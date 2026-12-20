using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Procurement;

public sealed class HospitalVendorService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IHospitalVendorService
{
    public async Task<HospitalVendorResult<HospitalVendorPage>> ListAsync(
        Guid hospitalId,
        HospitalVendorPageRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = db.CurrentTenantId;
        if (tenantId is null || tenantId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ProcurementVendorPermissions.Read, hospitalId))
            return Failure<HospitalVendorPage>("Resource not found.", 404);

        if (!await db.Hospitals.AnyAsync(
                hospital => hospital.TenantId == tenantId && hospital.Id == hospitalId,
                cancellationToken))
            return Failure<HospitalVendorPage>("Resource not found.", 404);

        var query = db.HospitalVendors.AsNoTracking()
            .Where(vendor => vendor.TenantId == tenantId && vendor.HospitalId == hospitalId);
        var term = NormalizeOptional(request.Query);
        if (term is not null)
        {
            var pattern = $"%{term}%";
            query = query.Where(vendor =>
                EF.Functions.ILike(vendor.Code, pattern) ||
                EF.Functions.ILike(vendor.Name, pattern) ||
                EF.Functions.ILike(vendor.Category, pattern));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(vendor => vendor.Code)
            .ThenBy(vendor => vendor.Id)
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .Select(vendor => ToDto(vendor))
            .ToListAsync(cancellationToken);

        return HospitalVendorResult<HospitalVendorPage>.Success(new(
            items, request.SafePage, request.SafePageSize, total));
    }

    public async Task<HospitalVendorResult<HospitalVendorDto>> CreateAsync(
        Guid hospitalId,
        HospitalVendorInput input,
        CancellationToken cancellationToken)
    {
        var tenantId = db.CurrentTenantId;
        if (tenantId is null || tenantId == Guid.Empty)
            return Failure<HospitalVendorDto>("Tenant context required.", 400);
        if (!roleAssignments.CanManageHospital(ProcurementVendorPermissions.Manage, hospitalId))
            return Failure<HospitalVendorDto>("Resource not found.", 404);
        if (!await db.Hospitals.AnyAsync(
                hospital => hospital.TenantId == tenantId && hospital.Id == hospitalId,
                cancellationToken))
            return Failure<HospitalVendorDto>("Resource not found.", 404);

        var validated = Validate(input);
        if (validated.Error is not null)
            return Failure<HospitalVendorDto>(validated.Error, 400);

        var vendor = new HospitalVendor
        {
            TenantId = tenantId.Value,
            HospitalId = hospitalId,
            Code = validated.Code!,
            Name = validated.Name!,
            Category = validated.Category!,
            IsActive = input.IsActive
        };
        db.HospitalVendors.Add(vendor);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return HospitalVendorResult<HospitalVendorDto>.Created(ToDto(vendor));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Failure<HospitalVendorDto>("Vendor code already exists in this hospital.", 409);
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return Failure<HospitalVendorDto>("Resource not found.", 404);
        }
    }

    public async Task<HospitalVendorResult<HospitalVendorDto>> UpdateAsync(
        Guid hospitalId,
        Guid vendorId,
        HospitalVendorInput input,
        CancellationToken cancellationToken)
    {
        var tenantId = db.CurrentTenantId;
        if (tenantId is null || tenantId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ProcurementVendorPermissions.Manage, hospitalId))
            return Failure<HospitalVendorDto>("Resource not found.", 404);

        var vendor = await db.HospitalVendors.FirstOrDefaultAsync(
            value => value.TenantId == tenantId && value.HospitalId == hospitalId && value.Id == vendorId,
            cancellationToken);
        if (vendor is null)
            return Failure<HospitalVendorDto>("Resource not found.", 404);

        var validated = Validate(input);
        if (validated.Error is not null)
            return Failure<HospitalVendorDto>(validated.Error, 400);

        vendor.Code = validated.Code!;
        vendor.Name = validated.Name!;
        vendor.Category = validated.Category!;
        vendor.IsActive = input.IsActive;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return HospitalVendorResult<HospitalVendorDto>.Success(ToDto(vendor));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<HospitalVendorDto>("Vendor changed concurrently. Reload and retry.", 409);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Failure<HospitalVendorDto>("Vendor code already exists in this hospital.", 409);
        }
    }

    private static (string? Code, string? Name, string? Category, string? Error) Validate(
        HospitalVendorInput input)
    {
        var code = NormalizeRequired(input.Code)?.ToUpperInvariant();
        var name = NormalizeRequired(input.Name);
        var category = NormalizeRequired(input.Category);

        if (code is null || code.Length > 64)
            return (null, null, null, "Vendor code is required and must be at most 64 characters.");
        if (name is null || name.Length > 200)
            return (null, null, null, "Vendor name is required and must be at most 200 characters.");
        if (category is null || category.Length > 80)
            return (null, null, null, "Vendor category is required and must be at most 80 characters.");

        return (code, name, category, null);
    }

    private static string? NormalizeRequired(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static bool IsForeignKeyViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

    private static HospitalVendorResult<T> Failure<T>(string error, int statusCode) =>
        HospitalVendorResult<T>.Failure(error, statusCode);

    private static HospitalVendorDto ToDto(HospitalVendor vendor) => new(
        vendor.Id,
        vendor.HospitalId,
        vendor.Code,
        vendor.Name,
        vendor.Category,
        vendor.IsActive,
        vendor.CreatedAtUtc,
        vendor.UpdatedAtUtc);
}
