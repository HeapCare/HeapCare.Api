namespace HeapCare.Application.Tenancy;

/// <summary>
/// Request-scoped, immutable snapshot of the active role assignments for one
/// tenant membership. This is data only: existing authorization continues to
/// use the legacy membership role/scope context until all resource consumers
/// are migrated and scope semantics have been approved.
/// </summary>
public interface ITenantRoleAssignmentContext
{
    Guid? TenantId { get; }
    Guid? MembershipId { get; }
    bool IsInitialized { get; }
    IReadOnlyList<TenantRoleAssignmentAuthorization> Assignments { get; }

    /// <summary>
    /// Coarse permission check only. Resource operations must use one of the
    /// permission-and-scope methods below.
    /// </summary>
    bool HasAnyAssignmentPermission(string permissionCode);

    /// <summary>
    /// Returns only scopes owned by assignments that grant every requested
    /// permission. This is intended for permission-specific list-query filters;
    /// it must not be cached or reused for a different operation.
    /// </summary>
    IReadOnlyList<OrganizationScope> GetAuthorizedScopes(params string[] permissionCodes);

    bool CanAccessTenant(string permissionCode);
    bool CanAccessHospital(string permissionCode, Guid hospitalId);
    bool CanManageHospital(string permissionCode, Guid hospitalId);
    bool CanAccessDepartment(string permissionCode, Guid hospitalId, Guid departmentId);
    bool CanManageDepartment(string permissionCode, Guid hospitalId, Guid departmentId);

    void SetAssignments(
        Guid tenantId,
        Guid membershipId,
        IReadOnlyList<TenantRoleAssignmentAuthorization> assignments);
}

public sealed class TenantRoleAssignmentContext : ITenantRoleAssignmentContext
{
    private IReadOnlyList<TenantRoleAssignmentAuthorization> _assignments =
        Array.Empty<TenantRoleAssignmentAuthorization>();

    public Guid? TenantId { get; private set; }
    public Guid? MembershipId { get; private set; }
    public bool IsInitialized { get; private set; }
    public IReadOnlyList<TenantRoleAssignmentAuthorization> Assignments => _assignments;

    public bool HasAnyAssignmentPermission(string permissionCode) =>
        IsInitialized &&
        !string.IsNullOrWhiteSpace(permissionCode) &&
        _assignments.Any(assignment => HasPermission(assignment, permissionCode));

    /// <summary>
    /// Builds an operation-specific scope projection. An assignment contributes
    /// scopes only when that same assignment grants every requested permission.
    /// Scope rows are not joined across assignments to satisfy a permission.
    /// </summary>
    public IReadOnlyList<OrganizationScope> GetAuthorizedScopes(params string[] permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);
        if (!IsInitialized ||
            permissionCodes.Length == 0 ||
            permissionCodes.Any(string.IsNullOrWhiteSpace))
            return Array.Empty<OrganizationScope>();

