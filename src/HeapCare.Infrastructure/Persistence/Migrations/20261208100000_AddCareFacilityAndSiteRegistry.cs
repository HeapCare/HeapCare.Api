using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HeapCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(HeapCareDbContext))]
[Migration("20261208100000_AddCareFacilityAndSiteRegistry")]
public partial class AddCareFacilityAndSiteRegistry : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        HeapCareDbContextModelSnapshot.BuildModelForMigration(modelBuilder);

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "care_facilities",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                Kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                LegacyHospitalId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_care_facilities", x => x.Id);
                table.UniqueConstraint("AK_care_facilities_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_care_facilities_hospitals_TenantId_LegacyHospitalId",
                    columns: x => new { x.TenantId, x.LegacyHospitalId },
                    principalTable: "hospitals",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_care_facilities_tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint(
                    "CK_care_facilities_kind_legacy_hospital",
                    "\"Kind\" IN ('Hospital', 'Clinic') AND " +
                    "((\"Kind\" = 'Hospital' AND \"LegacyHospitalId\" IS NOT NULL) OR " +
                    "(\"Kind\" = 'Clinic' AND \"LegacyHospitalId\" IS NULL))");
            });

        migrationBuilder.CreateTable(
            name: "facility_sites",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                SiteKind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                ParentSiteId = table.Column<Guid>(type: "uuid", nullable: true),
                TimeZoneId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_facility_sites", x => x.Id);
                table.UniqueConstraint("AK_facility_sites_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_facility_sites_facility_sites_TenantId_ParentSiteId",
                    columns: x => new { x.TenantId, x.ParentSiteId },
                    principalTable: "facility_sites",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_facility_sites_tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_facility_sites_kind", "\"SiteKind\" IN ('Hospital', 'Campus', 'Branch', 'Clinic')");
                table.CheckConstraint(
                    "CK_facility_sites_not_own_parent",
                    "\"ParentSiteId\" IS NULL OR \"ParentSiteId\" <> \"Id\"");
            });

        migrationBuilder.CreateTable(
            name: "care_facility_sites",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                CareFacilityId = table.Column<Guid>(type: "uuid", nullable: false),
                FacilitySiteId = table.Column<Guid>(type: "uuid", nullable: false),
                IsPrimary = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_care_facility_sites", x => x.Id);
                table.UniqueConstraint("AK_care_facility_sites_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_care_facility_sites_care_facilities_TenantId_CareFacilityId",
                    columns: x => new { x.TenantId, x.CareFacilityId },
                    principalTable: "care_facilities",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_care_facility_sites_facility_sites_TenantId_FacilitySiteId",
                    columns: x => new { x.TenantId, x.FacilitySiteId },
                    principalTable: "facility_sites",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_care_facility_sites_tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_care_facilities_TenantId_Code",
            table: "care_facilities",
            columns: new[] { "TenantId", "Code" },
            unique: true,
            filter: "\"Code\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_care_facilities_TenantId_LegacyHospitalId",
            table: "care_facilities",
            columns: new[] { "TenantId", "LegacyHospitalId" },
            unique: true,
            filter: "\"LegacyHospitalId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_care_facility_sites_TenantId_CareFacilityId_FacilitySiteId",
            table: "care_facility_sites",
            columns: new[] { "TenantId", "CareFacilityId", "FacilitySiteId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_care_facility_sites_TenantId_CareFacilityId",
            table: "care_facility_sites",
            columns: new[] { "TenantId", "CareFacilityId" },
            unique: true,
            filter: "\"IsPrimary\" = TRUE");

        migrationBuilder.CreateIndex(
            name: "IX_care_facility_sites_TenantId_FacilitySiteId",
            table: "care_facility_sites",
            columns: new[] { "TenantId", "FacilitySiteId" });

        migrationBuilder.CreateIndex(
            name: "IX_facility_sites_TenantId_Code",
            table: "facility_sites",
            columns: new[] { "TenantId", "Code" },
            unique: true,
            filter: "\"Code\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_facility_sites_TenantId_ParentSiteId",
            table: "facility_sites",
            columns: new[] { "TenantId", "ParentSiteId" });

        // Stable additive backfill: every existing Hospital receives one Hospital-kind
        // CareFacility and one primary physical Hospital site. Site Id reuses HospitalId
        // only as a one-to-one compatibility key; no existing HospitalId value is changed.
        migrationBuilder.Sql("""
            INSERT INTO "care_facilities"
                ("Id", "TenantId", "Name", "Code", "Kind", "IsActive", "LegacyHospitalId",
                 "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT gen_random_uuid(), h."TenantId", h."Name", h."Code", 'Hospital', TRUE, h."Id",
                   NOW(), NOW(), gen_random_uuid()
            FROM "hospitals" AS h;

            INSERT INTO "facility_sites"
                ("Id", "TenantId", "Name", "Code", "SiteKind", "ParentSiteId", "TimeZoneId", "IsActive",
                 "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT h."Id", h."TenantId", h."Name", h."Code", 'Hospital', NULL, NULL, TRUE,
                   NOW(), NOW(), gen_random_uuid()
            FROM "hospitals" AS h;

            INSERT INTO "care_facility_sites"
                ("Id", "TenantId", "CareFacilityId", "FacilitySiteId", "IsPrimary",
                 "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT gen_random_uuid(), cf."TenantId", cf."Id", fs."Id", TRUE,
                   NOW(), NOW(), gen_random_uuid()
            FROM "care_facilities" AS cf
            JOIN "facility_sites" AS fs
              ON fs."TenantId" = cf."TenantId"
             AND fs."Id" = cf."LegacyHospitalId"
            WHERE cf."Kind" = 'Hospital';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $care_facility_registry_rollback$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM "care_facilities"
                    WHERE "Kind" <> 'Hospital' OR "LegacyHospitalId" IS NULL
                ) THEN
                    RAISE EXCEPTION 'Cannot roll back CareFacility registry while independent operating facilities exist.';
                END IF;

                IF EXISTS (
                    SELECT 1
                    FROM "care_facilities" AS cf
                    JOIN "hospitals" AS h
                      ON h."TenantId" = cf."TenantId"
                     AND h."Id" = cf."LegacyHospitalId"
                    WHERE cf."Name" IS DISTINCT FROM h."Name"
                       OR cf."Code" IS DISTINCT FROM h."Code"
                       OR cf."IsActive" IS NOT TRUE
                ) THEN
                    RAISE EXCEPTION 'Cannot roll back CareFacility registry after operational owner data has diverged from its Hospital compatibility record.';
                END IF;

                IF EXISTS (
                    SELECT 1
                    FROM "facility_sites" AS fs
                    JOIN "hospitals" AS h
                      ON h."TenantId" = fs."TenantId"
                     AND h."Id" = fs."Id"
                    WHERE fs."Name" IS DISTINCT FROM h."Name"
                       OR fs."Code" IS DISTINCT FROM h."Code"
                       OR fs."SiteKind" <> 'Hospital'
                       OR fs."IsActive" IS NOT TRUE
                       OR fs."ParentSiteId" IS NOT NULL
                       OR fs."TimeZoneId" IS NOT NULL
                ) THEN
                    RAISE EXCEPTION 'Cannot roll back CareFacility registry after primary Hospital site details have been independently changed.';
                END IF;

                IF EXISTS (
                    SELECT 1
                    FROM "care_facilities" AS cf
                    WHERE NOT EXISTS (
                        SELECT 1
                        FROM "care_facility_sites" AS cfs
                        WHERE cfs."TenantId" = cf."TenantId"
                          AND cfs."CareFacilityId" = cf."Id"
                          AND cfs."IsPrimary" = TRUE
                          AND cfs."FacilitySiteId" = cf."LegacyHospitalId"
                    )
                ) THEN
                    RAISE EXCEPTION 'Cannot roll back CareFacility registry while a CareFacility has lost its legacy primary Hospital site mapping.';
                END IF;

                IF EXISTS (
                    SELECT 1
                    FROM "facility_sites" AS fs
                    WHERE fs."ParentSiteId" IS NOT NULL
                       OR NOT EXISTS (
                           SELECT 1
                           FROM "care_facility_sites" AS cfs
                           JOIN "care_facilities" AS cf
                             ON cf."TenantId" = cfs."TenantId"
                            AND cf."Id" = cfs."CareFacilityId"
                           WHERE cfs."TenantId" = fs."TenantId"
                             AND cfs."FacilitySiteId" = fs."Id"
                             AND cfs."IsPrimary" = TRUE
                             AND cf."LegacyHospitalId" = fs."Id"
                       )
                ) THEN
                    RAISE EXCEPTION 'Cannot roll back CareFacility registry while additional or re-parented FacilitySites exist.';
                END IF;

                IF EXISTS (
                    SELECT 1
                    FROM "care_facility_sites"
                    GROUP BY "TenantId", "CareFacilityId"
                    HAVING COUNT(*) <> 1 OR BOOL_AND("IsPrimary") IS NOT TRUE
                ) THEN
                    RAISE EXCEPTION 'Cannot roll back CareFacility registry while a CareFacility has non-legacy site assignments.';
                END IF;
            END;
            $care_facility_registry_rollback$;
        """);

        migrationBuilder.DropTable(name: "care_facility_sites");
        migrationBuilder.DropTable(name: "facility_sites");
        migrationBuilder.DropTable(name: "care_facilities");
    }
}
