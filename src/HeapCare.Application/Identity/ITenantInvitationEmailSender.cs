namespace HeapCare.Application.Identity;

public sealed record TenantInvitationEmailMessage(
    Guid InvitationId,
    Guid TenantId,
    string RecipientEmail,
    string InvitationSecret,
    DateTimeOffset ExpiresAtUtc,
    IReadOnlyList<string> RoleCodes,
    bool IsInitialAdministrator,
    string? TemporaryPassword = null,
    string? Username = null);

public sealed record TenantInvitationAcceptedEmailMessage(
    Guid InvitationId,
    Guid TenantId,
    string InvitedEmail,
    IReadOnlyList<string> AssignedRoles,
    DateTimeOffset AcceptedAtUtc);

public sealed record InvitationEmailSendResult(
    bool Succeeded,
    string DeliveryStatus,
    string? ExternalMessageId = null,
    string? ErrorCode = null);

/// <summary>
/// Sends tenant invitation hand-off emails through an approved HTTPS delivery adapter
/// (such as Google Gmail API). Must never log secrets, tokens, or invitation codes.
/// </summary>
public interface ITenantInvitationEmailSender
{
    bool IsEnabled { get; }

    Task<InvitationEmailSendResult> SendInvitationAsync(
        TenantInvitationEmailMessage message,
        CancellationToken cancellationToken = default);

    Task<InvitationEmailSendResult> SendInvitationAcceptedNotificationAsync(
        TenantInvitationAcceptedEmailMessage message,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "NOT_IMPLEMENTED"));

    Task<InvitationEmailSendResult> SendPasswordResetAsync(
        PasswordResetEmailMessage message,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new InvitationEmailSendResult(false, "NotConfigured", ErrorCode: "NOT_IMPLEMENTED"));
}
