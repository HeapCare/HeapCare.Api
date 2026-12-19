using HeapCare.Application.Assets;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Assets;

public sealed class HospitalAssetService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IHospitalAssetService
{
    public async Task<HospitalAssetResult<HospitalAssetPage>> ListAsync(
        Guid hospitalId,
        HospitalAssetPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!roleAssignments.CanAccessHospital(AssetPermissions.Read, hospitalId))
            return Failure<HospitalAssetPage>("Resource not found.", 404);
        if (!await db.Hospitals.AnyAsync(hospital => hospital.Id == hospitalId, cancellationToken))
            return Failure<HospitalAssetPage>("Resource not found.", 404);

        var query = db.HospitalAssets.AsNoTracking().Where(asset => asset.HospitalId == hospitalId);
        var term = NormalizeOptional(request.Query);
        if (term is not null)
        {
            var pattern = $"%{term}%";
            query = query.Where(asset =>
                EF.Functions.ILike(asset.AssetTag, pattern) ||
                EF.Functions.ILike(asset.Name, pattern) ||
                EF.Functions.ILike(asset.Category, pattern) ||
                (asset.SerialNumber != null && EF.Functions.ILike(asset.SerialNumber, pattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        var assets = await query
            .OrderBy(asset => asset.AssetTag)
            .ThenBy(asset => asset.Id)
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);
        var items = assets.Select(ToDto).ToArray();

        return HospitalAssetResult<HospitalAssetPage>.Success(new(
            items, request.SafePage, request.SafePageSize, total));
    }

    public async Task<HospitalAssetResult<HospitalAssetDto>> GetAsync(
        Guid hospitalId,
        Guid assetId,
        CancellationToken cancellationToken)
    {
        if (!roleAssignments.CanAccessHospital(AssetPermissions.Read, hospitalId))
            return Failure<HospitalAssetDto>("Resource not found.", 404);

        var asset = await db.HospitalAssets.AsNoTracking()
            .FirstOrDefaultAsync(
                value => value.HospitalId == hospitalId && value.Id == assetId,
                cancellationToken);

        return asset is null
            ? Failure<HospitalAssetDto>("Resource not found.", 404)
            : HospitalAssetResult<HospitalAssetDto>.Success(ToDto(asset));
    }

    public async Task<HospitalAssetResult<HospitalAssetDto>> CreateAsync(
        Guid hospitalId,
        HospitalAssetInput input,
        CancellationToken cancellationToken)
    {
        if (db.CurrentTenantId is null || db.CurrentTenantId == Guid.Empty)
            return Failure<HospitalAssetDto>("Tenant context required.", 400);
        if (!roleAssignments.CanManageHospital(AssetPermissions.Manage, hospitalId))
            return Failure<HospitalAssetDto>("Resource not found.", 404);
        if (!await db.Hospitals.AnyAsync(hospital => hospital.Id == hospitalId, cancellationToken))
            return Failure<HospitalAssetDto>("Resource not found.", 404);

        var validated = Validate(input);
        if (validated.Error is not null)
            return Failure<HospitalAssetDto>(validated.Error, 400);

        var asset = new HospitalAsset
        {
            TenantId = db.CurrentTenantId.Value,
            HospitalId = hospitalId,
            AssetTag = validated.AssetTag!,
            Name = validated.Name!,
            Category = validated.Category!,
            Manufacturer = validated.Manufacturer,
            Model = validated.Model,
            SerialNumber = validated.SerialNumber,
            AcquiredOn = input.AcquiredOn,
            Location = validated.Location,
            IsActive = input.IsActive
        };

        db.HospitalAssets.Add(asset);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return HospitalAssetResult<HospitalAssetDto>.Created(ToDto(asset));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Failure<HospitalAssetDto>("Asset tag already exists in this hospital.", 409);
        }
    }

    public async Task<HospitalAssetResult<HospitalAssetDto>> UpdateAsync(
        Guid hospitalId,
        Guid assetId,
        HospitalAssetInput input,
        CancellationToken cancellationToken)
    {
        if (!roleAssignments.CanManageHospital(AssetPermissions.Manage, hospitalId))
            return Failure<HospitalAssetDto>("Resource not found.", 404);

        var asset = await db.HospitalAssets.FirstOrDefaultAsync(
            value => value.HospitalId == hospitalId && value.Id == assetId,
            cancellationToken);
        if (asset is null)
            return Failure<HospitalAssetDto>("Resource not found.", 404);

        var validated = Validate(input);
        if (validated.Error is not null)
            return Failure<HospitalAssetDto>(validated.Error, 400);

        asset.AssetTag = validated.AssetTag!;
        asset.Name = validated.Name!;
        asset.Category = validated.Category!;
        asset.Manufacturer = validated.Manufacturer;
        asset.Model = validated.Model;
        asset.SerialNumber = validated.SerialNumber;
        asset.AcquiredOn = input.AcquiredOn;
        asset.Location = validated.Location;
        asset.IsActive = input.IsActive;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return HospitalAssetResult<HospitalAssetDto>.Success(ToDto(asset));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<HospitalAssetDto>("Asset changed concurrently. Reload and retry.", 409);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Failure<HospitalAssetDto>("Asset tag already exists in this hospital.", 409);
        }
    }

    private static (string? AssetTag, string? Name, string? Category, string? Manufacturer,
        string? Model, string? SerialNumber, string? Location, string? Error) Validate(HospitalAssetInput input)
    {
        var assetTag = NormalizeRequired(input.AssetTag);
        var name = NormalizeRequired(input.Name);
        var category = NormalizeRequired(input.Category);
        if (assetTag is null || assetTag.Length > 64)
            return (null, null, null, null, null, null, null, "Asset tag is required and must be at most 64 characters.");
        if (name is null || name.Length > 200)
            return (null, null, null, null, null, null, null, "Name is required and must be at most 200 characters.");
        if (category is null || category.Length > 80)
            return (null, null, null, null, null, null, null, "Category is required and must be at most 80 characters.");

        var manufacturer = NormalizeOptional(input.Manufacturer);
        var model = NormalizeOptional(input.Model);
        var serial = NormalizeOptional(input.SerialNumber);
        var location = NormalizeOptional(input.Location);
        if (manufacturer?.Length > 120 || model?.Length > 120 ||
            serial?.Length > 120 || location?.Length > 200)
            return (null, null, null, null, null, null, null, "Optional asset metadata exceeds its maximum length.");

        return (assetTag, name, category, manufacturer, model, serial, location, null);
    }

    private static string? NormalizeRequired(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static HospitalAssetResult<T> Failure<T>(string error, int statusCode) =>
        HospitalAssetResult<T>.Failure(error, statusCode);

    private static HospitalAssetDto ToDto(HospitalAsset asset) => new(
        asset.Id,
        asset.HospitalId,
        asset.AssetTag,
        asset.Name,
        asset.Category,
        asset.Manufacturer,
        asset.Model,
        asset.SerialNumber,
        asset.AcquiredOn,
        asset.Location,
        asset.IsActive,
        asset.CreatedAtUtc,
        asset.UpdatedAtUtc);
}
