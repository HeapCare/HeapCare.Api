namespace HeapCare.Application.Tenancy;

/// <summary>
/// Request-scoped, immutable snapshot of the active role assignments for one
/// tenant membership. This is data only: existing authorization continues to
/// use the legacy membership role/scope context until all resource consumers
/// are migrated and scope semantics have been approved.
/// </summary>
public interface ITenantRoleAssignmentContext
{
    Guid? TenantId { get; }
    Guid? MembershipId { get; }
    bool IsInitialized { get; }
    IReadOnlyList<TenantRoleAssignmentAuthorization> Assignments { get; }

    void SetAssignments(
        Guid tenantId,
        Guid membershipId,
        IReadOnlyList<TenantRoleAssignmentAuthorization> assignments);
}

public sealed class TenantRoleAssignmentContext : ITenantRoleAssignmentContext
{
    private IReadOnlyList<TenantRoleAssignmentAuthorization> _assignments =
        Array.Empty<TenantRoleAssignmentAuthorization>();

    public Guid? TenantId { get; private set; }
    public Guid? MembershipId { get; private set; }
    public bool IsInitialized { get; private set; }
    public IReadOnlyList<TenantRoleAssignmentAuthorization> Assignments => _assignments;

    public void SetAssignments(
        Guid tenantId,
        Guid membershipId,
        IReadOnlyList<TenantRoleAssignmentAuthorization> assignments)
    {
        ArgumentNullException.ThrowIfNull(assignments);

        if (IsInitialized)
            throw new InvalidOperationException(
                "Tenant role-assignment context cannot change during a request.");
        if (tenantId == Guid.Empty)
            throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (membershipId == Guid.Empty)
            throw new ArgumentException("Membership ID cannot be empty.", nameof(membershipId));

        var snapshot = assignments
            .Select(assignment =>
            {
                ArgumentNullException.ThrowIfNull(assignment);
                if (assignment.TenantId != tenantId || assignment.MembershipId != membershipId)
                    throw new ArgumentException(
                        "Every role assignment must belong to the current tenant membership.",
                        nameof(assignments));
                if (assignment.AssignmentId == Guid.Empty || assignment.RoleId == Guid.Empty)
                    throw new ArgumentException(
                        "Role assignment and role identifiers must be non-empty.",
                        nameof(assignments));
                if (string.IsNullOrWhiteSpace(assignment.RoleCode) ||
                    assignment.Status != MembershipRoleAssignmentStatuses.Active)
                    throw new ArgumentException(
                        "Only active assignments with a valid role code can enter the request snapshot.",
                        nameof(assignments));
                if (assignment.Permissions.Count == 0 ||
                    assignment.Permissions.Any(string.IsNullOrWhiteSpace))
                    throw new ArgumentException(
                        "An assignment snapshot must contain its own validated permission list.",
                        nameof(assignments));

                var scopes = Array.AsReadOnly(assignment.Scopes.ToArray());
                var permissions = Array.AsReadOnly(assignment.Permissions
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray());

                return assignment with
                {
                    Scopes = scopes,
                    Permissions = permissions
                };
            })
            .OrderBy(value => value.EffectiveFromUtc)
            .ThenBy(value => value.AssignmentId)
            .ToArray();

        if (snapshot.Select(value => value.AssignmentId).Distinct().Count() != snapshot.Length)
            throw new ArgumentException("Role assignment identifiers must be unique.", nameof(assignments));

        TenantId = tenantId;
        MembershipId = membershipId;
        _assignments = Array.AsReadOnly(snapshot);
        IsInitialized = true;
    }
}
