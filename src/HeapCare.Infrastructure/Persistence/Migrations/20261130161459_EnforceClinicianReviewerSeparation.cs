using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceClinicianReviewerSeparation : Migration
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

            // Legacy preview rows that were self-approved or self-reviewed
            // are not allowed to retain approval/verification under the new
            // dual-control policy. Preserve their request/registration record
            // and return the item to the queue for an independent reviewer.
            migrationBuilder.Sql("""
                UPDATE staff_identity_links
                SET "Status" = 'Pending',
                    "ApprovedAtUtc" = NULL,
                    "ApprovedByIssuer" = NULL,
                    "ApprovedBySubject" = NULL,
                    "ReasonCode" = 'independent_reapproval_required'
                WHERE "Status" = 'Active'
                  AND "RequestedByIssuer" = "ApprovedByIssuer"
                  AND "RequestedBySubject" = "ApprovedBySubject";

                UPDATE professional_credential_evidence
                SET "Status" = 'Pending',
                    "ReviewedAtUtc" = NULL,
                    "ReviewedByIssuer" = NULL,
                    "ReviewedBySubject" = NULL,
                    "VerifiedAtUtc" = NULL,
                    "VerifiedByIssuer" = NULL,
                    "VerifiedBySubject" = NULL,
                    "ReviewReasonCode" = 'independent_review_required'
                WHERE "Status" <> 'Pending'
                  AND "RegisteredByIssuer" = "ReviewedByIssuer"
                  AND "RegisteredBySubject" = "ReviewedBySubject";
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_staff_identity_links_approval",
                table: "staff_identity_links",
                sql: "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" IS NOT NULL AND \"ApprovedBySubject\" <> '' AND (\"RequestedByIssuer\" <> \"ApprovedByIssuer\" OR \"RequestedBySubject\" <> \"ApprovedBySubject\"))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_review",
                table: "professional_credential_evidence",
                sql: "\"Status\" = 'Pending' OR (\"ReviewedAtUtc\" IS NOT NULL AND \"ReviewedByIssuer\" IS NOT NULL AND \"ReviewedByIssuer\" <> '' AND \"ReviewedBySubject\" IS NOT NULL AND \"ReviewedBySubject\" <> '' AND (\"RegisteredByIssuer\" <> \"ReviewedByIssuer\" OR \"RegisteredBySubject\" <> \"ReviewedBySubject\"))");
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

            migrationBuilder.AddCheckConstraint(
                name: "CK_staff_identity_links_approval",
                table: "staff_identity_links",
                sql: "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" IS NOT NULL AND \"ApprovedBySubject\" <> '')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_review",
                table: "professional_credential_evidence",
                sql: "\"Status\" = 'Pending' OR (\"ReviewedAtUtc\" IS NOT NULL AND \"ReviewedByIssuer\" IS NOT NULL AND \"ReviewedByIssuer\" <> '' AND \"ReviewedBySubject\" IS NOT NULL AND \"ReviewedBySubject\" <> '')");
        }
    }
}