        var required = permissionCodes
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return Array.AsReadOnly(_assignments
            .Where(assignment => required.All(permission =>
                HasPermission(assignment, permission)))
            .SelectMany(assignment => assignment.Scopes)
            .Distinct()
            .OrderBy(scope => scope.ScopeType, StringComparer.Ordinal)
            .ThenBy(scope => scope.HospitalId)
            .ThenBy(scope => scope.DepartmentId)
            .ToArray());
    }

    /// <summary>
    /// Checks a permission only against a Tenant-scoped assignment. Tenant
    /// scope applies to tenant-owned resources; hospital and department scopes
    /// cannot be borrowed for a tenant-level operation.
    /// </summary>
    public bool CanAccessTenant(string permissionCode) =>
        HasPermissionAndScope(
            permissionCode,
            assignment => assignment.Scopes.Any(scope =>
                scope.ScopeType == OrganizationScopeTypes.Tenant));

    /// <summary>
    /// Compatibility semantics mirror OrganizationScopeContext.CanAccessHospital,
    /// but the permission and matching scope must belong to the same assignment.
    /// A department-scoped assignment can read its parent hospital as before.
    /// </summary>
    public bool CanAccessHospital(string permissionCode, Guid hospitalId) =>
        hospitalId != Guid.Empty &&
        HasPermissionAndScope(
            permissionCode,
            assignment => assignment.Scopes.Any(scope =>
                scope.ScopeType == OrganizationScopeTypes.Tenant ||
                (scope.ScopeType == OrganizationScopeTypes.Hospital &&
                 scope.HospitalId == hospitalId) ||
                (scope.ScopeType == OrganizationScopeTypes.Department &&
                 scope.HospitalId == hospitalId)));

    /// <summary>
    /// Compatibility semantics mirror OrganizationScopeContext.CanManageHospital:
    /// department scope alone does not grant hospital-management authority.
    /// </summary>
    public bool CanManageHospital(string permissionCode, Guid hospitalId) =>
        hospitalId != Guid.Empty &&
        HasPermissionAndScope(
            permissionCode,
            assignment => assignment.Scopes.Any(scope =>
                scope.ScopeType == OrganizationScopeTypes.Tenant ||
                (scope.ScopeType == OrganizationScopeTypes.Hospital &&
                 scope.HospitalId == hospitalId)));

    /// <summary>
    /// Checks a permission and an exact matching resource scope on one assignment.
    /// Tenant and Hospital scopes retain the existing inheritance behavior for
    /// hospital-owned departments; Department scope is exact.
    /// </summary>
    public bool CanAccessDepartment(string permissionCode, Guid hospitalId, Guid departmentId) =>
        hospitalId != Guid.Empty &&
        departmentId != Guid.Empty &&
        HasPermissionAndScope(
            permissionCode,
            assignment => assignment.Scopes.Any(scope =>
                scope.ScopeType == OrganizationScopeTypes.Tenant ||
                (scope.ScopeType == OrganizationScopeTypes.Hospital &&
                 scope.HospitalId == hospitalId) ||
                (scope.ScopeType == OrganizationScopeTypes.Department &&
                 scope.HospitalId == hospitalId &&
                 scope.DepartmentId == departmentId)));

    public bool CanManageDepartment(string permissionCode, Guid hospitalId, Guid departmentId) =>
        CanAccessDepartment(permissionCode, hospitalId, departmentId);

    private bool HasPermissionAndScope(
        string permissionCode,
        Func<TenantRoleAssignmentAuthorization, bool> scopePredicate) =>
        IsInitialized &&
        !string.IsNullOrWhiteSpace(permissionCode) &&
        _assignments.Any(assignment =>
            HasPermission(assignment, permissionCode) &&
            scopePredicate(assignment));

    private static bool HasPermission(
        TenantRoleAssignmentAuthorization assignment,
        string permissionCode) =>
        assignment.Permissions.Contains(permissionCode, StringComparer.Ordinal);

    public void SetAssignments(
        Guid tenantId,
        Guid membershipId,
        IReadOnlyList<TenantRoleAssignmentAuthorization> assignments)
    {
        ArgumentNullException.ThrowIfNull(assignments);

        if (IsInitialized)
            throw new InvalidOperationException(
                "Tenant role-assignment context cannot change during a request.");
        if (tenantId == Guid.Empty)
            throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (membershipId == Guid.Empty)
            throw new ArgumentException("Membership ID cannot be empty.", nameof(membershipId));

        var snapshot = assignments
            .Select(assignment =>
            {
                ArgumentNullException.ThrowIfNull(assignment);
                if (assignment.TenantId != tenantId || assignment.MembershipId != membershipId)
                    throw new ArgumentException(
                        "Every role assignment must belong to the current tenant membership.",
                        nameof(assignments));
                if (assignment.AssignmentId == Guid.Empty || assignment.RoleId == Guid.Empty)
                    throw new ArgumentException(
                        "Role assignment and role identifiers must be non-empty.",
                        nameof(assignments));
                if (string.IsNullOrWhiteSpace(assignment.RoleCode) ||
                    assignment.Status != "Active")
                    throw new ArgumentException(
                        "Only active assignments with a valid role code can enter the request snapshot.",
                        nameof(assignments));
                if (assignment.Permissions.Count == 0 ||
                    assignment.Permissions.Any(string.IsNullOrWhiteSpace))
                    throw new ArgumentException(
                        "An assignment snapshot must contain its own validated permission list.",
                        nameof(assignments));

                var scopes = Array.AsReadOnly(assignment.Scopes.ToArray());
                var permissions = Array.AsReadOnly(assignment.Permissions
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray());

                return assignment with
                {
                    Scopes = scopes,
                    Permissions = permissions
                };
            })
            .OrderBy(value => value.EffectiveFromUtc)
            .ThenBy(value => value.AssignmentId)
            .ToArray();

        if (snapshot.Select(value => value.AssignmentId).Distinct().Count() != snapshot.Length)
            throw new ArgumentException("Role assignment identifiers must be unique.", nameof(assignments));

        TenantId = tenantId;
        MembershipId = membershipId;
        _assignments = Array.AsReadOnly(snapshot);
        IsInitialized = true;
    }
}
