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

    public async Task<HospitalAssetResult<HospitalAssetServiceDuePage>> ListServiceDueAsync(
        Guid hospitalId,
        HospitalAssetPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!roleAssignments.CanAccessHospital(AssetPermissions.ServiceRead, hospitalId))
            return Failure<HospitalAssetServiceDuePage>("Resource not found.", 404);
        if (!await db.Hospitals.AnyAsync(hospital => hospital.Id == hospitalId, cancellationToken))
            return Failure<HospitalAssetServiceDuePage>("Resource not found.", 404);

        // Correlated top-1 lookup keeps the latest append-only record per asset.
        // The due-date filter is applied only after selecting that record: a newer entry
        // with no next-due date must clear, rather than revive, an older recorded date.
        var records = db.HospitalAssetServiceRecords.AsNoTracking()
            .Where(record => record.HospitalId == hospitalId)
            .Where(record => record.Id == db.HospitalAssetServiceRecords.AsNoTracking()
                .Where(candidate =>
                    candidate.HospitalId == hospitalId &&
                    candidate.HospitalAssetId == record.HospitalAssetId)
                .OrderByDescending(candidate => candidate.PerformedOn)
                .ThenByDescending(candidate => candidate.CreatedAtUtc)
                .ThenByDescending(candidate => candidate.Id)
                .Select(candidate => candidate.Id)
                .First());

        var dueCandidates =
            from record in records
            join asset in db.HospitalAssets.AsNoTracking()
                on record.HospitalAssetId equals asset.Id
            where record.HospitalId == hospitalId &&
                  asset.HospitalId == hospitalId &&
                  record.NextDueOn.HasValue
            select new { Asset = asset, Record = record };

        var total = await dueCandidates.CountAsync(cancellationToken);
        var items = await dueCandidates
            .OrderBy(item => item.Record.NextDueOn)
            .ThenBy(item => item.Asset.AssetTag)
            .ThenBy(item => item.Asset.Id)
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .Select(item => new HospitalAssetServiceDueDto(
                item.Asset.HospitalId,
                item.Asset.Id,
                item.Asset.AssetTag,
                item.Asset.Name,
                item.Asset.Category,
                item.Asset.Location,
                item.Asset.IsActive,
                item.Record.Id,
                item.Record.ActivityType,
                item.Record.PerformedOn,
                item.Record.NextDueOn!.Value,
                item.Record.Summary))
            .ToListAsync(cancellationToken);

        return HospitalAssetResult<HospitalAssetServiceDuePage>.Success(new(
            items, request.SafePage, request.SafePageSize, total));
    }

    public async Task<HospitalAssetResult<HospitalAssetServiceRecordPage>> ListServiceRecordsAsync(
        Guid hospitalId,
        Guid assetId,
        HospitalAssetPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!roleAssignments.CanAccessHospital(AssetPermissions.ServiceRead, hospitalId))
            return Failure<HospitalAssetServiceRecordPage>("Resource not found.", 404);

        var assetExists = await db.HospitalAssets.AnyAsync(
            asset => asset.HospitalId == hospitalId && asset.Id == assetId,
            cancellationToken);
        if (!assetExists)
            return Failure<HospitalAssetServiceRecordPage>("Resource not found.", 404);

        var query = db.HospitalAssetServiceRecords.AsNoTracking()
            .Where(record => record.HospitalId == hospitalId && record.HospitalAssetId == assetId);
        var total = await query.CountAsync(cancellationToken);
        var records = await query
            .OrderByDescending(record => record.PerformedOn)
            .ThenByDescending(record => record.CreatedAtUtc)
            .ThenByDescending(record => record.Id)
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        return HospitalAssetResult<HospitalAssetServiceRecordPage>.Success(new(
            records.Select(ToServiceRecordDto).ToArray(),
            request.SafePage,
            request.SafePageSize,
            total));
    }

    public async Task<HospitalAssetResult<HospitalAssetServiceRecordDto>> CreateServiceRecordAsync(
        Guid hospitalId,
        Guid assetId,
        HospitalAssetServiceRecordInput input,
        CancellationToken cancellationToken)
    {
        if (db.CurrentTenantId is null || db.CurrentTenantId == Guid.Empty)
            return Failure<HospitalAssetServiceRecordDto>("Tenant context required.", 400);
        if (!roleAssignments.CanManageHospital(AssetPermissions.ServiceRecord, hospitalId))
            return Failure<HospitalAssetServiceRecordDto>("Resource not found.", 404);

        var assetExists = await db.HospitalAssets.AnyAsync(
            asset => asset.HospitalId == hospitalId && asset.Id == assetId,
            cancellationToken);
        if (!assetExists)
            return Failure<HospitalAssetServiceRecordDto>("Resource not found.", 404);

        var validated = ValidateServiceRecord(input);
        if (validated.Error is not null)
            return Failure<HospitalAssetServiceRecordDto>(validated.Error, 400);

        var record = new HospitalAssetServiceRecord
        {
            TenantId = db.CurrentTenantId.Value,
            HospitalId = hospitalId,
            HospitalAssetId = assetId,
            ActivityType = validated.ActivityType!,
            ReferenceNumber = validated.ReferenceNumber,
            ProviderName = validated.ProviderName,
            PerformedOn = input.PerformedOn,
            NextDueOn = input.NextDueOn,
            Summary = validated.Summary!,
            Notes = validated.Notes
        };

        db.HospitalAssetServiceRecords.Add(record);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return HospitalAssetResult<HospitalAssetServiceRecordDto>.Created(ToServiceRecordDto(record));
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return Failure<HospitalAssetServiceRecordDto>("Resource not found.", 404);
        }
    }

    private static (string? ActivityType, string? ReferenceNumber, string? ProviderName,
        string? Summary, string? Notes, string? Error) ValidateServiceRecord(
        HospitalAssetServiceRecordInput input)
    {
        var activityType = NormalizeRequired(input.ActivityType);
        var summary = NormalizeRequired(input.Summary);
        var referenceNumber = NormalizeOptional(input.ReferenceNumber);
        var providerName = NormalizeOptional(input.ProviderName);
        var notes = NormalizeOptional(input.Notes);

        if (activityType is null || activityType.Length > 80)
            return (null, null, null, null, null, "Activity type is required and must be at most 80 characters.");
        if (input.PerformedOn == default)
            return (null, null, null, null, null, "Performed date is required.");
        if (input.NextDueOn is { } nextDue && nextDue < input.PerformedOn)
            return (null, null, null, null, null, "Next due date cannot be earlier than the performed date.");
        if (summary is null || summary.Length > 500)
            return (null, null, null, null, null, "Summary is required and must be at most 500 characters.");
        if (referenceNumber?.Length > 80 || providerName?.Length > 160 || notes?.Length > 2000)
            return (null, null, null, null, null, "Optional service-history metadata exceeds its maximum length.");

        return (activityType, referenceNumber, providerName, summary, notes, null);
    }

    private static HospitalAssetServiceRecordDto ToServiceRecordDto(HospitalAssetServiceRecord record) => new(
        record.Id,
        record.HospitalId,
        record.HospitalAssetId,
        record.ActivityType,
        record.ReferenceNumber,
        record.ProviderName,
        record.PerformedOn,
        record.NextDueOn,
        record.Summary,
        record.Notes,
        record.CreatedAtUtc,
        record.UpdatedAtUtc);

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

    private static bool IsForeignKeyViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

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
