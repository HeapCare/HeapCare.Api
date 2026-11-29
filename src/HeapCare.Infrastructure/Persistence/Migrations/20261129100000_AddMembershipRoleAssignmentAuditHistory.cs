using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(HeapCareDbContext))]
[Migration("20261129100000_AddMembershipRoleAssignmentAuditHistory")]
public partial class AddMembershipRoleAssignmentAuditHistory : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        HeapCareDbContextModelSnapshot.BuildModelForMigration(modelBuilder);

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "membership_role_assignment_audits",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                MembershipId = table.Column<Guid>(type: "uuid", nullable: false),
                RoleAssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ActorIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                ActorSubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                PreviousStateJson = table.Column<string>(type: "jsonb", nullable: true),
                NewStateJson = table.Column<string>(type: "jsonb", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_membership_role_assignment_audits", x => x.Id);
                table.CheckConstraint(
                    "CK_membership_role_assignment_audits_action",
                    "\"Action\" IN ('Created', 'ScopesUpdated', 'Revoked', 'Expired', 'LegacyRoleReplaced', 'LegacyScopesUpdated')");
                table.CheckConstraint(
                    "CK_membership_role_assignment_audits_actor_identity",
                    "(\"ActorIssuer\" IS NULL AND \"ActorSubject\" IS NULL) OR (\"ActorIssuer\" IS NOT NULL AND \"ActorSubject\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_membership_role_assignment_audits_tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_membership_role_assignment_audits_tenant_memberships_TenantId_MembershipId",
                    columns: x => new { x.TenantId, x.MembershipId },
                    principalTable: "tenant_memberships",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_membership_role_assignment_audits_membership_role_assignments_TenantId_RoleAssignmentId",
                    columns: x => new { x.TenantId, x.RoleAssignmentId },
                    principalTable: "membership_role_assignments",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_membership_role_assignment_audits_TenantId_MembershipId",
            table: "membership_role_assignment_audits",
            columns: new[] { "TenantId", "MembershipId" });

        migrationBuilder.CreateIndex(
            name: "IX_mraa_tenant_assignment_created",
            table: "membership_role_assignment_audits",
            columns: new[] { "TenantId", "RoleAssignmentId", "CreatedAtUtc", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_mraa_tenant_actor_created",
            table: "membership_role_assignment_audits",
            columns: new[] { "TenantId", "ActorIssuer", "ActorSubject", "CreatedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "membership_role_assignment_audits");
    }
}
