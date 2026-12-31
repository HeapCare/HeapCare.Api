using System.Text.RegularExpressions;

namespace HeapCare.Infrastructure.Interoperability;

public sealed class AbdmOptions
{
    public const string SectionName = "Abdm";

    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "https://dev.abdm.gov.in";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string HipId { get; set; } = string.Empty;

    public bool HasRequiredCredentials =>
        Enabled &&
        !string.IsNullOrWhiteSpace(ClientId) &&
        !string.IsNullOrWhiteSpace(ClientSecret) &&
        !string.IsNullOrWhiteSpace(HipId);
}

public static partial class AbhaNumberValidator
{
    // Standard 14-digit ABHA number (with optional dashes: XX-XXXX-XXXX-XXXX)
    [GeneratedRegex(@"^\d{2}-?\d{4}-?\d{4}-?\d{4}$")]
    private static partial Regex AbhaPattern();

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && AbhaPattern().IsMatch(value.Trim());

    public static string? NormalizeDigits(string? value)
    {
        if (!IsValid(value)) return null;
        return value!.Trim().Replace("-", string.Empty, StringComparison.Ordinal);
    }
}

public sealed record AbdmConsentRequest(
    string AbhaAddress,
    string PurposeCode,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    string? CorrelationId = null);

public sealed record AbdmGatewayResult(
    bool Succeeded,
    string Status,
    string? ReferenceId = null,
    string? ErrorCode = null);

public interface IAbdmGatewayClient
{
    bool IsEnabled { get; }
    Task<AbdmGatewayResult> RequestConsentAsync(AbdmConsentRequest request, CancellationToken cancellationToken = default);
}

public sealed class DisabledAbdmGatewayClient : IAbdmGatewayClient
{
    public bool IsEnabled => false;

    public Task<AbdmGatewayResult> RequestConsentAsync(
        AbdmConsentRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new AbdmGatewayResult(false, "NotConfigured"));
}
