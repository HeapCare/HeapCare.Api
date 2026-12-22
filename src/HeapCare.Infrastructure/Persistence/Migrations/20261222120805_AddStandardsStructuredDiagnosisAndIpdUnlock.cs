using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStandardsStructuredDiagnosisAndIpdUnlock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "structured_diagnoses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    TerminologySystem = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DisplayTerm = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    DiagnosisRole = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ClinicalStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AmendsDiagnosisId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SignedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    SignedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    SignedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_structured_diagnoses", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_structured_diagnoses_TenantId_HospitalId_PatientId_SignedAt~",
                table: "structured_diagnoses",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "SignedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "structured_diagnoses");
        }
    }
}
