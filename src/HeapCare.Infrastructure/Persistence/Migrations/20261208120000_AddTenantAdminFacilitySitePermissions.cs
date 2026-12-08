using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HeapCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(HeapCareDbContext))]
[Migration("20261208120000_AddTenantAdminFacilitySitePermissions")]
public partial class AddTenantAdminFacilitySitePermissions : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        HeapCareDbContextModelSnapshot.BuildModelForMigration(modelBuilder);

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO "tenant_role_permissions"
                ("Id", "TenantId", "RoleId", "PermissionCode", "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT
                gen_random_uuid(), role."TenantId", role."Id", grant."PermissionCode",
                NOW(), NOW(), gen_random_uuid()
            FROM "tenant_roles" AS role
            CROSS JOIN (VALUES
                ('facility.site.read'),
                ('facility.site.manage')
            ) AS grant("PermissionCode")
            WHERE role."Code" = 'TenantAdmin'
              AND role."IsSystem" = TRUE
            ON CONFLICT ("TenantId", "RoleId", "PermissionCode") DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM "tenant_role_permissions"
            WHERE "PermissionCode" IN ('facility.site.read', 'facility.site.manage')
              AND "RoleId" IN (
                  SELECT "Id"
                  FROM "tenant_roles"
                  WHERE "Code" = 'TenantAdmin' AND "IsSystem" = TRUE
              );
            """);
    }
}
