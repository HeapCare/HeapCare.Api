using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClinicianIdentityCredentialFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "clinical_privileges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CapabilityCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    GrantedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    GrantedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RevokedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RevokedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clinical_privileges", x => x.Id);
                    table.UniqueConstraint("AK_clinical_privileges_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_clinical_privileges_grantor", "\"GrantedByIssuer\" <> '' AND \"GrantedBySubject\" <> ''");
                    table.CheckConstraint("CK_clinical_privileges_revocation", "\"Status\" <> 'Revoked' OR (\"RevokedAtUtc\" IS NOT NULL AND \"RevokedByIssuer\" <> '' AND \"RevokedBySubject\" <> '')");
                    table.CheckConstraint("CK_clinical_privileges_scope", "\"DepartmentId\" IS NULL OR \"HospitalId\" IS NOT NULL");
                    table.CheckConstraint("CK_clinical_privileges_status", "\"Status\" IN ('Pending', 'Active', 'Suspended', 'Revoked', 'Expired')");
                    table.CheckConstraint("CK_clinical_privileges_validity", "\"EffectiveUntil\" IS NULL OR \"EffectiveUntil\" >= \"EffectiveFrom\"");
                    table.ForeignKey(
                        name: "FK_clinical_privileges_departments_TenantId_HospitalId_Departm~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_clinical_privileges_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_clinical_privileges_staff_profiles_TenantId_StaffProfileId",
                        columns: x => new { x.TenantId, x.StaffProfileId },
                        principalTable: "staff_profiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_clinical_privileges_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "professional_credential_evidence",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvidenceReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EvidenceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IssuingAuthority = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    VerifiedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ReviewReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_professional_credential_evidence", x => x.Id);
                    table.UniqueConstraint("AK_professional_credential_evidence_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_professional_credential_evidence_status", "\"Status\" IN ('Pending', 'Verified', 'Rejected', 'Expired', 'Revoked')");
                    table.CheckConstraint("CK_professional_credential_evidence_validity", "\"ValidUntil\" IS NULL OR \"ValidFrom\" IS NULL OR \"ValidUntil\" >= \"ValidFrom\" ");
                    table.CheckConstraint("CK_professional_credential_evidence_verified", "\"Status\" <> 'Verified' OR (\"VerifiedAtUtc\" IS NOT NULL AND \"VerifiedByIssuer\" <> '' AND \"VerifiedBySubject\" <> '')");
                    table.ForeignKey(
                        name: "FK_professional_credential_evidence_staff_profiles_TenantId_St~",
                        columns: x => new { x.TenantId, x.StaffProfileId },
                        principalTable: "staff_profiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_professional_credential_evidence_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_identity_links",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserIdentityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RequestedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RequestedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ApprovedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RevokedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff_identity_links", x => x.Id);
                    table.UniqueConstraint("AK_staff_identity_links_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_staff_identity_links_actor", "\"RequestedByIssuer\" <> '' AND \"RequestedBySubject\" <> ''");
                    table.CheckConstraint("CK_staff_identity_links_approval", "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" <> '')");
                    table.CheckConstraint("CK_staff_identity_links_status", "\"Status\" IN ('Pending', 'Active', 'Revoked', 'Rejected')");
                    table.ForeignKey(
                        name: "FK_staff_identity_links_staff_profiles_TenantId_StaffProfileId",
                        columns: x => new { x.TenantId, x.StaffProfileId },
                        principalTable: "staff_profiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_staff_identity_links_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_staff_identity_links_user_identities_UserIdentityId",
                        column: x => x.UserIdentityId,
                        principalTable: "user_identities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_clinical_privileges_TenantId_HospitalId_DepartmentId",
                table: "clinical_privileges",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_clinical_privileges_TenantId_StaffProfileId_HospitalId_Depa~",
                table: "clinical_privileges",
                columns: new[] { "TenantId", "StaffProfileId", "HospitalId", "DepartmentId", "CapabilityCode", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_professional_credential_evidence_TenantId_EvidenceReference",
                table: "professional_credential_evidence",
                columns: new[] { "TenantId", "EvidenceReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_professional_credential_evidence_TenantId_StaffProfileId_St~",
                table: "professional_credential_evidence",
                columns: new[] { "TenantId", "StaffProfileId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_staff_identity_links_TenantId_StaffProfileId",
                table: "staff_identity_links",
                columns: new[] { "TenantId", "StaffProfileId" },
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_staff_identity_links_TenantId_UserIdentityId",
                table: "staff_identity_links",
                columns: new[] { "TenantId", "UserIdentityId" },
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_staff_identity_links_UserIdentityId",
                table: "staff_identity_links",
                column: "UserIdentityId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "clinical_privileges");

            migrationBuilder.DropTable(
                name: "professional_credential_evidence");

            migrationBuilder.DropTable(
                name: "staff_identity_links");
        }
    }
}
