namespace HeapCare.Application.Billing;

public static class BillingPermissions
{
    public const string CatalogueManage = "billing.catalogue.manage";
    public const string InvoiceRead = "billing.invoice.read";
    public const string PatientIdentityRead = "billing.patient.identity.read";
    public const string InvoiceManage = "billing.invoice.manage";
    public const string ChargeManage = "billing.charge.manage";
    public const string DepositRead = "billing.deposit.read";
    public const string DepositManage = "billing.deposit.manage";
    public const string PaymentManage = "billing.payment.manage";
    public const string RefundRead = "billing.refund.read";
    public const string RefundRequest = "billing.refund.request";
    public const string RefundApprove = "billing.refund.approve";
    public const string ReconciliationRead = "billing.reconciliation.read";
    public const string ReconciliationManage = "billing.reconciliation.manage";
    public const string ReportRead = "billing.report.read";
}

public static class BillingDocumentNotices
{
    public const string OperationalInvoiceClassification = "Invoice";
    public const string StatutoryTaxInvoiceClassification = "Tax Invoice";
    public const string OperationalReceiptClassification = "Payment Receipt";
    public const string NonStatutoryInvoice =
        "Hospital operational invoice issued from recorded service charges and line snapshots.";
    public const string NonStatutoryReceipt =
        "Hospital payment receipt confirming recorded payment allocation.";
    public const string NonStatutoryCreditNote =
        "Hospital credit note and refund advice issued under finance governance.";
}

public static class PaymentMethods
{
    public const string Cash = "Cash";
    public const string Upi = "UPI";
    public const string Card = "Card";
    public const string BankTransfer = "BankTransfer";
    public const string AdvanceAdjustment = "AdvanceAdjustment";

    public static bool IsSupported(string value) =>
        value is Cash or Upi or Card or BankTransfer;

    public static bool IsAnyLedgerMethod(string value) =>
        value is Cash or Upi or Card or BankTransfer or AdvanceAdjustment;
}

public static class InvoiceStatuses
{
    public const string Issued = "Issued";
    public const string PartiallyPaid = "PartiallyPaid";
    public const string Paid = "Paid";
    public const string PartiallyRefunded = "PartiallyRefunded";
    public const string Refunded = "Refunded";
}

public static class BillingServiceTypes
{
    public const string General = "General";
    public const string Consultation = "Consultation";
    public const string Procedure = "Procedure";
    public const string Diagnostic = "Diagnostic";
    public const string Bed = "Bed";
    public const string Nursing = "Nursing";
    public const string PharmacySummary = "PharmacySummary";

    public static bool IsSupported(string value) =>
        value is General or Consultation or Procedure or Diagnostic or Bed or Nursing or PharmacySummary;
}

public static class BillingChannels
{
    public const string Opd = "OPD";
    public const string Ipd = "IPD";

    public static bool IsSupported(string value) =>
        value is Opd or Ipd;
}

public static class BillingTpaHandoffStatuses
{
    public const string NotApplicable = "NotApplicable";
    public const string PendingPreAuth = "PendingPreAuth";
    public const string ReadyForTpa = "ReadyForTpa";
    public const string HandedOff = "HandedOff";

    public static bool IsSupported(string value) =>
        value is NotApplicable or PendingPreAuth or ReadyForTpa or HandedOff;
}

public sealed record BillingServiceItemInput(
    string Code,
    string Name,
    string Category,
    decimal UnitPrice,
    bool IsActive = true,
    Guid? DepartmentId = null,
    string ServiceType = BillingServiceTypes.General,
    decimal DefaultTaxRatePercent = 0m);

public sealed record BillingServiceItemDto(
    Guid Id,
    Guid HospitalId,
    string Code,
    string Name,
    string Category,
    decimal UnitPrice,
    bool IsActive,
    Guid? DepartmentId = null,
    string ServiceType = BillingServiceTypes.General,
    decimal DefaultTaxRatePercent = 0m);

public sealed record InvoiceLineInput(
    Guid ServiceItemId,
    int Quantity,
    decimal DiscountAmount = 0m,
    decimal? EstimatedTaxRatePercent = null);

public sealed record InvoiceCreateInput(
    Guid QueueEntryId,
    IReadOnlyList<InvoiceLineInput> Lines,
    string? SponsorName = null,
    string? TpaHandoffStatus = null,
    string? TpaReference = null);

public sealed record InvoiceLineDto(
    Guid Id,
    string ServiceCode,
    string Description,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    Guid? DepartmentId = null,
    decimal DiscountAmount = 0m,
    decimal ProvisionalTaxRatePercent = 0m,
    decimal ProvisionalTaxAmount = 0m,
    decimal NetLineTotal = 0m,
    Guid? SourceChargeId = null);

public sealed record InvoiceDto(
    Guid Id,
    Guid HospitalId,
    Guid? QueueEntryId,
    Guid PatientId,
    string InvoiceNumber,
    DateTimeOffset IssuedAtUtc,
    string Status,
    decimal Subtotal,
    decimal AmountPaid,
    decimal BalanceDue,
    IReadOnlyList<InvoiceLineDto> Lines,
    Guid? DepartmentId = null,
    Guid? AdmissionId = null,
    Guid? SourceQueueEntryId = null,
    string BillingChannel = BillingChannels.Opd,
    bool IsSupplemental = false,
    decimal DiscountTotal = 0m,
    decimal ProvisionalTaxTotal = 0m,
    decimal NetTotal = 0m,
    decimal RefundedAmount = 0m,
    decimal CreditedAmount = 0m,
    bool IsNonStatutoryEstimate = true,
    string DocumentNotice = BillingDocumentNotices.NonStatutoryInvoice,
    string? SponsorName = null,
    string TpaHandoffStatus = BillingTpaHandoffStatuses.NotApplicable,
    string? TpaReference = null);

