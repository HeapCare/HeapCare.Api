using System.Net;
using System.Text;
using HeapCare.Application.Identity;
using HeapCare.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using Xunit;

namespace HeapCare.UnitTests;

public sealed class SelfServicePasswordTests
{
    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Uri, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri?.ToString() ?? string.Empty, body));
            return responder(request);
        }
    }

    private static KeycloakIdentityProviderAdministration CreateSut(StubHttpMessageHandler handler, bool configured = true)
    {
        var opts = Options.Create(new KeycloakAdminOptions
        {
            Enabled = configured,
            BaseUrl = "http://keycloak.localhost:8082",
            Realm = "compilecare",
            ExpectedIssuer = "http://keycloak.localhost:8082/realms/compilecare",
            AdminUsername = "admin",
            AdminPassword = "synthetic-admin-password"
        });
        return new KeycloakIdentityProviderAdministration(new HttpClient(handler), opts);
    }

    [Fact]
    public async Task ChangeOwnPassword_RejectsWeakPassword_WithoutCallingKeycloak()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var sut = CreateSut(handler);

        var res = await sut.ChangeOwnPasswordAsync(
            new ExternalIdentityReference("http://keycloak.localhost:8082/realms/compilecare", "user-123"),
            "weak",
            CancellationToken.None);

        Assert.False(res.IsSuccess);
        Assert.Equal("password_policy_not_met", res.ErrorCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ChangeOwnPassword_StrongPassword_CallsResetPasswordWithNonTemporaryCredential()
    {
        var handler = new StubHttpMessageHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/protocol/openid-connect/token", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"access_token\":\"tok\",\"expires_in\":300}", Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        var sut = CreateSut(handler);

        var res = await sut.ChangeOwnPasswordAsync(
            new ExternalIdentityReference("http://keycloak.localhost:8082/realms/compilecare", "user-123"),
            "StrongPass#2026!",
            CancellationToken.None);

        Assert.True(res.IsSuccess);
        Assert.Equal(IdentityProviderOperationOutcomes.Succeeded, res.Outcome);
        Assert.Contains(handler.Requests, r =>
            r.Method == HttpMethod.Put &&
            r.Uri.EndsWith("/admin/realms/compilecare/users/user-123/reset-password", StringComparison.Ordinal) &&
            r.Body!.Contains("\"temporary\":false", StringComparison.Ordinal));
    }
}
