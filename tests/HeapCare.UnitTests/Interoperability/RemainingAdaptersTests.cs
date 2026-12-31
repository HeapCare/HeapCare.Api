using HeapCare.Infrastructure.Notifications;
using HeapCare.Infrastructure.Payments;
using Xunit;

namespace HeapCare.UnitTests.Interoperability;

public sealed class RemainingAdaptersTests
{
    [Theory]
    [InlineData("9876543210", "919876543210")]
    [InlineData("09876543210", "919876543210")]
    [InlineData("+91 98765 43210", "919876543210")]
    [InlineData("123", "")]
    public void NormalizesWhatsAppPhoneNumbers(string input, string expected)
    {
        Assert.Equal(expected, MetaWhatsAppCloudApiSender.NormalizePhone(input));
    }

    [Fact]
    public async Task DisabledRazorpayOrderClient_ReturnsNotConfigured()
    {
        var sut = new DisabledRazorpayOrderClient();
        Assert.False(sut.IsEnabled);
        var result = await sut.CreateOrderAsync(new RazorpayOrderRequest("RCT-1", 500m));
        Assert.False(result.Succeeded);
        Assert.Equal("NotConfigured", result.Status);
    }
}
