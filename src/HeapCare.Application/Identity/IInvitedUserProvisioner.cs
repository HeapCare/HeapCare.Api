namespace HeapCare.Application.Identity;

public sealed record InvitedUserProvisionResult(
    bool Provisioned,
    bool AlreadyExists,
    string Status,
    string? Username = null,
    string? ErrorCode = null);

/// <summary>
/// Provisions a brand-new identity-provider account for an invited email address
/// with a single-use temporary password and required UPDATE_PASSWORD action.
/// Must NEVER overwrite or reset passwords for existing accounts.
/// </summary>
public interface IInvitedUserProvisioner
{
    bool IsEnabled { get; }

    Task<InvitedUserProvisionResult> EnsureInvitedUserAsync(
        string email,
        string temporaryPassword,
        CancellationToken cancellationToken = default);
}
