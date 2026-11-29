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

        Assert.DoesNotContain("patient.read", facility.Permissions);
        Assert.Contains("patient.read", patient.Permissions);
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


    [Fact]
    public void ResourceAuthorization_DoesNotBorrowPermissionFromAnotherAssignmentScope()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var hospitalA = Guid.NewGuid();
        var departmentA = Guid.NewGuid();
        var hospitalB = Guid.NewGuid();
        var departmentB = Guid.NewGuid();

        var patientRegistrar = CreateAssignment(
            tenantId, membershipId, "PatientRegistrar",
            ["patient.read"],
            [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA)]);
        var facilityManager = CreateAssignment(
            tenantId, membershipId, "FacilityManager",
            [TenantPermissions.FacilityWrite],
            [new OrganizationScope(OrganizationScopeTypes.Department, hospitalB, departmentB)]);

        var context = new TenantRoleAssignmentContext();
        context.SetAssignments(tenantId, membershipId, [patientRegistrar, facilityManager]);

        Assert.True(context.HasAnyAssignmentPermission("patient.read"));
        Assert.True(context.CanAccessDepartment("patient.read", hospitalA, departmentA));
        Assert.False(context.CanAccessDepartment("patient.read", hospitalB, departmentB));
        Assert.False(context.CanAccessHospital("patient.read", hospitalB));

        Assert.True(context.HasAnyAssignmentPermission(TenantPermissions.FacilityWrite));
        Assert.True(context.CanAccessDepartment(TenantPermissions.FacilityWrite, hospitalB, departmentB));
        Assert.False(context.CanAccessDepartment(TenantPermissions.FacilityWrite, hospitalA, departmentA));
    }

    [Fact]
    public void ResourceAuthorization_PreservesExistingTenantHospitalAndDepartmentScopeSemantics()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var hospitalA = Guid.NewGuid();
        var departmentA = Guid.NewGuid();
        var departmentSibling = Guid.NewGuid();
        var hospitalB = Guid.NewGuid();

        var tenantContext = new TenantRoleAssignmentContext();
        tenantContext.SetAssignments(tenantId, membershipId,
        [
            CreateAssignment(
                tenantId, membershipId, "HospitalAdmin",
                [TenantPermissions.FacilityWrite],
                [new OrganizationScope(OrganizationScopeTypes.Tenant)])
        ]);
        Assert.True(tenantContext.CanAccessTenant(TenantPermissions.FacilityWrite));
        Assert.True(tenantContext.CanManageHospital(TenantPermissions.FacilityWrite, hospitalA));
        Assert.True(tenantContext.CanManageDepartment(TenantPermissions.FacilityWrite, hospitalB, Guid.NewGuid()));

        var hospitalContext = new TenantRoleAssignmentContext();
        hospitalContext.SetAssignments(tenantId, membershipId,
        [
            CreateAssignment(
                tenantId, membershipId, "FacilityManager",
                [TenantPermissions.FacilityWrite],
                [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA)])
        ]);
        Assert.False(hospitalContext.CanAccessTenant(TenantPermissions.FacilityWrite));
        Assert.True(hospitalContext.CanAccessHospital(TenantPermissions.FacilityWrite, hospitalA));
        Assert.True(hospitalContext.CanManageHospital(TenantPermissions.FacilityWrite, hospitalA));
        Assert.True(hospitalContext.CanAccessDepartment(TenantPermissions.FacilityWrite, hospitalA, departmentA));
        Assert.False(hospitalContext.CanAccessHospital(TenantPermissions.FacilityWrite, hospitalB));

        var departmentContext = new TenantRoleAssignmentContext();
        departmentContext.SetAssignments(tenantId, membershipId,
        [
            CreateAssignment(
                tenantId, membershipId, "FacilityManager",
                [TenantPermissions.FacilityWrite],
                [new OrganizationScope(OrganizationScopeTypes.Department, hospitalA, departmentA)])
        ]);
        Assert.True(departmentContext.CanAccessHospital(TenantPermissions.FacilityWrite, hospitalA));
        Assert.False(departmentContext.CanManageHospital(TenantPermissions.FacilityWrite, hospitalA));
        Assert.True(departmentContext.CanAccessDepartment(TenantPermissions.FacilityWrite, hospitalA, departmentA));
        Assert.False(departmentContext.CanAccessDepartment(TenantPermissions.FacilityWrite, hospitalA, departmentSibling));
        Assert.False(departmentContext.CanAccessDepartment(TenantPermissions.FacilityWrite, hospitalB, departmentA));
    }


    [Fact]
    public void GetAuthorizedScopes_ReturnsOnlyScopesOwnedByAssignmentsGrantingThePermission()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var hospitalA = Guid.NewGuid();
        var hospitalB = Guid.NewGuid();
        var departmentB = Guid.NewGuid();

        var context = new TenantRoleAssignmentContext();
        context.SetAssignments(tenantId, membershipId,
        [
            CreateAssignment(
                tenantId, membershipId, "PatientRegistrar",
                ["patient.read"],
                [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA)]),
            CreateAssignment(
                tenantId, membershipId, "FacilityManager",
                [TenantPermissions.FacilityWrite],
                [new OrganizationScope(OrganizationScopeTypes.Department, hospitalB, departmentB)])
        ]);

        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA) },
            context.GetAuthorizedScopes("patient.read"));
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Department, hospitalB, departmentB) },
            context.GetAuthorizedScopes(TenantPermissions.FacilityWrite));

        Assert.Empty(context.GetAuthorizedScopes("patient.read", TenantPermissions.FacilityWrite));
    }

    [Fact]
    public void GetAuthorizedScopes_AllowsMultipleScopesOnlyWhenOneAssignmentGrantsAllRequiredPermissions()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var hospitalA = Guid.NewGuid();
        var hospitalB = Guid.NewGuid();
        var departmentB = Guid.NewGuid();
        var unrelatedHospital = Guid.NewGuid();

        var context = new TenantRoleAssignmentContext();
        context.SetAssignments(tenantId, membershipId,
        [
            CreateAssignment(
                tenantId, membershipId, "ClinicalUser",
                ["patient.read", "patient.identity.read"],
                [
                    new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA),
                    new OrganizationScope(OrganizationScopeTypes.Department, hospitalB, departmentB)
                ]),
            CreateAssignment(
                tenantId, membershipId, "PatientRegistrar",
                ["patient.read"],
                [new OrganizationScope(OrganizationScopeTypes.Hospital, unrelatedHospital)])
        ]);

        Assert.Equal(
            new[]
            {
                new OrganizationScope(OrganizationScopeTypes.Department, hospitalB, departmentB),
                new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA)
            },
            context.GetAuthorizedScopes("patient.read", "patient.identity.read"));
    }
    [Fact]
    public void GetAuthorizedScopes_FailsClosedForUninitializedOrInvalidPermissionRequest()
    {
        var context = new TenantRoleAssignmentContext();

        Assert.Empty(context.GetAuthorizedScopes("patient.read"));
        Assert.Empty(context.GetAuthorizedScopes());
        Assert.Empty(context.GetAuthorizedScopes("patient.read", ""));
    }

    [Fact]
    public void ResourceAuthorization_FailsClosedBeforeSnapshotInitialization()
    {
        var context = new TenantRoleAssignmentContext();

        Assert.False(context.HasAnyAssignmentPermission(TenantPermissions.FacilityRead));
        Assert.False(context.CanAccessTenant(TenantPermissions.FacilityRead));
        Assert.False(context.CanAccessHospital(TenantPermissions.FacilityRead, Guid.NewGuid()));
        Assert.False(context.CanManageHospital(TenantPermissions.FacilityRead, Guid.NewGuid()));
        Assert.False(context.CanAccessDepartment(
            TenantPermissions.FacilityRead, Guid.NewGuid(), Guid.NewGuid()));
        Assert.False(context.CanManageDepartment(
            TenantPermissions.FacilityRead, Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public void SetAssignments_ExposesOnlyReadOnlySnapshotCollections()
    {
        var tenantId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var context = new TenantRoleAssignmentContext();
        var assignment = CreateAssignment(
            tenantId,
            membershipId,
            "FacilityViewer",
            [TenantPermissions.FacilityRead],
            [new OrganizationScope(OrganizationScopeTypes.Tenant)]);

        context.SetAssignments(tenantId, membershipId, [assignment]);

        Assert.Throws<NotSupportedException>(() =>
            ((IList<TenantRoleAssignmentAuthorization>)context.Assignments).Add(assignment));
        Assert.Throws<NotSupportedException>(() =>
            ((IList<OrganizationScope>)context.Assignments[0].Scopes)
                .Add(new OrganizationScope(OrganizationScopeTypes.Hospital, Guid.NewGuid())));
        Assert.Throws<NotSupportedException>(() =>
            ((IList<string>)context.Assignments[0].Permissions).Add("patient.read"));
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
