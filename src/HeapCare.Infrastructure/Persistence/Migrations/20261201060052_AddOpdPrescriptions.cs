using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOpdPrescriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_opd_encounters_TenantId_HospitalId_Id",
                table: "opd_encounters",
                columns: new[] { "TenantId", "HospitalId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_opd_encounters_TenantId_HospitalId_Id_PatientId",
                table: "opd_encounters",
                columns: new[] { "TenantId", "HospitalId", "Id", "PatientId" });

            migrationBuilder.CreateTable(
                name: "medication_catalogue_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GenericName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    BrandName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DosageForm = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Strength = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DefaultRoute = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_medication_catalogue_items", x => x.Id);
                    table.UniqueConstraint("AK_medication_catalogue_items_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_medication_catalogue_items_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_medication_catalogue_items_code", "length(trim(\"Code\")) BETWEEN 1 AND 64");
                    table.CheckConstraint("CK_medication_catalogue_items_display_name", "length(trim(\"DisplayName\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_medication_catalogue_items_form", "length(trim(\"DosageForm\")) BETWEEN 1 AND 80");
                    table.CheckConstraint("CK_medication_catalogue_items_generic_name", "length(trim(\"GenericName\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_medication_catalogue_items_route", "length(trim(\"DefaultRoute\")) BETWEEN 1 AND 80");
                    table.CheckConstraint("CK_medication_catalogue_items_strength", "length(trim(\"Strength\")) BETWEEN 1 AND 80");
                    table.ForeignKey(
                        name: "FK_medication_catalogue_items_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_medication_catalogue_items_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "opd_prescriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriberStaffProfileId = table.Column<Guid>(type: "uuid", nullable: true),
                    PrescriptionNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReissueOfPrescriptionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PrescriberIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    PrescriberSubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    SignedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SignedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SignedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelledByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CancelledBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opd_prescriptions", x => x.Id);
                    table.UniqueConstraint("AK_opd_prescriptions_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_opd_prescriptions_TenantId_HospitalId_Id_EncounterId_Patien~", x => new { x.TenantId, x.HospitalId, x.Id, x.EncounterId, x.PatientId });
                    table.UniqueConstraint("AK_opd_prescriptions_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_opd_prescriptions_cancelled_attribution", "\"Status\" <> 'Cancelled' OR (\"CancelledAtUtc\" IS NOT NULL AND \"CancelledByIssuer\" IS NOT NULL AND \"CancelledBySubject\" IS NOT NULL AND length(trim(\"CancellationReason\")) BETWEEN 1 AND 250)");
                    table.CheckConstraint("CK_opd_prescriptions_signed_attribution", "\"Status\" = 'Draft' OR (\"SignedAtUtc\" IS NOT NULL AND \"SignedByIssuer\" IS NOT NULL AND \"SignedBySubject\" IS NOT NULL)");
                    table.CheckConstraint("CK_opd_prescriptions_status", "\"Status\" IN ('Draft', 'Signed', 'Cancelled')");
                    table.ForeignKey(
                        name: "FK_opd_prescriptions_departments_TenantId_HospitalId_Departmen~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescriptions_hospital_patient_registrations_TenantId_H~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescriptions_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescriptions_opd_encounters_TenantId_HospitalId_Encoun~",
                        columns: x => new { x.TenantId, x.HospitalId, x.EncounterId, x.PatientId },
                        principalTable: "opd_encounters",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescriptions_opd_prescriptions_TenantId_HospitalId_Rei~",
                        columns: x => new { x.TenantId, x.HospitalId, x.ReissueOfPrescriptionId },
                        principalTable: "opd_prescriptions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescriptions_staff_profiles_TenantId_PrescriberStaffPr~",
                        columns: x => new { x.TenantId, x.PrescriberStaffProfileId },
                        principalTable: "staff_profiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescriptions_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "opd_prescription_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationCatalogueItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MedicationDisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GenericName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    BrandName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DosageForm = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Strength = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Dose = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Route = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Frequency = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    DurationDays = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Instructions = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsVoided = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opd_prescription_items", x => x.Id);
                    table.UniqueConstraint("AK_opd_prescription_items_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_opd_prescription_items_dose", "length(trim(\"Dose\")) BETWEEN 1 AND 120");
                    table.CheckConstraint("CK_opd_prescription_items_duration", "\"DurationDays\" BETWEEN 1 AND 365");
                    table.CheckConstraint("CK_opd_prescription_items_frequency", "length(trim(\"Frequency\")) BETWEEN 1 AND 120");
                    table.CheckConstraint("CK_opd_prescription_items_quantity", "\"Quantity\" > 0 AND \"Quantity\" <= 100000");
                    table.CheckConstraint("CK_opd_prescription_items_route", "length(trim(\"Route\")) BETWEEN 1 AND 80");
                    table.CheckConstraint("CK_opd_prescription_items_sort_order", "\"SortOrder\" >= 0");
                    table.ForeignKey(
                        name: "FK_opd_prescription_items_medication_catalogue_items_TenantId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId },
                        principalTable: "medication_catalogue_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescription_items_opd_prescriptions_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PrescriptionId },
                        principalTable: "opd_prescriptions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opd_prescription_items_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "prescription_pharmacy_handoffs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AcknowledgedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    AcknowledgedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prescription_pharmacy_handoffs", x => x.Id);
                    table.UniqueConstraint("AK_prescription_pharmacy_handoffs_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_prescription_pharmacy_handoffs_event", "\"EventType\" IN ('PrescriptionSigned', 'PrescriptionCancelled')");
                    table.CheckConstraint("CK_prescription_pharmacy_handoffs_status", "\"Status\" IN ('Pending', 'Acknowledged', 'Rejected')");
                    table.ForeignKey(
                        name: "FK_prescription_pharmacy_handoffs_hospital_patient_registratio~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_prescription_pharmacy_handoffs_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_prescription_pharmacy_handoffs_opd_encounters_TenantId_Hosp~",
                        columns: x => new { x.TenantId, x.HospitalId, x.EncounterId },
                        principalTable: "opd_encounters",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_prescription_pharmacy_handoffs_opd_prescriptions_TenantId_H~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PrescriptionId, x.EncounterId, x.PatientId },
                        principalTable: "opd_prescriptions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id", "EncounterId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_prescription_pharmacy_handoffs_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_medication_catalogue_items_TenantId_HospitalId_Code",
                table: "medication_catalogue_items",
                columns: new[] { "TenantId", "HospitalId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_medication_catalogue_items_TenantId_HospitalId_IsActive_Dis~",
                table: "medication_catalogue_items",
                columns: new[] { "TenantId", "HospitalId", "IsActive", "DisplayName" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescription_items_TenantId_HospitalId_MedicationCatalo~",
                table: "opd_prescription_items",
                columns: new[] { "TenantId", "HospitalId", "MedicationCatalogueItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescription_items_TenantId_HospitalId_PrescriptionId",
                table: "opd_prescription_items",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionId" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescription_items_TenantId_PrescriptionId_SortOrder",
                table: "opd_prescription_items",
                columns: new[] { "TenantId", "PrescriptionId", "SortOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_HospitalId_DepartmentId",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_HospitalId_EncounterId_CreatedAt~",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "HospitalId", "EncounterId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_HospitalId_EncounterId_PatientId",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "HospitalId", "EncounterId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_HospitalId_PatientId_CreatedAtUtc",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_HospitalId_PrescriptionNumber",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_HospitalId_ReissueOfPrescription~",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "HospitalId", "ReissueOfPrescriptionId" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_HospitalId_Status_CreatedAtUtc",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "HospitalId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_opd_prescriptions_TenantId_PrescriberStaffProfileId",
                table: "opd_prescriptions",
                columns: new[] { "TenantId", "PrescriberStaffProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_prescription_pharmacy_handoffs_TenantId_HospitalId_Encounte~",
                table: "prescription_pharmacy_handoffs",
                columns: new[] { "TenantId", "HospitalId", "EncounterId" });

            migrationBuilder.CreateIndex(
                name: "IX_prescription_pharmacy_handoffs_TenantId_HospitalId_PatientId",
                table: "prescription_pharmacy_handoffs",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_prescription_pharmacy_handoffs_TenantId_HospitalId_Prescrip~",
                table: "prescription_pharmacy_handoffs",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionId", "EncounterId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_prescription_pharmacy_handoffs_TenantId_HospitalId_Status_C~",
                table: "prescription_pharmacy_handoffs",
                columns: new[] { "TenantId", "HospitalId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_prescription_pharmacy_handoffs_TenantId_IdempotencyKey",
                table: "prescription_pharmacy_handoffs",
                columns: new[] { "TenantId", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "opd_prescription_items");

            migrationBuilder.DropTable(
                name: "prescription_pharmacy_handoffs");

            migrationBuilder.DropTable(
                name: "medication_catalogue_items");

            migrationBuilder.DropTable(
                name: "opd_prescriptions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_opd_encounters_TenantId_HospitalId_Id",
                table: "opd_encounters");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_opd_encounters_TenantId_HospitalId_Id_PatientId",
                table: "opd_encounters");
        }
    }
}
