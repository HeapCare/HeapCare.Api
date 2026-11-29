using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_invitations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvitedEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    SecretHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    CreatedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    AcceptedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    AcceptedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RevokedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_invitations", x => x.Id);
                    table.UniqueConstraint("AK_tenant_invitations_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_tenant_invitations_accepted_identity", "(\"AcceptedByIssuer\" IS NULL AND \"AcceptedBySubject\" IS NULL AND \"AcceptedAtUtc\" IS NULL) OR (\"AcceptedByIssuer\" IS NOT NULL AND \"AcceptedBySubject\" IS NOT NULL AND \"AcceptedAtUtc\" IS NOT NULL)");
                    table.CheckConstraint("CK_tenant_invitations_revoked_identity", "(\"RevokedByIssuer\" IS NULL AND \"RevokedBySubject\" IS NULL AND \"RevokedAtUtc\" IS NULL) OR (\"RevokedByIssuer\" IS NOT NULL AND \"RevokedBySubject\" IS NOT NULL AND \"RevokedAtUtc\" IS NOT NULL)");
                    table.CheckConstraint("CK_tenant_invitations_status", "\"Status\" IN ('Pending', 'Accepted', 'Expired', 'Revoked')");
                    table.ForeignKey(
                        name: "FK_tenant_invitations_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_invitation_audits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvitationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PreviousStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NewStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ActorIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ActorSubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_invitation_audits", x => x.Id);
                    table.UniqueConstraint("AK_tenant_invitation_audits_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_tenant_invitation_audits_action", "\"Action\" IN ('Created', 'Resent', 'Revoked', 'Expired', 'Accepted')");
                    table.CheckConstraint("CK_tenant_invitation_audits_actor_identity", "(\"ActorIssuer\" IS NULL AND \"ActorSubject\" IS NULL) OR (\"ActorIssuer\" IS NOT NULL AND \"ActorSubject\" IS NOT NULL)");
                    table.CheckConstraint("CK_tenant_invitation_audits_status", "\"PreviousStatus\" IN ('', 'Pending', 'Accepted', 'Expired', 'Revoked') AND \"NewStatus\" IN ('Pending', 'Accepted', 'Expired', 'Revoked')");
                    table.ForeignKey(
                        name: "FK_tenant_invitation_audits_tenant_invitations_TenantId_Invita~",
                        columns: x => new { x.TenantId, x.InvitationId },
                        principalTable: "tenant_invitations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_invitation_audits_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_invitation_role_assignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvitationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermissionsRevision = table.Column<int>(type: "integer", nullable: false),
                    EffectiveFromUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EffectiveUntilUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_invitation_role_assignments", x => x.Id);
                    table.UniqueConstraint("AK_tenant_invitation_role_assignments_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_tenant_invitation_role_assignments_effective_range", "\"EffectiveUntilUtc\" IS NULL OR \"EffectiveUntilUtc\" > \"EffectiveFromUtc\"");
                    table.ForeignKey(
                        name: "FK_tenant_invitation_role_assignments_tenant_invitations_Tenan~",
                        columns: x => new { x.TenantId, x.InvitationId },
                        principalTable: "tenant_invitations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_invitation_role_assignments_tenant_roles_TenantId_Ro~",
                        columns: x => new { x.TenantId, x.RoleId },
                        principalTable: "tenant_roles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_invitation_role_assignments_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_invitation_role_assignment_scopes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvitationRoleAssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScopeType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_invitation_role_assignment_scopes", x => x.Id);
                    table.CheckConstraint("CK_tenant_invitation_role_assignment_scopes_shape", "(\"ScopeType\" = 'Tenant' AND \"HospitalId\" IS NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Hospital' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Department' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_tenant_invitation_role_assignment_scopes_departments_Tenant~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_invitation_role_assignment_scopes_hospitals_TenantId~",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_invitation_role_assignment_scopes_tenant_invitation_~",
                        columns: x => new { x.TenantId, x.InvitationRoleAssignmentId },
                        principalTable: "tenant_invitation_role_assignments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_invitation_role_assignment_scopes_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_invitation_audits_tenant_actor_created",
                table: "tenant_invitation_audits",
                columns: new[] { "TenantId", "ActorIssuer", "ActorSubject", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_invitation_audits_tenant_invitation_created",
                table: "tenant_invitation_audits",
                columns: new[] { "TenantId", "InvitationId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_invitation_role_scopes_tenant_hospital_department",
                table: "tenant_invitation_role_assignment_scopes",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "UX_tenant_invitation_role_scopes_department",
                table: "tenant_invitation_role_assignment_scopes",
                columns: new[] { "TenantId", "InvitationRoleAssignmentId", "DepartmentId" },
                unique: true,
                filter: "\"ScopeType\" = 'Department'");

            migrationBuilder.CreateIndex(
                name: "UX_tenant_invitation_role_scopes_hospital",
                table: "tenant_invitation_role_assignment_scopes",
                columns: new[] { "TenantId", "InvitationRoleAssignmentId", "HospitalId" },
                unique: true,
                filter: "\"ScopeType\" = 'Hospital'");

            migrationBuilder.CreateIndex(
                name: "UX_tenant_invitation_role_scopes_tenant",
                table: "tenant_invitation_role_assignment_scopes",
                columns: new[] { "TenantId", "InvitationRoleAssignmentId" },
                unique: true,
                filter: "\"ScopeType\" = 'Tenant'");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_invitation_role_assignments_TenantId_InvitationId",
                table: "tenant_invitation_role_assignments",
                columns: new[] { "TenantId", "InvitationId" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_invitation_role_assignments_TenantId_RoleId",
                table: "tenant_invitation_role_assignments",
                columns: new[] { "TenantId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "UX_tenant_invitation_role_assignment_role",
                table: "tenant_invitation_role_assignments",
                columns: new[] { "TenantId", "InvitationId", "RoleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_invitations_status_expiry",
                table: "tenant_invitations",
                columns: new[] { "TenantId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_invitations_TenantId_CreatedAtUtc",
                table: "tenant_invitations",
                columns: new[] { "TenantId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_tenant_invitations_idempotency",
                table: "tenant_invitations",
                columns: new[] { "TenantId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_tenant_invitations_secret_hash",
                table: "tenant_invitations",
                column: "SecretHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_invitation_audits");

            migrationBuilder.DropTable(
                name: "tenant_invitation_role_assignment_scopes");

            migrationBuilder.DropTable(
                name: "tenant_invitation_role_assignments");

            migrationBuilder.DropTable(
                name: "tenant_invitations");
        }
    }
}
