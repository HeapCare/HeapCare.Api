using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Application.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HeapCare.Infrastructure.Identity;

/// <summary>
/// Sends tenant invitation and acceptance-notification emails exclusively over HTTPS
/// via the Zoho Mail REST API (works on hosts that block outbound SMTP such as Render Free).
/// Never logs OAuth credentials, access tokens, temporary passwords, or invitation tokens.
/// </summary>
public sealed class ZohoMailInvitationEmailSender(
    HttpClient httpClient,
    IOptions<ZohoMailOptions> options,
    ILogger<ZohoMailInvitationEmailSender> logger) : ITenantInvitationEmailSender
{
    private readonly ZohoMailOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _cachedAccessToken;
    private DateTimeOffset _accessTokenExpiresAtUtc = DateTimeOffset.MinValue;
    private string? _cachedAccountId;

    public bool IsEnabled => _options.HasRequiredCredentials;

    public async Task<InvitationEmailSendResult> SendInvitationAsync(
        TenantInvitationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!_options.HasRequiredCredentials)
            return new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "ZOHO_NOT_CONFIGURED");

        var roleLabel = message.IsInitialAdministrator
            ? "Initial Tenant Administrator"
            : string.Join(", ", message.RoleCodes.OrderBy(r => r, StringComparer.Ordinal));
        var subject = message.IsInitialAdministrator
            ? "Your HeapCare Tenant Administrator Invitation"
            : "You are invited to HeapCare";
        var expires = message.ExpiresAtUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
        var acceptUrl = BuildAppUrl("/accept-invitation");

        var credsHtml = !string.IsNullOrWhiteSpace(message.TemporaryPassword)
            ? "<div style=\"background:#f3faf8;border:1px solid #b9e4d9;border-radius:8px;padding:14px 16px;margin:16px 0;\">" +
              "<div style=\"font-size:11px;color:#0f5c4e;text-transform:uppercase;letter-spacing:.05em;font-weight:700;\">First-Time Sign-In Credentials</div>" +
              $"<div style=\"margin-top:6px;font-size:13.5px;color:#102e3a;\"><strong>Username / Email:</strong> {WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(message.Username) ? message.RecipientEmail : message.Username.Trim())}</div>" +
              $"<div style=\"margin-top:4px;font-size:13.5px;color:#102e3a;\"><strong>Temporary Password:</strong> <code style=\"background:#e4f4f0;padding:2px 6px;border-radius:4px;font-weight:700;\">{WebUtility.HtmlEncode(message.TemporaryPassword)}</code></div>" +
              "<div style=\"font-size:12px;color:#3d665f;margin-top:6px;\">You will be asked to create your own new password on your first sign-in.</div>" +
              "</div>"
            : "<div style=\"background:#f8fafc;border:1px solid #d5e1ee;border-radius:8px;padding:12px 16px;margin:16px 0;font-size:13px;color:#334155;\">" +
              "<strong>Already have a HeapCare account?</strong> Sign in with your existing email and password (or use Forgot Password) to accept this invitation. If you expected a temporary password, ask your HeapCare operator to confirm identity-provider auto-provisioning is enabled." +
              "</div>";

        var linkHtml = acceptUrl is not null
            ? $"<p style=\"margin:18px 0;\"><a href=\"{WebUtility.HtmlEncode(acceptUrl)}\" style=\"display:inline-block;padding:11px 20px;background:#102e3a;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;\">Open HeapCare to Accept</a></p>"
            : string.Empty;

        var html = WrapCard(
            "Tenant Invitation",
            subject,
            $"<p style=\"margin:0 0 12px;\">You have been invited to join HeapCare as <strong>{WebUtility.HtmlEncode(roleLabel)}</strong>.</p>" +
            credsHtml +
            "<div style=\"background:#f0f6fc;border:1px solid #cfe0f3;border-radius:8px;padding:14px 16px;margin:16px 0;\">" +
            "<div style=\"font-size:11px;color:#475569;text-transform:uppercase;letter-spacing:.05em;\">One-Time Invitation Token</div>" +
            $"<div style=\"font-family:monospace;font-size:14px;font-weight:700;color:#102e3a;margin-top:4px;word-break:break-all;\">{WebUtility.HtmlEncode(message.InvitationSecret)}</div>" +
            $"<div style=\"font-size:12px;color:#64748b;margin-top:8px;\">Invitation ID: {WebUtility.HtmlEncode(message.InvitationId.ToString())} &middot; Expires: {WebUtility.HtmlEncode(expires)}</div>" +
            "</div>" +
            linkHtml +
            "<p style=\"margin:14px 0 0;color:#64748b;font-size:12px;\">Keep this single-use token private. Acceptance binds to your verified sign-in identity.</p>");

        return await SendZohoMessageAsync(message.RecipientEmail, subject, html, message.InvitationId, "invitation", cancellationToken);
    }

    public async Task<InvitationEmailSendResult> SendInvitationAcceptedNotificationAsync(
        TenantInvitationAcceptedEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!_options.HasRequiredCredentials)
            return new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "ZOHO_NOT_CONFIGURED");

        var adminTo = string.IsNullOrWhiteSpace(_options.AdminNotificationAddress)
            ? _options.SenderAddress
            : _options.AdminNotificationAddress;
        var roles = message.AssignedRoles.Count > 0
            ? string.Join(", ", message.AssignedRoles.OrderBy(r => r, StringComparer.Ordinal))
            : "—";
        var accepted = message.AcceptedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
        var platformUrl = BuildAppUrl("/#platform-tenants");
        var subject = $"[HeapCare] Invitation Accepted - {message.InvitedEmail}";

        var buttonHtml = platformUrl is not null
            ? $"<p style=\"margin:18px 0;\"><a href=\"{WebUtility.HtmlEncode(platformUrl)}\" style=\"display:inline-block;padding:11px 20px;background:#102e3a;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;\">Open Platform Tenants</a></p>"
            : string.Empty;

        var html = WrapCard(
            "Platform Admin Update",
            "Invitation Accepted",
            $"<p style=\"margin:0 0 12px;\"><strong>{WebUtility.HtmlEncode(message.InvitedEmail)}</strong> has accepted their HeapCare invitation.</p>" +
            "<table style=\"width:100%;border-collapse:collapse;font-size:13.5px;margin:12px 0;\">" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;width:160px;\">Invited Email</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;\">{WebUtility.HtmlEncode(message.InvitedEmail)}</td></tr>" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;\">Assigned Roles</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;\">{WebUtility.HtmlEncode(roles)}</td></tr>" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;\">Tenant ID</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;font-family:monospace;\">{WebUtility.HtmlEncode(message.TenantId.ToString())}</td></tr>" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;\">Accepted At</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;\">{WebUtility.HtmlEncode(accepted)}</td></tr>" +
            "</table>" + buttonHtml);

        return await SendZohoMessageAsync(adminTo, subject, html, message.InvitationId, "invitation-accepted notification", cancellationToken);
    }

    public async Task<InvitationEmailSendResult> SendPasswordResetAsync(
        PasswordResetEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!_options.HasRequiredCredentials)
            return new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "ZOHO_NOT_CONFIGURED");

        const string subject = "Reset your HeapCare password";
        var expires = message.ExpiresAtUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
        var safeUrl = WebUtility.HtmlEncode(message.ResetUrl);

        var html = WrapCard(
            "Password Reset",
            subject,
            "<p style=\"margin:0 0 12px;\">We received a request to reset the password for your HeapCare account.</p>" +
            $"<p style=\"margin:18px 0;\"><a href=\"{safeUrl}\" style=\"display:inline-block;padding:11px 20px;background:#0e827c;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;\">Reset Password</a></p>" +
            $"<p style=\"margin:0 0 12px;color:#475569;font-size:13px;\">This link expires at <strong>{WebUtility.HtmlEncode(expires)}</strong> and can only be used once.</p>" +
            "<p style=\"margin:14px 0 0;color:#64748b;font-size:12px;\">If you did not request a password reset, you can safely ignore this email.</p>");

        return await SendZohoMessageAsync(message.RecipientEmail, subject, html, Guid.Empty, "password-reset", cancellationToken);
    }

    private async Task<InvitationEmailSendResult> SendZohoMessageAsync(
        string toAddress,
        string subject,
        string htmlBody,
        Guid invitationId,
        string emailKind,
        CancellationToken cancellationToken)
    {
        var tokenResult = await GetAccessTokenAsync(cancellationToken);
        if (!tokenResult.Succeeded)
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: tokenResult.ErrorCode);

        var accountId = await ResolveAccountIdAsync(tokenResult.AccessToken!, cancellationToken);
        if (string.IsNullOrWhiteSpace(accountId))
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: "ZOHO_ACCOUNT_NOT_FOUND");

        var url = $"{_options.ApiBaseUrl.TrimEnd('/')}/api/accounts/{Uri.EscapeDataString(accountId)}/messages";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new
            {
                fromAddress = _options.SenderAddress.Trim(),
                toAddress = toAddress.Trim(),
                subject,
                content = htmlBody,
                mailFormat = "html"
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Zoho-oauthtoken", tokenResult.AccessToken);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                if (statusCode == 401) InvalidateTokenCache();
                logger.LogError(
                    "Zoho Mail {EmailKind} failed for invitation {InvitationId} with HTTP {StatusCode}.",
                    emailKind, invitationId, statusCode);
                return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: $"ZOHO_HTTP_{statusCode}");
            }

            logger.LogInformation("Zoho Mail {EmailKind} sent for invitation {InvitationId}.", emailKind, invitationId);
            return new InvitationEmailSendResult(true, "Sent");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError(
                "Zoho Mail {EmailKind} transport error for invitation {InvitationId}: {ExceptionType}.",
                emailKind, invitationId, ex.GetType().Name);
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: "ZOHO_TRANSPORT_ERROR");
        }
    }

    private async Task<string?> ResolveAccountIdAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_options.AccountId)) return _options.AccountId.Trim();
        if (!string.IsNullOrWhiteSpace(_cachedAccountId)) return _cachedAccountId;

        var url = $"{_options.ApiBaseUrl.TrimEnd('/')}/api/accounts";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Zoho-oauthtoken", accessToken);
        using var resp = await httpClient.SendAsync(req, cancellationToken);
        if (!resp.IsSuccessStatusCode)
        {
            logger.LogError("Zoho Mail account lookup failed with HTTP {StatusCode}.", (int)resp.StatusCode);
            return null;
        }

        var json = await resp.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
        {
            foreach (var acc in data.EnumerateArray())
            {
                if (acc.TryGetProperty("accountId", out var idProp) && !string.IsNullOrWhiteSpace(idProp.GetString()))
                {
                    _cachedAccountId = idProp.GetString();
                    return _cachedAccountId;
                }
            }
        }
        return null;
    }

    private void InvalidateTokenCache()
    {
        _cachedAccessToken = null;
        _accessTokenExpiresAtUtc = DateTimeOffset.MinValue;
    }

    private async Task<(bool Succeeded, string? AccessToken, string? ErrorCode)> GetAccessTokenAsync(
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(_cachedAccessToken) && _accessTokenExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(1))
            return (true, _cachedAccessToken, null);

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(_cachedAccessToken) && _accessTokenExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(1))
                return (true, _cachedAccessToken, null);

            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["refresh_token"] = _options.RefreshToken,
                ["client_id"] = _options.ClientId,
                ["client_secret"] = _options.ClientSecret,
                ["grant_type"] = "refresh_token"
            });

            using var resp = await httpClient.PostAsync(_options.TokenEndpoint, content, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                logger.LogError("Zoho OAuth token refresh failed with HTTP {StatusCode}.", (int)resp.StatusCode);
                return (false, null, $"ZOHO_OAUTH_HTTP_{(int)resp.StatusCode}");
            }

            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("access_token", out var tokProp) || string.IsNullOrWhiteSpace(tokProp.GetString()))
                return (false, null, "ZOHO_OAUTH_INVALID_RESPONSE");

            var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var expProp) && expProp.TryGetInt32(out var secs)
                ? secs
                : 3600;
            _cachedAccessToken = tokProp.GetString();
            _accessTokenExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn));
            return (true, _cachedAccessToken, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError("Zoho OAuth token refresh error: {ExceptionType}.", ex.GetType().Name);
            return (false, null, "ZOHO_OAUTH_TRANSPORT_ERROR");
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private string? BuildAppUrl(string path) =>
        Uri.TryCreate(_options.AppBaseUrl, UriKind.Absolute, out var parsed) && parsed.Scheme is "https" or "http"
            ? $"{parsed.ToString().TrimEnd('/')}{path}"
            : null;

    private static string WrapCard(string badge, string title, string innerHtml) =>
        "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1.0\"></head>" +
        "<body style=\"margin:0;padding:24px;background:#f4f7fb;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Arial,sans-serif;\">" +
        "<table role=\"presentation\" style=\"max-width:620px;margin:0 auto;width:100%;background:#ffffff;border:1px solid #dce3ee;border-radius:10px;overflow:hidden;\">" +
        "<tr><td style=\"background:linear-gradient(135deg,#102e3a,#14506b);padding:20px 24px;color:#ffffff;\">" +
        $"<div style=\"font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:#62d7c2;font-weight:700;\">HeapCare &middot; {WebUtility.HtmlEncode(badge)}</div>" +
        $"<h1 style=\"margin:6px 0 0;font-size:20px;font-weight:700;\">{WebUtility.HtmlEncode(title)}</h1></td></tr>" +
        $"<tr><td style=\"padding:24px;color:#1e293b;font-size:14px;line-height:1.6;\">{innerHtml}</td></tr>" +
        "<tr><td style=\"background:#f8fafc;border-top:1px solid #e2e8f0;padding:12px 24px;font-size:12px;color:#64748b;\">HeapCare Hospital Management System &middot; Automated notification</td></tr>" +
        "</table></body></html>";
}
