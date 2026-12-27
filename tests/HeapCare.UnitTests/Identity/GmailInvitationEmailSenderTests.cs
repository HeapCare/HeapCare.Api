using System.Net;
using System.Text;
using System.Text.Json;
using HeapCare.Application.Identity;
using HeapCare.Infrastructure.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HeapCare.UnitTests.Identity;

public sealed class GmailInvitationEmailSenderTests
{
    private static TenantInvitationEmailMessage CreateSampleMessage(string email = "admin@example.com") =>
        new(
            InvitationId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            RecipientEmail: email,
            InvitationSecret: "inv-secret-token-1234567890",
            ExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(7),
            RoleCodes: ["TenantAdmin"],
            IsInitialAdministrator: true);

    [Fact]
    public async Task SendInvitationAsync_WhenDisabled_ReturnsNotConfiguredWithoutHttpCalls()
    {
        var calls = 0;
        var handler = new StubHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var options = Options.Create(new GmailInvitationOptions { Enabled = false });
        var sut = new GmailInvitationEmailSender(new HttpClient(handler), options, NullLogger<GmailInvitationEmailSender>.Instance);

        Assert.False(sut.IsEnabled);
        var result = await sut.SendInvitationAsync(CreateSampleMessage());

        Assert.False(result.Succeeded);
        Assert.Equal("NotConfigured", result.DeliveryStatus);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task SendInvitationAsync_WhenEnabled_ExchangesTokenAndSendsMimeOverHttps()
    {
        var seenUrls = new List<string>();
        string? seenAuth = null;
        string? seenRaw = null;

        var handler = new StubHandler(req =>
        {
            seenUrls.Add(req.RequestUri!.ToString());
            if (req.RequestUri.Host == "oauth2.googleapis.com")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new { access_token = "tok_123", expires_in = 3600 }),
                        Encoding.UTF8,
                        "application/json")
                };
            }

            seenAuth = req.Headers.Authorization?.ToString();
            var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(body);
            seenRaw = doc.RootElement.GetProperty("raw").GetString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { id = "gmail-msg-1" }), Encoding.UTF8, "application/json")
            };
        });

        var options = Options.Create(new GmailInvitationOptions
        {
            Enabled = true,
            ClientId = "cid",
            ClientSecret = "csec",
            RefreshToken = "rtok",
            SenderAddress = "heapcare@gmail.com",
            SenderName = "HeapCare",
            AppBaseUrl = "https://heapcare-web.heapcare.workers.dev"
        });
        var sut = new GmailInvitationEmailSender(new HttpClient(handler), options, NullLogger<GmailInvitationEmailSender>.Instance);

        Assert.True(sut.IsEnabled);
        var result = await sut.SendInvitationAsync(CreateSampleMessage());

        Assert.True(result.Succeeded);
        Assert.Equal("Sent", result.DeliveryStatus);
        Assert.Equal("gmail-msg-1", result.ExternalMessageId);
        Assert.Equal(2, seenUrls.Count);
        Assert.Equal("Bearer tok_123", seenAuth);
        Assert.False(string.IsNullOrWhiteSpace(seenRaw));
    }

    [Fact]
    public async Task SendInvitationAsync_WhenGmailReturnsError_ReturnsDeliveryFailed()
    {
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.Host == "oauth2.googleapis.com")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new { access_token = "tok_123", expires_in = 3600 }),
                        Encoding.UTF8,
                        "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        });

        var options = Options.Create(new GmailInvitationOptions
        {
            Enabled = true,
            ClientId = "cid",
            ClientSecret = "csec",
            RefreshToken = "rtok",
            SenderAddress = "heapcare@gmail.com"
        });
        var sut = new GmailInvitationEmailSender(new HttpClient(handler), options, NullLogger<GmailInvitationEmailSender>.Instance);

        var result = await sut.SendInvitationAsync(CreateSampleMessage());

        Assert.False(result.Succeeded);
        Assert.Equal("DeliveryFailed", result.DeliveryStatus);
        Assert.Equal("GMAIL_HTTP_500", result.ErrorCode);
    }

    [Fact]
    public async Task SendInvitationAcceptedNotificationAsync_SendsToAdminAddressOrSenderFallback()
    {
        var seenRaw = string.Empty;
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.Host == "oauth2.googleapis.com")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new { access_token = "tok_123", expires_in = 3600 }),
                        Encoding.UTF8,
                        "application/json")
                };
            }

            var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(body);
            seenRaw = doc.RootElement.GetProperty("raw").GetString() ?? string.Empty;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { id = "acc-msg-1" }), Encoding.UTF8, "application/json")
            };
        });

        var options = Options.Create(new GmailInvitationOptions
        {
            Enabled = true,
            ClientId = "cid",
            ClientSecret = "csec",
            RefreshToken = "rtok",
            SenderAddress = "heapcare@gmail.com",
            SenderName = "HeapCare",
            AppBaseUrl = "https://heapcare-web.heapcare.workers.dev"
        });
        var sut = new GmailInvitationEmailSender(new HttpClient(handler), options, NullLogger<GmailInvitationEmailSender>.Instance);

        var result = await sut.SendInvitationAcceptedNotificationAsync(
            new TenantInvitationAcceptedEmailMessage(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "newadmin@hospital.com",
                ["TenantAdmin"],
                DateTimeOffset.UtcNow));

        Assert.True(result.Succeeded);
        Assert.Equal("Sent", result.DeliveryStatus);
        Assert.Equal("acc-msg-1", result.ExternalMessageId);
        var padded = seenRaw.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
        Assert.Contains("To: heapcare@gmail.com", mime);
        Assert.Contains("Subject: =?UTF-8?B?", mime);
        var subjectLine = mime.Split("\r\n").First(l => l.StartsWith("Subject: =?UTF-8?B?", StringComparison.Ordinal));
        var subjectB64 = subjectLine["Subject: =?UTF-8?B?".Length..^2];
        var decodedSubject = Encoding.UTF8.GetString(Convert.FromBase64String(subjectB64));
        Assert.Contains("Invitation Accepted", decodedSubject);
    }

    [Fact]
    public void SanitizeHeaderValue_StripsCrLfAndControlCharacters()
    {
        var cleaned = GmailInvitationEmailSender.SanitizeHeaderValue("HeapCare\r\nBcc: evil@example.com\0");
        Assert.DoesNotContain('\r', cleaned);
        Assert.DoesNotContain('\n', cleaned);
        Assert.DoesNotContain('\0', cleaned);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }
}
