using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingRevenueCycleM17 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_payments_method",
                table: "billing_payments");

            migrationBuilder.DropIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_QueueEntryId",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_status",
                table: "billing_invoices");

            migrationBuilder.AddColumn<decimal>(
                name: "DefaultTaxRatePercent",
                table: "billing_service_items",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "billing_service_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceType",
                table: "billing_service_items",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "General");

            migrationBuilder.AddColumn<Guid>(
                name: "PatientDepositTransactionId",
                table: "billing_payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentBatchId",
                table: "billing_payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "QueueEntryId",
                table: "billing_invoices",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "AdmissionId",
                table: "billing_invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingChannel",
                table: "billing_invoices",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "OPD");

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountTotal",
                table: "billing_invoices",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsNonStatutoryEstimate",
                table: "billing_invoices",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsSupplemental",
                table: "billing_invoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "NetTotal",
                table: "billing_invoices",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ProvisionalTaxTotal",
                table: "billing_invoices",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "RefundSequence",
                table: "billing_invoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceQueueEntryId",
                table: "billing_invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SponsorName",
                table: "billing_invoices",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TpaHandoffStatus",
                table: "billing_invoices",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "NotApplicable");

            migrationBuilder.AddColumn<string>(
                name: "TpaReference",
                table: "billing_invoices",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TpaUpdatedAtUtc",
                table: "billing_invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "billing_invoice_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "billing_invoice_lines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "NetLineTotal",
                table: "billing_invoice_lines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ProvisionalTaxAmount",
                table: "billing_invoice_lines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ProvisionalTaxRatePercent",
                table: "billing_invoice_lines",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceChargeId",
                table: "billing_invoice_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "billing_invoices"
                SET "NetTotal" = "Subtotal",
                    "SourceQueueEntryId" = COALESCE("SourceQueueEntryId", "QueueEntryId");

                UPDATE "billing_invoice_lines"
                SET "NetLineTotal" = "LineTotal";
                """);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_billing_invoice_lines_TenantId_HospitalId_Id",
                table: "billing_invoice_lines",
                columns: new[] { "TenantId", "HospitalId", "Id" });

            migrationBuilder.CreateTable(
                name: "billing_patient_charges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncounterType = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    QueueEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChargeCategory = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ServiceItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Description = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    GrossAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ProvisionalTaxRatePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    ProvisionalTaxAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PostedInvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    PostedInvoiceLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    CapturedByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CapturedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CapturedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VoidedByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VoidedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VoidedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_patient_charges", x => x.Id);
                    table.UniqueConstraint("AK_billing_patient_charges_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_billing_patient_charges_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_billing_patient_charges_amounts", "\"UnitPrice\" >= 0 AND \"GrossAmount\" >= 0 AND \"DiscountAmount\" >= 0 AND \"DiscountAmount\" <= \"GrossAmount\" AND \"ProvisionalTaxRatePercent\" >= 0 AND \"ProvisionalTaxRatePercent\" <= 100 AND \"ProvisionalTaxAmount\" >= 0 AND \"NetAmount\" >= 0");
                    table.CheckConstraint("CK_billing_patient_charges_category", "\"ChargeCategory\" IN ('Consultation', 'Procedure', 'Diagnostic', 'Bed', 'Nursing', 'PharmacySummary', 'Other')");
                    table.CheckConstraint("CK_billing_patient_charges_encounter_link", "(\"EncounterType\" = 'OPD' AND \"QueueEntryId\" IS NOT NULL AND \"AdmissionId\" IS NULL) OR (\"EncounterType\" = 'IPD' AND \"AdmissionId\" IS NOT NULL AND \"QueueEntryId\" IS NULL)");
                    table.CheckConstraint("CK_billing_patient_charges_encounter_type", "\"EncounterType\" IN ('OPD', 'IPD')");
                    table.CheckConstraint("CK_billing_patient_charges_posted_link", "(\"Status\" = 'Posted' AND \"PostedInvoiceId\" IS NOT NULL AND \"PostedInvoiceLineId\" IS NOT NULL) OR (\"Status\" IN ('Pending', 'Voided') AND \"PostedInvoiceId\" IS NULL AND \"PostedInvoiceLineId\" IS NULL)");
                    table.CheckConstraint("CK_billing_patient_charges_quantity", "\"Quantity\" BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_billing_patient_charges_status", "\"Status\" IN ('Pending', 'Posted', 'Voided')");
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_billing_invoice_lines_TenantId_Hosp~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PostedInvoiceLineId },
                        principalTable: "billing_invoice_lines",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_billing_invoices_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PostedInvoiceId },
                        principalTable: "billing_invoices",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_billing_service_items_TenantId_Hosp~",
                        columns: x => new { x.TenantId, x.HospitalId, x.ServiceItemId },
                        principalTable: "billing_service_items",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_departments_TenantId_HospitalId_Dep~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_hospital_patient_registrations_Tena~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_inpatient_admissions_TenantId_Hospi~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_queue_entries_TenantId_HospitalId_Q~",
                        columns: x => new { x.TenantId, x.HospitalId, x.QueueEntryId },
                        principalTable: "queue_entries",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_charges_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_patient_deposits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrentBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalCollected = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalApplied = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalRefunded = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TransactionSequence = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_patient_deposits", x => x.Id);
                    table.UniqueConstraint("AK_billing_patient_deposits_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_billing_patient_deposits_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_billing_patient_deposits_balances", "\"CurrentBalance\" >= 0 AND \"TotalCollected\" >= 0 AND \"TotalApplied\" >= 0 AND \"TotalRefunded\" >= 0 AND \"TransactionSequence\" >= 0");
                    table.ForeignKey(
                        name: "FK_billing_patient_deposits_hospital_patient_registrations_Ten~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_deposits_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_deposits_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_payment_batches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    MasterReceiptNumber = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    PaidAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ActorSubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_payment_batches", x => x.Id);
                    table.UniqueConstraint("AK_billing_payment_batches_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_billing_payment_batches_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_billing_payment_batches_amount", "\"TotalAmount\" > 0");
                    table.CheckConstraint("CK_billing_payment_batches_method", "\"Method\" IN ('Cash', 'UPI', 'Card', 'BankTransfer')");
                    table.ForeignKey(
                        name: "FK_billing_payment_batches_hospital_patient_registrations_Tena~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_payment_batches_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_payment_batches_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_reconciliation_batches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    BatchNumber = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ShiftLabel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    WindowStartUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    WindowEndUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpectedCash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedUpi = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedCard = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedBankTransfer = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedRefundsOut = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedNetTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedCash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedUpi = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedCard = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedBankTransfer = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedNetTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    VarianceAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    VarianceNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OpenedByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OpenedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OpenedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewedByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReviewedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_reconciliation_batches", x => x.Id);
                    table.UniqueConstraint("AK_billing_reconciliation_batches_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_billing_reconciliation_batches_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_billing_reconciliation_counted", "\"CountedCash\" >= 0 AND \"CountedUpi\" >= 0 AND \"CountedCard\" >= 0 AND \"CountedBankTransfer\" >= 0");
                    table.CheckConstraint("CK_billing_reconciliation_expected", "\"ExpectedCash\" >= 0 AND \"ExpectedUpi\" >= 0 AND \"ExpectedCard\" >= 0 AND \"ExpectedBankTransfer\" >= 0 AND \"ExpectedRefundsOut\" >= 0");
                    table.CheckConstraint("CK_billing_reconciliation_reviewer_separation", "\"Status\" NOT IN ('Approved', 'Closed') OR (\"ReviewedByIssuer\" IS NOT NULL AND \"SubmittedByIssuer\" IS NOT NULL AND NOT (\"ReviewedByIssuer\" = \"SubmittedByIssuer\" AND \"ReviewedBySubject\" = \"SubmittedBySubject\"))");
                    table.CheckConstraint("CK_billing_reconciliation_status", "\"Status\" IN ('Open', 'Submitted', 'Approved', 'Closed')");
                    table.CheckConstraint("CK_billing_reconciliation_window", "\"WindowEndUtc\" > \"WindowStartUtc\"");
                    table.ForeignKey(
                        name: "FK_billing_reconciliation_batches_departments_TenantId_Hospita~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_reconciliation_batches_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_reconciliation_batches_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_patient_deposit_transactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepositId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    TransactionType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ReceiptNumber = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ActorIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ActorSubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Notes = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_patient_deposit_transactions", x => x.Id);
                    table.UniqueConstraint("AK_billing_patient_deposit_transactions_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_billing_patient_deposit_transactions_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_billing_deposit_tx_amounts", "\"Amount\" > 0 AND \"BalanceAfter\" >= 0");
                    table.CheckConstraint("CK_billing_deposit_tx_method", "\"PaymentMethod\" IS NULL OR \"PaymentMethod\" IN ('Cash', 'UPI', 'Card', 'BankTransfer', 'AdvanceAdjustment')");
                    table.CheckConstraint("CK_billing_deposit_tx_type", "\"TransactionType\" IN ('Collect', 'Allocate', 'Refund')");
                    table.ForeignKey(
                        name: "FK_billing_patient_deposit_transactions_billing_invoices_Tenan~",
                        columns: x => new { x.TenantId, x.HospitalId, x.InvoiceId },
                        principalTable: "billing_invoices",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_deposit_transactions_billing_patient_deposi~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepositId },
                        principalTable: "billing_patient_deposits",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_deposit_transactions_hospital_patient_regis~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_deposit_transactions_hospitals_TenantId_Hos~",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_deposit_transactions_inpatient_admissions_T~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdmissionId },
                        principalTable: "inpatient_admissions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_patient_deposit_transactions_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_refund_requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestNumber = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    DocumentType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RefundMethod = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreditNoteNumber = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    SettlementReference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    SettlementIdempotencyKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    AdvanceDepositTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RequestedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReviewedBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewNotes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SettledByIssuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SettledBySubject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SettledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_refund_requests", x => x.Id);
                    table.UniqueConstraint("AK_billing_refund_requests_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_billing_refund_requests_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_billing_refund_requests_amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_billing_refund_requests_method", "\"RefundMethod\" IS NULL OR \"RefundMethod\" IN ('Cash', 'UPI', 'Card', 'BankTransfer', 'AdvanceWallet')");
                    table.CheckConstraint("CK_billing_refund_requests_reviewer_separation", "\"ReviewedByIssuer\" IS NULL OR NOT (\"ReviewedByIssuer\" = \"RequestedByIssuer\" AND \"ReviewedBySubject\" = \"RequestedBySubject\")");
                    table.CheckConstraint("CK_billing_refund_requests_settler_separation", "\"SettledByIssuer\" IS NULL OR NOT (\"SettledByIssuer\" = \"RequestedByIssuer\" AND \"SettledBySubject\" = \"RequestedBySubject\")");
                    table.CheckConstraint("CK_billing_refund_requests_status", "\"Status\" IN ('Requested', 'Approved', 'Rejected', 'Settled')");
                    table.CheckConstraint("CK_billing_refund_requests_type", "\"DocumentType\" IN ('Refund', 'CreditNote')");
                    table.ForeignKey(
                        name: "FK_billing_refund_requests_billing_invoices_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.InvoiceId },
                        principalTable: "billing_invoices",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_refund_requests_billing_patient_deposit_transaction~",
                        columns: x => new { x.TenantId, x.HospitalId, x.AdvanceDepositTransactionId },
                        principalTable: "billing_patient_deposit_transactions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_refund_requests_departments_TenantId_HospitalId_Dep~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_refund_requests_hospital_patient_registrations_Tena~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PatientId },
                        principalTable: "hospital_patient_registrations",
                        principalColumns: new[] { "TenantId", "HospitalId", "PatientId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_refund_requests_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_refund_requests_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_billing_service_items_TenantId_HospitalId_DepartmentId",
                table: "billing_service_items",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_service_items_service_type",
                table: "billing_service_items",
                sql: "\"ServiceType\" IN ('General', 'Consultation', 'Procedure', 'Diagnostic', 'Bed', 'Nursing', 'PharmacySummary')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_service_items_tax_rate",
                table: "billing_service_items",
                sql: "\"DefaultTaxRatePercent\" >= 0 AND \"DefaultTaxRatePercent\" <= 100");

            migrationBuilder.CreateIndex(
                name: "IX_billing_payments_TenantId_HospitalId_PatientDepositTransact~",
                table: "billing_payments",
                columns: new[] { "TenantId", "HospitalId", "PatientDepositTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_payments_TenantId_HospitalId_PaymentBatchId",
                table: "billing_payments",
                columns: new[] { "TenantId", "HospitalId", "PaymentBatchId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_payments_method",
                table: "billing_payments",
                sql: "\"Method\" IN ('Cash', 'UPI', 'Card', 'BankTransfer', 'AdvanceAdjustment')");

            migrationBuilder.CreateIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_AdmissionId",
                table: "billing_invoices",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_QueueEntryId",
                table: "billing_invoices",
                columns: new[] { "TenantId", "HospitalId", "QueueEntryId" },
                unique: true,
                filter: "\"QueueEntryId\" IS NOT NULL AND \"IsSupplemental\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_SourceQueueEntryId",
                table: "billing_invoices",
                columns: new[] { "TenantId", "HospitalId", "SourceQueueEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_TpaHandoffStatus",
                table: "billing_invoices",
                columns: new[] { "TenantId", "HospitalId", "TpaHandoffStatus" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_channel",
                table: "billing_invoices",
                sql: "\"BillingChannel\" IN ('OPD', 'IPD')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_discount_total",
                table: "billing_invoices",
                sql: "\"DiscountTotal\" >= 0 AND \"DiscountTotal\" <= \"Subtotal\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_encounter_source",
                table: "billing_invoices",
                sql: "(\"BillingChannel\" = 'OPD' AND (\"QueueEntryId\" IS NOT NULL OR \"SourceQueueEntryId\" IS NOT NULL) AND \"AdmissionId\" IS NULL) OR (\"BillingChannel\" = 'IPD' AND \"AdmissionId\" IS NOT NULL AND \"QueueEntryId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_net_total",
                table: "billing_invoices",
                sql: "\"NetTotal\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_provisional_tax_total",
                table: "billing_invoices",
                sql: "\"ProvisionalTaxTotal\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_refund_sequence",
                table: "billing_invoices",
                sql: "\"RefundSequence\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_status",
                table: "billing_invoices",
                sql: "\"Status\" IN ('Issued', 'PartiallyPaid', 'Paid', 'PartiallyRefunded', 'Refunded')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_tpa_status",
                table: "billing_invoices",
                sql: "\"TpaHandoffStatus\" IN ('NotApplicable', 'PendingPreAuth', 'ReadyForTpa', 'HandedOff')");

            migrationBuilder.CreateIndex(
                name: "IX_billing_invoice_lines_TenantId_HospitalId_DepartmentId",
                table: "billing_invoice_lines",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_invoice_lines_TenantId_HospitalId_SourceChargeId",
                table: "billing_invoice_lines",
                columns: new[] { "TenantId", "HospitalId", "SourceChargeId" },
                unique: true,
                filter: "\"SourceChargeId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoice_lines_discount",
                table: "billing_invoice_lines",
                sql: "\"DiscountAmount\" >= 0 AND \"DiscountAmount\" <= \"LineTotal\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoice_lines_tax",
                table: "billing_invoice_lines",
                sql: "\"ProvisionalTaxRatePercent\" >= 0 AND \"ProvisionalTaxRatePercent\" <= 100 AND \"ProvisionalTaxAmount\" >= 0 AND \"NetLineTotal\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_AdmissionId",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_DepartmentId_St~",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_IdempotencyKey",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_PatientId_Status",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_PostedInvoiceId",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "PostedInvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_PostedInvoiceLi~",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "PostedInvoiceLineId" },
                unique: true,
                filter: "\"PostedInvoiceLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_QueueEntryId",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "QueueEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_charges_TenantId_HospitalId_ServiceItemId",
                table: "billing_patient_charges",
                columns: new[] { "TenantId", "HospitalId", "ServiceItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_deposit_transactions_TenantId_HospitalId_Ad~",
                table: "billing_patient_deposit_transactions",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_deposit_transactions_TenantId_HospitalId_De~",
                table: "billing_patient_deposit_transactions",
                columns: new[] { "TenantId", "HospitalId", "DepositId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_deposit_transactions_TenantId_HospitalId_In~",
                table: "billing_patient_deposit_transactions",
                columns: new[] { "TenantId", "HospitalId", "InvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_deposit_transactions_TenantId_HospitalId_P~1",
                table: "billing_patient_deposit_transactions",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "TransactionType", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_deposit_transactions_TenantId_HospitalId_Pa~",
                table: "billing_patient_deposit_transactions",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_deposit_transactions_TenantId_HospitalId_Re~",
                table: "billing_patient_deposit_transactions",
                columns: new[] { "TenantId", "HospitalId", "ReceiptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_patient_deposits_TenantId_HospitalId_PatientId",
                table: "billing_patient_deposits",
                columns: new[] { "TenantId", "HospitalId", "PatientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_payment_batches_TenantId_HospitalId_IdempotencyKey",
                table: "billing_payment_batches",
                columns: new[] { "TenantId", "HospitalId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_billing_payment_batches_TenantId_HospitalId_MasterReceiptNu~",
                table: "billing_payment_batches",
                columns: new[] { "TenantId", "HospitalId", "MasterReceiptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_payment_batches_TenantId_HospitalId_PatientId_PaidA~",
                table: "billing_payment_batches",
                columns: new[] { "TenantId", "HospitalId", "PatientId", "PaidAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_reconciliation_batches_TenantId_HospitalId_BatchNum~",
                table: "billing_reconciliation_batches",
                columns: new[] { "TenantId", "HospitalId", "BatchNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_reconciliation_batches_TenantId_HospitalId_Business~",
                table: "billing_reconciliation_batches",
                columns: new[] { "TenantId", "HospitalId", "BusinessDate", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_reconciliation_batches_TenantId_HospitalId_Departme~",
                table: "billing_reconciliation_batches",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_refund_requests_TenantId_HospitalId_AdvanceDepositT~",
                table: "billing_refund_requests",
                columns: new[] { "TenantId", "HospitalId", "AdvanceDepositTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_refund_requests_TenantId_HospitalId_CreditNoteNumber",
                table: "billing_refund_requests",
                columns: new[] { "TenantId", "HospitalId", "CreditNoteNumber" },
                unique: true,
                filter: "\"CreditNoteNumber\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_billing_refund_requests_TenantId_HospitalId_DepartmentId_St~",
                table: "billing_refund_requests",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_refund_requests_TenantId_HospitalId_InvoiceId_Status",
                table: "billing_refund_requests",
                columns: new[] { "TenantId", "HospitalId", "InvoiceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_refund_requests_TenantId_HospitalId_PatientId",
                table: "billing_refund_requests",
                columns: new[] { "TenantId", "HospitalId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_billing_refund_requests_TenantId_HospitalId_RequestNumber",
                table: "billing_refund_requests",
                columns: new[] { "TenantId", "HospitalId", "RequestNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_refund_requests_TenantId_HospitalId_SettlementIdemp~",
                table: "billing_refund_requests",
                columns: new[] { "TenantId", "HospitalId", "SettlementIdempotencyKey" },
                unique: true,
                filter: "\"SettlementIdempotencyKey\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_billing_invoice_lines_departments_TenantId_HospitalId_Depar~",
                table: "billing_invoice_lines",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" },
                principalTable: "departments",
                principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_billing_invoices_inpatient_admissions_TenantId_HospitalId_A~",
                table: "billing_invoices",
                columns: new[] { "TenantId", "HospitalId", "AdmissionId" },
                principalTable: "inpatient_admissions",
                principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_billing_invoices_queue_entries_TenantId_HospitalId_SourceQu~",
                table: "billing_invoices",
                columns: new[] { "TenantId", "HospitalId", "SourceQueueEntryId" },
                principalTable: "queue_entries",
                principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_billing_payments_billing_patient_deposit_transactions_Tenan~",
                table: "billing_payments",
                columns: new[] { "TenantId", "HospitalId", "PatientDepositTransactionId" },
                principalTable: "billing_patient_deposit_transactions",
                principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_billing_payments_billing_payment_batches_TenantId_HospitalI~",
                table: "billing_payments",
                columns: new[] { "TenantId", "HospitalId", "PaymentBatchId" },
                principalTable: "billing_payment_batches",
                principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_billing_service_items_departments_TenantId_HospitalId_Depar~",
                table: "billing_service_items",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" },
                principalTable: "departments",
                principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_billing_invoice_lines_departments_TenantId_HospitalId_Depar~",
                table: "billing_invoice_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_billing_invoices_inpatient_admissions_TenantId_HospitalId_A~",
                table: "billing_invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_billing_invoices_queue_entries_TenantId_HospitalId_SourceQu~",
                table: "billing_invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_billing_payments_billing_patient_deposit_transactions_Tenan~",
                table: "billing_payments");

            migrationBuilder.DropForeignKey(
                name: "FK_billing_payments_billing_payment_batches_TenantId_HospitalI~",
                table: "billing_payments");

            migrationBuilder.DropForeignKey(
                name: "FK_billing_service_items_departments_TenantId_HospitalId_Depar~",
                table: "billing_service_items");

            migrationBuilder.DropTable(
                name: "billing_patient_charges");

            migrationBuilder.DropTable(
                name: "billing_payment_batches");

            migrationBuilder.DropTable(
                name: "billing_reconciliation_batches");

            migrationBuilder.DropTable(
                name: "billing_refund_requests");

            migrationBuilder.DropTable(
                name: "billing_patient_deposit_transactions");

            migrationBuilder.DropTable(
                name: "billing_patient_deposits");

            migrationBuilder.DropIndex(
                name: "IX_billing_service_items_TenantId_HospitalId_DepartmentId",
                table: "billing_service_items");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_service_items_service_type",
                table: "billing_service_items");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_service_items_tax_rate",
                table: "billing_service_items");

            migrationBuilder.DropIndex(
                name: "IX_billing_payments_TenantId_HospitalId_PatientDepositTransact~",
                table: "billing_payments");

            migrationBuilder.DropIndex(
                name: "IX_billing_payments_TenantId_HospitalId_PaymentBatchId",
                table: "billing_payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_payments_method",
                table: "billing_payments");

            migrationBuilder.DropIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_AdmissionId",
                table: "billing_invoices");

            migrationBuilder.DropIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_QueueEntryId",
                table: "billing_invoices");

            migrationBuilder.DropIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_SourceQueueEntryId",
                table: "billing_invoices");

            migrationBuilder.DropIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_TpaHandoffStatus",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_channel",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_discount_total",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_encounter_source",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_net_total",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_provisional_tax_total",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_refund_sequence",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_status",
                table: "billing_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoices_tpa_status",
                table: "billing_invoices");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_billing_invoice_lines_TenantId_HospitalId_Id",
                table: "billing_invoice_lines");

            migrationBuilder.DropIndex(
                name: "IX_billing_invoice_lines_TenantId_HospitalId_DepartmentId",
                table: "billing_invoice_lines");

            migrationBuilder.DropIndex(
                name: "IX_billing_invoice_lines_TenantId_HospitalId_SourceChargeId",
                table: "billing_invoice_lines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoice_lines_discount",
                table: "billing_invoice_lines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_billing_invoice_lines_tax",
                table: "billing_invoice_lines");

            migrationBuilder.DropColumn(
                name: "DefaultTaxRatePercent",
                table: "billing_service_items");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "billing_service_items");

            migrationBuilder.DropColumn(
                name: "ServiceType",
                table: "billing_service_items");

            migrationBuilder.DropColumn(
                name: "PatientDepositTransactionId",
                table: "billing_payments");

            migrationBuilder.DropColumn(
                name: "PaymentBatchId",
                table: "billing_payments");

            migrationBuilder.DropColumn(
                name: "AdmissionId",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "BillingChannel",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "DiscountTotal",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "IsNonStatutoryEstimate",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "IsSupplemental",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "NetTotal",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "ProvisionalTaxTotal",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "RefundSequence",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "SourceQueueEntryId",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "SponsorName",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "TpaHandoffStatus",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "TpaReference",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "TpaUpdatedAtUtc",
                table: "billing_invoices");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "billing_invoice_lines");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "billing_invoice_lines");

            migrationBuilder.DropColumn(
                name: "NetLineTotal",
                table: "billing_invoice_lines");

            migrationBuilder.DropColumn(
                name: "ProvisionalTaxAmount",
                table: "billing_invoice_lines");

            migrationBuilder.DropColumn(
                name: "ProvisionalTaxRatePercent",
                table: "billing_invoice_lines");

            migrationBuilder.DropColumn(
                name: "SourceChargeId",
                table: "billing_invoice_lines");

            migrationBuilder.AlterColumn<Guid>(
                name: "QueueEntryId",
                table: "billing_invoices",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_payments_method",
                table: "billing_payments",
                sql: "\"Method\" IN ('Cash', 'UPI', 'Card', 'BankTransfer')");

            migrationBuilder.CreateIndex(
                name: "IX_billing_invoices_TenantId_HospitalId_QueueEntryId",
                table: "billing_invoices",
                columns: new[] { "TenantId", "HospitalId", "QueueEntryId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_billing_invoices_status",
                table: "billing_invoices",
                sql: "\"Status\" IN ('Issued', 'PartiallyPaid', 'Paid')");
        }
    }
}
