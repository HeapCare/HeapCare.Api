namespace HeapCare.Infrastructure.Notifications;

public sealed class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";

    public bool Enabled { get; set; }
    public string Provider { get; set; } = "MetaCloudApi";
    public string PhoneNumberId { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
    public string DefaultCountryCode { get; set; } = "91";

    public bool HasRequiredCredentials =>
        Enabled &&
        !string.IsNullOrWhiteSpace(PhoneNumberId) &&
        !string.IsNullOrWhiteSpace(AccessToken);
}

public sealed record WhatsAppMessage(
    string RecipientPhone,
    string TemplateName,
    string PlainTextFallback,
    string? CorrelationId = null);

public sealed record WhatsAppSendResult(
    bool Succeeded,
    string DeliveryStatus,
    string? ExternalMessageId = null,
    string? ErrorCode = null);

public interface IWhatsAppNotificationSender
{
    bool IsEnabled { get; }
    Task<WhatsAppSendResult> SendAsync(WhatsAppMessage message, CancellationToken cancellationToken = default);
}

public sealed class DisabledWhatsAppNotificationSender : IWhatsAppNotificationSender
{
    public bool IsEnabled => false;

    public Task<WhatsAppSendResult> SendAsync(
        WhatsAppMessage message,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new WhatsAppSendResult(false, "NotConfigured"));
}
