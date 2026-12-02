using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace HeapCare.IntegrationTests;

/// <summary>
/// Configures the same request-scoped assignment snapshot populated by
/// TenantContextMiddleware, for tests that invoke IPD services directly.
/// </summary>
internal static class InpatientTestRoleAssignmentSetup
{
    private static readonly string[] AllInpatientPermissions =
    [
        InpatientPermissions.Read,
        InpatientPermissions.Admit,
        InpatientPermissions.BedAssign,
        InpatientPermissions.BedTransfer,
        InpatientPermissions.CancelAdmission,
        InpatientPermissions.Discharge,
        InpatientPermissions.AdmissionRequest,
        InpatientPermissions.AdmissionApprove
    ];

    public static void Set(
        IServiceProvider services,
        Guid tenantId,
        Guid membershipId,
        string roleCode,
        IReadOnlyList<OrganizationScope> scopes)
    {
        services.GetRequiredService<ITenantRoleAssignmentContext>().SetAssignments(
            tenantId,
            membershipId,
            [
                new TenantRoleAssignmentAuthorization(
                    tenantId,
                    membershipId,
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    roleCode,
                    "Active",
                    DateTimeOffset.UtcNow.AddMinutes(-1),
                    null,
                    scopes,
                    AllInpatientPermissions)
            ]);
    }
}
