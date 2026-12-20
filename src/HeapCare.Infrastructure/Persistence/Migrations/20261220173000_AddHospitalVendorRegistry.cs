using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations;

public partial class AddHospitalVendorRegistry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "hospital_vendors",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_hospital_vendors", x => x.Id);
                table.UniqueConstraint(
                    "AK_hospital_vendors_TenantId_HospitalId_Id",
                    x => new { x.TenantId, x.HospitalId, x.Id });
                table.CheckConstraint(
                    "CK_hospital_vendors_code",
                    "length(trim(\"Code\")) BETWEEN 1 AND 64");
                table.CheckConstraint(
                    "CK_hospital_vendors_name",
                    "length(trim(\"Name\")) BETWEEN 1 AND 200");
                table.CheckConstraint(
                    "CK_hospital_vendors_category",
                    "length(trim(\"Category\")) BETWEEN 1 AND 80");
                table.ForeignKey(
                    name: "FK_hospital_vendors_hospitals_TenantId_HospitalId",
                    columns: x => new { x.TenantId, x.HospitalId },
                    principalTable: "hospitals",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_hospital_vendors_tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_hospital_vendors_TenantId_HospitalId_Code",
            table: "hospital_vendors",
            columns: new[] { "TenantId", "HospitalId", "Code" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_hospital_vendors_TenantId_HospitalId_Name",
            table: "hospital_vendors",
            columns: new[] { "TenantId", "HospitalId", "Name" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "hospital_vendors");
    }
}
