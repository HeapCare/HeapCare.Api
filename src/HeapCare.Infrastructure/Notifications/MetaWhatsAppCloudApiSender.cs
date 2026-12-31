using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HeapCare.Infrastructure.Notifications;

public sealed class MetaWhatsAppCloudApiSender(
    HttpClient httpClient,
    IOptions<WhatsAppOptions> options,
    ILogger<MetaWhatsAppCloudApiSender> logger) : IWhatsAppNotificationSender
{
    public bool IsEnabled => options.Value.HasRequiredCredentials;

    public async Task<WhatsAppSendResult> SendAsync(
        WhatsAppMessage message,
        CancellationToken cancellationToken = default)
    {
        var cfg = options.Value;
        if (!cfg.HasRequiredCredentials)
            return new WhatsAppSendResult(false, "NotConfigured");

        var to = NormalizePhone(message.RecipientPhone, cfg.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(to))
            return new WhatsAppSendResult(false, "ValidationFailed", ErrorCode: "INVALID_PHONE");

        var url = $"https://graph.facebook.com/v21.0/{Uri.EscapeDataString(cfg.PhoneNumberId)}/messages";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.AccessToken);
        req.Content = JsonContent.Create(new
        {
            messaging_product = "whatsapp",
            to,
            type = "text",
            text = new { body = message.PlainTextFallback }
        });

        try
        {
            using var res = await httpClient.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                logger.LogWarning("WhatsApp Cloud API returned HTTP {StatusCode}.", (int)res.StatusCode);
                return new WhatsAppSendResult(false, "DeliveryFailed", ErrorCode: $"WA_HTTP_{(int)res.StatusCode}");
            }

            return new WhatsAppSendResult(true, "Sent");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "WhatsApp Cloud API send failed.");
            return new WhatsAppSendResult(false, "DeliveryFailed", ErrorCode: "WA_NETWORK_ERROR");
        }
    }

    public static string NormalizePhone(string? rawPhone, string defaultCountryCode = "91")
    {
        if (string.IsNullOrWhiteSpace(rawPhone)) return string.Empty;
        var digits = new string(rawPhone.Where(char.IsDigit).ToArray());
        if (digits.Length == 10) return $"{defaultCountryCode}{digits}";
        if (digits.Length == 11 && digits.StartsWith('0')) return $"{defaultCountryCode}{digits[1..]}";
        return digits.Length >= 10 ? digits : string.Empty;
    }
}
