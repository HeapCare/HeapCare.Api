using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Memberships;

/// <summary>
/// Creates the canonical system roles for a tenant provisioned after the
/// persisted-RBAC migration. Existing tenants are seeded by the migration itself.
/// </summary>
public static class TenantRoleBootstrapper
{
    public static async Task<int> BackfillSoloDoctorPermissionsAsync(
        HeapCareDbContext db,
        CancellationToken cancellationToken = default)
    {
        var soloDefinition = TenantPermissionCatalog.SystemRoles
            .FirstOrDefault(value => value.Code == TenantRoles.SoloDoctor);
        if (soloDefinition is null)
            return 0;

        var soloRoles = await db.TenantRoles
            .IgnoreQueryFilters()
            .Where(value => value.IsSystem && value.IsActive && value.Code == TenantRoles.SoloDoctor)
            .Select(value => new { value.TenantId, value.Id })
            .ToListAsync(cancellationToken);

        if (soloRoles.Count == 0)
            return 0;

        var roleIds = soloRoles.Select(value => value.Id).ToArray();
        var existingGrants = await db.TenantRolePermissions
            .IgnoreQueryFilters()
            .Where(value => roleIds.Contains(value.RoleId))
            .Select(value => new { value.RoleId, value.PermissionCode })
            .ToListAsync(cancellationToken);

        var grantsByRole = existingGrants
            .GroupBy(value => value.RoleId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item => item.PermissionCode).ToHashSet(StringComparer.Ordinal));

        var added = 0;
        foreach (var role in soloRoles)
        {
            var actual = grantsByRole.TryGetValue(role.Id, out var set)
                ? set
                : new HashSet<string>(StringComparer.Ordinal);

            foreach (var missingCode in soloDefinition.PermissionCodes.Except(actual, StringComparer.Ordinal))
            {
                db.TenantRolePermissions.Add(new TenantRolePermission
                {
                    TenantId = role.TenantId,
                    RoleId = role.Id,
                    PermissionCode = missingCode
                });
                added++;
            }
        }

        if (added > 0)
            await db.SaveChangesAsync(cancellationToken);

        return added;
    }

    public static async Task EnsureSystemRolesAsync(
        HeapCareDbContext db,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("A tenant identifier is required.", nameof(tenantId));

        var existingRoles = await db.TenantRoles
            .IgnoreQueryFilters()
            .Where(value => value.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        if (existingRoles.Count > 0)
        {
            var expectedCodes = TenantPermissionCatalog.SystemRoles
                .Select(value => value.Code)
                .ToHashSet(StringComparer.Ordinal);
            var existingSystemCodes = existingRoles
                .Where(value => value.IsSystem)
                .Select(value => value.Code)
                .ToHashSet(StringComparer.Ordinal);

            if (!expectedCodes.SetEquals(existingSystemCodes))
                throw new InvalidOperationException(
                    "Tenant system roles are incomplete. Refusing to provision an administrator against a partial RBAC seed.");

            var roleIds = existingRoles.Where(value => value.IsSystem).Select(value => value.Id).ToArray();
            var persistedGrants = await db.TenantRolePermissions
                .IgnoreQueryFilters()
                .Where(value => value.TenantId == tenantId && roleIds.Contains(value.RoleId))
                .Select(value => new { value.RoleId, value.PermissionCode })
                .ToListAsync(cancellationToken);

            var grantsAdded = false;
            foreach (var definition in TenantPermissionCatalog.SystemRoles)
            {
                var role = existingRoles.Single(value => value.Code == definition.Code && value.IsSystem);
                if (!role.IsActive)
                    throw new InvalidOperationException("A system role was unexpectedly deactivated.");

                var actual = persistedGrants
                    .Where(value => value.RoleId == role.Id)
                    .Select(value => value.PermissionCode)
                    .ToHashSet(StringComparer.Ordinal);
                if (!actual.SetEquals(definition.PermissionCodes))
                {
                    // Safely backfill newly introduced baseline grants on SoloDoctor for
                    // existing tenants without relaxing strict verification on legacy roles.
                    if (definition.Code == TenantRoles.SoloDoctor && actual.IsSubsetOf(definition.PermissionCodes))
                    {
                        foreach (var missingCode in definition.PermissionCodes.Except(actual, StringComparer.Ordinal))
                        {
                            db.TenantRolePermissions.Add(new TenantRolePermission
                            {
                                TenantId = tenantId,
                                RoleId = role.Id,
                                PermissionCode = missingCode
                            });
                            grantsAdded = true;
                        }
                        continue;
                    }

                    throw new InvalidOperationException(
                        $"System role '{definition.Code}' does not match its canonical baseline grants.");
                }
            }

            if (grantsAdded)
                await db.SaveChangesAsync(cancellationToken);

            return;
        }

        foreach (var definition in TenantPermissionCatalog.SystemRoles)
        {
            var role = new TenantRole
            {
                TenantId = tenantId,
                Code = definition.Code,
                Name = definition.DisplayName,
                Description = definition.Description,
                IsSystem = true,
                IsActive = true
            };
            db.TenantRoles.Add(role);

            foreach (var permissionCode in definition.PermissionCodes)
            {
                db.TenantRolePermissions.Add(new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = permissionCode
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
