using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HeapCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddM20ProcurementAndInventoryComplete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_procurement_requisitions_status",
                table: "procurement_requisitions");

            migrationBuilder.AddColumn<string>(
                name: "CreatedByIssuer",
                table: "procurement_requisitions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedBySubject",
                table: "procurement_requisitions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DecidedAtUtc",
                table: "procurement_requisitions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DecidedByIssuer",
                table: "procurement_requisitions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DecidedBySubject",
                table: "procurement_requisitions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DecisionNotes",
                table: "procurement_requisitions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SubmittedAtUtc",
                table: "procurement_requisitions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmittedByIssuer",
                table: "procurement_requisitions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmittedBySubject",
                table: "procurement_requisitions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ItemCode",
                table: "procurement_requisition_lines",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_procurement_requisitions_TenantId_HospitalId_Id",
                table: "procurement_requisitions",
                columns: new[] { "TenantId", "HospitalId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_procurement_requisition_lines_TenantId_HospitalId_Id",
                table: "procurement_requisition_lines",
                columns: new[] { "TenantId", "HospitalId", "Id" });

            migrationBuilder.CreateTable(
                name: "inventory_stock_lots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    LotFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StoreCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ItemCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BatchNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    QuantityOnHand = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    TotalCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_stock_lots", x => x.Id);
                    table.UniqueConstraint("AK_inventory_stock_lots_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_inventory_stock_lots_non_negative", "\"QuantityOnHand\" >= 0 AND \"UnitCost\" >= 0 AND \"TotalCost\" >= 0");
                    table.ForeignKey(
                        name: "FK_inventory_stock_lots_departments_TenantId_HospitalId_Depart~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_stock_lots_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_stock_lots_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "procurement_quotations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    VendorId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuotationNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    VendorQuoteReference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ValidUntilDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryLeadDays = table.Column<int>(type: "integer", nullable: false),
                    CurrencyCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    SubtotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    IsSelected = table.Column<bool>(type: "boolean", nullable: false),
                    SelectionJustification = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RecordedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    RecordedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    SelectedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SelectedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SelectedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procurement_quotations", x => x.Id);
                    table.UniqueConstraint("AK_procurement_quotations_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_procurement_quotations_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_procurement_quotations_amounts", "\"SubtotalAmount\" >= 0 AND \"TaxAmount\" >= 0 AND \"TotalAmount\" >= 0");
                    table.CheckConstraint("CK_procurement_quotations_currency", "\"CurrencyCode\" = 'INR'");
                    table.CheckConstraint("CK_procurement_quotations_lead_days", "\"DeliveryLeadDays\" >= 0 AND \"DeliveryLeadDays\" <= 3650");
                    table.CheckConstraint("CK_procurement_quotations_selection", "(\"IsSelected\" = FALSE\n    AND \"SelectionJustification\" IS NULL\n    AND \"SelectedAtUtc\" IS NULL\n    AND \"SelectedByIssuer\" IS NULL\n    AND \"SelectedBySubject\" IS NULL)\nOR (\"IsSelected\" = TRUE\n    AND length(trim(\"SelectionJustification\")) BETWEEN 1 AND 500\n    AND \"SelectedAtUtc\" IS NOT NULL\n    AND \"SelectedByIssuer\" IS NOT NULL\n    AND \"SelectedBySubject\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_procurement_quotations_hospital_vendors_TenantId_HospitalId~",
                        columns: x => new { x.TenantId, x.HospitalId, x.VendorId },
                        principalTable: "hospital_vendors",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procurement_quotations_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procurement_quotations_procurement_requisitions_TenantId_Ho~",
                        columns: x => new { x.TenantId, x.HospitalId, x.RequisitionId },
                        principalTable: "procurement_requisitions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procurement_quotations_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "procurement_workflow_audits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PreviousStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    NewStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_procurement_workflow_audits", x => x.Id);
                    table.CheckConstraint("CK_procurement_workflow_audits_entity_type", "\"EntityType\" IN ('Requisition', 'Quotation', 'PurchaseOrder', 'GoodsReceipt')");
                    table.ForeignKey(
                        name: "FK_procurement_workflow_audits_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procurement_workflow_audits_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "store_stock_movements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    StockLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ItemCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BatchNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    MovementType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    QuantityDelta = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    TotalCostDelta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReferenceType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    VendorId = table.Column<Guid>(type: "uuid", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ActorSubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_store_stock_movements", x => x.Id);
                    table.CheckConstraint("CK_store_stock_movements_quantities", "\"QuantityDelta\" <> 0 AND \"BalanceAfter\" >= 0 AND \"UnitCost\" >= 0");
                    table.CheckConstraint("CK_store_stock_movements_type", "\"MovementType\" IN ('GrnReceipt', 'TransferOut', 'TransferIn', 'StockAdjustment', 'VendorReturn', 'WastageWriteOff')");
                    table.ForeignKey(
                        name: "FK_store_stock_movements_departments_TenantId_HospitalId_Depar~",
                        columns: x => new { x.TenantId, x.HospitalId, x.DepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_store_stock_movements_hospital_vendors_TenantId_HospitalId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.VendorId },
                        principalTable: "hospital_vendors",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_store_stock_movements_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_store_stock_movements_inventory_stock_lots_TenantId_Hospita~",
                        columns: x => new { x.TenantId, x.HospitalId, x.StockLotId },
                        principalTable: "inventory_stock_lots",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_store_stock_movements_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "procurement_quotation_lines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcurementQuotationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequisitionLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ItemCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    UnitRate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    LineSubtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LineTaxAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LineTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procurement_quotation_lines", x => x.Id);
                    table.CheckConstraint("CK_procurement_quotation_lines_values", "\"Quantity\" > 0 AND \"UnitRate\" > 0 AND \"TaxPercent\" >= 0 AND \"TaxPercent\" <= 100 AND \"LineSubtotal\" >= 0 AND \"LineTaxAmount\" >= 0 AND \"LineTotal\" >= 0");
                    table.ForeignKey(
                        name: "FK_procurement_quotation_lines_procurement_quotations_TenantId~",
                        columns: x => new { x.TenantId, x.ProcurementQuotationId },
                        principalTable: "procurement_quotations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_procurement_quotation_lines_procurement_requisition_lines_T~",
                        columns: x => new { x.TenantId, x.HospitalId, x.RequisitionLineId },
                        principalTable: "procurement_requisition_lines",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_procurement_quotation_lines_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseOrderNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    VendorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    QuotationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ExpectedDeliveryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CurrencyCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    SubtotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    CreatedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    SubmittedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SubmittedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    DecidedBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    DecidedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelledByIssuer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CancelledBySubject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_orders", x => x.Id);
                    table.UniqueConstraint("AK_purchase_orders_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_purchase_orders_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_purchase_orders_amounts", "\"SubtotalAmount\" >= 0 AND \"TaxAmount\" >= 0 AND \"TotalAmount\" >= 0");
                    table.CheckConstraint("CK_purchase_orders_currency", "\"CurrencyCode\" = 'INR'");
                    table.CheckConstraint("CK_purchase_orders_status", "\"Status\" IN ('Draft', 'PendingApproval', 'Approved', 'Rejected', 'PartiallyReceived', 'Received', 'Cancelled')");
                    table.ForeignKey(
                        name: "FK_purchase_orders_hospital_vendors_TenantId_HospitalId_Vendor~",
                        columns: x => new { x.TenantId, x.HospitalId, x.VendorId },
                        principalTable: "hospital_vendors",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_orders_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_orders_procurement_quotations_TenantId_HospitalId_~",
                        columns: x => new { x.TenantId, x.HospitalId, x.QuotationId },
                        principalTable: "procurement_quotations",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_orders_procurement_requisitions_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.RequisitionId },
                        principalTable: "procurement_requisitions",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_orders_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goods_receipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrnNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PurchaseOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    VendorId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetStoreCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetDepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    SupplierInvoiceOrChallanNumber = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    InspectionStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    InspectionNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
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
                    table.PrimaryKey("PK_goods_receipts", x => x.Id);
                    table.UniqueConstraint("AK_goods_receipts_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.UniqueConstraint("AK_goods_receipts_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_goods_receipts_inspection_status", "\"InspectionStatus\" IN ('Passed', 'PartialAccept', 'Rejected')");
                    table.ForeignKey(
                        name: "FK_goods_receipts_departments_TenantId_HospitalId_TargetDepart~",
                        columns: x => new { x.TenantId, x.HospitalId, x.TargetDepartmentId },
                        principalTable: "departments",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_goods_receipts_hospital_vendors_TenantId_HospitalId_VendorId",
                        columns: x => new { x.TenantId, x.HospitalId, x.VendorId },
                        principalTable: "hospital_vendors",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_goods_receipts_hospitals_TenantId_HospitalId",
                        columns: x => new { x.TenantId, x.HospitalId },
                        principalTable: "hospitals",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_goods_receipts_purchase_orders_TenantId_HospitalId_Purchase~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PurchaseOrderId },
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_goods_receipts_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_lines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OrderedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    AcceptedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RejectedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    LineSubtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LineTaxAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LineTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_order_lines", x => x.Id);
                    table.UniqueConstraint("AK_purchase_order_lines_TenantId_HospitalId_Id", x => new { x.TenantId, x.HospitalId, x.Id });
                    table.CheckConstraint("CK_purchase_order_lines_prices", "\"UnitPrice\" > 0 AND \"TaxPercent\" >= 0 AND \"TaxPercent\" <= 100 AND \"LineSubtotal\" >= 0 AND \"LineTaxAmount\" >= 0 AND \"LineTotal\" >= 0");
                    table.CheckConstraint("CK_purchase_order_lines_quantities", "\"OrderedQuantity\" > 0 AND \"ReceivedQuantity\" >= 0 AND \"AcceptedQuantity\" >= 0 AND \"RejectedQuantity\" >= 0 AND \"ReceivedQuantity\" <= \"OrderedQuantity\" AND \"AcceptedQuantity\" + \"RejectedQuantity\" = \"ReceivedQuantity\"");
                    table.ForeignKey(
                        name: "FK_purchase_order_lines_purchase_orders_TenantId_PurchaseOrder~",
                        columns: x => new { x.TenantId, x.PurchaseOrderId },
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_purchase_order_lines_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goods_receipt_lines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HospitalId = table.Column<Guid>(type: "uuid", nullable: false),
                    GoodsReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseOrderLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    AcceptedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RejectedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RejectionReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    BatchNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SerialNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_goods_receipt_lines", x => x.Id);
                    table.CheckConstraint("CK_goods_receipt_lines_quantities", "\"ReceivedQuantity\" > 0 AND \"AcceptedQuantity\" >= 0 AND \"RejectedQuantity\" >= 0 AND \"ReceivedQuantity\" = \"AcceptedQuantity\" + \"RejectedQuantity\" AND \"UnitPrice\" >= 0");
                    table.CheckConstraint("CK_goods_receipt_lines_rejection_reason", "(\"RejectedQuantity\" = 0 AND \"RejectionReason\" IS NULL) OR (\"RejectedQuantity\" > 0 AND length(trim(\"RejectionReason\")) BETWEEN 1 AND 300)");
                    table.ForeignKey(
                        name: "FK_goods_receipt_lines_goods_receipts_TenantId_GoodsReceiptId",
                        columns: x => new { x.TenantId, x.GoodsReceiptId },
                        principalTable: "goods_receipts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_goods_receipt_lines_purchase_order_lines_TenantId_HospitalI~",
                        columns: x => new { x.TenantId, x.HospitalId, x.PurchaseOrderLineId },
                        principalTable: "purchase_order_lines",
                        principalColumns: new[] { "TenantId", "HospitalId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_goods_receipt_lines_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_procurement_requisitions_status",
                table: "procurement_requisitions",
                sql: "\"Status\" IN ('Draft', 'Submitted', 'PendingApproval', 'Approved', 'Rejected', 'Cancelled')");

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_lines_TenantId_GoodsReceiptId_SortOrder",
                table: "goods_receipt_lines",
                columns: new[] { "TenantId", "GoodsReceiptId", "SortOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_lines_TenantId_HospitalId_PurchaseOrderLineId",
                table: "goods_receipt_lines",
                columns: new[] { "TenantId", "HospitalId", "PurchaseOrderLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_idempotency_key",
                table: "goods_receipts",
                columns: new[] { "TenantId", "HospitalId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_TenantId_HospitalId_GrnNumber",
                table: "goods_receipts",
                columns: new[] { "TenantId", "HospitalId", "GrnNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_TenantId_HospitalId_PurchaseOrderId_Received~",
                table: "goods_receipts",
                columns: new[] { "TenantId", "HospitalId", "PurchaseOrderId", "ReceivedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_TenantId_HospitalId_TargetDepartmentId",
                table: "goods_receipts",
                columns: new[] { "TenantId", "HospitalId", "TargetDepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_TenantId_HospitalId_VendorId",
                table: "goods_receipts",
                columns: new[] { "TenantId", "HospitalId", "VendorId" });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_lots_TenantId_HospitalId_DepartmentId",
                table: "inventory_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_lots_TenantId_HospitalId_ExpiryDate",
                table: "inventory_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "ExpiryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_lots_TenantId_HospitalId_LotFingerprint",
                table: "inventory_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "LotFingerprint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_lots_TenantId_HospitalId_StoreCode_ItemCode",
                table: "inventory_stock_lots",
                columns: new[] { "TenantId", "HospitalId", "StoreCode", "ItemCode" });

            migrationBuilder.CreateIndex(
                name: "IX_procurement_quotation_lines_TenantId_HospitalId_Requisition~",
                table: "procurement_quotation_lines",
                columns: new[] { "TenantId", "HospitalId", "RequisitionLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_procurement_quotation_lines_TenantId_ProcurementQuotationId~",
                table: "procurement_quotation_lines",
                columns: new[] { "TenantId", "ProcurementQuotationId", "SortOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_procurement_quotations_selected_winner",
                table: "procurement_quotations",
                columns: new[] { "TenantId", "HospitalId", "RequisitionId" },
                unique: true,
                filter: "\"IsSelected\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_procurement_quotations_TenantId_HospitalId_QuotationNumber",
                table: "procurement_quotations",
                columns: new[] { "TenantId", "HospitalId", "QuotationNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_procurement_quotations_TenantId_HospitalId_RequisitionId_Cr~",
                table: "procurement_quotations",
                columns: new[] { "TenantId", "HospitalId", "RequisitionId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_procurement_quotations_TenantId_HospitalId_VendorId",
                table: "procurement_quotations",
                columns: new[] { "TenantId", "HospitalId", "VendorId" });

            migrationBuilder.CreateIndex(
                name: "IX_procurement_workflow_audits_TenantId_HospitalId_EntityType_~",
                table: "procurement_workflow_audits",
                columns: new[] { "TenantId", "HospitalId", "EntityType", "EntityId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_lines_TenantId_PurchaseOrderId_SortOrder",
                table: "purchase_order_lines",
                columns: new[] { "TenantId", "PurchaseOrderId", "SortOrder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId_HospitalId_PurchaseOrderNumber",
                table: "purchase_orders",
                columns: new[] { "TenantId", "HospitalId", "PurchaseOrderNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId_HospitalId_QuotationId",
                table: "purchase_orders",
                columns: new[] { "TenantId", "HospitalId", "QuotationId" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId_HospitalId_RequisitionId",
                table: "purchase_orders",
                columns: new[] { "TenantId", "HospitalId", "RequisitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId_HospitalId_Status_CreatedAtUtc",
                table: "purchase_orders",
                columns: new[] { "TenantId", "HospitalId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId_HospitalId_VendorId",
                table: "purchase_orders",
                columns: new[] { "TenantId", "HospitalId", "VendorId" });

            migrationBuilder.CreateIndex(
                name: "IX_store_stock_movements_idempotency_key",
                table: "store_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "MovementType", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_store_stock_movements_TenantId_HospitalId_DepartmentId",
                table: "store_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_store_stock_movements_TenantId_HospitalId_ItemCode_Occurred~",
                table: "store_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "ItemCode", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_store_stock_movements_TenantId_HospitalId_OccurredAtUtc_Id",
                table: "store_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_store_stock_movements_TenantId_HospitalId_StockLotId_Occurr~",
                table: "store_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "StockLotId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_store_stock_movements_TenantId_HospitalId_VendorId",
                table: "store_stock_movements",
                columns: new[] { "TenantId", "HospitalId", "VendorId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "goods_receipt_lines");

            migrationBuilder.DropTable(
                name: "procurement_quotation_lines");

            migrationBuilder.DropTable(
                name: "procurement_workflow_audits");

            migrationBuilder.DropTable(
                name: "store_stock_movements");

            migrationBuilder.DropTable(
                name: "goods_receipts");

            migrationBuilder.DropTable(
                name: "purchase_order_lines");

            migrationBuilder.DropTable(
                name: "inventory_stock_lots");

            migrationBuilder.DropTable(
                name: "purchase_orders");

            migrationBuilder.DropTable(
                name: "procurement_quotations");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_procurement_requisitions_TenantId_HospitalId_Id",
                table: "procurement_requisitions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_procurement_requisitions_status",
                table: "procurement_requisitions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_procurement_requisition_lines_TenantId_HospitalId_Id",
                table: "procurement_requisition_lines");

            migrationBuilder.DropColumn(
                name: "CreatedByIssuer",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "CreatedBySubject",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "DecidedAtUtc",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "DecidedByIssuer",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "DecidedBySubject",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "DecisionNotes",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "SubmittedAtUtc",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "SubmittedByIssuer",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "SubmittedBySubject",
                table: "procurement_requisitions");

            migrationBuilder.DropColumn(
                name: "ItemCode",
                table: "procurement_requisition_lines");

            migrationBuilder.AddCheckConstraint(
                name: "CK_procurement_requisitions_status",
                table: "procurement_requisitions",
                sql: "\"Status\" IN ('Draft', 'Submitted', 'Cancelled')");
        }
    }
}
