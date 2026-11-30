using System.Net;
using System.Net.Http.Headers;
using System.Text;
using HeapCare.Application.Identity;
using HeapCare.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using Xunit;

namespace HeapCare.UnitTests;

public sealed class KeycloakIdentityProviderAdministrationTests
{
    private const string Issuer = "https://identity.example.test/realms/heapcare";
    private static readonly ExternalIdentityReference Identity = new(Issuer, "external-subject-1");

    [Fact]
    public void GetCapabilities_WhenNotConfigured_ReportsNoProviderAdministrationCapabilities()
    {
        var handler = new StubHandler((_, _) =>
            throw new InvalidOperationException("An unconfigured provider must not make an HTTP request."));
        var provider = CreateProvider(handler, enabled: false);

        var capabilities = provider.GetCapabilities();

        Assert.False(capabilities.IsConfigured);
        Assert.False(capabilities.CanReadIdentityStatus);
        Assert.False(capabilities.CanEnableDisableIdentity);
        Assert.False(capabilities.CanRevokeSessions);
        Assert.False(capabilities.CanInitiatePasswordRecovery);
        Assert.False(capabilities.CanSendInvitations);
    }

    [Fact]
    public async Task GetIdentityStatus_RejectsAnIssuerThatDoesNotMatchConfiguredAuthority()
    {
        var handler = new StubHandler((_, _) =>
            throw new InvalidOperationException("An issuer mismatch must fail before provider access."));
        var provider = CreateProvider(handler);
        var result = await provider.GetIdentityStatusAsync(
            new ExternalIdentityReference("https://other.example.test/realms/heapcare", Identity.Subject),
            CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Failed, result.Outcome);
        Assert.Equal("identity_reference_invalid", result.ErrorCode);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task GetIdentityStatus_ReadsOnlyTheProviderEnabledFlag()
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token"}"""));

            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("admin-access-token", request.Headers.Authorization?.Parameter);
            Assert.EndsWith("/admin/realms/heapcare/users/external-subject-1", request.RequestUri.AbsolutePath);
            return Task.FromResult(Json(HttpStatusCode.OK, """{"id":"external-subject-1","username":"safe-user","enabled":false,"email":"private@example.test"}"""));
        });
        var provider = CreateProvider(handler);

        var result = await provider.GetIdentityStatusAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Succeeded, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.False(result.Value!.IsEnabled);
        Assert.Equal(Issuer, result.Value.Issuer);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task SetIdentityEnabled_ChangesOnlyEnabledAndPreservesOtherProviderFields()
    {
        string? updateBody = null;
        var handler = new StubHandler(async (request, cancellationToken) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, """{"access_token":"admin-access-token"}""");

            if (request.Method == HttpMethod.Get)
                return Json(HttpStatusCode.OK, """{"id":"external-subject-1","username":"safe-user","enabled":false,"email":"private@example.test","attributes":{"department":["one"]}}""");

            Assert.Equal(HttpMethod.Put, request.Method);
            updateBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        var provider = CreateProvider(handler);

        var result = await provider.SetIdentityEnabledAsync(Identity, enabled: true, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Succeeded, result.Outcome);
        Assert.NotNull(updateBody);
        using var document = System.Text.Json.JsonDocument.Parse(updateBody!);
        Assert.True(document.RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal("safe-user", document.RootElement.GetProperty("username").GetString());
        Assert.Equal("private@example.test", document.RootElement.GetProperty("email").GetString());
        Assert.Equal("one", document.RootElement.GetProperty("attributes").GetProperty("department")[0].GetString());
        Assert.Equal(3, handler.RequestCount);
    }

    [Fact]
    public async Task SetIdentityEnabled_WhenAlreadyInDesiredState_DoesNotUpdateProvider()
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token"}"""));

            Assert.Equal(HttpMethod.Get, request.Method);
            return Task.FromResult(Json(HttpStatusCode.OK, """{"id":"external-subject-1","enabled":true}"""));
        });
        var provider = CreateProvider(handler);

        var result = await provider.SetIdentityEnabledAsync(Identity, enabled: true, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.AlreadyInDesiredState, result.Outcome);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task RevokeSessions_ReportsSuccessOnlyAfterKeycloakConfirms()
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token"}"""));

            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.EndsWith("/admin/realms/heapcare/users/external-subject-1/logout", request.RequestUri.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });
        var provider = CreateProvider(handler);

        var result = await provider.RevokeSessionsAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Succeeded, result.Outcome);
        Assert.Contains("may remain valid until expiry", result.Value!.Description);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task PasswordRecovery_IsUnsupportedWhenLocalDeliveryIsNotConfigured()
    {
        var handler = new StubHandler((_, _) =>
            throw new InvalidOperationException("Unsupported password recovery must not call Keycloak."));
        var provider = CreateProvider(handler);

        var result = await provider.InitiatePasswordRecoveryAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Unsupported, result.Outcome);
        Assert.Equal("password_recovery_delivery_not_configured", result.ErrorCode);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task GetIdentityStatus_WhenProviderAdminAuthenticationIsRejected_ReportsAuthenticationFailure()
    {
        var handler = new StubHandler((request, _) =>
        {
            Assert.EndsWith("/realms/master/protocol/openid-connect/token", request.RequestUri!.AbsolutePath);
            return Task.FromResult(Json(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}"""));
        });
        var provider = CreateProvider(handler);

        var result = await provider.GetIdentityStatusAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Failed, result.Outcome);
        Assert.Equal("provider_admin_authentication_failed", result.ErrorCode);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task GetIdentityStatus_WhenProviderIsUnavailable_ReportsStableUnavailableCode()
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token","expires_in":300}"""));

            return Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, """{"error":"temporarily_unavailable"}"""));
        });
        var provider = CreateProvider(handler);

        var result = await provider.GetIdentityStatusAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Failed, result.Outcome);
        Assert.Equal("provider_unavailable", result.ErrorCode);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task GetIdentityStatus_WhenProviderRateLimitsTheRequest_ReportsRateLimitedCode()
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token","expires_in":300}"""));

            return Task.FromResult(Json(HttpStatusCode.TooManyRequests, """{"error":"slow_down"}"""));
        });
        var provider = CreateProvider(handler);

        var result = await provider.GetIdentityStatusAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Failed, result.Outcome);
        Assert.Equal("provider_rate_limited", result.ErrorCode);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task GetIdentityStatus_WhenProviderRequestTimesOut_ReportsTimeoutCode()
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token","expires_in":300}"""));

            throw new TaskCanceledException("The provider request timed out.");
        });
        var provider = CreateProvider(handler);

        var result = await provider.GetIdentityStatusAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Failed, result.Outcome);
        Assert.Equal("provider_timeout", result.ErrorCode);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task SetIdentityEnabled_WhenProviderAppliesChangeButResponseIsLost_RetryReconcilesWithoutDuplicateMutation()
    {
        var enabled = false;
        var updateCount = 0;
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token","expires_in":300}"""));

            if (request.Method == HttpMethod.Get)
                return Task.FromResult(Json(
                    HttpStatusCode.OK,
                    enabled
                        ? """{"id":"external-subject-1","enabled":true}"""
                        : """{"id":"external-subject-1","enabled":false}"""));

            Assert.Equal(HttpMethod.Put, request.Method);
            updateCount++;
            enabled = true;

            // Simulate Keycloak applying the requested state but the caller
            // losing the response. A safe retry must re-read current state.
            if (updateCount == 1)
                return Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, """{"error":"response_lost"}"""));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });
        var provider = CreateProvider(handler);

        var firstAttempt = await provider.SetIdentityEnabledAsync(Identity, enabled: true, CancellationToken.None);
        var retry = await provider.SetIdentityEnabledAsync(Identity, enabled: true, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Failed, firstAttempt.Outcome);
        Assert.Equal("provider_unavailable", firstAttempt.ErrorCode);
        Assert.Equal(IdentityProviderOperationOutcomes.AlreadyInDesiredState, retry.Outcome);
        Assert.Equal(1, updateCount);
        Assert.Equal(4, handler.RequestCount);
    }

    [Fact]
    public async Task AdminAccessToken_IsReusedAcrossProviderOperationsUntilItExpires()
    {
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/realms/master/protocol/openid-connect/token", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"access_token":"admin-access-token","expires_in":300}"""));

            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("admin-access-token", request.Headers.Authorization?.Parameter);
            if (request.Method == HttpMethod.Get && path.EndsWith("/admin/realms/heapcare/users/external-subject-1", StringComparison.Ordinal))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"id":"external-subject-1","enabled":true}"""));

            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.EndsWith("/admin/realms/heapcare/users/external-subject-1/logout", path);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });
        var provider = CreateProvider(handler);

        var status = await provider.GetIdentityStatusAsync(Identity, CancellationToken.None);
        var revoke = await provider.RevokeSessionsAsync(Identity, CancellationToken.None);

        Assert.Equal(IdentityProviderOperationOutcomes.Succeeded, status.Outcome);
        Assert.Equal(IdentityProviderOperationOutcomes.Succeeded, revoke.Outcome);
        Assert.Equal(3, handler.RequestCount);
    }

    private static KeycloakIdentityProviderAdministration CreateProvider(
        StubHandler handler,
        bool enabled = true)
    {
        var options = new KeycloakAdminOptions
        {
            Enabled = enabled,
            ProviderName = "Keycloak",
            BaseUrl = "https://identity.example.test",
            Realm = "heapcare",
            AdminUsername = "test-admin",
            AdminPassword = "not-a-real-secret",
            ExpectedIssuer = Issuer
        };
        return new KeycloakIdentityProviderAdministration(
            new HttpClient(handler),
            Options.Create(options));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            return handler(request, cancellationToken);
        }
    }
}
