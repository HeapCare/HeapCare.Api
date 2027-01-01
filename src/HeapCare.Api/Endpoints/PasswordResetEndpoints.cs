using System.Net.Mail;
using HeapCare.Application.Identity;
using HeapCare.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace HeapCare.Api.Endpoints;

public static class PasswordResetEndpoints
{
    private const string GenericAcceptedMessage =
        "If an active account exists for that email address, a password reset link has been sent.";

    public static IEndpointRouteBuilder MapPasswordResetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth")
            .WithTags("Authentication")
            .AllowAnonymous();

        group.MapPost("/forgot-password", async (
            ForgotPasswordRequest request,
            IPasswordResetIdentityLookup identityLookup,
            IPasswordResetTokenService tokenService,
            ITenantInvitationEmailSender emailSender,
            IOptions<ZohoMailOptions> zohoOptions,
            IOptions<GmailInvitationOptions> gmailOptions,
            HttpContext httpContext,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var logger = loggerFactory.CreateLogger("PasswordReset");
            var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(email))
                return Results.BadRequest(new { code = "email_required", message = "Please enter your email address." });

            if (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
                return Results.Ok(new { accepted = true, message = GenericAcceptedMessage });

            if (!identityLookup.IsEnabled || !emailSender.IsEnabled)
            {
                logger.LogWarning(
                    "Password reset requested while lookupEnabled={LookupEnabled} or emailEnabled={EmailEnabled}.",
                    identityLookup.IsEnabled,
                    emailSender.IsEnabled);
                return Results.Ok(new { accepted = true, message = GenericAcceptedMessage });
            }

            var identity = await identityLookup.FindIdentityByEmailAsync(email, cancellationToken);
            if (identity is null)
                return Results.Ok(new { accepted = true, message = GenericAcceptedMessage });

            var token = tokenService.IssueToken(identity, email, out var expiresAtUtc);
            var appBaseUrl = ResolveAppBaseUrl(zohoOptions.Value.AppBaseUrl, gmailOptions.Value.AppBaseUrl, httpContext);
            var resetUrl = $"{appBaseUrl.TrimEnd('/')}/reset-password?token={Uri.EscapeDataString(token)}";

            var result = await emailSender.SendPasswordResetAsync(
                new PasswordResetEmailMessage(email, resetUrl, expiresAtUtc),
                cancellationToken);

            if (!result.Succeeded)
                logger.LogWarning("Password reset email delivery failed with code {ErrorCode}.", result.ErrorCode);

            return Results.Ok(new { accepted = true, message = GenericAcceptedMessage });
        });

        group.MapPost("/reset-password", async (
            ResetPasswordRequest request,
            IPasswordResetTokenService tokenService,
            IIdentityProviderAdministration identityProvider,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Token))
                return Results.BadRequest(new { code = "invalid_or_expired_token", message = "The password reset link is invalid or has expired." });

            if (!tokenService.TryValidate(request.Token.Trim(), out var identity, out _, out _) || identity is null)
                return Results.BadRequest(new { code = "invalid_or_expired_token", message = "The password reset link is invalid or has expired." });

            if (!IsStrongPassword(request.NewPassword))
            {
                return Results.BadRequest(new
                {
                    code = "password_policy_not_met",
                    message = "Password must be 12–128 characters and include uppercase, lowercase, a number, and a special character."
                });
            }

            var updateResult = await identityProvider.ChangeOwnPasswordAsync(
                identity,
                request.NewPassword!,
                cancellationToken);

            if (updateResult.Outcome != IdentityProviderOperationOutcomes.Succeeded)
            {
                var status = updateResult.Outcome == IdentityProviderOperationOutcomes.Unsupported
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status400BadRequest;
                return Results.Json(
                    new
                    {
                        code = updateResult.ErrorCode ?? "password_reset_failed",
                        message = "Could not update your password. Please request a new reset link and try again."
                    },
                    statusCode: status);
            }

            tokenService.TryValidateAndConsume(request.Token.Trim(), out _, out _);

            return Results.Ok(new
            {
                succeeded = true,
                message = "Your password has been updated. You can now sign in with your new password."
            });
        });

        return app;
    }

    private static string ResolveAppBaseUrl(string? zohoBaseUrl, string? gmailBaseUrl, HttpContext httpContext)
    {
        if (Uri.TryCreate(zohoBaseUrl, UriKind.Absolute, out var zoho) && zoho.Scheme is "https" or "http")
            return zoho.ToString();
        if (Uri.TryCreate(gmailBaseUrl, UriKind.Absolute, out var gmail) && gmail.Scheme is "https" or "http")
            return gmail.ToString();

        var origin = httpContext.Request.Headers.Origin.FirstOrDefault();
        if (Uri.TryCreate(origin, UriKind.Absolute, out var originUri) && originUri.Scheme is "https" or "http")
            return originUri.ToString();

        return "https://app.heapcare.in";
    }

    private static bool IsStrongPassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 12 || password.Length > 128)
            return false;

        var hasUpper = false;
        var hasLower = false;
        var hasDigit = false;
        var hasSpecial = false;
        foreach (var ch in password)
        {
            if (char.IsUpper(ch)) hasUpper = true;
            else if (char.IsLower(ch)) hasLower = true;
            else if (char.IsDigit(ch)) hasDigit = true;
            else if (!char.IsWhiteSpace(ch)) hasSpecial = true;
        }
        return hasUpper && hasLower && hasDigit && hasSpecial;
    }

    public sealed record ForgotPasswordRequest(string? Email);
    public sealed record ResetPasswordRequest(string? Token, string? NewPassword);
}
