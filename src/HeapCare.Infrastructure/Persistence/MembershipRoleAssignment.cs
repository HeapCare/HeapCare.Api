namespace HeapCare.Infrastructure.Persistence;

public static class MembershipRoleAssignmentStatuses
{
    public const string Pending = "Pending";
    public const string Active = "Active";
    public const string Revoked = "Revoked";
    public const string Expired = "Expired";

    public static bool IsKnown(string? status) =>
        status is Pending or Active or Revoked or Expired;
}

/// <summary>
/// One role assigned to a tenant membership. Assignment lifecycle is independent
/// from membership lifecycle: a deactivated membership may retain active
/// assignments that become effective again when the membership is reactivated.
/// </summary>
public sealed class MembershipRoleAssignment : TenantOwnedEntity
{
    public Guid MembershipId { get; set; }
    public TenantMembership Membership { get; set; } = null!;

    public Guid RoleId { get; set; }

    public string Status { get; set; } = MembershipRoleAssignmentStatuses.Active;
    public DateTimeOffset EffectiveFromUtc { get; set; }
    public DateTimeOffset? EffectiveUntilUtc { get; set; }

    public string? AssignedByIssuer { get; set; }
    public string? AssignedBySubject { get; set; }
    public string? Reason { get; set; }

    public ICollection<MembershipRoleAssignmentScope> Scopes { get; set; } = [];
}

/// <summary>
/// Organization boundary owned by one membership role assignment.
/// Permission and scope must be evaluated together on the parent assignment.
/// </summary>
public sealed class MembershipRoleAssignmentScope : TenantOwnedEntity
{
    public Guid RoleAssignmentId { get; set; }
    public MembershipRoleAssignment RoleAssignment { get; set; } = null!;

    public string ScopeType { get; set; } = string.Empty;
    public Guid? HospitalId { get; set; }
    public Guid? DepartmentId { get; set; }
}
