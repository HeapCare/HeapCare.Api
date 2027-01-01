using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HeapCare.Application.Identity;
using Microsoft.Extensions.Options;

namespace HeapCare.Infrastructure.Identity;

/// <summary>
/// Local-first Keycloak administration adapter. All credentials are supplied
/// from configuration and never persisted or logged. No email or password
/// operation is performed by HeapCare.
/// </summary>
public sealed class KeycloakIdentityProviderAdministration(
    HttpClient httpClient,
    IOptions<KeycloakAdminOptions> options) : IIdentityProviderAdministration, IInvitedUserProvisioner, IPasswordResetIdentityLookup
{
    private readonly KeycloakAdminOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);
    private string? _cachedAdminToken;
    private DateTimeOffset _adminTokenExpiresAtUtc = DateTimeOffset.MinValue;

    private bool IsConfigured =>
        _options.Enabled &&
        Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var baseUri) &&
        (baseUri.Scheme == Uri.UriSchemeHttps || baseUri.Scheme == Uri.UriSchemeHttp) &&
        !string.IsNullOrWhiteSpace(_options.Realm) &&
        !string.IsNullOrWhiteSpace(_options.AdminUsername) &&
        !string.IsNullOrWhiteSpace(_options.AdminPassword) &&
        Uri.TryCreate(_options.ExpectedIssuer, UriKind.Absolute, out _);

    public IdentityProviderCapabilities GetCapabilities()
    {
        var configured = IsConfigured;
        return new IdentityProviderCapabilities(
            _options.ProviderName,
            configured,
            CanReadIdentityStatus: configured,
            CanEnableDisableIdentity: configured,
            CanRevokeSessions: configured,
            CanInitiatePasswordRecovery: false,
            CanSendInvitations: false,
            AccessTokenRevocationSemantics:
                "Provider sessions and refresh-token sessions can be revoked. Already-issued self-contained API access tokens may remain valid until expiry.");
    }

    public async Task<IdentityProviderOperationResult<ExternalIdentityStatus>> GetIdentityStatusAsync(
        ExternalIdentityReference identity,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return IdentityProviderOperationResult<ExternalIdentityStatus>.Unsupported(
                "keycloak_admin_not_configured");
        if (!IsValidIdentity(identity))
            return IdentityProviderOperationResult<ExternalIdentityStatus>.Failed(
                "identity_reference_invalid");

        var (response, errorCode) = await SendAdminRequestAsync(
            HttpMethod.Get,
            UserPath(identity.Subject),
            content: null,
            cancellationToken);
        if (response is null)
            return IdentityProviderOperationResult<ExternalIdentityStatus>.Failed(errorCode!);

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                return IdentityProviderOperationResult<ExternalIdentityStatus>.NotFound();
            if (!response.IsSuccessStatusCode)
                return IdentityProviderOperationResult<ExternalIdentityStatus>.Failed(
                    MapProviderError(response.StatusCode));

            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                if (!document.RootElement.TryGetProperty("enabled", out var enabled) ||
                    (enabled.ValueKind != JsonValueKind.True && enabled.ValueKind != JsonValueKind.False))
                {
                    return IdentityProviderOperationResult<ExternalIdentityStatus>.Failed(
                        "provider_identity_status_invalid");
                }

                return IdentityProviderOperationResult<ExternalIdentityStatus>.Success(
                    new ExternalIdentityStatus(
                        _options.ProviderName,
                        identity.Issuer,
                        identity.Subject,
                        enabled.GetBoolean(),
                        DateTimeOffset.UtcNow));
            }
            catch (JsonException)
            {
                return IdentityProviderOperationResult<ExternalIdentityStatus>.Failed(
                    "provider_identity_response_invalid");
            }
        }
    }

    public async Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> SetIdentityEnabledAsync(
        ExternalIdentityReference identity,
        bool enabled,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Unsupported(
                "keycloak_admin_not_configured");
        if (!IsValidIdentity(identity))
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                "identity_reference_invalid");

        var (getResponse, getError) = await SendAdminRequestAsync(
            HttpMethod.Get,
            UserPath(identity.Subject),
            content: null,
            cancellationToken);
        if (getResponse is null)
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(getError!);

        JsonNode? representation;
        using (getResponse)
        {
            if (getResponse.StatusCode == HttpStatusCode.NotFound)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.NotFound();
            if (!getResponse.IsSuccessStatusCode)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                    MapProviderError(getResponse.StatusCode));

            try
            {
                var json = await getResponse.Content.ReadAsStringAsync(cancellationToken);
                representation = JsonNode.Parse(json);
            }
            catch (JsonException)
            {
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                    "provider_identity_response_invalid");
            }
        }

        if (representation is not JsonObject userObject ||
            userObject["enabled"] is not JsonValue enabledNode ||
            !enabledNode.TryGetValue<bool>(out var currentEnabled))
        {
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                "provider_identity_status_invalid");
        }

        if (currentEnabled == enabled)
        {
            var already = CreateReceipt(identity, "AlreadyInDesiredState",
                enabled ? "Provider identity is already enabled." : "Provider identity is already disabled.");
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.AlreadyInDesiredState(already);
        }

        userObject["enabled"] = enabled;
        using var requestContent = new StringContent(
            userObject.ToJsonString(),
            Encoding.UTF8,
            "application/json");
        var (putResponse, putError) = await SendAdminRequestAsync(
            HttpMethod.Put,
            UserPath(identity.Subject),
            requestContent,
            cancellationToken);
        if (putResponse is null)
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(putError!);

        using (putResponse)
        {
            if (putResponse.StatusCode == HttpStatusCode.NotFound)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.NotFound();
            if (!putResponse.IsSuccessStatusCode)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                    MapProviderError(putResponse.StatusCode));
        }

        var receipt = CreateReceipt(
            identity,
            IdentityProviderOperationOutcomes.Succeeded,
            enabled ? "Provider identity enabled." : "Provider identity disabled.");
        return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Success(receipt);
    }

    public async Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> RevokeSessionsAsync(
        ExternalIdentityReference identity,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Unsupported(
                "keycloak_admin_not_configured");
        if (!IsValidIdentity(identity))
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                "identity_reference_invalid");

        var (response, errorCode) = await SendAdminRequestAsync(
            HttpMethod.Post,
            $"{UserPath(identity.Subject)}/logout",
            content: null,
            cancellationToken);
        if (response is null)
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(errorCode!);

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.NotFound();
            if (!response.IsSuccessStatusCode)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                    MapProviderError(response.StatusCode));
        }

        return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Success(
            CreateReceipt(
                identity,
                IdentityProviderOperationOutcomes.Succeeded,
                "The identity provider confirmed session and refresh-token session revocation. Existing self-contained API access tokens may remain valid until expiry."));
    }

    public Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> InitiatePasswordRecoveryAsync(
        ExternalIdentityReference identity,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsConfigured)
            return Task.FromResult(
                IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Unsupported(
                    "keycloak_admin_not_configured"));

        if (!IsValidIdentity(identity))
            return Task.FromResult(
                IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                    "identity_reference_invalid"));

        // Local Keycloak has no configured SMTP/action-email delivery. Do not
        // trigger an endpoint that may succeed at the provider but fail to deliver.
        return Task.FromResult(
            IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Unsupported(
                "password_recovery_delivery_not_configured"));
    }

    public async Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> ChangeOwnPasswordAsync(
        ExternalIdentityReference identity,
        string newPassword,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Unsupported(
                "keycloak_admin_not_configured");

        if (!IsValidIdentity(identity))
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                "identity_reference_invalid");

        if (!IsStrongPassword(newPassword))
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                "password_policy_not_met");

        using var content = new StringContent(
            JsonSerializer.Serialize(new
            {
                type = "password",
                value = newPassword,
                temporary = false
            }),
            Encoding.UTF8,
            "application/json");

        var (response, errorCode) = await SendAdminRequestAsync(
            HttpMethod.Put,
            $"{UserPath(identity.Subject)}/reset-password",
            content,
            cancellationToken);

        if (response is null)
            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                errorCode ?? "provider_unavailable");

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.NotFound();

            if (!response.IsSuccessStatusCode)
                return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Failed(
                    MapProviderError(response.StatusCode));

            return IdentityProviderOperationResult<IdentityProviderOperationReceipt>.Success(
                CreateReceipt(
                    identity,
                    IdentityProviderOperationOutcomes.Succeeded,
                    "Password updated via self-service portal."));
        }
    }

    public bool IsEnabled => IsConfigured;

    public async Task<ExternalIdentityReference?> FindIdentityByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            return null;

        var normalizedEmail = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedEmail))
            return null;

        var usersBase = $"/admin/realms/{Uri.EscapeDataString(_options.Realm)}/users";
        var (lookupResponse, _) = await SendAdminRequestAsync(
            HttpMethod.Get,
            $"{usersBase}?email={Uri.EscapeDataString(normalizedEmail)}&exact=true",
            content: null,
            cancellationToken);

        if (lookupResponse is null)
            return null;

        using (lookupResponse)
        {
            if (!lookupResponse.IsSuccessStatusCode)
                return null;

            var body = await lookupResponse.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "[]" : body);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
                return null;

            foreach (var user in doc.RootElement.EnumerateArray())
            {
                if (user.TryGetProperty("id", out var idProp) && !string.IsNullOrWhiteSpace(idProp.GetString()))
                {
                    var enabled = !user.TryGetProperty("enabled", out var enabledProp) || enabledProp.GetBoolean();
                    if (!enabled)
                        return null;

                    return new ExternalIdentityReference(
                        _options.ExpectedIssuer.TrimEnd('/'),
                        idProp.GetString()!);
                }
            }

            return null;
        }
    }

    public async Task<InvitedUserProvisionResult> EnsureInvitedUserAsync(
        string email,
        string temporaryPassword,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            return new InvitedUserProvisionResult(false, false, "NotConfigured", ErrorCode: "keycloak_admin_not_configured");

        var normalizedEmail = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedEmail))
            return new InvitedUserProvisionResult(false, false, "Failed", ErrorCode: "invalid_email");

        if (!IsStrongPassword(temporaryPassword))
            return new InvitedUserProvisionResult(false, false, "Failed", ErrorCode: "password_policy_not_met");

        var usersBase = $"/admin/realms/{Uri.EscapeDataString(_options.Realm)}/users";
        var (lookupResponse, lookupError) = await SendAdminRequestAsync(
            HttpMethod.Get,
            $"{usersBase}?email={Uri.EscapeDataString(normalizedEmail)}&exact=true",
            content: null,
            cancellationToken);

        if (lookupResponse is null)
            return new InvitedUserProvisionResult(false, false, "Failed", ErrorCode: lookupError ?? "provider_unavailable");

        using (lookupResponse)
        {
            if (!lookupResponse.IsSuccessStatusCode)
                return new InvitedUserProvisionResult(false, false, "Failed", ErrorCode: MapProviderError(lookupResponse.StatusCode));

            var body = await lookupResponse.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "[]" : body);
            if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
            {
                // Never overwrite or reset the password of an existing Keycloak account.
                return new InvitedUserProvisionResult(false, true, "AlreadyExists", Username: normalizedEmail);
            }
        }

        using var createContent = new StringContent(
            JsonSerializer.Serialize(new
            {
                username = normalizedEmail,
                email = normalizedEmail,
                emailVerified = true,
                enabled = true,
                requiredActions = new[] { "UPDATE_PASSWORD" },
                credentials = new[]
                {
                    new
                    {
                        type = "password",
                        value = temporaryPassword,
                        temporary = true
                    }
                }
            }),
            Encoding.UTF8,
            "application/json");

        var (createResponse, createError) = await SendAdminRequestAsync(
            HttpMethod.Post,
            usersBase,
            createContent,
            cancellationToken);

        if (createResponse is null)
            return new InvitedUserProvisionResult(false, false, "Failed", ErrorCode: createError ?? "provider_unavailable");

        using (createResponse)
        {
            if (createResponse.StatusCode == HttpStatusCode.Conflict)
                return new InvitedUserProvisionResult(false, true, "AlreadyExists", Username: normalizedEmail);

            if (!createResponse.IsSuccessStatusCode)
                return new InvitedUserProvisionResult(false, false, "Failed", ErrorCode: MapProviderError(createResponse.StatusCode));

            return new InvitedUserProvisionResult(true, false, "Provisioned", Username: normalizedEmail);
        }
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

    private bool IsValidIdentity(ExternalIdentityReference? identity) =>
        identity is not null &&
        !string.IsNullOrWhiteSpace(identity.Issuer) &&
        string.Equals(identity.Issuer, _options.ExpectedIssuer.TrimEnd('/'), StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(identity.Subject) &&
        identity.Subject.Length <= 255;

    private string UserPath(string subject) =>
        $"/admin/realms/{Uri.EscapeDataString(_options.Realm)}/users/{Uri.EscapeDataString(subject)}";

    private IdentityProviderOperationReceipt CreateReceipt(
        ExternalIdentityReference identity,
        string outcome,
        string description) =>
        new(
            _options.ProviderName,
            identity.Issuer,
            identity.Subject,
            outcome,
            DateTimeOffset.UtcNow,
            description);

    private async Task<(HttpResponseMessage? Response, string? ErrorCode)> SendAdminRequestAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        var accessToken = await GetAdminAccessTokenAsync(cancellationToken);
        if (accessToken.Token is null)
            return (null, accessToken.ErrorCode);

        try
        {
            using var request = new HttpRequestMessage(
                method,
                $"{_options.BaseUrl.TrimEnd('/')}{path}");
            request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken.Token);
            request.Content = content;

            var response = await httpClient.SendAsync(request, cancellationToken);
            return (response, null);
        }
        catch (HttpRequestException)
        {
            return (null, "provider_unavailable");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, "provider_timeout");
        }
    }

    private async Task<(string? Token, string? ErrorCode)> GetAdminAccessTokenAsync(
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(_cachedAdminToken) &&
            _adminTokenExpiresAtUtc > now.AddSeconds(10))
            return (_cachedAdminToken, null);

        await _tokenGate.WaitAsync(cancellationToken);
        try
        {
            now = DateTimeOffset.UtcNow;
            if (!string.IsNullOrWhiteSpace(_cachedAdminToken) &&
                _adminTokenExpiresAtUtc > now.AddSeconds(10))
                return (_cachedAdminToken, null);

            try
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{_options.BaseUrl.TrimEnd('/')}/realms/master/protocol/openid-connect/token")
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = "password",
                        ["client_id"] = "admin-cli",
                        ["username"] = _options.AdminUsername,
                        ["password"] = _options.AdminPassword
                    })
                };

                using var response = await httpClient.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                    return (null, MapProviderError(response.StatusCode));

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                if (!document.RootElement.TryGetProperty("access_token", out var token) ||
                    token.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(token.GetString()))
                    return (null, "provider_admin_token_missing");

                var expiresIn = document.RootElement.TryGetProperty("expires_in", out var expiresElement) &&
                                expiresElement.TryGetInt32(out var parsedExpires)
                    ? Math.Max(20, parsedExpires)
                    : 60;
                _cachedAdminToken = token.GetString();
                _adminTokenExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(expiresIn - 10);
                return (_cachedAdminToken, null);
            }
            catch (HttpRequestException)
            {
                return (null, "provider_unavailable");
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (null, "provider_timeout");
            }
            catch (JsonException)
            {
                return (null, "provider_admin_response_invalid");
            }
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    private static string MapProviderError(HttpStatusCode statusCode) =>
        statusCode switch
        {
            HttpStatusCode.NotFound => "identity_not_found",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "provider_admin_authentication_failed",
            HttpStatusCode.TooManyRequests => "provider_rate_limited",
            _ when (int)statusCode >= 500 => "provider_unavailable",
            _ => "provider_operation_failed"
        };
}
