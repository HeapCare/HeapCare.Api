using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Inpatient;

public sealed class InpatientBedBoardService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IInpatientBedBoardService
{
    public async Task<InpatientOperationResult<InpatientBedBoardPage>> ListAsync(
        Guid hospitalId,
        InpatientBedBoardPageRequest request,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || request is null)
            return InpatientOperationResult<InpatientBedBoardPage>.Failure(
                "A valid hospital and bed-board request are required.", 400);

        var scopes = GetAuthorizedScopes(InpatientPermissions.Read);
        var hasHospitalWideScope = HasHospitalWideScope(scopes, hospitalId);
        var departmentIds = GetDepartmentIds(scopes, hospitalId);

        // A parent hospital context does not grant hospital-wide bed visibility.
        // Only an inpatient.read assignment with a Tenant/Hospital scope, or an
        // exact Department scope, contributes rows to this board.
        if (!hasHospitalWideScope && departmentIds.Length == 0)
            return InpatientOperationResult<InpatientBedBoardPage>.Failure(
                "Hospital not found.", 404);

        var query =
            from bed in db.Beds.AsNoTracking()
            join room in db.Rooms.AsNoTracking()
                on new { bed.TenantId, Id = bed.RoomId }
                equals new { room.TenantId, Id = room.Id }
            join ward in db.Wards.AsNoTracking()
                on new { room.TenantId, Id = room.WardId }
                equals new { ward.TenantId, Id = ward.Id }
            join department in db.Departments.AsNoTracking()
                on new { ward.TenantId, Id = ward.DepartmentId }
                equals new { department.TenantId, Id = department.Id }
            where department.HospitalId == hospitalId
            select new
            {
                DepartmentId = department.Id,
                DepartmentName = department.Name,
                WardId = ward.Id,
                WardName = ward.Name,
                RoomId = room.Id,
                RoomName = room.Name,
                BedId = bed.Id,
                BedNumber = bed.Number,
                bed.IsActive,
                IsOccupied = db.InpatientBedPlacements.AsNoTracking().Any(placement =>
                    placement.HospitalId == hospitalId &&
                    placement.BedId == bed.Id &&
                    placement.EndedAtUtc == null)
            };

        if (!hasHospitalWideScope)
            query = query.Where(item => departmentIds.Contains(item.DepartmentId));

        var totalCount = await query.CountAsync(cancellationToken);
        var page = request.SafePage;
        var pageSize = request.SafePageSize;
        var rows = await query
            .OrderBy(item => item.DepartmentName)
            .ThenBy(item => item.WardName)
            .ThenBy(item => item.RoomName)
            .ThenBy(item => item.BedNumber)
            .ThenBy(item => item.BedId)
            .Skip(request.Skip)
            .Take(pageSize)
            .Select(item => new InpatientBedBoardItem(
                item.DepartmentId,
                item.DepartmentName,
                item.WardId,
                item.WardName,
                item.RoomId,
                item.RoomName,
                item.BedId,
                item.BedNumber,
                item.IsActive,
                item.IsOccupied))
            .ToListAsync(cancellationToken);

        return InpatientOperationResult<InpatientBedBoardPage>.Success(
            new InpatientBedBoardPage(rows, page, pageSize, totalCount));
    }

    private IReadOnlyList<OrganizationScope> GetAuthorizedScopes(params string[] permissionCodes)
    {
        // Match the request-scoped persisted role-assignment snapshot to the
        // current database tenant. Direct/uninitialized contexts fail closed.
        if (!roleAssignments.IsInitialized ||
            !roleAssignments.TenantId.HasValue ||
            db.CurrentTenantId is not Guid currentTenantId ||
            roleAssignments.TenantId.Value != currentTenantId)
            return Array.Empty<OrganizationScope>();

        return roleAssignments.GetAuthorizedScopes(permissionCodes);
    }

    private static bool HasHospitalWideScope(
        IReadOnlyList<OrganizationScope> scopes,
        Guid hospitalId) =>
        scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant) ||
        scopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Hospital &&
            scope.HospitalId == hospitalId);

    private static Guid[] GetDepartmentIds(
        IReadOnlyList<OrganizationScope> scopes,
        Guid hospitalId) =>
        scopes
            .Where(scope =>
                scope.ScopeType == OrganizationScopeTypes.Department &&
                scope.HospitalId == hospitalId &&
                scope.DepartmentId.HasValue)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();
}
