using System.Net;
using System.Text;
using System.Text.Json;
using HeapCare.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace HeapCare.UnitTests.Identity;

public sealed class InvitedUserProvisioningTests
{
    private static KeycloakIdentityProviderAdministration CreateSut(HttpMessageHandler handler) =>
        new(
            new HttpClient(handler),
            Options.Create(new KeycloakAdminOptions
            {
                Enabled = true,
                BaseUrl = "https://auth.example.com",
                Realm = "compilecare",
                AdminUsername = "admin",
                AdminPassword = "admin-password",
                ExpectedIssuer = "https://auth.example.com/realms/compilecare"
            }));

    [Fact]
    public async Task EnsureInvitedUserAsync_WhenUserDoesNotExist_CreatesWithTemporaryPasswordAndUpdatePasswordAction()
    {
        string? createBody = null;
        var calls = new List<(HttpMethod Method, string Path)>();

        var handler = new StubHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            calls.Add((req.Method, path));

            if (path.EndsWith("/token", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, new { access_token = "adm_tok", expires_in = 300 });
            }
            if (req.Method == HttpMethod.Get && path.EndsWith("/users", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, Array.Empty<object>());
            }
            if (req.Method == HttpMethod.Post && path.EndsWith("/users", StringComparison.Ordinal))
            {
                createBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.Created);
            }
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        });

        var sut = CreateSut(handler);
        var result = await sut.EnsureInvitedUserAsync("NewDoctor@Example.com", "Str0ng!TempPass99", CancellationToken.None);

        Assert.True(result.Provisioned);
        Assert.False(result.AlreadyExists);
        Assert.Equal("Provisioned", result.Status);
        Assert.Equal("newdoctor@example.com", result.Username);
        Assert.NotNull(createBody);

        using var doc = JsonDocument.Parse(createBody!);
        Assert.True(doc.RootElement.GetProperty("emailVerified").GetBoolean());
        Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal("UPDATE_PASSWORD", doc.RootElement.GetProperty("requiredActions")[0].GetString());
        Assert.True(doc.RootElement.GetProperty("credentials")[0].GetProperty("temporary").GetBoolean());
    }

    [Fact]
    public async Task EnsureInvitedUserAsync_WhenUserAlreadyExists_DoesNotOverwriteOrCreate()
    {
        var postUsersCalled = false;
        var handler = new StubHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/token", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, new { access_token = "adm_tok", expires_in = 300 });
            }
            if (req.Method == HttpMethod.Get && path.EndsWith("/users", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, new[] { new { id = "existing-id", email = "existing@example.com" } });
            }
            if (req.Method == HttpMethod.Post && path.EndsWith("/users", StringComparison.Ordinal))
            {
                postUsersCalled = true;
                return new HttpResponseMessage(HttpStatusCode.Created);
            }
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        });

        var sut = CreateSut(handler);
        var result = await sut.EnsureInvitedUserAsync("existing@example.com", "Str0ng!TempPass99", CancellationToken.None);

        Assert.False(result.Provisioned);
        Assert.True(result.AlreadyExists);
        Assert.Equal("AlreadyExists", result.Status);
        Assert.False(postUsersCalled);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, object payload) =>
        new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }
}
