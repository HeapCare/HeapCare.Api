using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIpdAdmissionRequestEncounterHistoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ipd_admission_requests_encounter_history",
                table: "inpatient_admission_requests",
                columns: new[] { "TenantId", "HospitalId", "EncounterId", "RequestedAtUtc", "Id" },
                descending: new[] { false, false, false, true, false });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ipd_admission_requests_encounter_history",
                table: "inpatient_admission_requests");
        }
    }
}