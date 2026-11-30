using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(HeapCareDbContext))]
[Migration("20261130190000_AddClinicianIdentityCredentialFoundation")]
public partial class AddClinicianIdentityCredentialFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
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
                table.CheckConstraint("CK_staff_identity_links_status", "\"Status\" IN ('Pending', 'Active', 'Revoked', 'Rejected')");
                table.CheckConstraint("CK_staff_identity_links_actor", "\"RequestedByIssuer\" <> '' AND \"RequestedBySubject\" <> ''");
                table.CheckConstraint("CK_staff_identity_links_approval", "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" <> '')");
                table.ForeignKey("FK_staff_identity_links_staff_profiles_TenantId_StaffProfileId",
                    x => new { x.TenantId, x.StaffProfileId }, "staff_profiles", new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_staff_identity_links_user_identities_UserIdentityId",
                    x => x.UserIdentityId, "user_identities", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_staff_identity_links_tenants_TenantId",
                    x => x.TenantId, "tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_staff_identity_links_TenantId_StaffProfileId", "staff_identity_links",
            new[] { "TenantId", "StaffProfileId" }, unique: true, filter: "\"Status\" = 'Active'");
        migrationBuilder.CreateIndex("IX_staff_identity_links_TenantId_UserIdentityId", "staff_identity_links",
            new[] { "TenantId", "UserIdentityId" }, unique: true, filter: "\"Status\" = 'Active'");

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
                table.CheckConstraint("CK_professional_credential_evidence_status",
                    "\"Status\" IN ('Pending', 'Verified', 'Rejected', 'Expired', 'Revoked')");
                table.CheckConstraint("CK_professional_credential_evidence_validity",
                    "\"ValidUntil\" IS NULL OR \"ValidFrom\" IS NULL OR \"ValidUntil\" >= \"ValidFrom\"");
                table.CheckConstraint("CK_professional_credential_evidence_verified",
                    "\"Status\" <> 'Verified' OR (\"VerifiedAtUtc\" IS NOT NULL AND \"VerifiedByIssuer\" <> '' AND \"VerifiedBySubject\" <> '')");
                table.ForeignKey("FK_professional_credential_evidence_staff_profiles_TenantId_StaffProfileId",
                    x => new { x.TenantId, x.StaffProfileId }, "staff_profiles", new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_professional_credential_evidence_tenants_TenantId",
                    x => x.TenantId, "tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_professional_credential_evidence_TenantId_StaffProfileId_Status",
            "professional_credential_evidence", new[] { "TenantId", "StaffProfileId", "Status" });
        migrationBuilder.CreateIndex("IX_professional_credential_evidence_TenantId_EvidenceReference",
            "professional_credential_evidence", new[] { "TenantId", "EvidenceReference" }, unique: true);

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
                table.CheckConstraint("CK_clinical_privileges_status",
                    "\"Status\" IN ('Pending', 'Active', 'Suspended', 'Revoked', 'Expired')");
                table.CheckConstraint("CK_clinical_privileges_validity",
                    "\"EffectiveUntil\" IS NULL OR \"EffectiveUntil\" >= \"EffectiveFrom\"");
                table.CheckConstraint("CK_clinical_privileges_scope",
                    "\"DepartmentId\" IS NULL OR \"HospitalId\" IS NOT NULL");
                table.CheckConstraint("CK_clinical_privileges_grantor",
                    "\"GrantedByIssuer\" <> '' AND \"GrantedBySubject\" <> ''");
                table.CheckConstraint("CK_clinical_privileges_revocation",
                    "\"Status\" <> 'Revoked' OR (\"RevokedAtUtc\" IS NOT NULL AND \"RevokedByIssuer\" <> '' AND \"RevokedBySubject\" <> '')");
                table.ForeignKey("FK_clinical_privileges_staff_profiles_TenantId_StaffProfileId",
                    x => new { x.TenantId, x.StaffProfileId }, "staff_profiles", new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_clinical_privileges_hospitals_TenantId_HospitalId",
                    x => new { x.TenantId, x.HospitalId }, "hospitals", new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_clinical_privileges_departments_TenantId_HospitalId_DepartmentId",
                    x => new { x.TenantId, x.HospitalId, x.DepartmentId }, "departments", new[] { "TenantId", "HospitalId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_clinical_privileges_tenants_TenantId",
                    x => x.TenantId, "tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_clinical_privileges_TenantId_StaffProfileId_HospitalId_DepartmentId_CapabilityCode_Status",
            "clinical_privileges", new[] { "TenantId", "StaffProfileId", "HospitalId", "DepartmentId", "CapabilityCode", "Status" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("clinical_privileges");
        migrationBuilder.DropTable("professional_credential_evidence");
        migrationBuilder.DropTable("staff_identity_links");
    }
}
