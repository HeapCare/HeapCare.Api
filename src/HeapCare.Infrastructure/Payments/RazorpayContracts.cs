namespace HeapCare.Infrastructure.Payments;

public sealed class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    public bool Enabled { get; set; }
    public string KeyId { get; set; } = string.Empty;
    public string KeySecret { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;

    public bool HasRequiredCredentials =>
        Enabled &&
        !string.IsNullOrWhiteSpace(KeyId) &&
        !string.IsNullOrWhiteSpace(KeySecret);
}

public sealed record RazorpayOrderRequest(
    string ReceiptNumber,
    decimal AmountInr,
    string Currency = "INR",
    string? NotesInvoiceId = null);

public sealed record RazorpayOrderResult(
    bool Succeeded,
    string Status,
    string? OrderId = null,
    long? AmountPaise = null,
    string? ErrorCode = null);

public interface IRazorpayOrderClient
{
    bool IsEnabled { get; }
    Task<RazorpayOrderResult> CreateOrderAsync(RazorpayOrderRequest request, CancellationToken cancellationToken = default);
}

public sealed class DisabledRazorpayOrderClient : IRazorpayOrderClient
{
    public bool IsEnabled => false;

    public Task<RazorpayOrderResult> CreateOrderAsync(
        RazorpayOrderRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new RazorpayOrderResult(false, "NotConfigured"));
}
