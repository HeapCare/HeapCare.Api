using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClinicianDualControlAttribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_verified",
                table: "professional_credential_evidence");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RegisteredAtUtc",
                table: "professional_credential_evidence",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "RegisteredByIssuer",
                table: "professional_credential_evidence",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RegisteredBySubject",
                table: "professional_credential_evidence",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAtUtc",
                table: "professional_credential_evidence",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewedByIssuer",
                table: "professional_credential_evidence",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewedBySubject",
                table: "professional_credential_evidence",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAtUtc",
                table: "clinical_privileges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedByIssuer",
                table: "clinical_privileges",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedBySubject",
                table: "clinical_privileges",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            // Preserve rows created by an earlier local preview of this feature.
            // Such rows predate the dual-control attribution fields; identify their
            // legacy origin explicitly instead of blocking a populated upgrade.
            migrationBuilder.Sql("""
                UPDATE professional_credential_evidence
                SET "RegisteredAtUtc" = "CreatedAtUtc",
                    "RegisteredByIssuer" = 'system:migration',
                    "RegisteredBySubject" = 'system:migration'
                WHERE "RegisteredByIssuer" = ''
                   OR "RegisteredBySubject" = ''
                   OR "RegisteredAtUtc" < "CreatedAtUtc";

                UPDATE professional_credential_evidence
                SET "ReviewedAtUtc" = COALESCE("VerifiedAtUtc", "CreatedAtUtc"),
                    "ReviewedByIssuer" = COALESCE(NULLIF("VerifiedByIssuer", ''), 'system:migration'),
                    "ReviewedBySubject" = COALESCE(NULLIF("VerifiedBySubject", ''), 'system:migration')
                WHERE "Status" <> 'Pending';
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_registered",
                table: "professional_credential_evidence",
                sql: "\"RegisteredAtUtc\" IS NOT NULL AND \"RegisteredByIssuer\" <> '' AND \"RegisteredBySubject\" <> ''");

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_registered",
                table: "professional_credential_evidence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_review",
                table: "professional_credential_evidence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_professional_credential_evidence_verified",
                table: "professional_credential_evidence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_clinical_privileges_approval",
                table: "clinical_privileges");

            migrationBuilder.DropColumn(
                name: "RegisteredAtUtc",
                table: "professional_credential_evidence");

            migrationBuilder.DropColumn(
                name: "RegisteredByIssuer",
                table: "professional_credential_evidence");

            migrationBuilder.DropColumn(
                name: "RegisteredBySubject",
                table: "professional_credential_evidence");

            migrationBuilder.DropColumn(
                name: "ReviewedAtUtc",
                table: "professional_credential_evidence");

            migrationBuilder.DropColumn(
                name: "ReviewedByIssuer",
                table: "professional_credential_evidence");

            migrationBuilder.DropColumn(
                name: "ReviewedBySubject",
                table: "professional_credential_evidence");

            migrationBuilder.DropColumn(
                name: "ApprovedAtUtc",
                table: "clinical_privileges");

            migrationBuilder.DropColumn(
                name: "ApprovedByIssuer",
                table: "clinical_privileges");

            migrationBuilder.DropColumn(
                name: "ApprovedBySubject",
                table: "clinical_privileges");

            migrationBuilder.AddCheckConstraint(
                name: "CK_professional_credential_evidence_verified",
                table: "professional_credential_evidence",
                sql: "\"Status\" <> 'Verified' OR (\"VerifiedAtUtc\" IS NOT NULL AND \"VerifiedByIssuer\" <> '' AND \"VerifiedBySubject\" <> '')");
        }
    }
}
