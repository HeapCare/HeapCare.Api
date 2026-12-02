using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace HeapCare.IntegrationTests;

/// <summary>
/// Initializes the same immutable, permission-bearing role-assignment snapshot
/// that TenantContextMiddleware builds for a real tenant-scoped request.
/// </summary>
internal static class InpatientServiceTestAccess
{
    private static readonly string[] DefaultPermissions =
    [
        InpatientPermissions.Read,
        InpatientPermissions.Admit,
        InpatientPermissions.BedAssign,
        InpatientPermissions.BedTransfer
    ];

    public static void SetSingle(
        IServiceProvider services,
        Guid tenantId,
        IReadOnlyList<OrganizationScope> scopes) =>
        SetAssignments(services, tenantId, (scopes, DefaultPermissions));

    public static void SetAssignments(
        IServiceProvider services,
        Guid tenantId,
        params (IReadOnlyList<OrganizationScope> Scopes, IReadOnlyList<string> Permissions)[] grants)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(grants);

        var membershipId = Guid.NewGuid();
        var effectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        var assignments = grants.Select((grant, index) =>
            new TenantRoleAssignmentAuthorization(
                tenantId,
                membershipId,
                Guid.NewGuid(),
                Guid.NewGuid(),
                $"InpatientTestRole{index + 1}",
                "Active",
                effectiveFromUtc,
                null,
                grant.Scopes,
                grant.Permissions)).ToArray();

        services.GetRequiredService<ITenantRoleAssignmentContext>()
            .SetAssignments(tenantId, membershipId, assignments);
    }
}
