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
    private static readonly IReadOnlySet<string> AdditiveSystemRoleCodes =
        new HashSet<string>(StringComparer.Ordinal)
        {
            TenantRoles.SoloDoctor,
            TenantRoles.Nurse,
            TenantRoles.Pharmacist,
            TenantRoles.BillingOperator
        };

    public static async Task<int> BackfillSoloDoctorPermissionsAsync(
        HeapCareDbContext db,
        CancellationToken cancellationToken = default)
    {
        var added = 0;

        // 1. Ensure newly introduced additive system roles exist on every seeded existing tenant.
        // Uses parameterized SQL with ON CONFLICT DO NOTHING so startup backfill does not bypass
        // or weaken HeapCareDbContext's strict CurrentTenantId check on normal SaveChangesAsync calls.
        var tenantIds = await db.Tenants
            .IgnoreQueryFilters()
            .Select(value => value.Id)
            .ToListAsync(cancellationToken);

        var existingSystemRoles = await db.TenantRoles
            .IgnoreQueryFilters()
            .Where(value => value.IsSystem)
            .Select(value => new { value.TenantId, value.Id, value.Code, value.IsActive })
            .ToListAsync(cancellationToken);

        var rolesByTenant = existingSystemRoles
            .GroupBy(value => value.TenantId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Code, x => x, StringComparer.Ordinal));

        var additiveDefs = TenantPermissionCatalog.SystemRoles
            .Where(def => AdditiveSystemRoleCodes.Contains(def.Code))
            .ToList();

        var now = DateTimeOffset.UtcNow;
        foreach (var tenantId in tenantIds)
        {
            rolesByTenant.TryGetValue(tenantId, out var tenantRoles);
            if (tenantRoles is null || tenantRoles.Count == 0)
                continue; // Unseeded tenant — EnsureSystemRolesAsync will handle full seed.

            foreach (var def in additiveDefs)
            {
                Guid roleId;
                if (tenantRoles.TryGetValue(def.Code, out var existingRole))
                {
                    if (!existingRole.IsActive || def.Code != TenantRoles.SoloDoctor)
                        continue;
                    roleId = existingRole.Id;
                }
                else
                {
                    roleId = Guid.NewGuid();
                    var version = Guid.NewGuid();
                    await db.Database.ExecuteSqlInterpolatedAsync($@"
                        INSERT INTO public.tenant_roles
                            (""Id"", ""TenantId"", ""Code"", ""Name"", ""Description"", ""IsSystem"", ""IsActive"", ""PermissionsRevision"", ""CreatedAtUtc"", ""UpdatedAtUtc"", ""Version"")
                        VALUES
                            ({roleId}, {tenantId}, {def.Code}, {def.DisplayName}, {def.Description}, TRUE, TRUE, 0, {now}, {now}, {version})
                        ON CONFLICT (""TenantId"", ""Code"") DO NOTHING;", cancellationToken);

                    // Re-read in case of concurrent startup.
                    var persistedId = await db.TenantRoles
                        .IgnoreQueryFilters()
                        .Where(r => r.TenantId == tenantId && r.Code == def.Code)
                        .Select(r => r.Id)
                        .FirstOrDefaultAsync(cancellationToken);
                    if (persistedId == Guid.Empty)
                        continue;
                    roleId = persistedId;
                }

                foreach (var permissionCode in def.PermissionCodes)
                {
                    var permId = Guid.NewGuid();
                    var permVersion = Guid.NewGuid();
                    added += await db.Database.ExecuteSqlInterpolatedAsync($@"
                        INSERT INTO public.tenant_role_permissions
                            (""Id"", ""TenantId"", ""RoleId"", ""PermissionCode"", ""CreatedAtUtc"", ""UpdatedAtUtc"", ""Version"")
                        VALUES
                            ({permId}, {tenantId}, {roleId}, {permissionCode}, {now}, {now}, {permVersion})
                        ON CONFLICT (""TenantId"", ""RoleId"", ""PermissionCode"") DO NOTHING;", cancellationToken);
                }
            }
        }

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
            {
                var missingCodes = expectedCodes.Except(existingSystemCodes, StringComparer.Ordinal).ToList();
                var unexpectedCodes = existingSystemCodes.Except(expectedCodes, StringComparer.Ordinal).ToList();
                if (unexpectedCodes.Count > 0 || missingCodes.Any(code => !AdditiveSystemRoleCodes.Contains(code)))
                {
                    throw new InvalidOperationException(
                        "Tenant system roles are incomplete. Refusing to provision an administrator against a partial RBAC seed.");
                }

                foreach (var missingCode in missingCodes)
                {
                    var def = TenantPermissionCatalog.SystemRoles.Single(v => v.Code == missingCode);
                    var addedRole = new TenantRole
                    {
                        TenantId = tenantId,
                        Code = def.Code,
                        Name = def.DisplayName,
                        Description = def.Description,
                        IsSystem = true,
                        IsActive = true
                    };
                    db.TenantRoles.Add(addedRole);
                    existingRoles.Add(addedRole);
                    foreach (var permissionCode in def.PermissionCodes)
                    {
                        db.TenantRolePermissions.Add(new TenantRolePermission
                        {
                            TenantId = tenantId,
                            RoleId = addedRole.Id,
                            PermissionCode = permissionCode
                        });
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
                return;
            }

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
