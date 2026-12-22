using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class BillingServiceItemConfiguration : IEntityTypeConfiguration<BillingServiceItem>
{
    public void Configure(EntityTypeBuilder<BillingServiceItem> builder)
    {
        builder.ToTable("billing_service_items", table =>
        {
            table.HasCheckConstraint("CK_billing_service_items_price", "\"UnitPrice\" >= 0");
            table.HasCheckConstraint("CK_billing_service_items_tax_rate", "\"DefaultTaxRatePercent\" >= 0 AND \"DefaultTaxRatePercent\" <= 100");
            table.HasCheckConstraint("CK_billing_service_items_service_type",
                "\"ServiceType\" IN ('General', 'Consultation', 'Procedure', 'Diagnostic', 'Bed', 'Nursing', 'PharmacySummary')");
            table.HasCheckConstraint("CK_billing_service_items_code", "length(trim(\"Code\")) BETWEEN 1 AND 40");
            table.HasCheckConstraint("CK_billing_service_items_name", "length(trim(\"Name\")) BETWEEN 1 AND 160");
        });
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ServiceType).HasMaxLength(24).HasDefaultValue("General").IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.DefaultTaxRatePercent).HasPrecision(5, 2).HasDefaultValue(0m);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Code }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.IsActive, x.Category });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DepartmentId });
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BillingInvoiceConfiguration : IEntityTypeConfiguration<BillingInvoice>
{
    public void Configure(EntityTypeBuilder<BillingInvoice> builder)
    {
        builder.ToTable("billing_invoices", table =>
        {
            table.HasCheckConstraint("CK_billing_invoices_subtotal", "\"Subtotal\" >= 0");
            table.HasCheckConstraint("CK_billing_invoices_discount_total", "\"DiscountTotal\" >= 0 AND \"DiscountTotal\" <= \"Subtotal\"");
            table.HasCheckConstraint("CK_billing_invoices_provisional_tax_total", "\"ProvisionalTaxTotal\" >= 0");
            table.HasCheckConstraint("CK_billing_invoices_net_total", "\"NetTotal\" >= 0");
            table.HasCheckConstraint("CK_billing_invoices_status",
                "\"Status\" IN ('Issued', 'PartiallyPaid', 'Paid', 'PartiallyRefunded', 'Refunded')");
            table.HasCheckConstraint("CK_billing_invoices_channel", "\"BillingChannel\" IN ('OPD', 'IPD')");
            table.HasCheckConstraint("CK_billing_invoices_tpa_status",
                "\"TpaHandoffStatus\" IN ('NotApplicable', 'PendingPreAuth', 'ReadyForTpa', 'HandedOff')");
            table.HasCheckConstraint("CK_billing_invoices_payment_sequence", "\"PaymentSequence\" >= 0");
            table.HasCheckConstraint("CK_billing_invoices_refund_sequence", "\"RefundSequence\" >= 0");
            table.HasCheckConstraint("CK_billing_invoices_encounter_source",
                "(\"BillingChannel\" = 'OPD' AND (\"QueueEntryId\" IS NOT NULL OR \"SourceQueueEntryId\" IS NOT NULL) AND \"AdmissionId\" IS NULL) OR (\"BillingChannel\" = 'IPD' AND \"AdmissionId\" IS NOT NULL AND \"QueueEntryId\" IS NULL)");
        });
        builder.Property(x => x.InvoiceNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.BillingChannel).HasMaxLength(12).HasDefaultValue("OPD").IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Subtotal).HasPrecision(18, 2);
        builder.Property(x => x.DiscountTotal).HasPrecision(18, 2).HasDefaultValue(0m);
        builder.Property(x => x.ProvisionalTaxTotal).HasPrecision(18, 2).HasDefaultValue(0m);
        builder.Property(x => x.NetTotal).HasPrecision(18, 2).HasDefaultValue(0m);
        builder.Property(x => x.IsNonStatutoryEstimate).HasDefaultValue(true);
        builder.Property(x => x.SponsorName).HasMaxLength(120);
        builder.Property(x => x.TpaHandoffStatus).HasMaxLength(24).HasDefaultValue("NotApplicable").IsRequired();
        builder.Property(x => x.TpaReference).HasMaxLength(80);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.InvoiceNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.QueueEntryId })
            .IsUnique()
            .HasFilter("\"QueueEntryId\" IS NOT NULL AND \"IsSupplemental\" = FALSE");
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.SourceQueueEntryId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.IssuedAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DepartmentId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.TpaHandoffStatus });
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QueueEntry>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.QueueEntryId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QueueEntry>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.SourceQueueEntryId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId }).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BillingInvoiceLineConfiguration : IEntityTypeConfiguration<BillingInvoiceLine>
{
    public void Configure(EntityTypeBuilder<BillingInvoiceLine> builder)
    {
        builder.ToTable("billing_invoice_lines", table =>
        {
            table.HasCheckConstraint("CK_billing_invoice_lines_quantity", "\"Quantity\" BETWEEN 1 AND 1000");
            table.HasCheckConstraint("CK_billing_invoice_lines_price", "\"UnitPrice\" >= 0 AND \"LineTotal\" >= 0");
            table.HasCheckConstraint("CK_billing_invoice_lines_discount", "\"DiscountAmount\" >= 0 AND \"DiscountAmount\" <= \"LineTotal\"");
            table.HasCheckConstraint("CK_billing_invoice_lines_tax",
                "\"ProvisionalTaxRatePercent\" >= 0 AND \"ProvisionalTaxRatePercent\" <= 100 AND \"ProvisionalTaxAmount\" >= 0 AND \"NetLineTotal\" >= 0");
        });
        builder.Property(x => x.ServiceCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(160).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.LineTotal).HasPrecision(18, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2).HasDefaultValue(0m);
        builder.Property(x => x.ProvisionalTaxRatePercent).HasPrecision(5, 2).HasDefaultValue(0m);
        builder.Property(x => x.ProvisionalTaxAmount).HasPrecision(18, 2).HasDefaultValue(0m);
        builder.Property(x => x.NetLineTotal).HasPrecision(18, 2).HasDefaultValue(0m);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.InvoiceId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.InvoiceId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DepartmentId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ServiceItemId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.SourceChargeId })
            .IsUnique().HasFilter("\"SourceChargeId\" IS NOT NULL");
        builder.HasOne<BillingInvoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingServiceItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.ServiceItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BillingPaymentBatchConfiguration : IEntityTypeConfiguration<BillingPaymentBatch>
{
    public void Configure(EntityTypeBuilder<BillingPaymentBatch> builder)
    {
        builder.ToTable("billing_payment_batches", table =>
        {
            table.HasCheckConstraint("CK_billing_payment_batches_amount", "\"TotalAmount\" > 0");
            table.HasCheckConstraint("CK_billing_payment_batches_method", "\"Method\" IN ('Cash', 'UPI', 'Card', 'BankTransfer')");
        });
        builder.Property(x => x.MasterReceiptNumber).HasMaxLength(48).IsRequired();
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.Method).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Reference).HasMaxLength(80);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(80);
        builder.Property(x => x.ActorIssuer).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ActorSubject).HasMaxLength(200).IsRequired();
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.MasterReceiptNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.IdempotencyKey })
            .IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.PaidAtUtc });
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId }).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BillingPaymentConfiguration : IEntityTypeConfiguration<BillingPayment>
{
    public void Configure(EntityTypeBuilder<BillingPayment> builder)
    {
        builder.ToTable("billing_payments", table =>
        {
            table.HasCheckConstraint("CK_billing_payments_amount", "\"Amount\" > 0");
            table.HasCheckConstraint("CK_billing_payments_method", "\"Method\" IN ('Cash', 'UPI', 'Card', 'BankTransfer', 'AdvanceAdjustment')");
        });
        builder.Property(x => x.ReceiptNumber).HasMaxLength(48).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Method).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Reference).HasMaxLength(80);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ReceiptNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.InvoiceId, x.PaidAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.InvoiceId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PaidAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PaymentBatchId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientDepositTransactionId });
        builder.HasOne<BillingInvoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingPaymentBatch>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PaymentBatchId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PatientDepositTransaction>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientDepositTransactionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PatientBillingChargeConfiguration : IEntityTypeConfiguration<PatientBillingCharge>
{
    public void Configure(EntityTypeBuilder<PatientBillingCharge> builder)
    {
        builder.ToTable("billing_patient_charges", table =>
        {
            table.HasCheckConstraint("CK_billing_patient_charges_encounter_type", "\"EncounterType\" IN ('OPD', 'IPD')");
            table.HasCheckConstraint("CK_billing_patient_charges_encounter_link",
                "(\"EncounterType\" = 'OPD' AND \"QueueEntryId\" IS NOT NULL AND \"AdmissionId\" IS NULL) OR (\"EncounterType\" = 'IPD' AND \"AdmissionId\" IS NOT NULL AND \"QueueEntryId\" IS NULL)");
            table.HasCheckConstraint("CK_billing_patient_charges_category",
                "\"ChargeCategory\" IN ('Consultation', 'Procedure', 'Diagnostic', 'Bed', 'Nursing', 'PharmacySummary', 'Other')");
            table.HasCheckConstraint("CK_billing_patient_charges_status", "\"Status\" IN ('Pending', 'Posted', 'Voided')");
            table.HasCheckConstraint("CK_billing_patient_charges_posted_link",
                "(\"Status\" = 'Posted' AND \"PostedInvoiceId\" IS NOT NULL AND \"PostedInvoiceLineId\" IS NOT NULL) OR (\"Status\" IN ('Pending', 'Voided') AND \"PostedInvoiceId\" IS NULL AND \"PostedInvoiceLineId\" IS NULL)");
            table.HasCheckConstraint("CK_billing_patient_charges_quantity", "\"Quantity\" BETWEEN 1 AND 1000");
            table.HasCheckConstraint("CK_billing_patient_charges_amounts",
                "\"UnitPrice\" >= 0 AND \"GrossAmount\" >= 0 AND \"DiscountAmount\" >= 0 AND \"DiscountAmount\" <= \"GrossAmount\" AND \"ProvisionalTaxRatePercent\" >= 0 AND \"ProvisionalTaxRatePercent\" <= 100 AND \"ProvisionalTaxAmount\" >= 0 AND \"NetAmount\" >= 0");
        });
        builder.Property(x => x.EncounterType).HasMaxLength(12).IsRequired();
        builder.Property(x => x.ChargeCategory).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ServiceCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(160).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.GrossAmount).HasPrecision(18, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.ProvisionalTaxRatePercent).HasPrecision(5, 2);
        builder.Property(x => x.ProvisionalTaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.NetAmount).HasPrecision(18, 2);
        builder.Property(x => x.SourceReference).HasMaxLength(80);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(80);
        builder.Property(x => x.Status).HasMaxLength(16).IsRequired();
        builder.Property(x => x.CapturedByIssuer).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CapturedBySubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.VoidedByIssuer).HasMaxLength(200);
        builder.Property(x => x.VoidedBySubject).HasMaxLength(200);
        builder.Property(x => x.VoidReason).HasMaxLength(240);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DepartmentId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.QueueEntryId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.IdempotencyKey })
            .IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PostedInvoiceLineId })
            .IsUnique().HasFilter("\"PostedInvoiceLineId\" IS NOT NULL");
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingServiceItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.ServiceItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QueueEntry>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.QueueEntryId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingInvoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PostedInvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingInvoiceLine>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PostedInvoiceLineId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PatientAdvanceDepositConfiguration : IEntityTypeConfiguration<PatientAdvanceDeposit>
{
    public void Configure(EntityTypeBuilder<PatientAdvanceDeposit> builder)
    {
        builder.ToTable("billing_patient_deposits", table =>
        {
            table.HasCheckConstraint("CK_billing_patient_deposits_balances",
                "\"CurrentBalance\" >= 0 AND \"TotalCollected\" >= 0 AND \"TotalApplied\" >= 0 AND \"TotalRefunded\" >= 0 AND \"TransactionSequence\" >= 0");
        });
        builder.Property(x => x.CurrentBalance).HasPrecision(18, 2);
        builder.Property(x => x.TotalCollected).HasPrecision(18, 2);
        builder.Property(x => x.TotalApplied).HasPrecision(18, 2);
        builder.Property(x => x.TotalRefunded).HasPrecision(18, 2);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId }).IsUnique();
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId }).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PatientDepositTransactionConfiguration : IEntityTypeConfiguration<PatientDepositTransaction>
{
    public void Configure(EntityTypeBuilder<PatientDepositTransaction> builder)
    {
        builder.ToTable("billing_patient_deposit_transactions", table =>
        {
            table.HasCheckConstraint("CK_billing_deposit_tx_type", "\"TransactionType\" IN ('Collect', 'Allocate', 'Refund')");
            table.HasCheckConstraint("CK_billing_deposit_tx_amounts", "\"Amount\" > 0 AND \"BalanceAfter\" >= 0");
            table.HasCheckConstraint("CK_billing_deposit_tx_method",
                "\"PaymentMethod\" IS NULL OR \"PaymentMethod\" IN ('Cash', 'UPI', 'Card', 'BankTransfer', 'AdvanceAdjustment')");
        });
        builder.Property(x => x.TransactionType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.BalanceAfter).HasPrecision(18, 2);
        builder.Property(x => x.PaymentMethod).HasMaxLength(20);
        builder.Property(x => x.Reference).HasMaxLength(80);
        builder.Property(x => x.ReceiptNumber).HasMaxLength(48).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(80);
        builder.Property(x => x.ActorIssuer).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ActorSubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(240);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ReceiptNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DepositId, x.OccurredAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.OccurredAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.TransactionType, x.IdempotencyKey })
            .IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PatientAdvanceDeposit>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepositId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingInvoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BillingRefundRequestConfiguration : IEntityTypeConfiguration<BillingRefundRequest>
{
    public void Configure(EntityTypeBuilder<BillingRefundRequest> builder)
    {
        builder.ToTable("billing_refund_requests", table =>
        {
            table.HasCheckConstraint("CK_billing_refund_requests_type", "\"DocumentType\" IN ('Refund', 'CreditNote')");
            table.HasCheckConstraint("CK_billing_refund_requests_status", "\"Status\" IN ('Requested', 'Approved', 'Rejected', 'Settled')");
            table.HasCheckConstraint("CK_billing_refund_requests_amount", "\"Amount\" > 0");
            table.HasCheckConstraint("CK_billing_refund_requests_method",
                "\"RefundMethod\" IS NULL OR \"RefundMethod\" IN ('Cash', 'UPI', 'Card', 'BankTransfer', 'AdvanceWallet')");
            table.HasCheckConstraint("CK_billing_refund_requests_reviewer_separation",
                "\"ReviewedByIssuer\" IS NULL OR NOT (\"ReviewedByIssuer\" = \"RequestedByIssuer\" AND \"ReviewedBySubject\" = \"RequestedBySubject\")");
            table.HasCheckConstraint("CK_billing_refund_requests_settler_separation",
                "\"SettledByIssuer\" IS NULL OR NOT (\"SettledByIssuer\" = \"RequestedByIssuer\" AND \"SettledBySubject\" = \"RequestedBySubject\")");
        });
        builder.Property(x => x.RequestNumber).HasMaxLength(48).IsRequired();
        builder.Property(x => x.DocumentType).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.RefundMethod).HasMaxLength(20);
        builder.Property(x => x.Reason).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreditNoteNumber).HasMaxLength(48);
        builder.Property(x => x.SettlementReference).HasMaxLength(80);
        builder.Property(x => x.SettlementIdempotencyKey).HasMaxLength(80);
        builder.Property(x => x.RequestedByIssuer).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RequestedBySubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ReviewedByIssuer).HasMaxLength(200);
        builder.Property(x => x.ReviewedBySubject).HasMaxLength(200);
        builder.Property(x => x.ReviewNotes).HasMaxLength(300);
        builder.Property(x => x.SettledByIssuer).HasMaxLength(200);
        builder.Property(x => x.SettledBySubject).HasMaxLength(200);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.RequestNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.CreditNoteNumber })
            .IsUnique().HasFilter("\"CreditNoteNumber\" IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.SettlementIdempotencyKey })
            .IsUnique().HasFilter("\"SettlementIdempotencyKey\" IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.InvoiceId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DepartmentId, x.Status });
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BillingInvoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PatientDepositTransaction>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdvanceDepositTransactionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BillingReconciliationBatchConfiguration : IEntityTypeConfiguration<BillingReconciliationBatch>
{
    public void Configure(EntityTypeBuilder<BillingReconciliationBatch> builder)
    {
        builder.ToTable("billing_reconciliation_batches", table =>
        {
            table.HasCheckConstraint("CK_billing_reconciliation_status", "\"Status\" IN ('Open', 'Submitted', 'Approved', 'Closed')");
            table.HasCheckConstraint("CK_billing_reconciliation_window", "\"WindowEndUtc\" > \"WindowStartUtc\"");
            table.HasCheckConstraint("CK_billing_reconciliation_expected",
                "\"ExpectedCash\" >= 0 AND \"ExpectedUpi\" >= 0 AND \"ExpectedCard\" >= 0 AND \"ExpectedBankTransfer\" >= 0 AND \"ExpectedRefundsOut\" >= 0");
            table.HasCheckConstraint("CK_billing_reconciliation_counted",
                "\"CountedCash\" >= 0 AND \"CountedUpi\" >= 0 AND \"CountedCard\" >= 0 AND \"CountedBankTransfer\" >= 0");
            table.HasCheckConstraint("CK_billing_reconciliation_reviewer_separation",
                "\"Status\" NOT IN ('Approved', 'Closed') OR (\"ReviewedByIssuer\" IS NOT NULL AND \"SubmittedByIssuer\" IS NOT NULL AND NOT (\"ReviewedByIssuer\" = \"SubmittedByIssuer\" AND \"ReviewedBySubject\" = \"SubmittedBySubject\"))");
        });
        builder.Property(x => x.BatchNumber).HasMaxLength(48).IsRequired();
        builder.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ShiftLabel).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ExpectedCash).HasPrecision(18, 2);
        builder.Property(x => x.ExpectedUpi).HasPrecision(18, 2);
        builder.Property(x => x.ExpectedCard).HasPrecision(18, 2);
        builder.Property(x => x.ExpectedBankTransfer).HasPrecision(18, 2);
        builder.Property(x => x.ExpectedRefundsOut).HasPrecision(18, 2);
        builder.Property(x => x.ExpectedNetTotal).HasPrecision(18, 2);
        builder.Property(x => x.CountedCash).HasPrecision(18, 2);
        builder.Property(x => x.CountedUpi).HasPrecision(18, 2);
        builder.Property(x => x.CountedCard).HasPrecision(18, 2);
        builder.Property(x => x.CountedBankTransfer).HasPrecision(18, 2);
        builder.Property(x => x.CountedNetTotal).HasPrecision(18, 2);
        builder.Property(x => x.VarianceAmount).HasPrecision(18, 2);
        builder.Property(x => x.VarianceNotes).HasMaxLength(500);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.OpenedByIssuer).HasMaxLength(200).IsRequired();
        builder.Property(x => x.OpenedBySubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SubmittedByIssuer).HasMaxLength(200);
        builder.Property(x => x.SubmittedBySubject).HasMaxLength(200);
        builder.Property(x => x.ReviewedByIssuer).HasMaxLength(200);
        builder.Property(x => x.ReviewedBySubject).HasMaxLength(200);
        builder.Property(x => x.ReviewNotes).HasMaxLength(500);
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.BatchNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.BusinessDate, x.Status });
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}
