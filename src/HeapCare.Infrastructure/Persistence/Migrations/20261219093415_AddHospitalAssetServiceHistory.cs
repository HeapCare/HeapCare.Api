using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHospitalAssetServiceHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_hospital_assets_TenantId_HospitalId_Id",
                table: "hospital_assets",
                columns: new[] { "TenantId", "HospitalId", "Id" });

            migrationBuilder.CreateTable(
                name: "hospital_asset_service_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalAssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActivityType = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ReferenceNumber = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ProviderName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    PerformedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    NextDueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Summary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hospital_asset_service_records", x => x.Id);
                    table.UniqueConstraint("AK_hospital_asset_service_records_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_hospital_asset_service_records_activity_type", "length(trim(\"ActivityType\")) BETWEEN 1 AND 80");
                    table.CheckConstraint("CK_hospital_asset_service_records_next_due", "\"NextDueOn\" IS NULL OR \"NextDueOn\" >= \"PerformedOn\"");
                    table.CheckConstraint("CK_hospital_asset_service_records_notes", "\"Notes\" IS NULL OR length(\"Notes\") <= 2000");
                    table.CheckConstraint("CK_hospital_asset_service_records_summary", "length(trim(\"Summary\")) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "FK_hospital_asset_service_records_hospital_assets_TenantId_Hos~",
                        columns: x => new { x.TenantId, x.HospitalId, x.HospitalAssetId },
                        principalTable: "hospital_assets",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hospital_asset_service_records_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_hospital_asset_service_records_TenantId_HospitalId_Hospital~",
                table: "hospital_asset_service_records",
                columns: new[] { "TenantId", "HospitalId", "HospitalAssetId", "PerformedOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hospital_asset_service_records");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_hospital_assets_TenantId_HospitalId_Id",
                table: "hospital_assets");
        }
    }
}
