using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddM14PharmacyDispensingInventoryAndRecalls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pharmacy_batch_recalls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationCatalogueItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    BatchNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RecallNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    RegulatoryReference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LotsQuarantinedCount = table.Column<int>(type: "integer", nullable: false),
                    UnitsQuarantined = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    InitiatedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    InitiatedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    InitiatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ClosedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ClosureNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_batch_recalls", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_batch_recalls_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_batch_recalls_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_batch_recalls_batch", "length(trim(\"BatchNumber\")) BETWEEN 1 AND 64");
                    table.CheckConstraint("CK_pharmacy_batch_recalls_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_pharmacy_batch_recalls_status", "\"Status\" IN ('Active', 'Closed')");
                    table.ForeignKey(
                        name: "FK_pharmacy_batch_recalls_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_batch_recalls_medication_catalogue_items_TenantId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId },
                        principalTable: "medication_catalogue_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_batch_recalls_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_dispenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispenseNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    IsPartial = table.Column<bool>(type: "boolean", nullable: false),
                    DispensedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    DispensedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    DispensedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_dispenses", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_dispenses_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_dispenses_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_dispenses_number", "length(trim(\"DispenseNumber\")) BETWEEN 1 AND 40");
                    table.CheckConstraint("CK_pharmacy_dispenses_status", "\"Status\" IN ('Completed', 'PartiallyReturned', 'Returned')");
                    table.ForeignKey(
                        name: "FK_pharmacy_dispenses_departments_TenantId_HospitalId_Departme~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispenses_hospital_patient_registrations_TenantId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispenses_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispenses_opd_prescriptions_TenantId_HospitalId_Pr~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PrescriptionId },
                        principalTable: "opd_prescriptions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispenses_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_interventions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ClarificationStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ClinicalNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ResolutionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RecordedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ResolvedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_interventions", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_interventions_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_interventions_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_interventions_note", "length(trim(\"ClinicalNote\")) BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_pharmacy_interventions_severity", "\"Severity\" IN ('Low', 'Moderate', 'High', 'Critical')");
                    table.CheckConstraint("CK_pharmacy_interventions_status", "\"ClarificationStatus\" IN ('Open', 'ClarificationRequested', 'Resolved', 'Dismissed')");
                    table.ForeignKey(
                        name: "FK_pharmacy_interventions_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_interventions_opd_prescription_items_TenantId_Pres~",
                        columns: x => new { x.TenantId, x.PrescriptionItemId },
                        principalTable: "opd_prescription_items",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_interventions_opd_prescriptions_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PrescriptionId },
                        principalTable: "opd_prescriptions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_interventions_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_stock_lots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationCatalogueItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MedicationDisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GenericName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DosageForm = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Strength = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    BatchNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    QuantityOnHand = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ReservedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    VendorReference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    VendorId = table.Column<Guid>(type: "uuid", nullable: true),
                    GrnReference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    IsRecalled = table.Column<bool>(type: "boolean", nullable: false),
                    RecallId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecallReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecalledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    QuarantineReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReceivedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ReceivedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_stock_lots", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_stock_lots_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_stock_lots_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_stock_lots_batch", "length(trim(\"BatchNumber\")) BETWEEN 1 AND 64");
                    table.CheckConstraint("CK_pharmacy_stock_lots_qty_non_negative", "\"QuantityOnHand\" >= 0");
                    table.CheckConstraint("CK_pharmacy_stock_lots_recall_consistency", "(\"IsRecalled\" = FALSE) OR (\"Status\" = 'Recalled')");
                    table.CheckConstraint("CK_pharmacy_stock_lots_reserved_bounds", "\"ReservedQuantity\" >= 0 AND \"ReservedQuantity\" <= \"QuantityOnHand\"");
                    table.CheckConstraint("CK_pharmacy_stock_lots_status", "\"Status\" IN ('Active', 'Quarantined', 'Recalled', 'Depleted')");
                    table.CheckConstraint("CK_pharmacy_stock_lots_unit_cost", "\"UnitCost\" >= 0");
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_lots_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_lots_medication_catalogue_items_TenantId_Hos~",
                        columns: x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId },
                        principalTable: "medication_catalogue_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_lots_pharmacy_batch_recalls_TenantId_Hospita~",
                        columns: x => new { x.TenantId, x.HospitalId, x.RecallId },
                        principalTable: "pharmacy_batch_recalls",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_lots_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_dispense_returns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispenseId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReturnMode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ProcessedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ProcessedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ProcessedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_dispense_returns", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_dispense_returns_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_dispense_returns_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_dispense_returns_mode", "\"ReturnMode\" IN ('PatientReturn', 'DispenseReversal')");
                    table.CheckConstraint("CK_pharmacy_dispense_returns_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_returns_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_returns_opd_prescriptions_TenantId_Hospit~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PrescriptionId },
                        principalTable: "opd_prescriptions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_returns_pharmacy_dispenses_TenantId_Hospi~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DispenseId },
                        principalTable: "pharmacy_dispenses",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_returns_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_dispense_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispenseId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescribedMedicationCatalogueItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispensedMedicationCatalogueItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispensedMedicationCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DispensedMedicationDisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    QuantityDispensed = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    QuantityReturned = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    QuantityReversed = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    IsSubstitution = table.Column<bool>(type: "boolean", nullable: false),
                    SubstitutionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SubstitutionApprovedBy = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SubstitutionApprovedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SubstitutionApprovedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SubstitutionApprovedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    InterventionId = table.Column<Guid>(type: "uuid", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_dispense_items", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_dispense_items_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_dispense_items_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_dispense_items_qty", "\"QuantityDispensed\" > 0");
                    table.CheckConstraint("CK_pharmacy_dispense_items_returned", "\"QuantityReturned\" >= 0 AND \"QuantityReturned\" <= \"QuantityDispensed\"");
                    table.CheckConstraint("CK_pharmacy_dispense_items_reversed", "\"QuantityReversed\" >= 0 AND \"QuantityReversed\" <= \"QuantityReturned\"");
                    table.CheckConstraint("CK_pharmacy_dispense_items_substitution", "(\"IsSubstitution\" = FALSE) OR (\"DispensedMedicationCatalogueItemId\" <> \"PrescribedMedicationCatalogueItemId\" AND length(trim(COALESCE(\"SubstitutionReason\", ''))) BETWEEN 1 AND 500 AND length(trim(COALESCE(\"SubstitutionApprovedBy\", ''))) BETWEEN 1 AND 255)");
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_items_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_items_medication_catalogue_items_TenantId~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DispensedMedicationCatalogueItemId },
                        principalTable: "medication_catalogue_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_items_medication_catalogue_items_TenantI~1",
                        columns: x => new { x.TenantId, x.HospitalId, x.PrescribedMedicationCatalogueItemId },
                        principalTable: "medication_catalogue_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_items_opd_prescription_items_TenantId_Pre~",
                        columns: x => new { x.TenantId, x.PrescriptionItemId },
                        principalTable: "opd_prescription_items",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_items_pharmacy_dispenses_TenantId_Hospita~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DispenseId },
                        principalTable: "pharmacy_dispenses",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_items_pharmacy_interventions_TenantId_Hos~",
                        columns: x => new { x.TenantId, x.HospitalId, x.InterventionId },
                        principalTable: "pharmacy_interventions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_items_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_stock_movements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    StockLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationCatalogueItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    MovementType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    QuantityDelta = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ReservedDelta = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BalanceOnHandAfter = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BalanceReservedAfter = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ReferenceType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_pharmacy_stock_movements", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_stock_movements_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_stock_movements_balances", "\"BalanceOnHandAfter\" >= 0 AND \"BalanceReservedAfter\" >= 0 AND \"BalanceReservedAfter\" <= \"BalanceOnHandAfter\"");
                    table.CheckConstraint("CK_pharmacy_stock_movements_type", "\"MovementType\" IN ('Receipt', 'Reserve', 'ReleaseReservation', 'Dispense', 'ReturnRestock', 'ReturnWastage', 'RecallQuarantine', 'Quarantine', 'ReleaseQuarantine', 'Adjustment', 'Wastage')");
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_movements_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_movements_medication_catalogue_items_TenantI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId },
                        principalTable: "medication_catalogue_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_movements_pharmacy_stock_lots_TenantId_Hospi~",
                        columns: x => new { x.TenantId, x.HospitalId, x.StockLotId },
                        principalTable: "pharmacy_stock_lots",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_movements_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_stock_reservations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrescriptionItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicationCatalogueItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    StockLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuantityReserved = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReservedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReservedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ReservedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ResolutionReason = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_stock_reservations", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_stock_reservations_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_stock_reservations_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_stock_reservations_qty", "\"QuantityReserved\" > 0");
                    table.CheckConstraint("CK_pharmacy_stock_reservations_status", "\"Status\" IN ('Active', 'Consumed', 'Released', 'Expired')");
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_reservations_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_reservations_medication_catalogue_items_Tena~",
                        columns: x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId },
                        principalTable: "medication_catalogue_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_reservations_opd_prescription_items_TenantId~",
                        columns: x => new { x.TenantId, x.PrescriptionItemId },
                        principalTable: "opd_prescription_items",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_reservations_opd_prescriptions_TenantId_Hosp~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PrescriptionId },
                        principalTable: "opd_prescriptions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_reservations_pharmacy_stock_lots_TenantId_Ho~",
                        columns: x => new { x.TenantId, x.HospitalId, x.StockLotId },
                        principalTable: "pharmacy_stock_lots",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_stock_reservations_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_dispense_allocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispenseId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispenseItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    StockLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    QuantityAllocated = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    QuantityReturned = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    StockReservationId = table.Column<Guid>(type: "uuid", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_dispense_allocations", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_dispense_allocations_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_pharmacy_dispense_allocations_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_dispense_allocations_qty", "\"QuantityAllocated\" > 0");
                    table.CheckConstraint("CK_pharmacy_dispense_allocations_returned", "\"QuantityReturned\" >= 0 AND \"QuantityReturned\" <= \"QuantityAllocated\"");
                    table.CheckConstraint("CK_pharmacy_dispense_allocations_unit_cost", "\"UnitCost\" >= 0");
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_allocations_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_allocations_pharmacy_dispense_items_Tenan~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DispenseItemId },
                        principalTable: "pharmacy_dispense_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_allocations_pharmacy_dispenses_TenantId_H~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DispenseId },
                        principalTable: "pharmacy_dispenses",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_allocations_pharmacy_stock_lots_TenantId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.StockLotId },
                        principalTable: "pharmacy_stock_lots",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_allocations_pharmacy_stock_reservations_T~",
                        columns: x => new { x.TenantId, x.HospitalId, x.StockReservationId },
                        principalTable: "pharmacy_stock_reservations",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_allocations_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pharmacy_dispense_return_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispenseItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispenseAllocationId = table.Column<Guid>(type: "uuid", nullable: false),
                    StockLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Disposition = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ConditionNote = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_dispense_return_items", x => x.Id);
                    table.UniqueConstraint("AK_pharmacy_dispense_return_items_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_pharmacy_dispense_return_items_disposition", "\"Disposition\" IN ('ReturnRestock', 'ReturnWastage')");
                    table.CheckConstraint("CK_pharmacy_dispense_return_items_qty", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_return_items_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_return_items_pharmacy_dispense_allocation~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DispenseAllocationId },
                        principalTable: "pharmacy_dispense_allocations",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_return_items_pharmacy_dispense_items_Tena~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DispenseItemId },
                        principalTable: "pharmacy_dispense_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_return_items_pharmacy_dispense_returns_Te~",
                        columns: x => new { x.TenantId, x.HospitalId, x.ReturnId },
                        principalTable: "pharmacy_dispense_returns",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_return_items_pharmacy_stock_lots_TenantId~",
                        columns: x => new { x.TenantId, x.HospitalId, x.StockLotId },
                        principalTable: "pharmacy_stock_lots",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pharmacy_dispense_return_items_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_batch_recalls_TenantId_HospitalId_BatchNumber_Stat~",
                table: "pharmacy_batch_recalls",
                columns: new[] { "TenantId", "HospitalId", "BatchNumber", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_batch_recalls_TenantId_HospitalId_MedicationCatalo~",
                table: "pharmacy_batch_recalls",
                columns: new[] { "TenantId", "HospitalId", "MedicationCatalogueItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_batch_recalls_TenantId_HospitalId_RecallNumber",
                table: "pharmacy_batch_recalls",
                columns: new[] { "TenantId", "HospitalId", "RecallNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_batch_recalls_TenantId_HospitalId_Status_Initiated~",
                table: "pharmacy_batch_recalls",
                columns: new[] { "TenantId", "HospitalId", "Status", "InitiatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_allocations_TenantId_HospitalId_DispenseI~",
                table: "pharmacy_dispense_allocations",
                columns: new[] { "TenantId", "HospitalId", "DispenseItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_allocations_TenantId_HospitalId_DispenseId",
                table: "pharmacy_dispense_allocations",
                columns: new[] { "TenantId", "HospitalId", "DispenseId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_allocations_TenantId_HospitalId_StockLotId",
                table: "pharmacy_dispense_allocations",
                columns: new[] { "TenantId", "HospitalId", "StockLotId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_allocations_TenantId_HospitalId_StockRese~",
                table: "pharmacy_dispense_allocations",
                columns: new[] { "TenantId", "HospitalId", "StockReservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_items_TenantId_HospitalId_DispensedMedica~",
                table: "pharmacy_dispense_items",
                columns: new[] { "TenantId", "HospitalId", "DispensedMedicationCatalogueItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_items_TenantId_HospitalId_DispenseId",
                table: "pharmacy_dispense_items",
                columns: new[] { "TenantId", "HospitalId", "DispenseId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_items_TenantId_HospitalId_InterventionId",
                table: "pharmacy_dispense_items",
                columns: new[] { "TenantId", "HospitalId", "InterventionId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_items_TenantId_HospitalId_PrescribedMedic~",
                table: "pharmacy_dispense_items",
                columns: new[] { "TenantId", "HospitalId", "PrescribedMedicationCatalogueItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_items_TenantId_PrescriptionItemId",
                table: "pharmacy_dispense_items",
                columns: new[] { "TenantId", "PrescriptionItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_return_items_TenantId_HospitalId_Dispens~1",
                table: "pharmacy_dispense_return_items",
                columns: new[] { "TenantId", "HospitalId", "DispenseItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_return_items_TenantId_HospitalId_Dispense~",
                table: "pharmacy_dispense_return_items",
                columns: new[] { "TenantId", "HospitalId", "DispenseAllocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_return_items_TenantId_HospitalId_ReturnId",
                table: "pharmacy_dispense_return_items",
                columns: new[] { "TenantId", "HospitalId", "ReturnId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_return_items_TenantId_HospitalId_StockLot~",
                table: "pharmacy_dispense_return_items",
                columns: new[] { "TenantId", "HospitalId", "StockLotId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_returns_TenantId_HospitalId_DispenseId_Pr~",
                table: "pharmacy_dispense_returns",
                columns: new[] { "TenantId", "HospitalId", "DispenseId", "ProcessedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_returns_TenantId_HospitalId_PrescriptionId",
                table: "pharmacy_dispense_returns",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispense_returns_TenantId_HospitalId_ReturnNumber",
                table: "pharmacy_dispense_returns",
                columns: new[] { "TenantId", "HospitalId", "ReturnNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispenses_TenantId_HospitalId_DepartmentId",
                table: "pharmacy_dispenses",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispenses_TenantId_HospitalId_DispenseNumber",
                table: "pharmacy_dispenses",
                columns: new[] { "TenantId", "HospitalId", "DispenseNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispenses_TenantId_HospitalId_PatientId_DispensedA~",
                table: "pharmacy_dispenses",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "DispensedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispenses_TenantId_HospitalId_PrescriptionId_Dispe~",
                table: "pharmacy_dispenses",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionId", "DispensedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_dispenses_TenantId_HospitalId_PrescriptionId_Idemp~",
                table: "pharmacy_dispenses",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_interventions_TenantId_HospitalId_PrescriptionId_R~",
                table: "pharmacy_interventions",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_interventions_TenantId_PrescriptionItemId",
                table: "pharmacy_interventions",
                columns: new[] { "TenantId", "PrescriptionItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_lots_TenantId_HospitalId_MedicationCatalogu~1",
                table: "pharmacy_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "MedicationCatalogueItemId", "Status", "ExpiryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_lots_TenantId_HospitalId_MedicationCatalogue~",
                table: "pharmacy_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "MedicationCatalogueItemId", "BatchNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_lots_TenantId_HospitalId_RecallId",
                table: "pharmacy_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "RecallId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_lots_TenantId_HospitalId_Status_ExpiryDate",
                table: "pharmacy_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "Status", "ExpiryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_movements_TenantId_HospitalId_MedicationCata~",
                table: "pharmacy_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "MedicationCatalogueItemId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_movements_TenantId_HospitalId_ReferenceType_~",
                table: "pharmacy_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "ReferenceType", "ReferenceId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_movements_TenantId_HospitalId_StockLotId_Occ~",
                table: "pharmacy_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "StockLotId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_reservations_TenantId_HospitalId_MedicationC~",
                table: "pharmacy_stock_reservations",
                columns: new[] { "TenantId", "HospitalId", "MedicationCatalogueItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_reservations_TenantId_HospitalId_Prescriptio~",
                table: "pharmacy_stock_reservations",
                columns: new[] { "TenantId", "HospitalId", "PrescriptionId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_reservations_TenantId_HospitalId_StockLotId_~",
                table: "pharmacy_stock_reservations",
                columns: new[] { "TenantId", "HospitalId", "StockLotId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_pharmacy_stock_reservations_TenantId_PrescriptionItemId",
                table: "pharmacy_stock_reservations",
                columns: new[] { "TenantId", "PrescriptionItemId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pharmacy_dispense_return_items");

            migrationBuilder.DropTable(
                name: "pharmacy_stock_movements");

            migrationBuilder.DropTable(
                name: "pharmacy_dispense_allocations");

            migrationBuilder.DropTable(
                name: "pharmacy_dispense_returns");

            migrationBuilder.DropTable(
                name: "pharmacy_dispense_items");

            migrationBuilder.DropTable(
                name: "pharmacy_stock_reservations");

            migrationBuilder.DropTable(
                name: "pharmacy_dispenses");

            migrationBuilder.DropTable(
                name: "pharmacy_interventions");

            migrationBuilder.DropTable(
                name: "pharmacy_stock_lots");

            migrationBuilder.DropTable(
                name: "pharmacy_batch_recalls");
        }
    }
}
