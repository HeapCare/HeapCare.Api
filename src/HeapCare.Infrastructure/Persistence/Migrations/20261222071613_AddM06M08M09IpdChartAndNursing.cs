using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddM06M08M09IpdChartAndNursing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BillingSettlementStatus",
                table: "inpatient_admissions",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "inpatient_admissions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelledByIssuer",
                table: "inpatient_admissions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelledBySubject",
                table: "inpatient_admissions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClinicalDischargeClearedAtUtc",
                table: "inpatient_admissions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DischargeDisposition",
                table: "inpatient_admissions",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DischargeSummary",
                table: "inpatient_admissions",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DischargedByIssuer",
                table: "inpatient_admissions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DischargedBySubject",
                table: "inpatient_admissions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OperationalStatus",
                table: "beds",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Available");

            migrationBuilder.AddColumn<string>(
                name: "OperationalStatusReason",
                table: "beds",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OperationalStatusUpdatedAtUtc",
                table: "beds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OperationalStatusUpdatedByIssuer",
                table: "beds",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OperationalStatusUpdatedBySubject",
                table: "beds",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_inpatient_admissions_TenantId_HospitalId_Id_PatientId",
                table: "inpatient_admissions",
                columns: new[] { "TenantId", "HospitalId", "Id", "PatientId" });

            migrationBuilder.CreateTable(
                name: "inpatient_bed_reservations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    BedId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ReservedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReleasedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FulfilledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ReleaseReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReservedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ReservedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ReleasedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ReleasedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inpatient_bed_reservations", x => x.Id);
                    table.UniqueConstraint("AK_inpatient_bed_reservations_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_inpatient_bed_reservations_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_inpatient_bed_reservations_status", "\"Status\" IN ('Active', 'Fulfilled', 'Released', 'Expired')");
                    table.CheckConstraint("CK_inpatient_bed_reservations_target", "\"PatientId\" IS NOT NULL OR \"AdmissionId\" IS NOT NULL");
                    table.CheckConstraint("CK_inpatient_bed_reservations_time_range", "\"ExpiresAtUtc\" > \"ReservedAtUtc\"");
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_beds_TenantId_RoomId_BedId",
                        columns: x => new { x.TenantId, x.RoomId, x.BedId },
                        principalTable: "beds",
                        principalColumns: new[] { "TenantId", "RoomId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_departments_TenantId_HospitalId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_hospital_patient_registrations_T~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_inpatient_admissions_TenantId_Ho~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_rooms_TenantId_WardId_RoomId",
                        columns: x => new { x.TenantId, x.WardId, x.RoomId },
                        principalTable: "rooms",
                        principalColumns: new[] { "TenantId", "WardId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_reservations_wards_TenantId_DepartmentId_Ward~",
                        columns: x => new { x.TenantId, x.DepartmentId, x.WardId },
                        principalTable: "wards",
                        principalColumns: new[] { "TenantId", "DepartmentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nursing_assessments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssessmentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ShiftName = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    FallRiskScore = table.Column<int>(type: "integer", nullable: false),
                    FallRiskLevel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PainScore = table.Column<int>(type: "integer", nullable: false),
                    AcuityLevel = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ConsciousnessLevel = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    SummaryNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    IsolationRequired = table.Column<bool>(type: "boolean", nullable: false),
                    IsolationType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AssessedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AssessedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    AssessedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nursing_assessments", x => x.Id);
                    table.UniqueConstraint("AK_nursing_assessments_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_nursing_assessments_fall_risk", "\"FallRiskScore\" BETWEEN 0 AND 100 AND \"FallRiskLevel\" IN ('Low', 'Moderate', 'High')");
                    table.CheckConstraint("CK_nursing_assessments_notes", "length(trim(\"SummaryNotes\")) BETWEEN 1 AND 2000");
                    table.CheckConstraint("CK_nursing_assessments_pain_acuity", "\"PainScore\" BETWEEN 0 AND 10 AND \"AcuityLevel\" IN ('Routine', 'Moderate', 'High', 'Critical')");
                    table.CheckConstraint("CK_nursing_assessments_shift", "\"ShiftName\" IN ('Morning', 'Afternoon', 'Night')");
                    table.CheckConstraint("CK_nursing_assessments_type", "\"AssessmentType\" IN ('Initial', 'Shift', 'Focused', 'FallRiskReassessment')");
                    table.ForeignKey(
                        name: "FK_nursing_assessments_hospital_patient_registrations_TenantId~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_assessments_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_assessments_inpatient_admissions_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_assessments_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nursing_care_plans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CareGoal = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    InterventionsSummary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    CreatedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nursing_care_plans", x => x.Id);
                    table.UniqueConstraint("AK_nursing_care_plans_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_nursing_care_plans_content", "length(trim(\"Title\")) BETWEEN 1 AND 200 AND length(trim(\"CareGoal\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_nursing_care_plans_status", "\"Status\" IN ('Active', 'Completed', 'Discontinued')");
                    table.ForeignKey(
                        name: "FK_nursing_care_plans_hospital_patient_registrations_TenantId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_care_plans_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_care_plans_inpatient_admissions_TenantId_HospitalId~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_care_plans_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nursing_mar_entries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourcePrescriptionId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourcePrescriptionItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderReference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    MedicationName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Dose = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Route = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ScheduleSlotKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ScheduledForUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AdministrationStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    IsPrn = table.Column<bool>(type: "boolean", nullable: false),
                    IsHighAlert = table.Column<bool>(type: "boolean", nullable: false),
                    IdentityConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    ExceptionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    WitnessNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ClinicalObservationNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AdministeredByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    AdministeredBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nursing_mar_entries", x => x.Id);
                    table.UniqueConstraint("AK_nursing_mar_entries_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_nursing_mar_entries_exception_reason", "\"AdministrationStatus\" = 'Given' OR (\"ExceptionReason\" IS NOT NULL AND length(trim(\"ExceptionReason\")) BETWEEN 1 AND 500)");
                    table.CheckConstraint("CK_nursing_mar_entries_high_alert_witness", "\"IsHighAlert\" = FALSE OR \"AdministrationStatus\" <> 'Given' OR (\"WitnessNote\" IS NOT NULL AND length(trim(\"WitnessNote\")) BETWEEN 1 AND 300)");
                    table.CheckConstraint("CK_nursing_mar_entries_identity_confirmed", "\"IdentityConfirmed\" = TRUE");
                    table.CheckConstraint("CK_nursing_mar_entries_status", "\"AdministrationStatus\" IN ('Given', 'Held', 'Refused', 'Missed', 'Delayed')");
                    table.ForeignKey(
                        name: "FK_nursing_mar_entries_hospital_patient_registrations_TenantId~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_mar_entries_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_mar_entries_inpatient_admissions_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_mar_entries_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nursing_observation_flowsheets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ObservedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TemperatureCelsius = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    SystolicBpMmHg = table.Column<int>(type: "integer", nullable: true),
                    DiastolicBpMmHg = table.Column<int>(type: "integer", nullable: true),
                    HeartRateBpm = table.Column<int>(type: "integer", nullable: true),
                    RespiratoryRatePerMin = table.Column<int>(type: "integer", nullable: true),
                    SpO2Percent = table.Column<int>(type: "integer", nullable: true),
                    PainScore = table.Column<int>(type: "integer", nullable: true),
                    FluidIntakeMl = table.Column<int>(type: "integer", nullable: true),
                    FluidOutputMl = table.Column<int>(type: "integer", nullable: true),
                    ShiftNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    EscalatedToClinician = table.Column<bool>(type: "boolean", nullable: false),
                    EscalationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EscalatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RecordedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nursing_observation_flowsheets", x => x.Id);
                    table.UniqueConstraint("AK_nursing_observation_flowsheets_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_nursing_flowsheets_escalation", "\"EscalatedToClinician\" = FALSE OR (\"EscalationReason\" IS NOT NULL AND length(trim(\"EscalationReason\")) BETWEEN 1 AND 500)");
                    table.CheckConstraint("CK_nursing_flowsheets_vitals_ranges", "(\"TemperatureCelsius\" IS NULL OR (\"TemperatureCelsius\" >= 25.0 AND \"TemperatureCelsius\" <= 46.0))\nAND (\"SystolicBpMmHg\" IS NULL OR (\"SystolicBpMmHg\" BETWEEN 30 AND 300))\nAND (\"DiastolicBpMmHg\" IS NULL OR (\"DiastolicBpMmHg\" BETWEEN 15 AND 200))\nAND (\"HeartRateBpm\" IS NULL OR (\"HeartRateBpm\" BETWEEN 20 AND 260))\nAND (\"RespiratoryRatePerMin\" IS NULL OR (\"RespiratoryRatePerMin\" BETWEEN 4 AND 80))\nAND (\"SpO2Percent\" IS NULL OR (\"SpO2Percent\" BETWEEN 30 AND 100))\nAND (\"PainScore\" IS NULL OR (\"PainScore\" BETWEEN 0 AND 10))\nAND (\"FluidIntakeMl\" IS NULL OR (\"FluidIntakeMl\" BETWEEN 0 AND 20000))\nAND (\"FluidOutputMl\" IS NULL OR (\"FluidOutputMl\" BETWEEN 0 AND 20000))");
                    table.ForeignKey(
                        name: "FK_nursing_observation_flowsheets_hospital_patient_registratio~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_observation_flowsheets_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_observation_flowsheets_inpatient_admissions_TenantI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_observation_flowsheets_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nursing_shift_handovers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    FromShift = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ToShift = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Situation = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: false),
                    Background = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: false),
                    Assessment = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: false),
                    Recommendation = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    HandedOverAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    OutgoingByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    OutgoingBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    AcknowledgedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    AcknowledgedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    AcknowledgementNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nursing_shift_handovers", x => x.Id);
                    table.UniqueConstraint("AK_nursing_shift_handovers_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_nursing_shift_handovers_ack", "(\"Status\" = 'PendingAck' AND \"AcknowledgedAtUtc\" IS NULL) OR (\"Status\" = 'Acknowledged' AND \"AcknowledgedAtUtc\" IS NOT NULL AND \"AcknowledgedByIssuer\" IS NOT NULL AND \"AcknowledgedBySubject\" IS NOT NULL)");
                    table.CheckConstraint("CK_nursing_shift_handovers_shifts", "\"FromShift\" IN ('Morning', 'Afternoon', 'Night') AND \"ToShift\" IN ('Morning', 'Afternoon', 'Night')");
                    table.CheckConstraint("CK_nursing_shift_handovers_status", "\"Status\" IN ('PendingAck', 'Acknowledged')");
                    table.ForeignKey(
                        name: "FK_nursing_shift_handovers_hospital_patient_registrations_Tena~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_shift_handovers_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_shift_handovers_inpatient_admissions_TenantId_Hospi~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_shift_handovers_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "patient_allergies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Allergen = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reaction = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Severity = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Criticality = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    VerificationStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ClinicalStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    OnsetAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    VerifiedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusTransitionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_allergies", x => x.Id);
                    table.UniqueConstraint("AK_patient_allergies_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_patient_allergies_allergen", "length(trim(\"Allergen\")) BETWEEN 1 AND 200 AND length(trim(\"Reaction\")) BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_patient_allergies_category", "\"Category\" IN ('Medication', 'Food', 'Environment', 'Biologic', 'Other')");
                    table.CheckConstraint("CK_patient_allergies_clinical_status", "\"ClinicalStatus\" IN ('Active', 'Inactive', 'Resolved')");
                    table.CheckConstraint("CK_patient_allergies_criticality", "\"Criticality\" IN ('Low', 'High', 'UnableToAssess')");
                    table.CheckConstraint("CK_patient_allergies_severity", "\"Severity\" IN ('Mild', 'Moderate', 'Severe', 'LifeThreatening')");
                    table.CheckConstraint("CK_patient_allergies_verification_status", "\"VerificationStatus\" IN ('Unconfirmed', 'Confirmed', 'Refuted', 'EnteredInError')");
                    table.ForeignKey(
                        name: "FK_patient_allergies_hospital_patient_registrations_TenantId_H~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_allergies_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_allergies_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "patient_medication_history",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceOpdPrescriptionId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MedicationName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Dosage = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Route = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Frequency = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Instructions = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReconciliationStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ReconciliationNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StartedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    StoppedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ReconciledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReconciledByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ReconciledBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_medication_history", x => x.Id);
                    table.UniqueConstraint("AK_patient_medication_history_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_patient_medication_history_name", "length(trim(\"MedicationName\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_patient_medication_history_source_kind", "\"SourceKind\" IN ('HomeMedication', 'ExternalPrescription', 'HospitalReconciled', 'PatientReported')");
                    table.CheckConstraint("CK_patient_medication_history_status", "\"ReconciliationStatus\" IN ('Active', 'Stopped', 'Verified')");
                    table.ForeignKey(
                        name: "FK_patient_medication_history_hospital_patient_registrations_T~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_medication_history_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_medication_history_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "patient_problems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceOpdEncounterId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceAdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProblemDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ClinicalStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    VerificationStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    TerminologyGovernanceStatus = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TerminologyGovernanceNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    OnsetDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    VerifiedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusTransitionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_problems", x => x.Id);
                    table.UniqueConstraint("AK_patient_problems_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_patient_problems_clinical_status", "\"ClinicalStatus\" IN ('Active', 'Resolved', 'Inactive')");
                    table.CheckConstraint("CK_patient_problems_description", "length(trim(\"ProblemDescription\")) BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_patient_problems_terminology_governance", "\"TerminologyGovernanceStatus\" IN ('PendingTerminologyApproval', 'HospitalNarrativeNote', 'EnteredInError')");
                    table.CheckConstraint("CK_patient_problems_verification_status", "\"VerificationStatus\" IN ('Provisional', 'Confirmed', 'Refuted', 'EnteredInError')");
                    table.ForeignKey(
                        name: "FK_patient_problems_hospital_patient_registrations_TenantId_Ho~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_problems_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_problems_inpatient_admissions_TenantId_HospitalId_S~",
                        columns: x => new { x.TenantId, x.HospitalId, x.SourceAdmissionId, x.PatientId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_problems_opd_encounters_TenantId_HospitalId_SourceO~",
                        columns: x => new { x.TenantId, x.HospitalId, x.SourceOpdEncounterId, x.PatientId },
                        principalTable: "opd_encounters",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_patient_problems_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inpatient_bed_lifecycle_audits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    WardId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    BedId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReservationId = table.Column<Guid>(type: "uuid", nullable: true),
                    EventType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PreviousStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    NewStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsBlockedOverride = table.Column<bool>(type: "boolean", nullable: false),
                    ActorIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ActorSubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inpatient_bed_lifecycle_audits", x => x.Id);
                    table.UniqueConstraint("AK_inpatient_bed_lifecycle_audits_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_inpatient_bed_lifecycle_audits_actor", "length(trim(\"ActorIssuer\")) BETWEEN 1 AND 255 AND length(trim(\"ActorSubject\")) BETWEEN 1 AND 255");
                    table.CheckConstraint("CK_inpatient_bed_lifecycle_audits_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_beds_TenantId_RoomId_BedId",
                        columns: x => new { x.TenantId, x.RoomId, x.BedId },
                        principalTable: "beds",
                        principalColumns: new[] { "TenantId", "RoomId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_departments_TenantId_Hospita~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_inpatient_admissions_TenantI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_inpatient_bed_reservations_T~",
                        columns: x => new { x.TenantId, x.HospitalId, x.ReservationId },
                        principalTable: "inpatient_bed_reservations",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_rooms_TenantId_WardId_RoomId",
                        columns: x => new { x.TenantId, x.WardId, x.RoomId },
                        principalTable: "rooms",
                        principalColumns: new[] { "TenantId", "WardId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inpatient_bed_lifecycle_audits_wards_TenantId_DepartmentId_~",
                        columns: x => new { x.TenantId, x.DepartmentId, x.WardId },
                        principalTable: "wards",
                        principalColumns: new[] { "TenantId", "DepartmentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nursing_tasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    CarePlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DueWindowStartUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DueWindowEndUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AssignedNurseSubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CompletionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CompletedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    EscalationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EscalatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EscalatedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    EscalatedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    CreatedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nursing_tasks", x => x.Id);
                    table.UniqueConstraint("AK_nursing_tasks_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_nursing_tasks_category", "\"Category\" IN ('Vitals', 'MedicationCheck', 'Mobility', 'Hygiene', 'WoundCare', 'Observation', 'Other')");
                    table.CheckConstraint("CK_nursing_tasks_due_window", "\"DueWindowEndUtc\" >= \"DueWindowStartUtc\"");
                    table.CheckConstraint("CK_nursing_tasks_escalation_reason", "\"Status\" <> 'Escalated' OR (\"EscalationReason\" IS NOT NULL AND length(trim(\"EscalationReason\")) BETWEEN 1 AND 500 AND \"EscalatedAtUtc\" IS NOT NULL)");
                    table.CheckConstraint("CK_nursing_tasks_priority", "\"Priority\" IN ('Routine', 'Urgent', 'Stat')");
                    table.CheckConstraint("CK_nursing_tasks_status", "\"Status\" IN ('Open', 'InProgress', 'Completed', 'Escalated')");
                    table.ForeignKey(
                        name: "FK_nursing_tasks_hospital_patient_registrations_TenantId_Hospi~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_tasks_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_tasks_inpatient_admissions_TenantId_HospitalId_Admi~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_tasks_nursing_care_plans_TenantId_HospitalId_CarePl~",
                        columns: x => new { x.TenantId, x.HospitalId, x.CarePlanId },
                        principalTable: "nursing_care_plans",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nursing_tasks_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_inpatient_admissions_billing_settlement_status",
                table: "inpatient_admissions",
                sql: "\"BillingSettlementStatus\" IS NULL OR \"BillingSettlementStatus\" IN ('PendingSettlement', 'PartiallySettled', 'Settled', 'Waived')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_inpatient_admissions_discharge_disposition",
                table: "inpatient_admissions",
                sql: "\"DischargeDisposition\" IS NULL OR \"DischargeDisposition\" IN ('Home', 'TransferOut', 'AgainstMedicalAdvice', 'Deceased', 'StepDownFacility')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_beds_operational_status",
                table: "beds",
                sql: "\"OperationalStatus\" IN ('Available', 'Reserved', 'Occupied', 'Cleaning', 'Blocked', 'OutOfService')");

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_lifecycle_audits_TenantId_DepartmentId_WardId",
                table: "inpatient_bed_lifecycle_audits",
                columns: new[] { "TenantId", "DepartmentId", "WardId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_lifecycle_audits_TenantId_HospitalId_Admissio~",
                table: "inpatient_bed_lifecycle_audits",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_lifecycle_audits_TenantId_HospitalId_BedId_Oc~",
                table: "inpatient_bed_lifecycle_audits",
                columns: new[] { "TenantId", "HospitalId", "BedId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_lifecycle_audits_TenantId_HospitalId_Departme~",
                table: "inpatient_bed_lifecycle_audits",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_lifecycle_audits_TenantId_HospitalId_Reservat~",
                table: "inpatient_bed_lifecycle_audits",
                columns: new[] { "TenantId", "HospitalId", "ReservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_lifecycle_audits_TenantId_RoomId_BedId",
                table: "inpatient_bed_lifecycle_audits",
                columns: new[] { "TenantId", "RoomId", "BedId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_lifecycle_audits_TenantId_WardId_RoomId",
                table: "inpatient_bed_lifecycle_audits",
                columns: new[] { "TenantId", "WardId", "RoomId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_BedId",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "BedId" },
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_DepartmentId_WardId",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "DepartmentId", "WardId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_HospitalId_AdmissionId",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_HospitalId_DepartmentId",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_HospitalId_PatientId",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_HospitalId_Status_Expir~",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "HospitalId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_RoomId_BedId",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "RoomId", "BedId" });

            migrationBuilder.CreateIndex(
                name: "IX_inpatient_bed_reservations_TenantId_WardId_RoomId",
                table: "inpatient_bed_reservations",
                columns: new[] { "TenantId", "WardId", "RoomId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_assessments_TenantId_HospitalId_AdmissionId_Assesse~",
                table: "nursing_assessments",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "AssessedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_assessments_TenantId_HospitalId_AdmissionId_Patient~",
                table: "nursing_assessments",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_assessments_TenantId_HospitalId_PatientId",
                table: "nursing_assessments",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_care_plans_TenantId_HospitalId_AdmissionId_PatientId",
                table: "nursing_care_plans",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_care_plans_TenantId_HospitalId_AdmissionId_StartedA~",
                table: "nursing_care_plans",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_care_plans_TenantId_HospitalId_PatientId",
                table: "nursing_care_plans",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_mar_entries_TenantId_HospitalId_AdmissionId_OrderRe~",
                table: "nursing_mar_entries",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "OrderReference", "ScheduleSlotKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_nursing_mar_entries_TenantId_HospitalId_AdmissionId_Patient~",
                table: "nursing_mar_entries",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_mar_entries_TenantId_HospitalId_AdmissionId_Schedul~",
                table: "nursing_mar_entries",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "ScheduledForUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_mar_entries_TenantId_HospitalId_PatientId",
                table: "nursing_mar_entries",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_observation_flowsheets_TenantId_HospitalId_Admissi~1",
                table: "nursing_observation_flowsheets",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_observation_flowsheets_TenantId_HospitalId_Admissio~",
                table: "nursing_observation_flowsheets",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "ObservedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_observation_flowsheets_TenantId_HospitalId_PatientI~",
                table: "nursing_observation_flowsheets",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "ObservedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_shift_handovers_TenantId_HospitalId_AdmissionId_Han~",
                table: "nursing_shift_handovers",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "HandedOverAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_shift_handovers_TenantId_HospitalId_AdmissionId_Pat~",
                table: "nursing_shift_handovers",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_shift_handovers_TenantId_HospitalId_PatientId",
                table: "nursing_shift_handovers",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_tasks_TenantId_HospitalId_AdmissionId_PatientId",
                table: "nursing_tasks",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_tasks_TenantId_HospitalId_AdmissionId_Status_DueWin~",
                table: "nursing_tasks",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId", "Status", "DueWindowStartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_tasks_TenantId_HospitalId_CarePlanId",
                table: "nursing_tasks",
                columns: new[] { "TenantId", "HospitalId", "CarePlanId" });

            migrationBuilder.CreateIndex(
                name: "IX_nursing_tasks_TenantId_HospitalId_PatientId",
                table: "nursing_tasks",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_patient_allergies_TenantId_HospitalId_PatientId_ClinicalSta~",
                table: "patient_allergies",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "ClinicalStatus", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_patient_medication_history_TenantId_HospitalId_PatientId_Re~",
                table: "patient_medication_history",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "ReconciliationStatus", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_patient_problems_TenantId_HospitalId_PatientId_ClinicalStat~",
                table: "patient_problems",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "ClinicalStatus", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_patient_problems_TenantId_HospitalId_SourceAdmissionId_Pati~",
                table: "patient_problems",
                columns: new[] { "TenantId", "HospitalId", "SourceAdmissionId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_patient_problems_TenantId_HospitalId_SourceOpdEncounterId_P~",
                table: "patient_problems",
                columns: new[] { "TenantId", "HospitalId", "SourceOpdEncounterId", "PatientId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inpatient_bed_lifecycle_audits");

            migrationBuilder.DropTable(
                name: "nursing_assessments");

            migrationBuilder.DropTable(
                name: "nursing_mar_entries");

            migrationBuilder.DropTable(
                name: "nursing_observation_flowsheets");

            migrationBuilder.DropTable(
                name: "nursing_shift_handovers");

            migrationBuilder.DropTable(
                name: "nursing_tasks");

            migrationBuilder.DropTable(
                name: "patient_allergies");

            migrationBuilder.DropTable(
                name: "patient_medication_history");

            migrationBuilder.DropTable(
                name: "patient_problems");

            migrationBuilder.DropTable(
                name: "inpatient_bed_reservations");

            migrationBuilder.DropTable(
                name: "nursing_care_plans");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_inpatient_admissions_TenantId_HospitalId_Id_PatientId",
                table: "inpatient_admissions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_inpatient_admissions_billing_settlement_status",
                table: "inpatient_admissions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_inpatient_admissions_discharge_disposition",
                table: "inpatient_admissions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_beds_operational_status",
                table: "beds");

            migrationBuilder.DropColumn(
                name: "BillingSettlementStatus",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "CancelledByIssuer",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "CancelledBySubject",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "ClinicalDischargeClearedAtUtc",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "DischargeDisposition",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "DischargeSummary",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "DischargedByIssuer",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "DischargedBySubject",
                table: "inpatient_admissions");

            migrationBuilder.DropColumn(
                name: "OperationalStatus",
                table: "beds");

            migrationBuilder.DropColumn(
                name: "OperationalStatusReason",
                table: "beds");

            migrationBuilder.DropColumn(
                name: "OperationalStatusUpdatedAtUtc",
                table: "beds");

            migrationBuilder.DropColumn(
                name: "OperationalStatusUpdatedByIssuer",
                table: "beds");

            migrationBuilder.DropColumn(
                name: "OperationalStatusUpdatedBySubject",
                table: "beds");
        }
    }
}
