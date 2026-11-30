using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HardenClinicianReviewerCheckConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_staff_identity_links_approval",
                table: "staff_identity_links");

            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_review",
                table: "professional_credential_evidence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_verified",
                table: "professional_credential_evidence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_clinical_privileges_approval",
                table: "clinical_privileges");

            migrationBuilder.DropCheckConstraint(
                name: "CK_clinical_privileges_revocation",
                table: "clinical_privileges");

            migrationBuilder.AddCheckConstraint(
                name: "CK_staff_identity_links_approval",
                table: "staff_identity_links",
                sql: "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" IS NOT NULL AND \"ApprovedBySubject\" <> '')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_review",
                table: "professional_credential_evidence",
                sql: "\"Status\" = 'Pending' OR (\"ReviewedAtUtc\" IS NOT NULL AND \"ReviewedByIssuer\" IS NOT NULL AND \"ReviewedByIssuer\" <> '' AND \"ReviewedBySubject\" IS NOT NULL AND \"ReviewedBySubject\" <> '')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_verified",
                table: "professional_credential_evidence",
                sql: "\"Status\" <> 'Verified' OR (\"VerifiedAtUtc\" IS NOT NULL AND \"VerifiedByIssuer\" IS NOT NULL AND \"VerifiedByIssuer\" <> '' AND \"VerifiedBySubject\" IS NOT NULL AND \"VerifiedBySubject\" <> '' AND \"ReviewedByIssuer\" IS NOT NULL AND \"ReviewedByIssuer\" = \"VerifiedByIssuer\" AND \"ReviewedBySubject\" IS NOT NULL AND \"ReviewedBySubject\" = \"VerifiedBySubject\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_clinical_privileges_approval",
                table: "clinical_privileges",
                sql: "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" IS NOT NULL AND \"ApprovedBySubject\" <> '' AND (\"GrantedByIssuer\" <> \"ApprovedByIssuer\" OR \"GrantedBySubject\" <> \"ApprovedBySubject\"))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_clinical_privileges_revocation",
                table: "clinical_privileges",
                sql: "\"Status\" <> 'Revoked' OR (\"RevokedAtUtc\" IS NOT NULL AND \"RevokedByIssuer\" IS NOT NULL AND \"RevokedByIssuer\" <> '' AND \"RevokedBySubject\" IS NOT NULL AND \"RevokedBySubject\" <> '')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_staff_identity_links_approval",
                table: "staff_identity_links");

            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_review",
                table: "professional_credential_evidence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_verified",
                table: "professional_credential_evidence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_clinical_privileges_approval",
                table: "clinical_privileges");

            migrationBuilder.DropCheckConstraint(
                name: "CK_clinical_privileges_revocation",
                table: "clinical_privileges");

            migrationBuilder.AddCheckConstraint(
                name: "CK_staff_identity_links_approval",
                table: "staff_identity_links",
                sql: "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" <> '')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_review",
                table: "professional_credential_evidence",
                sql: "\"Status\" = 'Pending' OR (\"ReviewedAtUtc\" IS NOT NULL AND \"ReviewedByIssuer\" <> '' AND \"ReviewedBySubject\" <> '')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_verified",
                table: "professional_credential_evidence",
                sql: "\"Status\" <> 'Verified' OR (\"VerifiedAtUtc\" IS NOT NULL AND \"VerifiedByIssuer\" <> '' AND \"VerifiedBySubject\" <> '' AND \"ReviewedByIssuer\" = \"VerifiedByIssuer\" AND \"ReviewedBySubject\" = \"VerifiedBySubject\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_clinical_privileges_approval",
                table: "clinical_privileges",
                sql: "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" <> '' AND (\"GrantedByIssuer\" <> \"ApprovedByIssuer\" OR \"GrantedBySubject\" <> \"ApprovedBySubject\"))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_clinical_privileges_revocation",
                table: "clinical_privileges",
                sql: "\"Status\" <> 'Revoked' OR (\"RevokedAtUtc\" IS NOT NULL AND \"RevokedByIssuer\" <> '' AND \"RevokedBySubject\" <> '')");
        }
    }
}
