using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class StaffAssignmentAuthorizationApiTests
{
    private readonly FacilityApiFactory _factory;

    public StaffAssignmentAuthorizationApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task StaffOperations_CannotBorrowStaffPermissionFromAnotherHospitalAssignment()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalA, departmentA1, departmentA2, hospitalB, departmentB) =
            await SeedTwoHospitalHierarchyAsync(tenantId);

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: "staff-assignment-seed");

        using var seedClient = CreateClient(tenantId, "staff-assignment-seed");

        // Seed one profile shared by Hospital A and Hospital B, one A-only profile,
        // and one B-only profile. The Tenant-scoped seed identity is intentionally
        // used only to create deterministic test data.
        var sharedCreate = await seedClient.PostAsJsonAsync(
            "/api/v1/staff",
            new StaffProfileCreateInput(
                "STAFF-SHARED", "Mira", null, "Joshi", "Consultant",
                hospitalA, departmentA1, new DateOnly(2026, 1, 1)));
        Assert.Equal(HttpStatusCode.Created, sharedCreate.StatusCode);
        var shared = await sharedCreate.Content.ReadFromJsonAsync<StaffProfileDto>();
        Assert.NotNull(shared);

        var sharedAtB = await seedClient.PostAsJsonAsync(
            $"/api/v1/staff/{shared!.Id:D}/assignments",
            new StaffAssignmentInput(hospitalB, departmentB, new DateOnly(2026, 2, 1)));
        Assert.Equal(HttpStatusCode.Created, sharedAtB.StatusCode);

        var hospitalAProfileResponse = await seedClient.PostAsJsonAsync(
            "/api/v1/staff",
            new StaffProfileCreateInput(
                "STAFF-A-ONLY", "Asha", null, "Patil", "Nurse",
                hospitalA, departmentA2, new DateOnly(2026, 1, 1)));
        Assert.Equal(HttpStatusCode.Created, hospitalAProfileResponse.StatusCode);
        var hospitalAProfile = await hospitalAProfileResponse.Content.ReadFromJsonAsync<StaffProfileDto>();
        Assert.NotNull(hospitalAProfile);

        var hospitalBProfileResponse = await seedClient.PostAsJsonAsync(
            "/api/v1/staff",
            new StaffProfileCreateInput(
                "STAFF-B-ONLY", "Ravi", null, "Deshmukh", "Technician",
                hospitalB, departmentB, new DateOnly(2026, 1, 1)));
        Assert.Equal(HttpStatusCode.Created, hospitalBProfileResponse.StatusCode);
        var hospitalBProfile = await hospitalBProfileResponse.Content.ReadFromJsonAsync<StaffProfileDto>();
        Assert.NotNull(hospitalBProfile);

        await SeedSplitStaffAssignmentsAsync(
            tenantId,
            hospitalA,
            hospitalB);

        // The legacy HospitalAdmin membership is intentionally scoped to both
        // Hospitals. The new assignment set grants staff.read/manage only at A;
        // the FacilityViewer assignment at B has no staff permissions.
        using var scopedClient = CreateClient(tenantId);

        var listResponse = await scopedClient.GetAsync("/api/v1/staff?page=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<StaffPage>();
        Assert.NotNull(list);
        Assert.Equal(2, list!.TotalCount);
        Assert.Contains(list.Items, item => item.Id == shared.Id);
        Assert.Contains(list.Items, item => item.Id == hospitalAProfile!.Id);
        Assert.DoesNotContain(list.Items, item => item.Id == hospitalBProfile!.Id);

        var sharedRead = await scopedClient.GetAsync($"/api/v1/staff/{shared.Id:D}");
        Assert.Equal(HttpStatusCode.OK, sharedRead.StatusCode);
        var sharedVisible = await sharedRead.Content.ReadFromJsonAsync<StaffProfileDto>();
        Assert.NotNull(sharedVisible);
        var visibleAssignment = Assert.Single(sharedVisible!.Assignments);
        Assert.Equal(hospitalA, visibleAssignment.HospitalId);
        Assert.NotEqual(hospitalB, visibleAssignment.HospitalId);

        var hiddenHospitalBRead = await scopedClient.GetAsync($"/api/v1/staff/{hospitalBProfile!.Id:D}");
        Assert.Equal(HttpStatusCode.NotFound, hiddenHospitalBRead.StatusCode);

        var hiddenHospitalBCreate = await scopedClient.PostAsJsonAsync(
            "/api/v1/staff",
            new StaffProfileCreateInput(
                "STAFF-B-DENIED", "Denied", null, "User", null,
                hospitalB, departmentB, new DateOnly(2026, 3, 1)));
        Assert.Equal(HttpStatusCode.NotFound, hiddenHospitalBCreate.StatusCode);

        // A profile with assignments in both Hospitals is visible through its
        // Hospital A assignment, but profile-wide mutation is denied because
        // the caller cannot manage every assignment attached to that profile.
        var sharedUpdate = await scopedClient.PutAsJsonAsync(
            $"/api/v1/staff/{shared.Id:D}",
            new StaffProfileUpdateInput("Unauthorized", null, "Change", "Unauthorized"));
        Assert.Equal(HttpStatusCode.NotFound, sharedUpdate.StatusCode);

        var sharedDeactivate = await scopedClient.PostAsync(
            $"/api/v1/staff/{shared.Id:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, sharedDeactivate.StatusCode);

        var aProfileUpdate = await scopedClient.PutAsJsonAsync(
            $"/api/v1/staff/{hospitalAProfile!.Id:D}",
            new StaffProfileUpdateInput("Asha", null, "Patil", "Senior Nurse"));
        Assert.Equal(HttpStatusCode.OK, aProfileUpdate.StatusCode);

        var addAssignmentAtA = await scopedClient.PostAsJsonAsync(
            $"/api/v1/staff/{hospitalAProfile.Id:D}/assignments",
            new StaffAssignmentInput(hospitalA, departmentA1, new DateOnly(2026, 4, 1)));
        Assert.Equal(HttpStatusCode.Created, addAssignmentAtA.StatusCode);

        var addAssignmentAtB = await scopedClient.PostAsJsonAsync(
            $"/api/v1/staff/{hospitalAProfile.Id:D}/assignments",
            new StaffAssignmentInput(hospitalB, departmentB, new DateOnly(2026, 5, 1)));
        Assert.Equal(HttpStatusCode.NotFound, addAssignmentAtB.StatusCode);

        var unchangedShared = await seedClient.GetFromJsonAsync<StaffProfileDto>(
            $"/api/v1/staff/{shared.Id:D}");
        Assert.NotNull(unchangedShared);
        Assert.Equal("Mira", unchangedShared!.GivenName);
        Assert.True(unchangedShared.IsActive);
        Assert.Equal(2, unchangedShared.Assignments.Count);
    }

    private async Task<(Guid HospitalA, Guid DepartmentA1, Guid DepartmentA2, Guid HospitalB, Guid DepartmentB)>
        SeedTwoHospitalHierarchyAsync(Guid tenantId)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Staff assignment test tenant",
                Slug = $"staff-assignment-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            await db.SaveChangesAsync();
        }

        await _factory.SeedSystemRolesAsync(tenantId);

        using var facilityScope = _factory.Services.CreateScope();
        facilityScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var facilityDb = facilityScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var hospitalA = new Hospital
        {
            Name = "Staff Assignment Hospital A",
            Code = $"A-{Guid.NewGuid():N}"[..10]
        };
        var hospitalB = new Hospital
        {
            Name = "Staff Assignment Hospital B",
            Code = $"B-{Guid.NewGuid():N}"[..10]
        };
        facilityDb.Hospitals.AddRange(hospitalA, hospitalB);
        await facilityDb.SaveChangesAsync();

        var departmentA1 = new Department
        {
            HospitalId = hospitalA.Id,
            Name = "Medicine A",
            Code = "MED-A"
        };
        var departmentA2 = new Department
        {
            HospitalId = hospitalA.Id,
            Name = "Surgery A",
            Code = "SUR-A"
        };
        var departmentB = new Department
        {
            HospitalId = hospitalB.Id,
            Name = "Medicine B",
            Code = "MED-B"
        };
        facilityDb.Departments.AddRange(departmentA1, departmentA2, departmentB);
        await facilityDb.SaveChangesAsync();

        return (hospitalA.Id, departmentA1.Id, departmentA2.Id, hospitalB.Id, departmentB.Id);
    }

    private async Task SeedSplitStaffAssignmentsAsync(
        Guid tenantId,
        Guid hospitalA,
        Guid hospitalB)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var identity = await UserIdentityResolver.ResolveAsync(
            db,
            TestJwtTokenFactory.Issuer,
            TestJwtTokenFactory.Subject,
            CancellationToken.None);

        var membership = new TenantMembership
        {
            TenantId = tenantId,
            UserIdentityId = identity.Id,
            Issuer = TestJwtTokenFactory.Issuer,
            Subject = TestJwtTokenFactory.Subject,
            Role = TenantRoles.HospitalAdmin,
            IsActive = true
        };
        membership.Scopes.Add(new TenantMembershipScope
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalA
        });
        membership.Scopes.Add(new TenantMembershipScope
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalB
        });

        var roleIds = await db.TenantRoles
            .Where(role => role.TenantId == tenantId)
            .ToDictionaryAsync(role => role.Code, role => role.Id);

        var hospitalAdmin = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = roleIds[TenantRoles.HospitalAdmin],
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Hospital A staff authorization regression"
        };
        hospitalAdmin.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = hospitalAdmin.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalA
        });

        var facilityViewer = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = roleIds[TenantRoles.FacilityViewer],
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Hospital B staff authorization regression"
        };
        facilityViewer.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = facilityViewer.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalB
        });

        db.TenantMemberships.Add(membership);
        db.MembershipRoleAssignments.AddRange(hospitalAdmin, facilityViewer);
        await db.SaveChangesAsync();
    }

    private HttpClient CreateClient(Guid tenantId, string subject = TestJwtTokenFactory.Subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
