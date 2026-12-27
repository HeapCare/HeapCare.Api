namespace HeapCare.Infrastructure.Identity;

public sealed class GmailInvitationOptions
{
    public const string SectionName = "Gmail";

    public bool Enabled { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public string SenderAddress { get; set; } = "heapcare@gmail.com";
    public string SenderName { get; set; } = "HeapCare";
    public string AdminNotificationAddress { get; set; } = string.Empty;
    public string AppBaseUrl { get; set; } = string.Empty;
    public string TokenEndpoint { get; set; } = "https://oauth2.googleapis.com/token";
    public string SendEndpoint { get; set; } = "https://gmail.googleapis.com/gmail/v1/users/me/messages/send";

    public bool HasRequiredCredentials =>
        Enabled &&
        !string.IsNullOrWhiteSpace(ClientId) &&
        !string.IsNullOrWhiteSpace(ClientSecret) &&
        !string.IsNullOrWhiteSpace(RefreshToken) &&
        !string.IsNullOrWhiteSpace(SenderAddress);
}
