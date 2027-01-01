using HeapCare.Application.Identity;
using HeapCare.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit;

namespace HeapCare.UnitTests.Identity;

public sealed class PasswordResetTokenServiceTests
{
    private static PasswordResetTokenService CreateService(string signingKey = "test-signing-key-for-unit-tests-only")
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PasswordReset:SigningKey"] = signingKey
            })
            .Build();
        var options = Options.Create(new KeycloakAdminOptions
        {
            Realm = "compilecare",
            ExpectedIssuer = "https://auth.heapcare.in/realms/compilecare"
        });
        return new PasswordResetTokenService(config, options);
    }

    [Fact]
    public void IssuedToken_ValidatesOnce_AndRejectsReuse()
    {
        var service = CreateService();
        var expected = new ExternalIdentityReference("https://auth.heapcare.in/realms/compilecare", "user-123");

        var token = service.IssueToken(expected, "Doctor@Example.org", out var expiresAtUtc);
        Assert.True(expiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(25));

        Assert.True(service.TryValidate(token, out var peeked, out var peekedEmail, out _));
        Assert.Equal(expected, peeked);
        Assert.Equal("doctor@example.org", peekedEmail);

        Assert.True(service.TryValidateAndConsume(token, out var consumed, out var consumedEmail));
        Assert.Equal(expected, consumed);
        Assert.Equal("doctor@example.org", consumedEmail);

        Assert.False(service.TryValidate(token, out _, out _, out _));
        Assert.False(service.TryValidateAndConsume(token, out _, out _));
    }

    [Fact]
    public void TamperedOrWrongKeyToken_IsRejected()
    {
        var issuer = CreateService("key-a");
        var other = CreateService("key-b");
        var identity = new ExternalIdentityReference("https://auth.heapcare.in/realms/compilecare", "user-456");

        var token = issuer.IssueToken(identity, "admin@example.org", out _);
        Assert.False(other.TryValidate(token, out _, out _, out _));
        Assert.False(issuer.TryValidate(token + "x", out _, out _, out _));
        Assert.False(issuer.TryValidate("not-a-valid-token", out _, out _, out _));
    }
}
