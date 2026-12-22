namespace HeapCare.Application.Billing;

public static class BillingChargeCategories
{
    public const string Consultation = "Consultation";
    public const string Procedure = "Procedure";
    public const string Diagnostic = "Diagnostic";
    public const string Bed = "Bed";
    public const string Nursing = "Nursing";
    public const string PharmacySummary = "PharmacySummary";
    public const string Other = "Other";

    public static bool IsSupported(string value) =>
        value is Consultation or Procedure or Diagnostic or Bed or Nursing or PharmacySummary or Other;
}

public static class BillingChargeStatuses
{
    public const string Pending = "Pending";
    public const string Posted = "Posted";
    public const string Voided = "Voided";

    public static bool IsSupported(string value) =>
        value is Pending or Posted or Voided;
}

public static class DepositTransactionTypes
{
    public const string Collect = "Collect";
    public const string Allocate = "Allocate";
    public const string Refund = "Refund";

    public static bool IsSupported(string value) =>
        value is Collect or Allocate or Refund;
}

public static class RefundDocumentTypes
{
    public const string Refund = "Refund";
    public const string CreditNote = "CreditNote";

    public static bool IsSupported(string value) =>
        value is Refund or CreditNote;
}

public static class RefundMethods
{
    public const string Cash = "Cash";
    public const string Upi = "UPI";
    public const string Card = "Card";
    public const string BankTransfer = "BankTransfer";
    public const string AdvanceWallet = "AdvanceWallet";

    public static bool IsSupported(string value) =>
        value is Cash or Upi or Card or BankTransfer or AdvanceWallet;
}

public static class RefundRequestStatuses
{
    public const string Requested = "Requested";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Settled = "Settled";

    public static bool IsSupported(string value) =>
        value is Requested or Approved or Rejected or Settled;
}

public static class ReconciliationStatuses
{
    public const string Open = "Open";
    public const string Submitted = "Submitted";
    public const string Approved = "Approved";
    public const string Closed = "Closed";

    public static bool IsSupported(string value) =>
        value is Open or Submitted or Approved or Closed;
}

// Charge Capture & IPD Invoicing
public sealed record PatientBillingChargeCreateInput(
    Guid DepartmentId,
    Guid PatientId,
    string EncounterType,
    Guid? QueueEntryId,
    Guid? AdmissionId,
    string ChargeCategory,
    Guid ServiceItemId,
    int Quantity,
    decimal DiscountAmount = 0m,
    decimal? EstimatedTaxRatePercent = null,
    string? DescriptionOverride = null,
    string? SourceReference = null,
    string? IdempotencyKey = null);

public sealed record PatientBillingChargeVoidInput(string Reason);

public sealed record PostChargesToInvoiceInput(
    IReadOnlyList<Guid> ChargeIds,
    bool CreateSupplementalIfVisitInvoiceExists = false,
    string? SponsorName = null,
    string? TpaHandoffStatus = null,
    string? TpaReference = null);

public sealed record PatientBillingChargeDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    Guid PatientId,
    string EncounterType,
    Guid? QueueEntryId,
    Guid? AdmissionId,
    string ChargeCategory,
    Guid ServiceItemId,
    string ServiceCode,
    string Description,
    int Quantity,
    decimal UnitPrice,
    decimal GrossAmount,
    decimal DiscountAmount,
    decimal ProvisionalTaxRatePercent,
    decimal ProvisionalTaxAmount,
    decimal NetAmount,
    string? SourceReference,
    string Status,
    Guid? PostedInvoiceId,
    Guid? PostedInvoiceLineId,
    DateTimeOffset CapturedAtUtc,
    DateTimeOffset? VoidedAtUtc,
    string? VoidReason);

