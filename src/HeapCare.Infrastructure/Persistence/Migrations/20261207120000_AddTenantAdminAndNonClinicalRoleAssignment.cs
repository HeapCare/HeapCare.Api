using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HeapCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(HeapCareDbContext))]
[Migration("20261207120000_AddTenantAdminAndNonClinicalRoleAssignment")]
public partial class AddTenantAdminAndNonClinicalRoleAssignment : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        HeapCareDbContextModelSnapshot.BuildModelForMigration(modelBuilder);

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO "tenant_roles"
                ("Id", "TenantId", "Code", "Name", "Description", "IsSystem", "IsActive",
                 "PermissionsRevision", "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT
                gen_random_uuid(), t."Id", 'TenantAdmin', 'Tenant Administrator',
                'Organization and membership administrator for one Tenant. No default patient, clinical, staff-credential, billing or financial access.',
                TRUE, TRUE, 0, NOW(), NOW(), gen_random_uuid()
            FROM "tenants" AS t
            ON CONFLICT ("TenantId", "Code") DO NOTHING;

            INSERT INTO "tenant_role_permissions"
                ("Id", "TenantId", "RoleId", "PermissionCode", "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT
                gen_random_uuid(), r."TenantId", r."Id", g."PermissionCode",
                NOW(), NOW(), gen_random_uuid()
            FROM "tenant_roles" AS r
            JOIN (VALUES
                ('facility.read'),
                ('facility.write'),
                ('membership.manage'),
                ('membership.role.assign.nonclinical-system')
            ) AS g("PermissionCode") ON TRUE
            WHERE r."Code" = 'TenantAdmin' AND r."IsSystem" = TRUE
            ON CONFLICT ("TenantId", "RoleId", "PermissionCode") DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $tenant_admin_rollback$
            BEGIN
                IF EXISTS (
                    SELECT 1
                    FROM "tenant_memberships"
                    WHERE "Role" = 'TenantAdmin'
                ) THEN
                    RAISE EXCEPTION 'Cannot remove TenantAdmin while tenant memberships still reference it.';
                END IF;
            END;
            $tenant_admin_rollback$;

            DELETE FROM "tenant_role_permissions"
            WHERE "RoleId" IN (
                SELECT "Id" FROM "tenant_roles"
                WHERE "Code" = 'TenantAdmin' AND "IsSystem" = TRUE
            );

            DELETE FROM "tenant_roles"
            WHERE "Code" = 'TenantAdmin' AND "IsSystem" = TRUE;
            """);
    }
}
