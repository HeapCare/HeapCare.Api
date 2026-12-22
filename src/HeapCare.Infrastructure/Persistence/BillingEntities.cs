using HeapCare.Application.Billing;

namespace HeapCare.Infrastructure.Persistence;

public sealed class BillingServiceItem : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string ServiceType { get; set; } = BillingServiceTypes.General;
    public decimal UnitPrice { get; set; }
    public decimal DefaultTaxRatePercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class BillingInvoice : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid? QueueEntryId { get; set; }
    public Guid? SourceQueueEntryId { get; set; }
    public Guid? AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public string BillingChannel { get; set; } = BillingChannels.Opd;
    public bool IsSupplemental { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateTimeOffset IssuedAtUtc { get; set; }
    public string Status { get; set; } = InvoiceStatuses.Issued;
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal ProvisionalTaxTotal { get; set; }
    public decimal NetTotal { get; set; }
    public int PaymentSequence { get; set; }
    public int RefundSequence { get; set; }
    public bool IsNonStatutoryEstimate { get; set; } = true;
    public string? SponsorName { get; set; }
    public string TpaHandoffStatus { get; set; } = BillingTpaHandoffStatuses.NotApplicable;
    public string? TpaReference { get; set; }
    public DateTimeOffset? TpaUpdatedAtUtc { get; set; }
}

public sealed class BillingInvoiceLine : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid ServiceItemId { get; set; }
    public Guid? SourceChargeId { get; set; }
    public string ServiceCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal ProvisionalTaxRatePercent { get; set; }
    public decimal ProvisionalTaxAmount { get; set; }
    public decimal NetLineTotal { get; set; }
}

public sealed class BillingPaymentBatch : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string MasterReceiptNumber { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public string Method { get; set; } = string.Empty;
    public string? Reference { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTimeOffset PaidAtUtc { get; set; }
    public string ActorIssuer { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
}

public sealed class BillingPayment : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid? PaymentBatchId { get; set; }
    public Guid? PatientDepositTransactionId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Method { get; set; } = string.Empty;
    public string? Reference { get; set; }
    public DateTimeOffset PaidAtUtc { get; set; }
}

public sealed class PatientBillingCharge : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid PatientId { get; set; }
    public string EncounterType { get; set; } = BillingChannels.Opd;
    public Guid? QueueEntryId { get; set; }
    public Guid? AdmissionId { get; set; }
    public string ChargeCategory { get; set; } = BillingChargeCategories.Consultation;
    public Guid ServiceItemId { get; set; }
    public string ServiceCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal ProvisionalTaxRatePercent { get; set; }
    public decimal ProvisionalTaxAmount { get; set; }
    public decimal NetAmount { get; set; }
    public string? SourceReference { get; set; }
    public string? IdempotencyKey { get; set; }
    public string Status { get; set; } = BillingChargeStatuses.Pending;
    public Guid? PostedInvoiceId { get; set; }
    public Guid? PostedInvoiceLineId { get; set; }
    public string CapturedByIssuer { get; set; } = string.Empty;
    public string CapturedBySubject { get; set; } = string.Empty;
    public DateTimeOffset CapturedAtUtc { get; set; }
    public string? VoidedByIssuer { get; set; }
    public string? VoidedBySubject { get; set; }
    public DateTimeOffset? VoidedAtUtc { get; set; }
    public string? VoidReason { get; set; }
}

public sealed class PatientAdvanceDeposit : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public decimal CurrentBalance { get; set; }
    public decimal TotalCollected { get; set; }
    public decimal TotalApplied { get; set; }
    public decimal TotalRefunded { get; set; }
    public int TransactionSequence { get; set; }
}

public sealed class PatientDepositTransaction : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepositId { get; set; }
    public Guid PatientId { get; set; }
    public string TransactionType { get; set; } = DepositTransactionTypes.Collect;
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string? PaymentMethod { get; set; }
    public string? Reference { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public Guid? InvoiceId { get; set; }
    public Guid? AdmissionId { get; set; }
    public string? IdempotencyKey { get; set; }
    public string ActorIssuer { get; set; } = string.Empty;
    public string ActorSubject { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
    public string? Notes { get; set; }
}

public sealed class BillingRefundRequest : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid PatientId { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public string DocumentType { get; set; } = RefundDocumentTypes.Refund;
    public decimal Amount { get; set; }
    public string? RefundMethod { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = RefundRequestStatuses.Requested;
    public string? CreditNoteNumber { get; set; }
    public string? SettlementReference { get; set; }
    public string? SettlementIdempotencyKey { get; set; }
    public Guid? AdvanceDepositTransactionId { get; set; }
    public string RequestedByIssuer { get; set; } = string.Empty;
    public string RequestedBySubject { get; set; } = string.Empty;
    public DateTimeOffset RequestedAtUtc { get; set; }
    public string? ReviewedByIssuer { get; set; }
    public string? ReviewedBySubject { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string? ReviewNotes { get; set; }
    public string? SettledByIssuer { get; set; }
    public string? SettledBySubject { get; set; }
    public DateTimeOffset? SettledAtUtc { get; set; }
}

public sealed class BillingReconciliationBatch : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string BatchNumber { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public string TimeZoneId { get; set; } = "Asia/Kolkata";
    public string ShiftLabel { get; set; } = string.Empty;
    public DateTimeOffset WindowStartUtc { get; set; }
    public DateTimeOffset WindowEndUtc { get; set; }
    public decimal ExpectedCash { get; set; }
    public decimal ExpectedUpi { get; set; }
    public decimal ExpectedCard { get; set; }
    public decimal ExpectedBankTransfer { get; set; }
    public decimal ExpectedRefundsOut { get; set; }
    public decimal ExpectedNetTotal { get; set; }
    public decimal CountedCash { get; set; }
    public decimal CountedUpi { get; set; }
    public decimal CountedCard { get; set; }
    public decimal CountedBankTransfer { get; set; }
    public decimal CountedNetTotal { get; set; }
    public decimal VarianceAmount { get; set; }
    public string? VarianceNotes { get; set; }
    public string Status { get; set; } = ReconciliationStatuses.Open;
    public string OpenedByIssuer { get; set; } = string.Empty;
    public string OpenedBySubject { get; set; } = string.Empty;
    public DateTimeOffset OpenedAtUtc { get; set; }
    public string? SubmittedByIssuer { get; set; }
    public string? SubmittedBySubject { get; set; }
    public DateTimeOffset? SubmittedAtUtc { get; set; }
    public string? ReviewedByIssuer { get; set; }
    public string? ReviewedBySubject { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string? ReviewNotes { get; set; }
    public DateTimeOffset? ClosedAtUtc { get; set; }
}
