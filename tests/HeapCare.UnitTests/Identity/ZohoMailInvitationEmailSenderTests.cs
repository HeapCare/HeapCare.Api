using System.Net;
using System.Text;
using System.Text.Json;
using HeapCare.Application.Identity;
using HeapCare.Infrastructure.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HeapCare.UnitTests.Identity;

public sealed class ZohoMailInvitationEmailSenderTests
{
    private static ZohoMailOptions ValidOptions() => new()
    {
        Enabled = true,
        ClientId = "zid",
        ClientSecret = "zsec",
        RefreshToken = "zrtok",
        SenderAddress = "team@heapcare.in",
        AppBaseUrl = "https://app.heapcare.in"
    };

    [Fact]
    public async Task SendInvitationAsync_WhenDisabled_ReturnsNotConfigured()
    {
        var calls = 0;
        var handler = new StubHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var sut = new ZohoMailInvitationEmailSender(
            new HttpClient(handler),
            Options.Create(new ZohoMailOptions { Enabled = false }),
            NullLogger<ZohoMailInvitationEmailSender>.Instance);

        var result = await sut.SendInvitationAsync(new TenantInvitationEmailMessage(
            Guid.NewGuid(), Guid.NewGuid(), "user@example.com", "secret", DateTimeOffset.UtcNow.AddDays(7), ["HospitalAdmin"], false));

        Assert.False(result.Succeeded);
        Assert.Equal("NotConfigured", result.DeliveryStatus);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task SendInvitationAsync_WhenEnabled_ExchangesTokenResolvesAccountAndSendsViaHttps()
    {
        var seen = new List<string>();
        string? seenFrom = null;
        string? seenTo = null;

        var handler = new StubHandler(req =>
        {
            seen.Add($"{req.Method} {req.RequestUri!.AbsolutePath}");
            if (req.RequestUri.Host == "accounts.zoho.in")
                return JsonResponse(new { access_token = "z_tok", expires_in = 3600 });
            if (req.Method == HttpMethod.Get && req.RequestUri.AbsolutePath == "/api/accounts")
                return JsonResponse(new { data = new[] { new { accountId = "123456789" } } });

            var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(body);
            seenFrom = doc.RootElement.GetProperty("fromAddress").GetString();
            seenTo = doc.RootElement.GetProperty("toAddress").GetString();
            return JsonResponse(new { status = new { code = 200 } });
        });

        var sut = new ZohoMailInvitationEmailSender(
            new HttpClient(handler),
            Options.Create(ValidOptions()),
            NullLogger<ZohoMailInvitationEmailSender>.Instance);

        var result = await sut.SendInvitationAsync(new TenantInvitationEmailMessage(
            Guid.NewGuid(), Guid.NewGuid(), "doctor@hospital.in", "tok-123", DateTimeOffset.UtcNow.AddDays(7), ["TenantAdmin"], true, "Tmp!Pass99999999", "doctor@hospital.in"));

        Assert.True(result.Succeeded);
        Assert.Equal("Sent", result.DeliveryStatus);
        Assert.Equal("team@heapcare.in", seenFrom);
        Assert.Equal("doctor@hospital.in", seenTo);
        Assert.Contains("POST /oauth/v2/token", seen);
        Assert.Contains("GET /api/accounts", seen);
        Assert.Contains("POST /api/accounts/123456789/messages", seen);
    }

    private static HttpResponseMessage JsonResponse(object payload) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }
}
