namespace HeapCare.Application.Identity;

public static class IdentityProviderOperationOutcomes
{
    public const string Succeeded = "Succeeded";
    public const string AlreadyInDesiredState = "AlreadyInDesiredState";
    public const string NotFound = "NotFound";
    public const string Unsupported = "Unsupported";
    public const string Pending = "Pending";
    public const string Failed = "Failed";
}

public sealed record ExternalIdentityReference(string Issuer, string Subject);

public sealed record IdentityProviderCapabilities(
    string Provider,
    bool IsConfigured,
    bool CanReadIdentityStatus,
    bool CanEnableDisableIdentity,
    bool CanRevokeSessions,
    bool CanInitiatePasswordRecovery,
    bool CanSendInvitations,
    string AccessTokenRevocationSemantics);

public sealed record ExternalIdentityStatus(
    string Provider,
    string Issuer,
    string Subject,
    bool IsEnabled,
    DateTimeOffset CheckedAtUtc);

public sealed record IdentityProviderOperationReceipt(
    string Provider,
    string Issuer,
    string Subject,
    string Outcome,
    DateTimeOffset CompletedAtUtc,
    string Description);

public sealed record IdentityProviderOperationResult<T>(
    string Outcome,
    T? Value,
    string? ErrorCode = null)
{
    public bool IsSuccess =>
        Outcome is IdentityProviderOperationOutcomes.Succeeded
            or IdentityProviderOperationOutcomes.AlreadyInDesiredState;

    public static IdentityProviderOperationResult<T> Success(T value) =>
        new(IdentityProviderOperationOutcomes.Succeeded, value);

    public static IdentityProviderOperationResult<T> AlreadyInDesiredState(T value) =>
        new(IdentityProviderOperationOutcomes.AlreadyInDesiredState, value);

    public static IdentityProviderOperationResult<T> NotFound(string errorCode = "identity_not_found") =>
        new(IdentityProviderOperationOutcomes.NotFound, default, errorCode);

    public static IdentityProviderOperationResult<T> Unsupported(string errorCode = "capability_not_supported") =>
        new(IdentityProviderOperationOutcomes.Unsupported, default, errorCode);

    public static IdentityProviderOperationResult<T> Pending(string errorCode = "provider_operation_pending") =>
        new(IdentityProviderOperationOutcomes.Pending, default, errorCode);

    public static IdentityProviderOperationResult<T> Failed(string errorCode) =>
        new(IdentityProviderOperationOutcomes.Failed, default, errorCode);
}

public interface IIdentityProviderAdministration
{
    IdentityProviderCapabilities GetCapabilities();

    Task<IdentityProviderOperationResult<ExternalIdentityStatus>> GetIdentityStatusAsync(
        ExternalIdentityReference identity,
        CancellationToken cancellationToken);

    Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> SetIdentityEnabledAsync(
        ExternalIdentityReference identity,
        bool enabled,
        CancellationToken cancellationToken);

    Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> RevokeSessionsAsync(
        ExternalIdentityReference identity,
        CancellationToken cancellationToken);

    Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> InitiatePasswordRecoveryAsync(
        ExternalIdentityReference identity,
        CancellationToken cancellationToken);

    Task<IdentityProviderOperationResult<IdentityProviderOperationReceipt>> ChangeOwnPasswordAsync(
        ExternalIdentityReference identity,
        string newPassword,
        CancellationToken cancellationToken);
}