/// <summary>
/// Minimum-necessary patient identity for a single Hospital invoice or scoped billing patient lookup.
/// Date of birth and other chart demographics are intentionally not part of this contract.
/// </summary>
public sealed record BillingInvoicePatientIdentityDto(
    string PatientName,
    string? MedicalRecordNumber);

/// <summary>
/// Bounded patient-wise invoice ledger search. SearchText is accepted only in the request body
/// so patient names and MRNs are not placed in URL/query-string access logs.
/// </summary>
public sealed record BillingPatientLedgerSearchInput(
    string SearchText,
    Guid? DepartmentId = null,
    int Page = 1,
    int PageSize = 25);

/// <summary>
/// Minimum-necessary patient/invoice row. Internal PatientId and all DOB/chart demographics are excluded.
/// </summary>
public sealed record BillingPatientLedgerEntryDto(
    string PatientName,
    string? MedicalRecordNumber,
    string InvoiceNumber,
    DateTimeOffset IssuedAtUtc,
    string Status,
    decimal Subtotal,
    decimal AmountPaid,
    decimal BalanceDue);

public sealed record BillingPatientLedgerPage(
    IReadOnlyList<BillingPatientLedgerEntryDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record PendingInvoiceVisitDto(int TokenNumber, string Status, DateTimeOffset CheckedInAtUtc);
public sealed record PendingInvoiceVisitPage(
    IReadOnlyList<PendingInvoiceVisitDto> Items, int Page, int PageSize, int TotalCount);
public sealed record PaymentCreateInput(decimal Amount, string Method, string? Reference);
public sealed record PaymentDto(Guid Id, Guid InvoiceId, string ReceiptNumber, decimal Amount, string Method, string? Reference, DateTimeOffset PaidAtUtc);
public sealed record ReceiptDto(
    string ReceiptNumber,
    string InvoiceNumber,
    Guid HospitalId,
    Guid PatientId,
    decimal Amount,
    string Method,
    string? Reference,
    DateTimeOffset PaidAtUtc,
    bool IsNonStatutoryReceipt = true,
    string DocumentNotice = BillingDocumentNotices.NonStatutoryReceipt);
public sealed record DailyCollectionReportDto(DateOnly BusinessDate, string TimeZoneId, decimal TotalCollected, IReadOnlyDictionary<string, decimal> ByMethod, int PaymentCount);

public sealed record BillingResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static BillingResult<T> Success(T value) => new(value, null, 200);
    public static BillingResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public partial interface IBillingService
{
    Task<BillingResult<BillingServiceItemDto>> CreateServiceItemAsync(Guid hospitalId, BillingServiceItemInput input, CancellationToken ct);
    Task<BillingResult<BillingServiceItemDto>> UpdateServiceItemAsync(Guid hospitalId, Guid serviceItemId, BillingServiceItemInput input, CancellationToken ct);
    Task<BillingResult<IReadOnlyList<BillingServiceItemDto>>> ListServiceItemsAsync(Guid hospitalId, bool includeInactive, CancellationToken ct);
    Task<BillingResult<InvoiceDto>> CreateInvoiceAsync(Guid hospitalId, InvoiceCreateInput input, CancellationToken ct);
    Task<BillingResult<InvoiceDto>> GetInvoiceAsync(Guid hospitalId, Guid invoiceId, CancellationToken ct);
    Task<BillingResult<BillingInvoicePatientIdentityDto>> GetInvoicePatientIdentityAsync(
        Guid hospitalId, Guid invoiceId, CancellationToken ct);
    Task<BillingResult<BillingInvoicePatientIdentityDto>> GetPatientBillingIdentityAsync(
        Guid hospitalId, Guid patientId, CancellationToken ct);
    Task<BillingResult<BillingPatientLedgerPage>> SearchPatientLedgerAsync(
        Guid hospitalId, BillingPatientLedgerSearchInput input, CancellationToken ct);
    Task<BillingResult<InvoiceDto>> GetInvoiceForVisitAsync(Guid hospitalId, Guid queueEntryId, CancellationToken ct);
    Task<BillingResult<PendingInvoiceVisitPage>> ListPendingInvoiceVisitsAsync(
        Guid hospitalId, Guid departmentId, DateOnly businessDate, int page, int pageSize, CancellationToken ct);
    Task<BillingResult<IReadOnlyList<PaymentDto>>> ListPaymentsAsync(Guid hospitalId, Guid invoiceId, CancellationToken ct);
    Task<BillingResult<PaymentDto>> RecordPaymentAsync(Guid hospitalId, Guid invoiceId, PaymentCreateInput input, CancellationToken ct);
    Task<BillingResult<ReceiptDto>> GetReceiptAsync(Guid hospitalId, Guid paymentId, CancellationToken ct);
    Task<BillingResult<DailyCollectionReportDto>> GetDailyCollectionAsync(Guid hospitalId, DateOnly businessDate, string timeZoneId, CancellationToken ct);
}
