using HeapCare.Application.Tenancy;

namespace HeapCare.Application.Identity;

public sealed record TenantInvitationRequestedRoleInput(
    string? RoleCode,
    IReadOnlyList<TenantMembershipScopeInput>? Scopes,
    DateTimeOffset? EffectiveFromUtc,
    DateTimeOffset? EffectiveUntilUtc);

public sealed record TenantInvitationCreateInput(
    string? InvitedEmail,
    IReadOnlyList<TenantInvitationRequestedRoleInput>? RoleAssignments,
    DateTimeOffset? ExpiresAtUtc,
    string? Reason,
    string? IdempotencyKey);

public sealed record TenantInitialAdministratorInvitationCreateInput(
    string? InvitedEmail,
    DateTimeOffset? ExpiresAtUtc,
    string? Reason,
    string? IdempotencyKey,
    string? InitialRoleCode = null);

public sealed record TenantInvitationAcceptInput(
    string? Secret,
    string? Issuer,
    string? Subject,
    string? VerifiedEmail,
    bool EmailVerified);

public sealed record TenantInvitationRoleAssignmentDto(
    string RoleCode,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset? EffectiveUntilUtc,
    IReadOnlyList<OrganizationScope> Scopes);

public sealed record TenantInvitationDto(
    Guid Id,
    string InvitedEmail,
    string Status,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? AcceptedAtUtc,
    DateTimeOffset? RevokedAtUtc,
    string Reason,
    IReadOnlyList<TenantInvitationRoleAssignmentDto> RoleAssignments,
    string? LocalSecret,
    string DeliveryStatus);

public sealed record TenantInvitationAcceptanceDto(
    Guid InvitationId,
    Guid TenantId,
    Guid MembershipId,
    bool MembershipCreated,
    IReadOnlyList<string> AssignedRoles,
    DateTimeOffset AcceptedAtUtc);

public sealed record TenantInvitationResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;

    public static TenantInvitationResult<T> Success(T value, int statusCode = 200) => new(value, null, statusCode);
    public static TenantInvitationResult<T> Failure(string error, int statusCode) =>
        new(default, error, statusCode);
}

public interface ITenantInvitationService
{
    Task<TenantInvitationResult<TenantMembershipPage<TenantInvitationDto>>> ListAsync(
        TenantMembershipPageRequest page,
        CancellationToken cancellationToken);

    Task<TenantInvitationResult<TenantInvitationDto>> CreateAsync(
        TenantInvitationCreateInput input,
        CancellationToken cancellationToken);

    Task<TenantInvitationResult<TenantInvitationDto>> CreateInitialAdministratorInvitationAsync(
        Guid tenantId,
        TenantInitialAdministratorInvitationCreateInput input,
        string? actorIssuer,
        string? actorSubject,
        CancellationToken cancellationToken);

    Task<TenantInvitationResult<TenantInvitationDto>> ResendAsync(
        Guid invitationId,
        string? reason,
        CancellationToken cancellationToken);

    Task<TenantInvitationResult<TenantInvitationDto>> RevokeAsync(
        Guid invitationId,
        string? reason,
        CancellationToken cancellationToken);

    Task<TenantInvitationResult<TenantInvitationDto>> ExpireAsync(
        Guid invitationId,
        CancellationToken cancellationToken);

    Task<TenantInvitationResult<TenantInvitationAcceptanceDto>> AcceptAsync(
        TenantInvitationAcceptInput input,
        CancellationToken cancellationToken);
}


