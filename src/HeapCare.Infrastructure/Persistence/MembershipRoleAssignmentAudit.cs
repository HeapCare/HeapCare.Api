namespace HeapCare.Infrastructure.Persistence;

/// <summary>
/// Append-only before/after history for membership role-assignment lifecycle changes.
/// Snapshots contain role and organization-access metadata only, never patient or clinical data.
/// </summary>
public sealed class MembershipRoleAssignmentAudit : TenantOwnedEntity
{
    public Guid MembershipId { get; set; }
    public Guid RoleAssignmentId { get; set; }

    public string Action { get; set; } = string.Empty;
    public string? ActorIssuer { get; set; }
    public string? ActorSubject { get; set; }
    public string Reason { get; set; } = string.Empty;

    /// <summary>JSONB snapshot before the operation; null for initial creation.</summary>
    public string? PreviousStateJson { get; set; }

    /// <summary>JSONB snapshot after the operation.</summary>
    public string NewStateJson { get; set; } = "{}";
}
