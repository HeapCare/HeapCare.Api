using System.Text.Json;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Memberships;

public sealed partial class TenantMembershipAdministrationService
{
    private static readonly JsonSerializerOptions AssignmentAuditJsonOptions =
        new(JsonSerializerDefaults.Web);

    private sealed record AssignmentAuditActor(string Issuer, string Subject);

    private async Task<AssignmentAuditActor?> GetCurrentAssignmentAuditActorAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        if (roleAssignmentContext.MembershipId is not Guid actorMembershipId)
            return null;

        var actor = await db.TenantMemberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId &&
                            value.Id == actorMembershipId &&
                            value.IsActive)
            .Select(value => new { value.Issuer, value.Subject })
            .SingleOrDefaultAsync(cancellationToken);

        return actor is null
            ? null
            : new AssignmentAuditActor(actor.Issuer, actor.Subject);
    }

    private static TenantRoleAssignmentSnapshotDto CreateAssignmentSnapshot(
        string roleCode,
        string status,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset? effectiveUntilUtc,
        IReadOnlyList<OrganizationScope> scopes) =>
        new(
            roleCode,
            status,
            effectiveFromUtc,
            effectiveUntilUtc,
            Array.AsReadOnly(scopes
                .OrderBy(value => value.ScopeType, StringComparer.Ordinal)
                .ThenBy(value => value.HospitalId)
                .ThenBy(value => value.DepartmentId)
                .ToArray()));

    private static string SerializeAssignmentSnapshot(TenantRoleAssignmentSnapshotDto snapshot) =>
        JsonSerializer.Serialize(snapshot, AssignmentAuditJsonOptions);

    private void AddAssignmentHistory(
        Guid tenantId,
        Guid membershipId,
        Guid assignmentId,
        string action,
        AssignmentAuditActor? actor,
        string reason,
        TenantRoleAssignmentSnapshotDto? previousState,
        TenantRoleAssignmentSnapshotDto newState)
    {
        db.MembershipRoleAssignmentAudits.Add(new MembershipRoleAssignmentAudit
        {
            TenantId = tenantId,
            MembershipId = membershipId,
            RoleAssignmentId = assignmentId,
            Action = action,
            ActorIssuer = actor?.Issuer,
            ActorSubject = actor?.Subject,
            Reason = reason,
            PreviousStateJson = previousState is null ? null : SerializeAssignmentSnapshot(previousState),
            NewStateJson = SerializeAssignmentSnapshot(newState)
        });
    }

    public async Task<TenantMembershipResult<IReadOnlyList<TenantRoleAssignmentAuditDto>>> ListRoleAssignmentHistoryAsync(
        Guid membershipId,
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<IReadOnlyList<TenantRoleAssignmentAuditDto>>("Tenant context is required.", 400);
        if (!HasRoleAssignmentManagementPermission())
            return Failure<IReadOnlyList<TenantRoleAssignmentAuditDto>>("Access denied.", 403);
        if (membershipId == Guid.Empty || assignmentId == Guid.Empty)
            return Failure<IReadOnlyList<TenantRoleAssignmentAuditDto>>("Valid membership and assignment identifiers are required.", 400);

        var assignment = await db.MembershipRoleAssignments
            .AsNoTracking()
            .Include(value => value.Scopes)
            .SingleOrDefaultAsync(value =>
                value.TenantId == tenantId &&
                value.MembershipId == membershipId &&
                value.Id == assignmentId,
                cancellationToken);
        if (assignment is null)
            return Failure<IReadOnlyList<TenantRoleAssignmentAuditDto>>("Role assignment not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(TenantPermissions.MembershipManage);
        if (!CanScopesBeManagedBy(ToAssignmentScopes(assignment), authorizedScopes))
            return Failure<IReadOnlyList<TenantRoleAssignmentAuditDto>>("Role assignment not found.", 404);

        var history = await db.MembershipRoleAssignmentAudits
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId &&
                            value.MembershipId == membershipId &&
                            value.RoleAssignmentId == assignmentId)
            .OrderBy(value => value.CreatedAtUtc)
            .ThenBy(value => value.Id)
            .ToArrayAsync(cancellationToken);

        try
        {
            var result = history.Select(value => new TenantRoleAssignmentAuditDto(
                value.Id,
                value.Action,
                value.ActorIssuer,
                value.ActorSubject,
                value.Reason,
                value.PreviousStateJson is null
                    ? null
                    : JsonSerializer.Deserialize<TenantRoleAssignmentSnapshotDto>(
                        value.PreviousStateJson, AssignmentAuditJsonOptions),
                JsonSerializer.Deserialize<TenantRoleAssignmentSnapshotDto>(
                    value.NewStateJson, AssignmentAuditJsonOptions)
                    ?? throw new JsonException("The assignment audit after-state is empty."),
                value.CreatedAtUtc)).ToArray();

            return TenantMembershipResult<IReadOnlyList<TenantRoleAssignmentAuditDto>>.Success(result);
        }
        catch (JsonException)
        {
            return Failure<IReadOnlyList<TenantRoleAssignmentAuditDto>>(
                "Role assignment history could not be read because a stored snapshot is invalid.",
                500);
        }
    }
}
