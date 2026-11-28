using HeapCare.Application.Tenancy;
using Xunit;

namespace HeapCare.UnitTests;

public sealed class TenantRoleAssignmentContextTests
{
    [Fact]
    public void SetAssignments_PreservesEachRolePermissionAndItsOwnScopes()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var hospitalId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();
        var facilityPermissions = new List<string> { TenantPermissions.FacilityRead };
        var facilityScopes = new List<OrganizationScope>
        {
            new(OrganizationScopeTypes.Department, hospitalId, departmentId)
        };
        var patientPermissions = new List<string>
        {
            TenantPermissions.FacilityRead,
            "patient.read"
        };
        var patientScopes = new List<OrganizationScope>
        {
            new(OrganizationScopeTypes.Hospital, hospitalId)
        };

        var assignments = new[]
        {
            CreateAssignment(
                tenantId, membershipId, "FacilityViewer",
                facilityPermissions, facilityScopes),
            CreateAssignment(
                tenantId, membershipId, "PatientRegistrar",
                patientPermissions, patientScopes)
        };

        var context = new TenantRoleAssignmentContext();
        context.SetAssignments(tenantId, membershipId, assignments);

        // Mutating source collections after initialization must not mutate the request snapshot.
        facilityPermissions.Add("patient.read");
        facilityScopes.Add(new OrganizationScope(OrganizationScopeTypes.Tenant));
        patientScopes.Clear();

        var facility = Assert.Single(context.Assignments, value => value.RoleCode == "FacilityViewer");
        Assert.Equal(new[] { TenantPermissions.FacilityRead }, facility.Permissions);
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentId) },
            facility.Scopes);

        var patient = Assert.Single(context.Assignments, value => value.RoleCode == "PatientRegistrar");
        Assert.Equal(
            new[] { TenantPermissions.FacilityRead, "patient.read" },
            patient.Permissions);
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId) },
            patient.Scopes);

        Assert.DoesNotContain(
            context.Assignments.SelectMany(value => value.Permissions)
                .Where(value => value == "patient.read" && value != "patient.read"),
            value => value == "patient.read");
        Assert.Equal(tenantId, context.TenantId);
        Assert.Equal(membershipId, context.MembershipId);
        Assert.True(context.IsInitialized);
    }

    [Fact]
    public void SetAssignments_RejectsAssignmentFromDifferentTenantOrMembership()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var context = new TenantRoleAssignmentContext();
        var mismatched = CreateAssignment(
            Guid.NewGuid(), membershipId, "FacilityViewer",
            [TenantPermissions.FacilityRead],
            [new OrganizationScope(OrganizationScopeTypes.Tenant)]);

        Assert.Throws<ArgumentException>(() =>
            context.SetAssignments(tenantId, membershipId, [mismatched]));
        Assert.False(context.IsInitialized);
        Assert.Null(context.TenantId);
        Assert.Null(context.MembershipId);
        Assert.Empty(context.Assignments);
    }

    [Fact]
    public void SetAssignments_CanOnlyInitializeOncePerRequest()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var context = new TenantRoleAssignmentContext();
        var assignment = CreateAssignment(
            tenantId, membershipId, "FacilityViewer",
            [TenantPermissions.FacilityRead],
            [new OrganizationScope(OrganizationScopeTypes.Tenant)]);

        context.SetAssignments(tenantId, membershipId, [assignment]);

        Assert.Throws<InvalidOperationException>(() =>
            context.SetAssignments(tenantId, membershipId, Array.Empty<TenantRoleAssignmentAuthorization>()));
    }

    [Fact]
    public void SetAssignments_RejectsDuplicateAssignmentIdentifiers()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var context = new TenantRoleAssignmentContext();
        var assignment = CreateAssignment(
            tenantId, membershipId, "FacilityViewer",
            [TenantPermissions.FacilityRead],
            [new OrganizationScope(OrganizationScopeTypes.Tenant)]);

        Assert.Throws<ArgumentException>(() =>
            context.SetAssignments(tenantId, membershipId, [assignment, assignment]));
        Assert.False(context.IsInitialized);
    }

    private static TenantRoleAssignmentAuthorization CreateAssignment(
        Guid tenantId,
        Guid membershipId,
        string roleCode,
        IReadOnlyList<string> permissions,
        IReadOnlyList<OrganizationScope> scopes) =>
        new(
            tenantId,
            membershipId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            roleCode,
            "Active",
            DateTimeOffset.UtcNow.AddMinutes(-1),
            null,
            scopes,
            permissions);
}
