using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using HeapCare.Application.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HeapCare.Infrastructure.Identity;

/// <summary>
/// Sends tenant invitation emails exclusively over HTTPS using the Google Gmail API
/// (users.messages.send) with OAuth 2.0 refresh-token renewal and the narrow gmail.send scope.
/// Never uses SMTP and never logs credentials, access tokens, or raw invitation secrets.
/// </summary>
public sealed class GmailInvitationEmailSender(
    HttpClient httpClient,
    IOptions<GmailInvitationOptions> options,
    ILogger<GmailInvitationEmailSender> logger) : ITenantInvitationEmailSender
{
    private readonly GmailInvitationOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _cachedAccessToken;
    private DateTimeOffset _accessTokenExpiresAtUtc = DateTimeOffset.MinValue;

    public bool IsEnabled => _options.HasRequiredCredentials;

    public async Task<InvitationEmailSendResult> SendInvitationAsync(
        TenantInvitationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!_options.HasRequiredCredentials)
        {
            return new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "GMAIL_NOT_CONFIGURED");
        }

        string rawMime;
        try
        {
            rawMime = BuildInvitationMimeMessage(message);
        }
        catch (ArgumentException)
        {
            logger.LogWarning(
                "Gmail invitation sender rejected invalid email headers for invitation {InvitationId}.",
                message.InvitationId);
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: "INVALID_MESSAGE");
        }

        return await SendMimeAsync(rawMime, message.InvitationId, "invitation", cancellationToken);
    }

    public async Task<InvitationEmailSendResult> SendInvitationAcceptedNotificationAsync(
        TenantInvitationAcceptedEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!_options.HasRequiredCredentials)
        {
            return new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "GMAIL_NOT_CONFIGURED");
        }

        string rawMime;
        try
        {
            rawMime = BuildAcceptedNotificationMimeMessage(message);
        }
        catch (ArgumentException)
        {
            logger.LogWarning(
                "Gmail accepted-notification rejected invalid headers for invitation {InvitationId}.",
                message.InvitationId);
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: "INVALID_MESSAGE");
        }

        return await SendMimeAsync(rawMime, message.InvitationId, "invitation-accepted notification", cancellationToken);
    }

    public async Task<InvitationEmailSendResult> SendPasswordResetAsync(
        PasswordResetEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (!_options.HasRequiredCredentials)
        {
            return new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "GMAIL_NOT_CONFIGURED");
        }

        string rawMime;
        try
        {
            var safeFrom = SanitizeEmailAddress(_options.SenderAddress);
            var safeFromName = SanitizeHeaderValue(
                string.IsNullOrWhiteSpace(_options.SenderName) ? "HeapCare" : _options.SenderName,
                80).Replace("\"", string.Empty, StringComparison.Ordinal);
            var safeTo = SanitizeEmailAddress(message.RecipientEmail);
            const string safeSubject = "Reset your HeapCare password";
            var expiresFormatted = message.ExpiresAtUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
            var safeUrl = WebUtility.HtmlEncode(message.ResetUrl);

            var plainText =
                $"We received a request to reset the password for your HeapCare account.\r\n\r\n" +
                $"Reset link (expires {expiresFormatted}):\r\n{message.ResetUrl}\r\n\r\n" +
                "If you did not request a password reset, you can safely ignore this email.";

            var htmlText =
                "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1.0\"></head>" +
                "<body style=\"margin:0;padding:24px;background:#f4f7fb;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Arial,sans-serif;\">" +
                "<table role=\"presentation\" style=\"max-width:620px;margin:0 auto;width:100%;background:#ffffff;border:1px solid #dce3ee;border-radius:10px;overflow:hidden;\">" +
                "<tr><td style=\"background:linear-gradient(135deg,#102e3a,#14506b);padding:20px 24px;color:#ffffff;\">" +
                "<div style=\"font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:#62d7c2;font-weight:700;\">HeapCare · Password Reset</div>" +
                "<h1 style=\"margin:6px 0 0;font-size:20px;font-weight:700;\">Reset your HeapCare password</h1></td></tr>" +
                "<tr><td style=\"padding:24px;color:#1e293b;font-size:14px;line-height:1.6;\">" +
                "<p style=\"margin:0 0 12px;\">We received a request to reset the password for your HeapCare account.</p>" +
                $"<p style=\"margin:18px 0;\"><a href=\"{safeUrl}\" style=\"display:inline-block;padding:11px 20px;background:#0e827c;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;\">Reset Password</a></p>" +
                $"<p style=\"margin:0 0 12px;color:#475569;font-size:13px;\">This link expires at <strong>{WebUtility.HtmlEncode(expiresFormatted)}</strong> and can only be used once.</p>" +
                "<p style=\"margin:14px 0 0;color:#64748b;font-size:12px;\">If you did not request a password reset, you can safely ignore this email.</p>" +
                "</td></tr>" +
                "<tr><td style=\"background:#f8fafc;border-top:1px solid #e2e8f0;padding:12px 24px;font-size:12px;color:#64748b;\">HeapCare Hospital Management System · Automated notification</td></tr>" +
                "</table></body></html>";

            var boundary = $"heapcare_{Guid.NewGuid():N}";
            var sb = new StringBuilder();
            sb.Append($"From: \"{safeFromName}\" <{safeFrom}>\r\n");
            sb.Append($"To: {safeTo}\r\n");
            sb.Append($"Subject: {EncodeRfc2047IfNeeded(safeSubject)}\r\n");
            sb.Append("MIME-Version: 1.0\r\n");
            sb.Append($"Content-Type: multipart/alternative; boundary=\"{boundary}\"\r\n\r\n");
            sb.Append($"--{boundary}\r\n");
            sb.Append("Content-Type: text/plain; charset=\"UTF-8\"\r\n");
            sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
            sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(plainText), Base64FormattingOptions.InsertLineBreaks));
            sb.Append($"\r\n--{boundary}\r\n");
            sb.Append("Content-Type: text/html; charset=\"UTF-8\"\r\n");
            sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
            sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(htmlText), Base64FormattingOptions.InsertLineBreaks));
            sb.Append($"\r\n--{boundary}--\r\n");
            rawMime = EncodeBase64Url(Encoding.UTF8.GetBytes(sb.ToString()));
        }
        catch (ArgumentException)
        {
            logger.LogWarning("Gmail password-reset sender rejected invalid email headers.");
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: "INVALID_MESSAGE");
        }

        return await SendMimeAsync(rawMime, Guid.Empty, "password-reset", cancellationToken);
    }

    private async Task<InvitationEmailSendResult> SendMimeAsync(
        string rawMime,
        Guid invitationId,
        string emailKind,
        CancellationToken cancellationToken)
    {
        var tokenResult = await GetAccessTokenAsync(cancellationToken);
        if (!tokenResult.Succeeded)
        {
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: tokenResult.ErrorCode);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, _options.SendEndpoint)
        {
            Content = JsonContent.Create(new { raw = rawMime })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenResult.AccessToken);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                if (statusCode == 401)
                {
                    InvalidateTokenCache();
                }

                logger.LogError(
                    "Gmail {EmailKind} delivery failed for invitation {InvitationId} with HTTP {StatusCode}.",
                    emailKind,
                    invitationId,
                    statusCode);
                return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: $"GMAIL_HTTP_{statusCode}");
            }

            string? externalId = null;
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(body))
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("id", out var idProp))
                {
                    externalId = idProp.GetString();
                }
            }

            logger.LogInformation(
                "Gmail {EmailKind} email sent for invitation {InvitationId} (message {MessageId}).",
                emailKind,
                invitationId,
                externalId ?? "unknown");
            return new InvitationEmailSendResult(true, "Sent", ExternalMessageId: externalId);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError(
                "Gmail {EmailKind} delivery transport error for invitation {InvitationId}: {ExceptionType}.",
                emailKind,
                invitationId,
                ex.GetType().Name);
            return new InvitationEmailSendResult(false, "DeliveryFailed", ErrorCode: "GMAIL_TRANSPORT_ERROR");
        }
    }

    private string BuildAcceptedNotificationMimeMessage(TenantInvitationAcceptedEmailMessage message)
    {
        var safeFrom = SanitizeEmailAddress(_options.SenderAddress);
        var safeFromName = SanitizeHeaderValue(_options.SenderName, 80).Replace("\"", string.Empty);
        var adminRecipient = string.IsNullOrWhiteSpace(_options.AdminNotificationAddress)
            ? _options.SenderAddress
            : _options.AdminNotificationAddress;
        var safeTo = SanitizeEmailAddress(adminRecipient);
        var safeInvited = SanitizeHeaderValue(message.InvitedEmail, 254);
        var safeSubject = SanitizeHeaderValue($"[HeapCare] Invitation Accepted — {safeInvited}", 200);
        var roles = message.AssignedRoles.Count > 0
            ? string.Join(", ", message.AssignedRoles.OrderBy(r => r, StringComparer.Ordinal))
            : "—";
        var acceptedFormatted = message.AcceptedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
        var platformUrl = Uri.TryCreate(_options.AppBaseUrl, UriKind.Absolute, out var parsedAppUrl) &&
                          parsedAppUrl.Scheme is "https" or "http"
            ? $"{parsedAppUrl.ToString().TrimEnd('/')}/#platform-tenants"
            : null;

        var plainLines = new List<string>
        {
            "HeapCare — Invitation Accepted",
            string.Empty,
            $"Invited Email: {safeInvited}",
            $"Assigned Roles: {roles}",
            $"Tenant ID: {message.TenantId}",
            $"Invitation ID: {message.InvitationId}",
            $"Accepted At: {acceptedFormatted}",
        };
        if (platformUrl is not null)
        {
            plainLines.Add(string.Empty);
            plainLines.Add($"Open Platform Tenants to activate: {platformUrl}");
        }
        var plainText = string.Join("\n", plainLines);

        var buttonHtml = platformUrl is not null
            ? $"<p style=\"margin:18px 0;\"><a href=\"{WebUtility.HtmlEncode(platformUrl)}\" style=\"display:inline-block;padding:11px 20px;background:#102e3a;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;\">Open Platform Tenants</a></p>"
            : string.Empty;

        var htmlText =
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1.0\"></head>" +
            "<body style=\"margin:0;padding:24px;background:#f4f7fb;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Arial,sans-serif;\">" +
            "<table role=\"presentation\" style=\"max-width:620px;margin:0 auto;width:100%;background:#ffffff;border:1px solid #dce3ee;border-radius:10px;overflow:hidden;\">" +
            "<tr><td style=\"background:linear-gradient(135deg,#102e3a,#14506b);padding:20px 24px;color:#ffffff;\">" +
            "<div style=\"font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:#62d7c2;font-weight:700;\">HeapCare · Platform Admin Update</div>" +
            "<h1 style=\"margin:6px 0 0;font-size:20px;font-weight:700;\">Invitation Accepted</h1></td></tr>" +
            "<tr><td style=\"padding:24px;color:#1e293b;font-size:14px;line-height:1.6;\">" +
            $"<p style=\"margin:0 0 12px;\"><strong>{WebUtility.HtmlEncode(safeInvited)}</strong> has accepted their HeapCare invitation.</p>" +
            "<table style=\"width:100%;border-collapse:collapse;font-size:13.5px;margin:12px 0;\">" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;width:160px;\">Invited Email</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;\">{WebUtility.HtmlEncode(safeInvited)}</td></tr>" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;\">Assigned Roles</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;\">{WebUtility.HtmlEncode(roles)}</td></tr>" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;\">Tenant ID</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;font-family:monospace;\">{WebUtility.HtmlEncode(message.TenantId.ToString())}</td></tr>" +
            $"<tr><td style=\"padding:8px 12px;border:1px solid #dce3ee;background:#f8fafc;font-weight:600;\">Accepted At</td><td style=\"padding:8px 12px;border:1px solid #dce3ee;\">{WebUtility.HtmlEncode(acceptedFormatted)}</td></tr>" +
            "</table>" +
            buttonHtml +
            "<p style=\"margin:12px 0 0;color:#64748b;font-size:12px;\">If this tenant is still in Provisioning, you can now activate it from Platform Tenants.</p>" +
            "</td></tr>" +
            "<tr><td style=\"background:#f8fafc;border-top:1px solid #e2e8f0;padding:12px 24px;font-size:12px;color:#64748b;\">HeapCare Hospital Management System · Automated admin notification</td></tr>" +
            "</table></body></html>";

        var boundary = $"heapcare_{Guid.NewGuid():N}";
        var sb = new StringBuilder();
        sb.Append($"From: \"{safeFromName}\" <{safeFrom}>\r\n");
        sb.Append($"To: {safeTo}\r\n");
        sb.Append($"Subject: {EncodeRfc2047IfNeeded(safeSubject)}\r\n");
        sb.Append("MIME-Version: 1.0\r\n");
        sb.Append($"Content-Type: multipart/alternative; boundary=\"{boundary}\"\r\n\r\n");
        sb.Append($"--{boundary}\r\n");
        sb.Append("Content-Type: text/plain; charset=\"UTF-8\"\r\n");
        sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(plainText), Base64FormattingOptions.InsertLineBreaks));
        sb.Append($"\r\n--{boundary}\r\n");
        sb.Append("Content-Type: text/html; charset=\"UTF-8\"\r\n");
        sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(htmlText), Base64FormattingOptions.InsertLineBreaks));
        sb.Append($"\r\n--{boundary}--\r\n");

        return EncodeBase64Url(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    private string BuildInvitationMimeMessage(TenantInvitationEmailMessage message)
    {
        var safeFrom = SanitizeEmailAddress(_options.SenderAddress);
        var safeFromName = SanitizeHeaderValue(_options.SenderName, 80).Replace("\"", string.Empty);
        var safeTo = SanitizeEmailAddress(message.RecipientEmail);
        var roleLabel = message.IsInitialAdministrator
            ? "Initial Tenant Administrator"
            : string.Join(", ", message.RoleCodes.OrderBy(r => r, StringComparer.Ordinal));
        var subject = message.IsInitialAdministrator
            ? "Your HeapCare Tenant Administrator Invitation"
            : "You are invited to HeapCare";
        var safeSubject = SanitizeHeaderValue(subject, 200);
        var expiresFormatted = message.ExpiresAtUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
        var appUrl = Uri.TryCreate(_options.AppBaseUrl, UriKind.Absolute, out var parsedAppUrl) &&
                     parsedAppUrl.Scheme is "https" or "http"
            ? $"{parsedAppUrl.ToString().TrimEnd('/')}/accept-invitation"
            : null;

        var plainLines = new List<string>
        {
            "Hello,",
            string.Empty,
            $"You have been invited to join HeapCare as: {roleLabel}.",
            string.Empty,
        };
        if (!string.IsNullOrWhiteSpace(message.TemporaryPassword))
        {
            var loginName = string.IsNullOrWhiteSpace(message.Username) ? safeTo : message.Username.Trim();
            plainLines.Add("First-Time Sign-In Credentials:");
            plainLines.Add($"  Username / Email: {loginName}");
            plainLines.Add($"  Temporary Password: {message.TemporaryPassword}");
            plainLines.Add("  (You will be prompted to create your own new password on first sign-in.)");
            plainLines.Add(string.Empty);
        }
        plainLines.Add($"Invitation ID: {message.InvitationId}");
        plainLines.Add($"One-Time Invitation Token: {message.InvitationSecret}");
        plainLines.Add($"Expires: {expiresFormatted}");
        if (appUrl is not null)
        {
            plainLines.Add(string.Empty);
            plainLines.Add($"Sign in at: {appUrl}");
        }
        plainLines.Add(string.Empty);
        plainLines.Add("Keep this one-time invitation token private. Do not forward this email.");
        plainLines.Add("Acceptance binds to your verified sign-in identity.");
        plainLines.Add(string.Empty);
        plainLines.Add("— HeapCare Platform");
        var plainText = string.Join("\n", plainLines);

        var credsHtml = !string.IsNullOrWhiteSpace(message.TemporaryPassword)
            ? "<div style=\"background:#f3faf8;border:1px solid #b9e4d9;border-radius:8px;padding:14px 16px;margin:16px 0;\">" +
              "<div style=\"font-size:11px;color:#0f5c4e;text-transform:uppercase;letter-spacing:.05em;font-weight:700;\">First-Time Sign-In Credentials</div>" +
              $"<div style=\"margin-top:6px;font-size:13.5px;color:#102e3a;\"><strong>Username / Email:</strong> {WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(message.Username) ? safeTo : message.Username.Trim())}</div>" +
              $"<div style=\"margin-top:4px;font-size:13.5px;color:#102e3a;\"><strong>Temporary Password:</strong> <code style=\"background:#e4f4f0;padding:2px 6px;border-radius:4px;font-weight:700;\">{WebUtility.HtmlEncode(message.TemporaryPassword)}</code></div>" +
              "<div style=\"font-size:12px;color:#3d665f;margin-top:6px;\">You will be asked to create your own new password on your first sign-in.</div>" +
              "</div>"
            : string.Empty;

        var linkHtml = appUrl is not null
            ? $"<p style=\"margin:18px 0;\"><a href=\"{WebUtility.HtmlEncode(appUrl)}\" style=\"display:inline-block;padding:11px 20px;background:#102e3a;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;\">Open HeapCare to Accept</a></p>"
            : string.Empty;

        var htmlText =
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1.0\"></head>" +
            "<body style=\"margin:0;padding:24px;background:#f4f7fb;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Arial,sans-serif;\">" +
            "<table role=\"presentation\" style=\"max-width:620px;margin:0 auto;width:100%;background:#ffffff;border:1px solid #dce3ee;border-radius:10px;overflow:hidden;\">" +
            "<tr><td style=\"background:linear-gradient(135deg,#102e3a,#14506b);padding:20px 24px;color:#ffffff;\">" +
            "<div style=\"font-size:11px;letter-spacing:.08em;text-transform:uppercase;color:#62d7c2;font-weight:700;\">HeapCare · Tenant Invitation</div>" +
            $"<h1 style=\"margin:6px 0 0;font-size:20px;font-weight:700;\">{WebUtility.HtmlEncode(safeSubject)}</h1></td></tr>" +
            "<tr><td style=\"padding:24px;color:#1e293b;font-size:14px;line-height:1.6;\">" +
            $"<p style=\"margin:0 0 12px;\">You have been invited to join HeapCare as <strong>{WebUtility.HtmlEncode(roleLabel)}</strong>.</p>" +
            credsHtml +
            "<div style=\"background:#f0f6fc;border:1px solid #cfe0f3;border-radius:8px;padding:14px 16px;margin:16px 0;\">" +
            $"<div style=\"font-size:11px;color:#475569;text-transform:uppercase;letter-spacing:.05em;\">One-Time Invitation Token</div>" +
            $"<div style=\"font-family:monospace;font-size:14px;font-weight:700;color:#102e3a;margin-top:4px;word-break:break-all;\">{WebUtility.HtmlEncode(message.InvitationSecret)}</div>" +
            $"<div style=\"font-size:12px;color:#64748b;margin-top:8px;\">Invitation ID: {WebUtility.HtmlEncode(message.InvitationId.ToString())} · Expires: {WebUtility.HtmlEncode(expiresFormatted)}</div>" +
            "</div>" +
            linkHtml +
            "<p style=\"margin:14px 0 0;color:#64748b;font-size:12px;\">Keep this single-use token private. Acceptance binds to your verified sign-in identity.</p>" +
            "</td></tr>" +
            "<tr><td style=\"background:#f8fafc;border-top:1px solid #e2e8f0;padding:12px 24px;font-size:12px;color:#64748b;\">HeapCare Hospital Management System · Automated invitation email</td></tr>" +
            "</table></body></html>";

        var boundary = $"heapcare_{Guid.NewGuid():N}";
        var sb = new StringBuilder();
        sb.Append($"From: \"{safeFromName}\" <{safeFrom}>\r\n");
        sb.Append($"To: {safeTo}\r\n");
        sb.Append($"Subject: {EncodeRfc2047IfNeeded(safeSubject)}\r\n");
        sb.Append("MIME-Version: 1.0\r\n");
        sb.Append($"Content-Type: multipart/alternative; boundary=\"{boundary}\"\r\n\r\n");
        sb.Append($"--{boundary}\r\n");
        sb.Append("Content-Type: text/plain; charset=\"UTF-8\"\r\n");
        sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(plainText), Base64FormattingOptions.InsertLineBreaks));
        sb.Append($"\r\n--{boundary}\r\n");
        sb.Append("Content-Type: text/html; charset=\"UTF-8\"\r\n");
        sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        sb.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(htmlText), Base64FormattingOptions.InsertLineBreaks));
        sb.Append($"\r\n--{boundary}--\r\n");

        return EncodeBase64Url(Encoding.UTF8.GetBytes(sb.ToString()));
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
        {
            return (true, _cachedAccessToken, null);
        }

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(_cachedAccessToken) && _accessTokenExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(1))
            {
                return (true, _cachedAccessToken, null);
            }

            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _options.ClientId,
                ["client_secret"] = _options.ClientSecret,
                ["refresh_token"] = _options.RefreshToken,
                ["grant_type"] = "refresh_token"
            });

            using var response = await httpClient.PostAsync(_options.TokenEndpoint, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                logger.LogError("Gmail OAuth token refresh failed with HTTP {StatusCode}.", statusCode);
                return (false, null, $"OAUTH_HTTP_{statusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("access_token", out var tokenProp) ||
                string.IsNullOrWhiteSpace(tokenProp.GetString()))
            {
                logger.LogError("Gmail OAuth token response did not contain an access_token.");
                return (false, null, "OAUTH_INVALID_RESPONSE");
            }

            var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var expProp) && expProp.TryGetInt32(out var secs)
                ? secs
                : 3600;

            _cachedAccessToken = tokenProp.GetString();
            _accessTokenExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn));
            return (true, _cachedAccessToken, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError("Gmail OAuth token refresh transport error: {ExceptionType}.", ex.GetType().Name);
            return (false, null, "OAUTH_TRANSPORT_ERROR");
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    public static string SanitizeHeaderValue(string? value, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(Math.Min(value.Length, maxLength));
        foreach (var ch in value.Trim())
        {
            if (ch is '\r' or '\n' || char.IsControl(ch)) continue;
            sb.Append(ch);
            if (sb.Length >= maxLength) break;
        }
        return sb.ToString().Trim();
    }

    private static string SanitizeEmailAddress(string? value)
    {
        var cleaned = SanitizeHeaderValue(value, 254);
        if (string.IsNullOrWhiteSpace(cleaned) || !MailAddress.TryCreate(cleaned, out var parsed) || parsed.Address != cleaned)
            throw new ArgumentException("Invalid email address.", nameof(value));
        return parsed.Address;
    }

    private static string EncodeRfc2047IfNeeded(string value) =>
        value.All(c => c >= 32 && c <= 126)
            ? value
            : $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(value))}?=";

    private static string EncodeBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
