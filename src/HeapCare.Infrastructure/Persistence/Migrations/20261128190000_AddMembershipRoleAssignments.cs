using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(HeapCareDbContext))]
[Migration("20261128190000_AddMembershipRoleAssignments")]
public partial class AddMembershipRoleAssignments : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        HeapCareDbContextModelSnapshot.BuildModelForMigration(modelBuilder);

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "membership_role_assignments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                MembershipId = table.Column<Guid>(type: "uuid", nullable: false),
                RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                EffectiveFromUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                EffectiveUntilUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                AssignedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                AssignedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_membership_role_assignments", x => x.Id);
                table.UniqueConstraint(
                    "AK_membership_role_assignments_TenantId_Id",
                    x => new { x.TenantId, x.Id });
                table.CheckConstraint(
                    "CK_membership_role_assignments_status",
                    "\"Status\" IN ('Pending', 'Active', 'Revoked', 'Expired')");
                table.CheckConstraint(
                    "CK_membership_role_assignments_effective_range",
                    "\"EffectiveUntilUtc\" IS NULL OR \"EffectiveUntilUtc\" > \"EffectiveFromUtc\"");
                table.CheckConstraint(
                    "CK_membership_role_assignments_actor_identity",
                    "(\"AssignedByIssuer\" IS NULL AND \"AssignedBySubject\" IS NULL) OR (\"AssignedByIssuer\" IS NOT NULL AND \"AssignedBySubject\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_membership_role_assignments_tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_membership_role_assignments_tenant_memberships_TenantId_MembershipId",
                    columns: x => new { x.TenantId, x.MembershipId },
                    principalTable: "tenant_memberships",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_membership_role_assignments_tenant_roles_TenantId_RoleId",
                    columns: x => new { x.TenantId, x.RoleId },
                    principalTable: "tenant_roles",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "membership_role_assignment_scopes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                RoleAssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                ScopeType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                HospitalId = table.Column<Guid>(type: "uuid", nullable: true),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_membership_role_assignment_scopes", x => x.Id);
                table.CheckConstraint(
                    "CK_membership_role_assignment_scopes_shape",
                    "(\"ScopeType\" = 'Tenant' AND \"HospitalId\" IS NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Hospital' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Department' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_membership_role_assignment_scopes_tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_membership_role_assignment_scopes_hospitals_TenantId_HospitalId",
                    columns: x => new { x.TenantId, x.HospitalId },
                    principalTable: "hospitals",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_membership_role_assignment_scopes_membership_role_assignments_TenantId_RoleAssignmentId",
                    columns: x => new { x.TenantId, x.RoleAssignmentId },
                    principalTable: "membership_role_assignments",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_membership_role_assignment_scopes_departments_TenantId_HospitalId_DepartmentId",
                    columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                    principalTable: "departments",
                    principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignments_TenantId_MembershipId_RoleId",
            table: "membership_role_assignments",
            columns: new[] { "TenantId", "MembershipId", "RoleId" },
            unique: true,
            filter: "\"Status\" = 'Active'");

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignments_TenantId_MembershipId_Status_EffectiveFromUtc",
            table: "membership_role_assignments",
            columns: new[] { "TenantId", "MembershipId", "Status", "EffectiveFromUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignments_TenantId_RoleId_Status",
            table: "membership_role_assignments",
            columns: new[] { "TenantId", "RoleId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignment_scopes_TenantId_RoleAssignmentId",
            table: "membership_role_assignment_scopes",
            columns: new[] { "TenantId", "RoleAssignmentId" },
            unique: true,
            filter: "\"ScopeType\" = 'Tenant'");

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignment_scopes_TenantId_HospitalId_DepartmentId",
            table: "membership_role_assignment_scopes",
            columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignment_scopes_TenantId_RoleAssignmentId_DepartmentId",
            table: "membership_role_assignment_scopes",
            columns: new[] { "TenantId", "RoleAssignmentId", "DepartmentId" },
            unique: true,
            filter: "\"ScopeType\" = 'Department'");

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignment_scopes_TenantId_RoleAssignmentId_HospitalId",
            table: "membership_role_assignment_scopes",
            columns: new[] { "TenantId", "RoleAssignmentId", "HospitalId" },
            unique: true,
            filter: "\"ScopeType\" = 'Hospital'");

        // A membership's active flag is an independent lifecycle gate. Existing
        // memberships receive an Active assignment even if IsActive is currently
        // false; reactivating the membership must restore its existing role unless
        // that assignment was explicitly revoked or expired.
        migrationBuilder.Sql("""
            INSERT INTO "membership_role_assignments"
                ("Id", "TenantId", "MembershipId", "RoleId", "Status",
                 "EffectiveFromUtc", "EffectiveUntilUtc", "AssignedByIssuer",
                 "AssignedBySubject", "Reason", "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT
                gen_random_uuid(),
                membership."TenantId",
                membership."Id",
                role."Id",
                'Active',
                membership."CreatedAtUtc",
                NULL,
                NULL,
                NULL,
                'M2 backfill: preserve existing membership role',
                membership."CreatedAtUtc",
                membership."UpdatedAtUtc",
                gen_random_uuid()
            FROM "tenant_memberships" AS membership
            INNER JOIN "tenant_roles" AS role
                ON role."TenantId" = membership."TenantId"
               AND role."Code" = membership."Role";
            """);

        migrationBuilder.Sql("""
            DO $$
            DECLARE
                membership_count bigint;
                assignment_count bigint;
            BEGIN
                SELECT COUNT(*) INTO membership_count FROM "tenant_memberships";
                SELECT COUNT(*) INTO assignment_count FROM "membership_role_assignments";
                IF membership_count <> assignment_count THEN
                    RAISE EXCEPTION
                        'Membership role assignment backfill mismatch: % memberships, % assignments',
                        membership_count, assignment_count;
                END IF;
            END $$;
            """);

        migrationBuilder.Sql("""
            INSERT INTO "membership_role_assignment_scopes"
                ("Id", "TenantId", "RoleAssignmentId", "ScopeType", "HospitalId",
                 "DepartmentId", "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT
                gen_random_uuid(),
                legacy_scope."TenantId",
                assignment."Id",
                legacy_scope."ScopeType",
                legacy_scope."HospitalId",
                legacy_scope."DepartmentId",
                legacy_scope."CreatedAtUtc",
                legacy_scope."UpdatedAtUtc",
                gen_random_uuid()
            FROM "tenant_membership_scopes" AS legacy_scope
            INNER JOIN "membership_role_assignments" AS assignment
                ON assignment."TenantId" = legacy_scope."TenantId"
               AND assignment."MembershipId" = legacy_scope."MembershipId";
            """);

        migrationBuilder.Sql("""
            DO $$
            DECLARE
                legacy_scope_count bigint;
                assignment_scope_count bigint;
            BEGIN
                SELECT COUNT(*) INTO legacy_scope_count FROM "tenant_membership_scopes";
                SELECT COUNT(*) INTO assignment_scope_count FROM "membership_role_assignment_scopes";
                IF legacy_scope_count <> assignment_scope_count THEN
                    RAISE EXCEPTION
                        'Membership assignment-scope backfill mismatch: % legacy scopes, % assignment scopes',
                        legacy_scope_count, assignment_scope_count;
                END IF;
            END $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "membership_role_assignment_scopes");
        migrationBuilder.DropTable(name: "membership_role_assignments");
    }
}
