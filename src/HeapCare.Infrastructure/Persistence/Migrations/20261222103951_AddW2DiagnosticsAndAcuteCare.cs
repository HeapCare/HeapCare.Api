using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddW2DiagnosticsAndAcuteCare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "blood_bank_units",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitNumber = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    ComponentType = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    AboGroup = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    RhFactor = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CrossmatchedPatientId = table.Column<Guid>(type: "uuid", nullable: true),
                    IssuedPatientId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReactionNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RegisteredBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blood_bank_units", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ed_emergency_visits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    TriageAcuity = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ChiefComplaint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    AssignedBay = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Disposition = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ArrivedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TriagedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ed_emergency_visits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "icu_stays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    BedCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    UnitType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    VentilatorMode = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    Fio2Percent = table.Column<decimal>(type: "numeric", nullable: true),
                    ApacheOrSofaScore = table.Column<int>(type: "integer", nullable: true),
                    LatestNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AdmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AdmittedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_icu_stays", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lis_lab_orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TestCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TestName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Priority = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    SpecimenBarcode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ResultSummary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    AbnormalFlag = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    OrderedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    VerifiedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lis_lab_orders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ot_surgery_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    TheatreRoom = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    ProcedureName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    WhoChecklistCompleted = table.Column<bool>(type: "boolean", nullable: false),
                    ChecklistNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ScheduledStartUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IntraOpNotes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    BookedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ot_surgery_bookings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ris_imaging_orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Modality = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    StudyDescription = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    DicomStudyUid = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ReportImpression = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    OrderedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    VerifiedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ris_imaging_orders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "specialty_sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    SpecialtyType = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    SessionSummary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PerformedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PerformedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_specialty_sessions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_blood_bank_units_TenantId_HospitalId_UnitNumber",
                table: "blood_bank_units",
                columns: new[] { "TenantId", "HospitalId", "UnitNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ed_emergency_visits_TenantId_HospitalId_Status",
                table: "ed_emergency_visits",
                columns: new[] { "TenantId", "HospitalId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_icu_stays_TenantId_HospitalId_Status",
                table: "icu_stays",
                columns: new[] { "TenantId", "HospitalId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_lis_lab_orders_TenantId_HospitalId_OrderNumber",
                table: "lis_lab_orders",
                columns: new[] { "TenantId", "HospitalId", "OrderNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ot_surgery_bookings_TenantId_HospitalId_ScheduledStartUtc",
                table: "ot_surgery_bookings",
                columns: new[] { "TenantId", "HospitalId", "ScheduledStartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ris_imaging_orders_TenantId_HospitalId_OrderNumber",
                table: "ris_imaging_orders",
                columns: new[] { "TenantId", "HospitalId", "OrderNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_specialty_sessions_TenantId_HospitalId_PatientId",
                table: "specialty_sessions",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "blood_bank_units");

            migrationBuilder.DropTable(
                name: "ed_emergency_visits");

            migrationBuilder.DropTable(
                name: "icu_stays");

            migrationBuilder.DropTable(
                name: "lis_lab_orders");

            migrationBuilder.DropTable(
                name: "ot_surgery_bookings");

            migrationBuilder.DropTable(
                name: "ris_imaging_orders");

            migrationBuilder.DropTable(
                name: "specialty_sessions");
        }
    }
}
