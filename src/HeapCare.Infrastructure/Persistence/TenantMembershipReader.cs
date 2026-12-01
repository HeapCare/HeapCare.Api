using HeapCare.Application.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Persistence;

public sealed class TenantMembershipReader(HeapCareDbContext db) : ITenantMembershipReader
{
    public async Task<TenantMembershipAuthorization?> FindActiveMembershipAsync(
        Guid tenantId,
        string issuer,
        string subject,
        CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(issuer) ||
            string.IsNullOrWhiteSpace(subject) || issuer.Length > 255 || subject.Length > 255)
            return null;

        var membership = await db.TenantMemberships
            .IgnoreQueryFilters()
            .Include(value => value.Scopes)
            .AsNoTracking()
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId &&
                         value.Issuer == issuer &&
                         value.Subject == subject &&
                         value.IsActive &&
                         db.Tenants.Any(tenant => tenant.Id == tenantId && tenant.Status == TenantStatuses.Active),
                cancellationToken);

        if (membership is null)
            return null;

        var role = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId &&
                            value.Code == membership.Role &&
                            value.IsActive)
            .Select(value => new { value.Id, value.Code, value.IsSystem })
            .SingleOrDefaultAsync(cancellationToken);

        if (role is null)
            return null;

        var permissions = await db.TenantRolePermissions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
            .OrderBy(value => value.PermissionCode)
            .Select(value => value.PermissionCode)
            .ToArrayAsync(cancellationToken);

        // Unknown or explicitly gated permissions must fail closed. In particular,
        // IPD permissions are catalogue-known but intentionally non-assignable.
        if (permissions.Length == 0 ||
            permissions.Any(permission => !IsValidPermissionForRole(permission, role.IsSystem)))
            return null;

        var scopes = membership.Scopes
            .OrderBy(scope => scope.ScopeType)
            .ThenBy(scope => scope.HospitalId)
            .ThenBy(scope => scope.DepartmentId)
            .Select(scope => new OrganizationScope(scope.ScopeType, scope.HospitalId, scope.DepartmentId))
            .ToArray();

        var roleAssignments = await LoadRoleAssignmentsAsync(
            tenantId, membership.Id, DateTimeOffset.UtcNow, cancellationToken);

        return new TenantMembershipAuthorization(
            membership.Id, role.Code, scopes, permissions, roleAssignments);
    }

    private async Task<IReadOnlyList<TenantRoleAssignmentAuthorization>> LoadRoleAssignmentsAsync(
        Guid tenantId,
        Guid membershipId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var assignments = await db.MembershipRoleAssignments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(value => value.Scopes)
            .Where(value =>
                value.TenantId == tenantId &&
                value.MembershipId == membershipId &&
                value.Status == MembershipRoleAssignmentStatuses.Active &&
                value.EffectiveFromUtc <= now &&
                (!value.EffectiveUntilUtc.HasValue || value.EffectiveUntilUtc > now))
            .OrderBy(value => value.EffectiveFromUtc)
            .ThenBy(value => value.Id)
            .ToListAsync(cancellationToken);

        if (assignments.Count == 0)
            return Array.Empty<TenantRoleAssignmentAuthorization>();

        var roleIds = assignments.Select(value => value.RoleId).Distinct().ToArray();
        var roles = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value =>
                value.TenantId == tenantId &&
                roleIds.Contains(value.Id) &&
                value.IsActive)
            .Select(value => new { value.Id, value.Code, value.IsSystem })
            .ToDictionaryAsync(value => value.Id, cancellationToken);

        if (roles.Count == 0)
            return Array.Empty<TenantRoleAssignmentAuthorization>();

        var grants = await db.TenantRolePermissions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && roleIds.Contains(value.RoleId))
            .OrderBy(value => value.PermissionCode)
            .Select(value => new { value.RoleId, value.PermissionCode })
            .ToListAsync(cancellationToken);

        var grantsByRoleId = grants
            .GroupBy(value => value.RoleId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(value => value.PermissionCode).ToArray());

        var result = new List<TenantRoleAssignmentAuthorization>(assignments.Count);
        foreach (var assignment in assignments)
        {
            if (!roles.TryGetValue(assignment.RoleId, out var role) ||
                !grantsByRoleId.TryGetValue(assignment.RoleId, out var rolePermissions) ||
                rolePermissions.Length == 0 ||
                rolePermissions.Any(permission => !IsValidPermissionForRole(permission, role.IsSystem)))
            {
                // An invalid or inactive role cannot contribute an assignment snapshot.
                // The legacy membership authorization result remains unchanged in this
                // compatibility increment; the new snapshot is informational only.
                continue;
            }

            var assignmentScopes = assignment.Scopes
                .OrderBy(scope => scope.ScopeType, StringComparer.Ordinal)
                .ThenBy(scope => scope.HospitalId)
                .ThenBy(scope => scope.DepartmentId)
                .Select(scope => new OrganizationScope(
                    scope.ScopeType, scope.HospitalId, scope.DepartmentId))
                .ToArray();

            result.Add(new TenantRoleAssignmentAuthorization(
                tenantId,
                membershipId,
                assignment.Id,
                role.Id,
                role.Code,
                assignment.Status,
                assignment.EffectiveFromUtc,
                assignment.EffectiveUntilUtc,
                Array.AsReadOnly(assignmentScopes),
                Array.AsReadOnly(rolePermissions)));
        }

        return Array.AsReadOnly(result.ToArray());
    }

    private static bool IsValidPermissionForRole(string permissionCode, bool isSystemRole)
    {
        var definition = TenantPermissionCatalog.Find(permissionCode);
        return definition is not null &&
               (definition.IsAssignable || (isSystemRole && definition.IsSystemOnly));
    }

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<TenantRoleAssignmentAuthorization>>>
        LoadRoleAssignmentsForMembershipsAsync(
            IReadOnlyCollection<TenantMembership> memberships,
            DateTimeOffset now,
            CancellationToken cancellationToken)
    {
        if (memberships.Count == 0)
            return new Dictionary<Guid, IReadOnlyList<TenantRoleAssignmentAuthorization>>();

        var membershipIds = memberships.Select(value => value.Id).Distinct().ToArray();
        var assignments = await db.MembershipRoleAssignments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(value => value.Scopes)
            .Where(value =>
                membershipIds.Contains(value.MembershipId) &&
                value.Status == MembershipRoleAssignmentStatuses.Active &&
                value.EffectiveFromUtc <= now &&
                (!value.EffectiveUntilUtc.HasValue || value.EffectiveUntilUtc > now))
            .OrderBy(value => value.EffectiveFromUtc)
            .ThenBy(value => value.Id)
            .ToListAsync(cancellationToken);

        if (assignments.Count == 0)
            return new Dictionary<Guid, IReadOnlyList<TenantRoleAssignmentAuthorization>>();

        var roleIds = assignments.Select(value => value.RoleId).Distinct().ToArray();
        var tenantIds = assignments.Select(value => value.TenantId).Distinct().ToArray();
        var roles = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value =>
                tenantIds.Contains(value.TenantId) &&
                roleIds.Contains(value.Id) &&
                value.IsActive)
            .Select(value => new { value.TenantId, value.Id, value.Code, value.IsSystem })
            .ToDictionaryAsync(value => value.Id, cancellationToken);

        var grants = await db.TenantRolePermissions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value =>
                tenantIds.Contains(value.TenantId) &&
                roleIds.Contains(value.RoleId))
            .OrderBy(value => value.PermissionCode)
            .Select(value => new { value.TenantId, value.RoleId, value.PermissionCode })
            .ToListAsync(cancellationToken);

        var grantsByRoleId = grants
            .GroupBy(value => value.RoleId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(value => value.PermissionCode).ToArray());

        var result = new Dictionary<Guid, List<TenantRoleAssignmentAuthorization>>();
        foreach (var assignment in assignments)
        {
            if (!roles.TryGetValue(assignment.RoleId, out var role) ||
                role.TenantId != assignment.TenantId ||
                !grantsByRoleId.TryGetValue(assignment.RoleId, out var rolePermissions) ||
                rolePermissions.Length == 0 ||
                rolePermissions.Any(permission => !IsValidPermissionForRole(permission, role.IsSystem)))
            {
                // Invalid or inactive roles never contribute to the UI context.
                // This response is informational; API authorization still checks
                // permission and scope on the same active assignment.
                continue;
            }

            var assignmentScopes = assignment.Scopes
                .OrderBy(scope => scope.ScopeType, StringComparer.Ordinal)
                .ThenBy(scope => scope.HospitalId)
                .ThenBy(scope => scope.DepartmentId)
                .Select(scope => new OrganizationScope(
                    scope.ScopeType, scope.HospitalId, scope.DepartmentId))
                .ToArray();

            if (!result.TryGetValue(assignment.MembershipId, out var membershipAssignments))
            {
                membershipAssignments = [];
                result.Add(assignment.MembershipId, membershipAssignments);
            }

            membershipAssignments.Add(new TenantRoleAssignmentAuthorization(
                assignment.TenantId,
                assignment.MembershipId,
                assignment.Id,
                role.Id,
                role.Code,
                assignment.Status,
                assignment.EffectiveFromUtc,
                assignment.EffectiveUntilUtc,
                Array.AsReadOnly(assignmentScopes),
                Array.AsReadOnly(rolePermissions)));
        }

        return result.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<TenantRoleAssignmentAuthorization>)
                Array.AsReadOnly(pair.Value.ToArray()));
    }

    public async Task<TenantMembershipPage<UserTenantContextDto>> ListActiveTenantContextsAsync(
        string issuer,
        string subject,
        TenantMembershipPageRequest page,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(issuer) || issuer.Length > 255 ||
            string.IsNullOrWhiteSpace(subject) || subject.Length > 255)
        {
            return new TenantMembershipPage<UserTenantContextDto>(
                Array.Empty<UserTenantContextDto>(), page.SafePage, page.SafePageSize, 0);
        }

        var memberships = db.TenantMemberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value =>
                value.Issuer == issuer &&
                value.Subject == subject &&
                value.IsActive &&
                db.Tenants.IgnoreQueryFilters().Any(tenant =>
                    tenant.Id == value.TenantId &&
                    tenant.Status == TenantStatuses.Active));

        var totalCount = await memberships.CountAsync(cancellationToken);
        var pageMemberships = await memberships
            .Include(value => value.Scopes)
            .OrderBy(value => value.TenantId)
            .ThenBy(value => value.Id)
            .Skip(page.Skip)
            .Take(page.SafePageSize)
            .ToListAsync(cancellationToken);

        if (pageMemberships.Count == 0)
        {
            return new TenantMembershipPage<UserTenantContextDto>(
                Array.Empty<UserTenantContextDto>(), page.SafePage, page.SafePageSize, totalCount);
        }

        var tenantIds = pageMemberships.Select(value => value.TenantId).Distinct().ToArray();
        var tenants = await db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => tenantIds.Contains(value.Id) && value.Status == TenantStatuses.Active)
            .Select(value => new { value.Id, value.Name, value.Slug })
            .ToDictionaryAsync(value => value.Id, cancellationToken);

        var roleCodes = pageMemberships.Select(value => value.Role).Distinct(StringComparer.Ordinal).ToArray();
        var roles = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => tenantIds.Contains(value.TenantId) &&
                            roleCodes.Contains(value.Code) &&
                            value.IsActive)
            .Select(value => new { value.TenantId, value.Code, value.Id, value.IsSystem })
            .ToListAsync(cancellationToken);
        var roleIds = roles.Select(value => value.Id).ToArray();
        var grants = await db.TenantRolePermissions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => tenantIds.Contains(value.TenantId) && roleIds.Contains(value.RoleId))
            .Select(value => new { value.TenantId, value.RoleId, value.PermissionCode })
            .ToListAsync(cancellationToken);

        var rolesByTenantAndCode = roles.ToDictionary(
            value => (value.TenantId, value.Code),
            value => value);
        var grantsByRoleId = grants
            .GroupBy(value => value.RoleId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(value => value.PermissionCode)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray());

        var roleAssignmentsByMembership = await LoadRoleAssignmentsForMembershipsAsync(
            pageMemberships,
            DateTimeOffset.UtcNow,
            cancellationToken);

        var items = pageMemberships
            .Where(value => tenants.ContainsKey(value.TenantId))
            .Select(value =>
            {
                var tenant = tenants[value.TenantId];
                if (!rolesByTenantAndCode.TryGetValue((value.TenantId, value.Role), out var role) ||
                    !grantsByRoleId.TryGetValue(role.Id, out var permissions) ||
                    permissions.Count == 0 ||
                    permissions.Any(permission => !IsValidPermissionForRole(permission, role.IsSystem)))
                    return null;

                var scopes = value.Scopes
                    .OrderBy(scope => scope.ScopeType)
                    .ThenBy(scope => scope.HospitalId)
                    .ThenBy(scope => scope.DepartmentId)
                    .Select(scope => new OrganizationScope(
                        scope.ScopeType, scope.HospitalId, scope.DepartmentId))
                    .ToArray();

                var roleAssignments = roleAssignmentsByMembership.TryGetValue(value.Id, out var assignmentsForMembership)
                    ? assignmentsForMembership
                    : Array.Empty<TenantRoleAssignmentAuthorization>();

                return new UserTenantContextDto(
                    value.TenantId, tenant.Name, tenant.Slug, value.Role, scopes, permissions, roleAssignments);
            })
            .Where(value => value is not null)
            .Select(value => value!)
            .ToArray();

        return new TenantMembershipPage<UserTenantContextDto>(
            items, page.SafePage, page.SafePageSize, totalCount);
    }
}
