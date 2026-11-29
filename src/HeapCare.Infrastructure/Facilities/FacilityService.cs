using HeapCare.Application.Facilities;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Facilities;

public sealed partial class FacilityService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IFacilityService
{
    private IReadOnlyList<OrganizationScope> AuthorizedScopes(string permissionCode) =>
        roleAssignmentContext.GetAuthorizedScopes(permissionCode);

    private IQueryable<Hospital> ScopedHospitals(string permissionCode)
    {
        var scopes = AuthorizedScopes(permissionCode);
        if (scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
            return db.Hospitals;

        var hospitalIds = scopes
            .Where(scope => scope.ScopeType is OrganizationScopeTypes.Hospital or OrganizationScopeTypes.Department)
            .Select(scope => scope.HospitalId!.Value)
            .Distinct()
            .ToArray();

        return db.Hospitals.Where(hospital => hospitalIds.Contains(hospital.Id));
    }

    private IQueryable<Department> ScopedDepartments(string permissionCode)
    {
        var scopes = AuthorizedScopes(permissionCode);
        if (scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
            return db.Departments;

        var hospitalIds = scopes
            .Where(scope => scope.ScopeType == OrganizationScopeTypes.Hospital)
            .Select(scope => scope.HospitalId!.Value)
            .Distinct()
            .ToArray();
        var departmentIds = scopes
            .Where(scope => scope.ScopeType == OrganizationScopeTypes.Department)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        return db.Departments.Where(department =>
            hospitalIds.Contains(department.HospitalId) ||
            departmentIds.Contains(department.Id));
    }

    private IQueryable<Ward> ScopedWards(string permissionCode)
    {
        var scopes = AuthorizedScopes(permissionCode);
        if (scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
            return db.Wards;

        var hospitalIds = scopes
            .Where(scope => scope.ScopeType is OrganizationScopeTypes.Hospital or OrganizationScopeTypes.Department)
            .Select(scope => scope.HospitalId!.Value)
            .Distinct()
            .ToArray();
        var departmentIds = scopes
            .Where(scope => scope.ScopeType == OrganizationScopeTypes.Department)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        return db.Wards.Where(ward =>
            departmentIds.Contains(ward.DepartmentId) ||
            db.Departments.Any(department =>
                department.Id == ward.DepartmentId &&
                hospitalIds.Contains(department.HospitalId)));
    }

    private IQueryable<Room> ScopedRooms(string permissionCode)
    {
        var scopes = AuthorizedScopes(permissionCode);
        if (scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
            return db.Rooms;

        var hospitalIds = scopes
            .Where(scope => scope.ScopeType is OrganizationScopeTypes.Hospital or OrganizationScopeTypes.Department)
            .Select(scope => scope.HospitalId!.Value)
            .Distinct()
            .ToArray();
        var departmentIds = scopes
            .Where(scope => scope.ScopeType == OrganizationScopeTypes.Department)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        return db.Rooms.Where(room =>
            db.Wards.Any(ward =>
                ward.Id == room.WardId &&
                (departmentIds.Contains(ward.DepartmentId) ||
                 db.Departments.Any(department =>
                     department.Id == ward.DepartmentId &&
                     hospitalIds.Contains(department.HospitalId)))));
    }

    private IQueryable<Bed> ScopedBeds(string permissionCode)
    {
        var scopes = AuthorizedScopes(permissionCode);
        if (scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
            return db.Beds;

        var hospitalIds = scopes
            .Where(scope => scope.ScopeType is OrganizationScopeTypes.Hospital or OrganizationScopeTypes.Department)
            .Select(scope => scope.HospitalId!.Value)
            .Distinct()
            .ToArray();
        var departmentIds = scopes
            .Where(scope => scope.ScopeType == OrganizationScopeTypes.Department)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        return db.Beds.Where(bed =>
            db.Rooms.Any(room =>
                room.Id == bed.RoomId &&
                db.Wards.Any(ward =>
                    ward.Id == room.WardId &&
                    (departmentIds.Contains(ward.DepartmentId) ||
                     db.Departments.Any(department =>
                         department.Id == ward.DepartmentId &&
                         hospitalIds.Contains(department.HospitalId))))));
    }

    private static FacilityResult<T> NotFound<T>() =>
        FacilityResult<T>.Failure("Resource not found.", 404);

    private static FacilityResult<T> ValidationFailure<T>(string field, string message) =>
        FacilityResult<T>.Failure($"{field}: {message}", 400);

    private static FacilityResult<T> Conflict<T>(string message) =>
        FacilityResult<T>.Failure(message, 409);

    private static FacilityResult<T> ConcurrencyConflict<T>() =>
        FacilityResult<T>.Failure("Resource changed concurrently. Reload and retry.", 409);

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static bool IsForeignKeyViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

    private static string? NormalizeText(string? value) => value?.Trim();
    private static string? NormalizeCode(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
}
