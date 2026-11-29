namespace HeapCare.Infrastructure.Persistence;

public static class TenantInvitationStatuses
{
    public const string Pending = "Pending";
    public const string Accepted = "Accepted";
    public const string Expired = "Expired";
    public const string Revoked = "Revoked";

    public static bool IsKnown(string? value) =>
        value is Pending or Accepted or Expired or Revoked;
}

/// <summary>
/// One tenant-bound invitation. Email is delivery metadata only; acceptance
/// binds the membership to the validated OIDC issuer and subject.
/// </summary>
public sealed class TenantInvitation : TenantOwnedEntity
{
    public string InvitedEmail { get; set; } = string.Empty;
    public string SecretHash { get; set; } = string.Empty;
    public string RequestFingerprint { get; set; } = string.Empty;
    public string Status { get; set; } = TenantInvitationStatuses.Pending;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public string? IdempotencyKey { get; set; }
    public string CreatedByIssuer { get; set; } = string.Empty;
    public string CreatedBySubject { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string? AcceptedByIssuer { get; set; }
    public string? AcceptedBySubject { get; set; }
    public DateTimeOffset? AcceptedAtUtc { get; set; }
    public string? RevokedByIssuer { get; set; }
    public string? RevokedBySubject { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }

    public ICollection<TenantInvitationRoleAssignment> RoleAssignments { get; set; } = [];
}

/// <summary>
/// One independently scoped role requested by an invitation.
/// </summary>
public sealed class TenantInvitationRoleAssignment : TenantOwnedEntity
{
    public Guid InvitationId { get; set; }
    public TenantInvitation Invitation { get; set; } = null!;
    public Guid RoleId { get; set; }
    public int PermissionsRevision { get; set; }
    public DateTimeOffset EffectiveFromUtc { get; set; }
    public DateTimeOffset? EffectiveUntilUtc { get; set; }
    public string Reason { get; set; } = string.Empty;

    public ICollection<TenantInvitationRoleAssignmentScope> Scopes { get; set; } = [];
}

/// <summary>
/// Organization boundary requested for one invitation role assignment.
/// </summary>
public sealed class TenantInvitationRoleAssignmentScope : TenantOwnedEntity
{
    public Guid InvitationRoleAssignmentId { get; set; }
    public TenantInvitationRoleAssignment InvitationRoleAssignment { get; set; } = null!;
    public string ScopeType { get; set; } = string.Empty;
    public Guid? HospitalId { get; set; }
    public Guid? DepartmentId { get; set; }
}
