using HeapCare.Infrastructure.Interoperability;
using Xunit;

namespace HeapCare.UnitTests.Interoperability;

public sealed class AbdmContractsTests
{
    [Theory]
    [InlineData("12-3456-7890-1234", true, "12345678901234")]
    [InlineData("12345678901234", true, "12345678901234")]
    [InlineData("12345", false, null)]
    [InlineData("ab-3456-7890-1234", false, null)]
    public void ValidatesAndNormalizesAbhaNumbers(string input, bool expectedValid, string? expectedNormalized)
    {
        Assert.Equal(expectedValid, AbhaNumberValidator.IsValid(input));
        Assert.Equal(expectedNormalized, AbhaNumberValidator.NormalizeDigits(input));
    }

    [Fact]
    public async Task DisabledAbdmGatewayClient_ReturnsNotConfigured()
    {
        var sut = new DisabledAbdmGatewayClient();
        Assert.False(sut.IsEnabled);
        var result = await sut.RequestConsentAsync(
            new AbdmConsentRequest("aarav@abdm", "CAREMGT", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow));
        Assert.False(result.Succeeded);
        Assert.Equal("NotConfigured", result.Status);
    }
}
