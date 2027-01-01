namespace HeapCare.Application.Identity;

public sealed record PasswordResetEmailMessage(
    string RecipientEmail,
    string ResetUrl,
    DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Looks up an external identity reference by exact email address for self-service password reset.
/// </summary>
public interface IPasswordResetIdentityLookup
{
    bool IsEnabled { get; }

    Task<ExternalIdentityReference?> FindIdentityByEmailAsync(
        string email,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Issues and validates short-lived, single-use, HMAC-signed password reset tokens.
/// Never logs raw tokens or signing keys.
/// </summary>
public interface IPasswordResetTokenService
{
    string IssueToken(
        ExternalIdentityReference identity,
        string email,
        out DateTimeOffset expiresAtUtc);

    bool TryValidate(
        string token,
        out ExternalIdentityReference? identity,
        out string? email,
        out DateTimeOffset expiresAtUtc);

    bool TryValidateAndConsume(
        string token,
        out ExternalIdentityReference? identity,
        out string? email);
}
