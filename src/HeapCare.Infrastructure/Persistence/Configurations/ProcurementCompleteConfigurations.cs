using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

internal sealed class ProcurementQuotationConfiguration : IEntityTypeConfiguration<ProcurementQuotation>
{
    public void Configure(EntityTypeBuilder<ProcurementQuotation> builder)
    {
        builder.ToTable("procurement_quotations", table =>
        {
            table.HasCheckConstraint(
                "CK_procurement_quotations_lead_days",
                "\"DeliveryLeadDays\" >= 0 AND \"DeliveryLeadDays\" <= 3650");
            table.HasCheckConstraint(
                "CK_procurement_quotations_amounts",
                "\"SubtotalAmount\" >= 0 AND \"TaxAmount\" >= 0 AND \"TotalAmount\" >= 0");
            table.HasCheckConstraint(
                "CK_procurement_quotations_currency",
                "\"CurrencyCode\" = 'INR'");
            table.HasCheckConstraint(
                "CK_procurement_quotations_selection",
                """
                ("IsSelected" = FALSE
                    AND "SelectionJustification" IS NULL
                    AND "SelectedAtUtc" IS NULL
                    AND "SelectedByIssuer" IS NULL
                    AND "SelectedBySubject" IS NULL)
                OR ("IsSelected" = TRUE
                    AND length(trim("SelectionJustification")) BETWEEN 1 AND 500
                    AND "SelectedAtUtc" IS NOT NULL
                    AND "SelectedByIssuer" IS NOT NULL
                    AND "SelectedBySubject" IS NOT NULL)
                """);
        });

        builder.Property(x => x.QuotationNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.VendorQuoteReference).HasMaxLength(80);
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(x => x.SubtotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.SelectionJustification).HasMaxLength(500);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.RecordedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.RecordedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.SelectedByIssuer).HasMaxLength(255);
        builder.Property(x => x.SelectedBySubject).HasMaxLength(255);

        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.QuotationNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.RequisitionId, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.RequisitionId })
            .IsUnique()
            .HasFilter("\"IsSelected\" = TRUE")
            .HasDatabaseName("IX_procurement_quotations_selected_winner");

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Requisition).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.RequisitionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Vendor).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.VendorId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Lines).WithOne(x => x.ProcurementQuotation)
            .HasForeignKey(x => new { x.TenantId, x.ProcurementQuotationId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProcurementQuotationLineConfiguration : IEntityTypeConfiguration<ProcurementQuotationLine>
{
    public void Configure(EntityTypeBuilder<ProcurementQuotationLine> builder)
    {
        builder.ToTable("procurement_quotation_lines", table => table.HasCheckConstraint(
            "CK_procurement_quotation_lines_values",
            "\"Quantity\" > 0 AND \"UnitRate\" > 0 AND \"TaxPercent\" >= 0 AND \"TaxPercent\" <= 100 AND \"LineSubtotal\" >= 0 AND \"LineTaxAmount\" >= 0 AND \"LineTotal\" >= 0"));

        builder.Property(x => x.ItemCode).HasMaxLength(64);
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(18, 3);
        builder.Property(x => x.Unit).HasMaxLength(40).IsRequired();
        builder.Property(x => x.UnitRate).HasPrecision(18, 2);
        builder.Property(x => x.TaxPercent).HasPrecision(5, 2);
        builder.Property(x => x.LineSubtotal).HasPrecision(18, 2);
        builder.Property(x => x.LineTaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.LineTotal).HasPrecision(18, 2);

        builder.HasIndex(x => new { x.TenantId, x.ProcurementQuotationId, x.SortOrder }).IsUnique();

        builder.HasOne<ProcurementRequisitionLine>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.RequisitionLineId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", table =>
        {
            table.HasCheckConstraint(
                "CK_purchase_orders_status",
                "\"Status\" IN ('Draft', 'PendingApproval', 'Approved', 'Rejected', 'PartiallyReceived', 'Received', 'Cancelled')");
            table.HasCheckConstraint(
                "CK_purchase_orders_amounts",
                "\"SubtotalAmount\" >= 0 AND \"TaxAmount\" >= 0 AND \"TotalAmount\" >= 0");
            table.HasCheckConstraint(
                "CK_purchase_orders_currency",
                "\"CurrencyCode\" = 'INR'");
        });

        builder.Property(x => x.PurchaseOrderNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(x => x.SubtotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.CreatedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.CreatedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.SubmittedByIssuer).HasMaxLength(255);
        builder.Property(x => x.SubmittedBySubject).HasMaxLength(255);
        builder.Property(x => x.DecidedByIssuer).HasMaxLength(255);
        builder.Property(x => x.DecidedBySubject).HasMaxLength(255);
        builder.Property(x => x.DecisionReason).HasMaxLength(500);
        builder.Property(x => x.CancelledByIssuer).HasMaxLength(255);
        builder.Property(x => x.CancelledBySubject).HasMaxLength(255);
        builder.Property(x => x.CancelReason).HasMaxLength(250);

        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PurchaseOrderNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.CreatedAtUtc });

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Vendor).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.VendorId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Requisition).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.RequisitionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Quotation).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.QuotationId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Lines).WithOne(x => x.PurchaseOrder)
            .HasForeignKey(x => new { x.TenantId, x.PurchaseOrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", table =>
        {
            table.HasCheckConstraint(
                "CK_purchase_order_lines_quantities",
                "\"OrderedQuantity\" > 0 AND \"ReceivedQuantity\" >= 0 AND \"AcceptedQuantity\" >= 0 AND \"RejectedQuantity\" >= 0 AND \"ReceivedQuantity\" <= \"OrderedQuantity\" AND \"AcceptedQuantity\" + \"RejectedQuantity\" = \"ReceivedQuantity\"");
            table.HasCheckConstraint(
                "CK_purchase_order_lines_prices",
                "\"UnitPrice\" > 0 AND \"TaxPercent\" >= 0 AND \"TaxPercent\" <= 100 AND \"LineSubtotal\" >= 0 AND \"LineTaxAmount\" >= 0 AND \"LineTotal\" >= 0");
        });

        builder.Property(x => x.ItemCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(40).IsRequired();
        builder.Property(x => x.OrderedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.ReceivedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.AcceptedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.RejectedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.TaxPercent).HasPrecision(5, 2);
        builder.Property(x => x.LineSubtotal).HasPrecision(18, 2);
        builder.Property(x => x.LineTaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.LineTotal).HasPrecision(18, 2);

        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.PurchaseOrderId, x.SortOrder }).IsUnique();
    }
}

internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("goods_receipts", table => table.HasCheckConstraint(
            "CK_goods_receipts_inspection_status",
            "\"InspectionStatus\" IN ('Passed', 'PartialAccept', 'Rejected')"));

        builder.Property(x => x.GrnNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.TargetStoreCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SupplierInvoiceOrChallanNumber).HasMaxLength(80).IsRequired();
        builder.Property(x => x.InspectionStatus).HasMaxLength(24).IsRequired();
        builder.Property(x => x.InspectionNotes).HasMaxLength(500);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.ReceivedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ReceivedBySubject).HasMaxLength(255).IsRequired();

        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.GrnNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PurchaseOrderId, x.ReceivedAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL")
            .HasDatabaseName("IX_goods_receipts_idempotency_key");

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.PurchaseOrder).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PurchaseOrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Vendor).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.VendorId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.TargetDepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Lines).WithOne(x => x.GoodsReceipt)
            .HasForeignKey(x => new { x.TenantId, x.GoodsReceiptId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("goods_receipt_lines", table =>
        {
            table.HasCheckConstraint(
                "CK_goods_receipt_lines_quantities",
                "\"ReceivedQuantity\" > 0 AND \"AcceptedQuantity\" >= 0 AND \"RejectedQuantity\" >= 0 AND \"ReceivedQuantity\" = \"AcceptedQuantity\" + \"RejectedQuantity\" AND \"UnitPrice\" >= 0");
            table.HasCheckConstraint(
                "CK_goods_receipt_lines_rejection_reason",
                "(\"RejectedQuantity\" = 0 AND \"RejectionReason\" IS NULL) OR (\"RejectedQuantity\" > 0 AND length(trim(\"RejectionReason\")) BETWEEN 1 AND 300)");
        });

        builder.Property(x => x.ItemCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(40).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.ReceivedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.AcceptedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.RejectedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.RejectionReason).HasMaxLength(300);
        builder.Property(x => x.BatchNumber).HasMaxLength(64);
        builder.Property(x => x.SerialNumber).HasMaxLength(64);

        builder.HasIndex(x => new { x.TenantId, x.GoodsReceiptId, x.SortOrder }).IsUnique();

        builder.HasOne(x => x.PurchaseOrderLine).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PurchaseOrderLineId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InventoryStockLotConfiguration : IEntityTypeConfiguration<InventoryStockLot>
{
    public void Configure(EntityTypeBuilder<InventoryStockLot> builder)
    {
        builder.ToTable("inventory_stock_lots", table => table.HasCheckConstraint(
            "CK_inventory_stock_lots_non_negative",
            "\"QuantityOnHand\" >= 0 AND \"UnitCost\" >= 0 AND \"TotalCost\" >= 0"));

        builder.Property(x => x.LotFingerprint).HasMaxLength(64).IsRequired();
        builder.Property(x => x.StoreCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ItemCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(40).IsRequired();
        builder.Property(x => x.BatchNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SerialNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.QuantityOnHand).HasPrecision(18, 3);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.Property(x => x.TotalCost).HasPrecision(18, 2);

        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.LotFingerprint }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.StoreCode, x.ItemCode });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ExpiryDate });

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StoreStockMovementConfiguration : IEntityTypeConfiguration<StoreStockMovement>
{
    public void Configure(EntityTypeBuilder<StoreStockMovement> builder)
    {
        builder.ToTable("store_stock_movements", table =>
        {
            table.HasCheckConstraint(
                "CK_store_stock_movements_type",
                "\"MovementType\" IN ('GrnReceipt', 'TransferOut', 'TransferIn', 'StockAdjustment', 'VendorReturn', 'WastageWriteOff')");
            table.HasCheckConstraint(
                "CK_store_stock_movements_quantities",
                "\"QuantityDelta\" <> 0 AND \"BalanceAfter\" >= 0 AND \"UnitCost\" >= 0");
        });

        builder.Property(x => x.StoreCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ItemCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(40).IsRequired();
        builder.Property(x => x.BatchNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SerialNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.MovementType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.QuantityDelta).HasPrecision(18, 3);
        builder.Property(x => x.BalanceAfter).HasPrecision(18, 3);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.Property(x => x.TotalCostDelta).HasPrecision(18, 2);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.ReferenceType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.ActorIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ActorSubject).HasMaxLength(255).IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.OccurredAtUtc, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.StockLotId, x.OccurredAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ItemCode, x.OccurredAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.MovementType, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL")
            .HasDatabaseName("IX_store_stock_movements_idempotency_key");

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.StockLot).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.StockLotId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<HospitalVendor>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.VendorId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProcurementWorkflowAuditConfiguration : IEntityTypeConfiguration<ProcurementWorkflowAudit>
{
    public void Configure(EntityTypeBuilder<ProcurementWorkflowAudit> builder)
    {
        builder.ToTable("procurement_workflow_audits", table => table.HasCheckConstraint(
            "CK_procurement_workflow_audits_entity_type",
            "\"EntityType\" IN ('Requisition', 'Quotation', 'PurchaseOrder', 'GoodsReceipt')"));

        builder.Property(x => x.EntityType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(40).IsRequired();
        builder.Property(x => x.PreviousStatus).HasMaxLength(32);
        builder.Property(x => x.NewStatus).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.ActorIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ActorSubject).HasMaxLength(255).IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.EntityType, x.EntityId, x.OccurredAtUtc });

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