public sealed record PatientBillingChargePage(
    IReadOnlyList<PatientBillingChargeDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record IpdInvoiceCreateInput(
    Guid AdmissionId,
    Guid DepartmentId,
    IReadOnlyList<InvoiceLineInput> Lines,
    string? SponsorName = null,
    string? TpaHandoffStatus = null,
    string? TpaReference = null);

public sealed record InvoiceSummaryDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    Guid PatientId,
    Guid? QueueEntryId,
    Guid? AdmissionId,
    string BillingChannel,
    bool IsSupplemental,
    string InvoiceNumber,
    DateTimeOffset IssuedAtUtc,
    string Status,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal ProvisionalTaxTotal,
    decimal NetTotal,
    decimal AmountPaid,
    decimal RefundedAmount,
    decimal CreditedAmount,
    decimal BalanceDue,
    string? SponsorName,
    string TpaHandoffStatus,
    string? TpaReference);

public sealed record InvoiceSummaryPage(
    IReadOnlyList<InvoiceSummaryDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record InvoiceTpaHandoffUpdateInput(
    string TpaHandoffStatus,
    string? SponsorName,
    string? TpaReference);

// Patient Advance Deposits
public sealed record DepositCollectInput(
    decimal Amount,
    string Method,
    string? Reference,
    string? Notes,
    string? IdempotencyKey = null,
    Guid? AdmissionId = null);

public sealed record DepositAllocateInput(
    Guid InvoiceId,
    decimal Amount,
    string? Notes = null,
    string? IdempotencyKey = null);

public sealed record DepositRefundInput(
    decimal Amount,
    string Method,
    string? Reference,
    string Reason,
    string? IdempotencyKey = null);

public sealed record PatientDepositTransactionDto(
    Guid Id,
    Guid HospitalId,
    Guid DepositId,
    Guid PatientId,
    string TransactionType,
    decimal Amount,
    decimal BalanceAfter,
    string? PaymentMethod,
    string? Reference,
    string ReceiptNumber,
    Guid? InvoiceId,
    Guid? AdmissionId,
    DateTimeOffset OccurredAtUtc,
    string? Notes);

public sealed record PatientAdvanceDepositDto(
    Guid Id,
    Guid HospitalId,
    Guid PatientId,
    decimal CurrentBalance,
    decimal TotalCollected,
    decimal TotalApplied,
    decimal TotalRefunded,
    int TransactionSequence,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<PatientDepositTransactionDto> Transactions);

// Multi-Invoice Payment Allocation
public sealed record PaymentAllocationLineInput(Guid InvoiceId, decimal Amount);

public sealed record MultiInvoicePaymentCreateInput(
    Guid PatientId,
    decimal TotalAmount,
    string Method,
    string? Reference,
    IReadOnlyList<PaymentAllocationLineInput> Allocations,
    string? IdempotencyKey = null);

public sealed record PaymentBatchAllocationDto(
    Guid PaymentId,
    Guid InvoiceId,
    string InvoiceNumber,
    string ReceiptNumber,
    decimal AllocatedAmount,
    string InvoiceStatusAfter,
    decimal RemainingBalanceDue);

public sealed record PaymentBatchDto(
    Guid BatchId,
    Guid HospitalId,
    Guid PatientId,
    string MasterReceiptNumber,
    decimal TotalAmount,
    string Method,
    string? Reference,
    DateTimeOffset PaidAtUtc,
    IReadOnlyList<PaymentBatchAllocationDto> Allocations,
    bool IsNonStatutoryReceipt = true,
    string DocumentNotice = BillingDocumentNotices.NonStatutoryReceipt);

// Refunds & Credit Notes (Maker-Checker)
public sealed record RefundRequestCreateInput(
    string DocumentType,
    decimal Amount,
    string? RefundMethod,
    string Reason);

public sealed record RefundRequestReviewInput(
    bool Approve,
    string? ReviewNotes);

public sealed record RefundRequestSettleInput(
    string? SettlementReference,
    string? IdempotencyKey = null);

public sealed record BillingRefundRequestDto(
    Guid Id,
    Guid HospitalId,
    Guid DepartmentId,
    Guid InvoiceId,
    string InvoiceNumber,
    Guid PatientId,
    string RequestNumber,
    string DocumentType,
    decimal Amount,
    string? RefundMethod,
    string Reason,
    string Status,
    string? CreditNoteNumber,
    string? SettlementReference,
    string RequestedBySubject,
    DateTimeOffset RequestedAtUtc,
    string? ReviewedBySubject,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewNotes,
    string? SettledBySubject,
    DateTimeOffset? SettledAtUtc,
    string DocumentNotice = BillingDocumentNotices.NonStatutoryCreditNote);

public sealed record BillingRefundRequestPage(
    IReadOnlyList<BillingRefundRequestDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

// Shift Reconciliation & Department Revenue Summary
public sealed record ReconciliationBatchOpenInput(
    DateOnly BusinessDate,
    string TimeZoneId,
    string ShiftLabel,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    Guid? DepartmentId = null);

public sealed record ReconciliationBatchSubmitInput(
    decimal CountedCash,
    decimal CountedUpi,
    decimal CountedCard,
    decimal CountedBankTransfer,
    string? VarianceNotes);

public sealed record ReconciliationBatchReviewInput(
    bool ApproveAndClose,
    string? ReviewNotes);

public sealed record BillingReconciliationBatchDto(
    Guid Id,
    Guid HospitalId,
    Guid? DepartmentId,
    string BatchNumber,
    DateOnly BusinessDate,
    string TimeZoneId,
    string ShiftLabel,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    decimal ExpectedCash,
    decimal ExpectedUpi,
    decimal ExpectedCard,
    decimal ExpectedBankTransfer,
    decimal ExpectedRefundsOut,
    decimal ExpectedNetTotal,
    decimal CountedCash,
    decimal CountedUpi,
    decimal CountedCard,
    decimal CountedBankTransfer,
    decimal CountedNetTotal,
    decimal VarianceAmount,
    string? VarianceNotes,
    string Status,
    string OpenedBySubject,
    DateTimeOffset OpenedAtUtc,
    string? SubmittedBySubject,
    DateTimeOffset? SubmittedAtUtc,
    string? ReviewedBySubject,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewNotes,
    DateTimeOffset? ClosedAtUtc);

public sealed record BillingReconciliationBatchPage(
    IReadOnlyList<BillingReconciliationBatchDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record DepartmentRevenueSummaryItemDto(
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int InvoiceCount,
    decimal GrossBilled,
    decimal Discounts,
    decimal ProvisionalTax,
    decimal NetBilled,
    decimal CollectedAmount,
    decimal RefundedAmount,
    decimal CreditedAmount,
    decimal PendingChargesAmount,
    decimal OutstandingBalance);

public sealed record DepartmentRevenueSummaryReportDto(
    Guid HospitalId,
    DateOnly FromDate,
    DateOnly ToDate,
    string TimeZoneId,
    decimal TotalNetBilled,
    decimal TotalCollected,
    decimal TotalRefunded,
    decimal TotalOutstanding,
    IReadOnlyList<DepartmentRevenueSummaryItemDto> Departments,
    bool IsNonStatutorySummary = true);

public partial interface IBillingService
{
    Task<BillingResult<PatientBillingChargeDto>> CaptureChargeAsync(
        Guid hospitalId, PatientBillingChargeCreateInput input, CancellationToken ct);
    Task<BillingResult<PatientBillingChargePage>> ListChargesAsync(
        Guid hospitalId, Guid? departmentId, Guid? patientId, string? encounterType,
        Guid? queueEntryId, Guid? admissionId, string? status, int page, int pageSize, CancellationToken ct);
    Task<BillingResult<PatientBillingChargeDto>> VoidChargeAsync(
        Guid hospitalId, Guid chargeId, PatientBillingChargeVoidInput input, CancellationToken ct);
    Task<BillingResult<InvoiceDto>> PostChargesToInvoiceAsync(
        Guid hospitalId, PostChargesToInvoiceInput input, CancellationToken ct);
    Task<BillingResult<InvoiceDto>> CreateIpdInvoiceAsync(
        Guid hospitalId, IpdInvoiceCreateInput input, CancellationToken ct);
    Task<BillingResult<IReadOnlyList<InvoiceSummaryDto>>> ListAdmissionInvoicesAsync(
        Guid hospitalId, Guid admissionId, CancellationToken ct);
    Task<BillingResult<InvoiceSummaryPage>> ListInvoicesAsync(
        Guid hospitalId, Guid? departmentId, string? billingChannel, string? status,
        DateOnly? fromDate, DateOnly? toDate, string? timeZoneId, int page, int pageSize, CancellationToken ct);
    Task<BillingResult<InvoiceDto>> UpdateInvoiceTpaHandoffAsync(
        Guid hospitalId, Guid invoiceId, InvoiceTpaHandoffUpdateInput input, CancellationToken ct);
    Task<BillingResult<InvoiceSummaryPage>> ListTpaHandoffSummaryAsync(
        Guid hospitalId, Guid? departmentId, string? tpaStatus, int page, int pageSize, CancellationToken ct);

    Task<BillingResult<PatientAdvanceDepositDto>> GetPatientDepositAsync(
        Guid hospitalId, Guid patientId, CancellationToken ct);
    Task<BillingResult<PatientDepositTransactionDto>> CollectPatientDepositAsync(
        Guid hospitalId, Guid patientId, DepositCollectInput input, CancellationToken ct);
    Task<BillingResult<PatientDepositTransactionDto>> AllocatePatientDepositToInvoiceAsync(
        Guid hospitalId, Guid patientId, DepositAllocateInput input, CancellationToken ct);
    Task<BillingResult<PatientDepositTransactionDto>> RefundPatientDepositAsync(
        Guid hospitalId, Guid patientId, DepositRefundInput input, CancellationToken ct);

    Task<BillingResult<PaymentBatchDto>> RecordMultiInvoicePaymentAsync(
        Guid hospitalId, MultiInvoicePaymentCreateInput input, CancellationToken ct);
    Task<BillingResult<PaymentBatchDto>> GetPaymentBatchAsync(
        Guid hospitalId, Guid batchId, CancellationToken ct);

    Task<BillingResult<BillingRefundRequestDto>> RequestRefundOrCreditNoteAsync(
        Guid hospitalId, Guid invoiceId, RefundRequestCreateInput input, CancellationToken ct);
    Task<BillingResult<BillingRefundRequestPage>> ListRefundRequestsAsync(
        Guid hospitalId, Guid? departmentId, Guid? invoiceId, string? status, string? documentType,
        int page, int pageSize, CancellationToken ct);
    Task<BillingResult<BillingRefundRequestDto>> ReviewRefundRequestAsync(
        Guid hospitalId, Guid requestId, RefundRequestReviewInput input, CancellationToken ct);
    Task<BillingResult<BillingRefundRequestDto>> SettleRefundRequestAsync(
        Guid hospitalId, Guid requestId, RefundRequestSettleInput input, CancellationToken ct);

    Task<BillingResult<BillingReconciliationBatchDto>> OpenReconciliationBatchAsync(
        Guid hospitalId, ReconciliationBatchOpenInput input, CancellationToken ct);
    Task<BillingResult<BillingReconciliationBatchPage>> ListReconciliationBatchesAsync(
        Guid hospitalId, DateOnly? businessDate, string? status, int page, int pageSize, CancellationToken ct);
    Task<BillingResult<BillingReconciliationBatchDto>> GetReconciliationBatchAsync(
        Guid hospitalId, Guid batchId, CancellationToken ct);
    Task<BillingResult<BillingReconciliationBatchDto>> SubmitReconciliationBatchAsync(
        Guid hospitalId, Guid batchId, ReconciliationBatchSubmitInput input, CancellationToken ct);
    Task<BillingResult<BillingReconciliationBatchDto>> ReviewReconciliationBatchAsync(
        Guid hospitalId, Guid batchId, ReconciliationBatchReviewInput input, CancellationToken ct);
    Task<BillingResult<DepartmentRevenueSummaryReportDto>> GetDepartmentRevenueSummaryAsync(
        Guid hospitalId, DateOnly fromDate, DateOnly toDate, string timeZoneId, CancellationToken ct);
}
