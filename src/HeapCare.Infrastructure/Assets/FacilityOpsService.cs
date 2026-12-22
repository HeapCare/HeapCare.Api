using HeapCare.Application.Governance;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Assets;

internal sealed class FacilityOpsService(
    HeapCareDbContext db,
    ITenantContext tenantContext,
    ITenantRoleAssignmentContext roleAssignmentContext) : IFacilityOpsService
{
    private Guid RequireTenantId() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private bool HasHospitalPermission(Guid hospitalId, string permission) =>
        roleAssignmentContext.Assignments.Any(a =>
            a.Permissions.Contains(permission, StringComparer.Ordinal) &&
            a.Scopes.Any(s => s.ScopeType == OrganizationScopeTypes.Tenant ||
                              (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId)));

    public async Task<GovernanceOpResult<IReadOnlyList<AssetMaintenanceWorkOrderDto>>> ListWorkOrdersAsync(
        Guid hospitalId, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var items = await db.AssetMaintenanceWorkOrders.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderBy(x => x.ScheduledDueUtc)
            .Select(x => new AssetMaintenanceWorkOrderDto(
                x.Id, x.HospitalId, x.AssetId, x.WorkOrderType, x.Title, x.Status, x.ScheduledDueUtc, x.AssignedTo, x.CompletedAtUtc, x.CompletionNotes))
            .ToListAsync(cancellationToken);
        return GovernanceOpResult<IReadOnlyList<AssetMaintenanceWorkOrderDto>>.Ok(items);
    }

    public async Task<GovernanceOpResult<AssetMaintenanceWorkOrderDto>> CreateWorkOrderAsync(
        Guid hospitalId, CreateAssetWorkOrderInput input, string actorSubject, CancellationToken cancellationToken)
    {
        if (!HasHospitalPermission(hospitalId, GovernancePermissions.AssetWorkOrderManage))
            return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Fail("Asset work-order management permission required for this hospital.", 403);
        var tenantId = RequireTenantId();
        var assetExists = await db.HospitalAssets.AnyAsync(a => a.TenantId == tenantId && a.HospitalId == hospitalId && a.Id == input.AssetId, cancellationToken);
        if (!assetExists)
            return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Fail("Asset not found in this hospital.", 404);
        if (string.IsNullOrWhiteSpace(input.Title))
            return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Fail("Work-order title is required.");

        var entity = new AssetMaintenanceWorkOrder
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AssetId = input.AssetId,
            WorkOrderType = string.IsNullOrWhiteSpace(input.WorkOrderType) ? "Preventive" : input.WorkOrderType.Trim(),
            Title = input.Title.Trim(),
            Status = "Open",
            ScheduledDueUtc = input.ScheduledDueUtc,
            AssignedTo = input.AssignedTo?.Trim(),
            CreatedBySubject = actorSubject,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.AssetMaintenanceWorkOrders.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Created(new AssetMaintenanceWorkOrderDto(
            entity.Id, entity.HospitalId, entity.AssetId, entity.WorkOrderType, entity.Title, entity.Status, entity.ScheduledDueUtc, entity.AssignedTo, entity.CompletedAtUtc, entity.CompletionNotes));
    }

    public async Task<GovernanceOpResult<AssetMaintenanceWorkOrderDto>> CompleteWorkOrderAsync(
        Guid hospitalId, Guid workOrderId, CompleteAssetWorkOrderInput input, string actorSubject, CancellationToken cancellationToken)
    {
        if (!HasHospitalPermission(hospitalId, GovernancePermissions.AssetWorkOrderManage))
            return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Fail("Asset work-order management permission required for this hospital.", 403);
        if (string.IsNullOrWhiteSpace(input.CompletionNotes))
            return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Fail("CompletionNotes are required.");

        var tenantId = RequireTenantId();
        var entity = await db.AssetMaintenanceWorkOrders.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == workOrderId, cancellationToken);
        if (entity is null)
            return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Fail("Work order not found.", 404);

        entity.Status = "Completed";
        entity.CompletedAtUtc = DateTimeOffset.UtcNow;
        entity.CompletionNotes = input.CompletionNotes.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<AssetMaintenanceWorkOrderDto>.Ok(new AssetMaintenanceWorkOrderDto(
            entity.Id, entity.HospitalId, entity.AssetId, entity.WorkOrderType, entity.Title, entity.Status, entity.ScheduledDueUtc, entity.AssignedTo, entity.CompletedAtUtc, entity.CompletionNotes));
    }

    public async Task<GovernanceOpResult<IReadOnlyList<AssetCalibrationCertificateDto>>> ListCalibrationsAsync(
        Guid hospitalId, Guid? assetId, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var q = db.AssetCalibrationCertificates.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId);
        if (assetId.HasValue) q = q.Where(x => x.AssetId == assetId.Value);
        var items = await q.OrderByDescending(x => x.CalibratedAtUtc)
            .Select(x => new AssetCalibrationCertificateDto(x.Id, x.HospitalId, x.AssetId, x.CertificateNumber, x.CalibratedAtUtc, x.ExpiresAtUtc, x.VendorName, x.Outcome))
            .ToListAsync(cancellationToken);
        return GovernanceOpResult<IReadOnlyList<AssetCalibrationCertificateDto>>.Ok(items);
    }

    public async Task<GovernanceOpResult<AssetCalibrationCertificateDto>> RecordCalibrationAsync(
        Guid hospitalId, RecordAssetCalibrationInput input, string actorSubject, CancellationToken cancellationToken)
    {
        if (!HasHospitalPermission(hospitalId, GovernancePermissions.AssetCalibrationManage))
            return GovernanceOpResult<AssetCalibrationCertificateDto>.Fail("Calibration management permission required for this hospital.", 403);
        var tenantId = RequireTenantId();
        var assetExists = await db.HospitalAssets.AnyAsync(a => a.TenantId == tenantId && a.HospitalId == hospitalId && a.Id == input.AssetId, cancellationToken);
        if (!assetExists)
            return GovernanceOpResult<AssetCalibrationCertificateDto>.Fail("Asset not found in this hospital.", 404);
        if (string.IsNullOrWhiteSpace(input.CertificateNumber) || input.ExpiresAtUtc <= input.CalibratedAtUtc)
            return GovernanceOpResult<AssetCalibrationCertificateDto>.Fail("Valid CertificateNumber and ExpiresAtUtc after CalibratedAtUtc are required.");

        var entity = new AssetCalibrationCertificate
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AssetId = input.AssetId,
            CertificateNumber = input.CertificateNumber.Trim(),
            CalibratedAtUtc = input.CalibratedAtUtc,
            ExpiresAtUtc = input.ExpiresAtUtc,
            VendorName = input.VendorName.Trim(),
            Outcome = input.Outcome is "Pass" or "Fail" ? input.Outcome : "Pass",
            RecordedBySubject = actorSubject,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.AssetCalibrationCertificates.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<AssetCalibrationCertificateDto>.Created(new AssetCalibrationCertificateDto(
            entity.Id, entity.HospitalId, entity.AssetId, entity.CertificateNumber, entity.CalibratedAtUtc, entity.ExpiresAtUtc, entity.VendorName, entity.Outcome));
    }

    public async Task<GovernanceOpResult<IReadOnlyList<FacilityUtilityInspectionDto>>> ListUtilityInspectionsAsync(
        Guid hospitalId, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenantId();
        var items = await db.FacilityUtilityInspections.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.InspectedAtUtc)
            .Select(x => new FacilityUtilityInspectionDto(x.Id, x.HospitalId, x.UtilityType, x.AreaName, x.Status, x.Findings, x.InspectedAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOpResult<IReadOnlyList<FacilityUtilityInspectionDto>>.Ok(items);
    }

    public async Task<GovernanceOpResult<FacilityUtilityInspectionDto>> RecordUtilityInspectionAsync(
        Guid hospitalId, RecordFacilityUtilityInspectionInput input, string actorSubject, CancellationToken cancellationToken)
    {
        if (!HasHospitalPermission(hospitalId, GovernancePermissions.FacilityInspectionManage))
            return GovernanceOpResult<FacilityUtilityInspectionDto>.Fail("Facility inspection management permission required for this hospital.", 403);
        if (string.IsNullOrWhiteSpace(input.UtilityType) || string.IsNullOrWhiteSpace(input.AreaName) || string.IsNullOrWhiteSpace(input.Findings))
            return GovernanceOpResult<FacilityUtilityInspectionDto>.Fail("UtilityType, AreaName, and Findings are required.");

        var tenantId = RequireTenantId();
        var entity = new FacilityUtilityInspection
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            UtilityType = input.UtilityType.Trim(),
            AreaName = input.AreaName.Trim(),
            Status = input.Status is "Pass" or "AttentionRequired" or "Fail" ? input.Status : "Pass",
            Findings = input.Findings.Trim(),
            InspectedBySubject = actorSubject,
            InspectedAtUtc = DateTimeOffset.UtcNow
        };
        db.FacilityUtilityInspections.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return GovernanceOpResult<FacilityUtilityInspectionDto>.Created(new FacilityUtilityInspectionDto(
            entity.Id, entity.HospitalId, entity.UtilityType, entity.AreaName, entity.Status, entity.Findings, entity.InspectedAtUtc));
    }
}
