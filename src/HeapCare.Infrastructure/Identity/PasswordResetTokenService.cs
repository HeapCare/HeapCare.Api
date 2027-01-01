using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HeapCare.Application.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace HeapCare.Infrastructure.Identity;

/// <summary>
/// Issues and verifies short-lived (30 minute), single-use, HMAC-SHA256 signed password reset tokens.
/// Uses an explicit PasswordReset:SigningKey if configured, otherwise derives a key from the configured
/// Keycloak administration settings so no extra environment variable is required.
/// </summary>
public sealed class PasswordResetTokenService : IPasswordResetTokenService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(30);
    private readonly byte[] _signingKey;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _consumedNonces = new(StringComparer.Ordinal);

    public PasswordResetTokenService(
        IConfiguration configuration,
        IOptions<KeycloakAdminOptions> keycloakOptions)
    {
        var explicitKey = configuration["PasswordReset:SigningKey"];
        if (!string.IsNullOrWhiteSpace(explicitKey))
        {
            _signingKey = SHA256.HashData(Encoding.UTF8.GetBytes(explicitKey));
            return;
        }

        var kc = keycloakOptions.Value;
        var seed = !string.IsNullOrWhiteSpace(kc.AdminPassword)
            ? $"{kc.AdminPassword}|{kc.Realm}|{kc.ExpectedIssuer}|heapcare-pwd-reset-v1"
            : Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _signingKey = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
    }

    public string IssueToken(
        ExternalIdentityReference identity,
        string email,
        out DateTimeOffset expiresAtUtc)
    {
        PruneExpiredNonces();
        expiresAtUtc = DateTimeOffset.UtcNow.Add(TokenLifetime);
        var payload = new ResetPayload(
            identity.Issuer,
            identity.Subject,
            email.Trim().ToLowerInvariant(),
            expiresAtUtc.ToUnixTimeSeconds(),
            Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));

        var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        var payloadB64 = Base64UrlEncode(payloadBytes);
        var signature = ComputeHmac(payloadB64);
        return $"{payloadB64}.{Base64UrlEncode(signature)}";
    }

    public bool TryValidate(
        string token,
        out ExternalIdentityReference? identity,
        out string? email,
        out DateTimeOffset expiresAtUtc)
    {
        identity = null;
        email = null;
        expiresAtUtc = DateTimeOffset.MinValue;

        if (!TryParsePayload(token, out var payload) || payload is null)
            return false;

        var exp = DateTimeOffset.FromUnixTimeSeconds(payload.Exp);
        if (exp <= DateTimeOffset.UtcNow)
            return false;

        if (_consumedNonces.ContainsKey(payload.Nonce))
            return false;

        identity = new ExternalIdentityReference(payload.Iss, payload.Sub);
        email = payload.Email;
        expiresAtUtc = exp;
        return true;
    }

    public bool TryValidateAndConsume(
        string token,
        out ExternalIdentityReference? identity,
        out string? email)
    {
        identity = null;
        email = null;

        if (!TryParsePayload(token, out var payload) || payload is null)
            return false;

        var exp = DateTimeOffset.FromUnixTimeSeconds(payload.Exp);
        if (exp <= DateTimeOffset.UtcNow)
            return false;

        PruneExpiredNonces();
        if (!_consumedNonces.TryAdd(payload.Nonce, exp))
            return false;

        identity = new ExternalIdentityReference(payload.Iss, payload.Sub);
        email = payload.Email;
        return true;
    }

    private bool TryParsePayload(string? token, out ResetPayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var dotIndex = token.IndexOf('.');
        if (dotIndex <= 0 || dotIndex != token.LastIndexOf('.'))
            return false;

        var payloadB64 = token[..dotIndex];
        var sigB64 = token[(dotIndex + 1)..];
        if (!TryBase64UrlDecode(sigB64, out var providedSig))
            return false;

        var expectedSig = ComputeHmac(payloadB64);
        if (providedSig.Length != expectedSig.Length ||
            !CryptographicOperations.FixedTimeEquals(providedSig, expectedSig))
            return false;

        if (!TryBase64UrlDecode(payloadB64, out var payloadBytes))
            return false;

        try
        {
            var parsed = JsonSerializer.Deserialize<ResetPayload>(payloadBytes);
            if (parsed is null ||
                string.IsNullOrWhiteSpace(parsed.Iss) ||
                string.IsNullOrWhiteSpace(parsed.Sub) ||
                string.IsNullOrWhiteSpace(parsed.Email) ||
                string.IsNullOrWhiteSpace(parsed.Nonce))
                return false;

            payload = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private byte[] ComputeHmac(string payloadB64)
    {
        using var hmac = new HMACSHA256(_signingKey);
        return hmac.ComputeHash(Encoding.ASCII.GetBytes(payloadB64));
    }

    private void PruneExpiredNonces()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in _consumedNonces)
        {
            if (entry.Value <= now)
                _consumedNonces.TryRemove(entry.Key, out _);
        }
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryBase64UrlDecode(string input, out byte[] bytes)
    {
        bytes = [];
        try
        {
            var padded = input.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 2: padded += "=="; break;
                case 3: padded += "="; break;
                case 1: return false;
            }
            bytes = Convert.FromBase64String(padded);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private sealed record ResetPayload(string Iss, string Sub, string Email, long Exp, string Nonce);
}
