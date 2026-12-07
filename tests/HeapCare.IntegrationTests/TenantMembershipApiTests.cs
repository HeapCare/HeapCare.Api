using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class TenantMembershipApiTests
{
    private readonly FacilityApiFactory _factory;

    public TenantMembershipApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }


    [Fact]
    public async Task GlobalIdentity_IsSharedAcrossTenantMembershipsAndPlatformOperator()
    {
        var firstTenant = Guid.NewGuid();
        var secondTenant = Guid.NewGuid();

        await _factory.SeedTenantMembershipAsync(firstTenant, TenantRoles.HospitalAdmin);
        await _factory.SeedTenantMembershipAsync(secondTenant, TenantRoles.ClinicalUser);
        await _factory.SeedPlatformOperatorAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var memberships = await db.TenantMemberships.IgnoreQueryFilters()
            .Where(value => value.Subject == TestJwtTokenFactory.Subject)
            .OrderBy(value => value.TenantId)
            .ToListAsync();
        var membershipA = Assert.Single(memberships, value => value.TenantId == firstTenant);
        var membershipB = Assert.Single(memberships, value => value.TenantId == secondTenant);
        var platformOperator = await db.PlatformOperators.SingleAsync(
            value => value.Issuer == TestJwtTokenFactory.Issuer &&
                     value.Subject == TestJwtTokenFactory.Subject);

        Assert.NotEqual(Guid.Empty, membershipA.UserIdentityId);
        Assert.Equal(membershipA.UserIdentityId, membershipB.UserIdentityId);
        Assert.Equal(membershipA.UserIdentityId, platformOperator.UserIdentityId);

        var identityCount = await db.UserIdentities.CountAsync(
            value => value.Issuer == TestJwtTokenFactory.Issuer &&
                     value.Subject == TestJwtTokenFactory.Subject);
        Assert.Equal(1, identityCount);

        // Issuer is part of the identity key. The same subject from another
        // OIDC authority must remain a distinct global identity.
        var otherIssuerIdentity = await UserIdentityResolver.ResolveAsync(
            db,
            "https://other-issuer.example",
            TestJwtTokenFactory.Subject,
            CancellationToken.None);
        Assert.NotEqual(membershipA.UserIdentityId, otherIssuerIdentity.Id);
    }

    [Fact]
    public async Task InitialAdministrator_IsPlatformProvisionedAndOnlyOneBootstrapWins()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(platformClient, "Bootstrap tenant", "bootstrap-tenant");

        using var firstClient = CreateClient(TestJwtTokenFactory.Subject);
        using var secondClient = CreateClient(TestJwtTokenFactory.Subject);

        var firstTask = firstClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "first-admin" });
        var secondTask = secondClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "second-admin" });

        using var firstResponse = await firstTask;
        using var secondResponse = await secondTask;

        var statuses = new[] { firstResponse.StatusCode, secondResponse.StatusCode };
        Assert.Equal(
            HttpStatusCode.Created,
            Assert.Single(statuses, status => status == HttpStatusCode.Created));
        Assert.Equal(
            HttpStatusCode.Conflict,
            Assert.Single(statuses, status => status == HttpStatusCode.Conflict));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var memberships = await db.TenantMemberships.IgnoreQueryFilters()
            .Where(value => value.TenantId == tenantId)
            .Include(value => value.Scopes)
            .ToListAsync();

        var membership = Assert.Single(memberships);
        Assert.Equal(TenantRoles.TenantAdmin, membership.Role);
        Assert.True(membership.IsActive);
        var tenantScope = Assert.Single(membership.Scopes);
        Assert.Equal(OrganizationScopeTypes.Tenant, tenantScope.ScopeType);
        Assert.Null(tenantScope.HospitalId);
        Assert.Null(tenantScope.DepartmentId);

        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        var retryBootstrap = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = membership.Subject });
        Assert.Equal(HttpStatusCode.OK, retryBootstrap.StatusCode);
        var retriedMembership = await retryBootstrap.Content.ReadFromJsonAsync<MembershipResponse>();
        Assert.NotNull(retriedMembership);
        Assert.Equal(membership.Id, retriedMembership!.Id);

        using var winningAdminClient = CreateClient(membership.Subject, tenantId);
        var hospitalList = await winningAdminClient.GetAsync("/api/v1/hospitals");
        Assert.Equal(HttpStatusCode.OK, hospitalList.StatusCode);
    }

    [Fact]
    public async Task DepartmentScopedManager_CannotReadOrMutateOtherHospitalData()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(platformClient, "Scope tenant", "scope-tenant");
        var initialAdminResponse = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "tenant-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdminResponse.StatusCode);

        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        using var adminClient = CreateClient("tenant-admin", tenantId);

        var hospitalA = await CreateHospitalAsync(adminClient, "Hospital A", "HOSP-A");
        var hospitalB = await CreateHospitalAsync(adminClient, "Hospital B", "HOSP-B");
        var departmentA = await CreateDepartmentAsync(adminClient, hospitalA, "Cardiology A");
        var departmentB = await CreateDepartmentAsync(adminClient, hospitalB, "Cardiology B");

        var membershipResponse = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "department-manager",
                role = TenantRoles.FacilityManager,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentA }
                }
            });
        Assert.Equal(HttpStatusCode.Created, membershipResponse.StatusCode);
        var membership = await membershipResponse.Content.ReadFromJsonAsync<MembershipResponse>();
        Assert.NotNull(membership);

        // Replacing the same scope must delete the old row before inserting its
        // replacement, rather than colliding with the filtered unique index.
        var sameScopeUpdate = await adminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}",
            new
            {
                role = TenantRoles.FacilityManager,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentA }
                }
            });
        var sameScopeBody = await sameScopeUpdate.Content.ReadAsStringAsync();
        Assert.True(
            sameScopeUpdate.StatusCode == HttpStatusCode.OK,
            $"Scope update returned {(int)sameScopeUpdate.StatusCode}: {sameScopeBody}");

        var reassignResponse = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "scope-reassigned",
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentA }
                }
            });
        Assert.Equal(HttpStatusCode.Created, reassignResponse.StatusCode);
        var reassignMembership = await reassignResponse.Content.ReadFromJsonAsync<MembershipResponse>();
        Assert.NotNull(reassignMembership);

        var reassignment = await adminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{reassignMembership!.Id:D}",
            new
            {
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentB }
                }
            });
        var reassignmentBody = await reassignment.Content.ReadAsStringAsync();
        Assert.True(
            reassignment.StatusCode == HttpStatusCode.OK,
            $"Department reassignment returned {(int)reassignment.StatusCode}: {reassignmentBody}");

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var persistedScope = await verifyDb.TenantMembershipScopes.IgnoreQueryFilters()
                .SingleAsync(value => value.MembershipId == reassignMembership.Id);
            Assert.Equal(departmentB, persistedScope.DepartmentId);
            Assert.Equal(hospitalB, persistedScope.HospitalId);
        }

        using var managerClient = CreateClient("department-manager", tenantId);
        var hospitalList = await managerClient.GetFromJsonAsync<JsonElement>("/api/v1/hospitals");
        Assert.Equal(1, hospitalList.GetProperty("totalCount").GetInt32());
        Assert.Equal(
            hospitalA,
            hospitalList.GetProperty("items")[0].GetProperty("id").GetGuid());

        var hiddenHospital = await managerClient.GetAsync($"/api/v1/hospitals/{hospitalB:D}");
        Assert.Equal(HttpStatusCode.NotFound, hiddenHospital.StatusCode);

        var ownDepartments = await managerClient.GetFromJsonAsync<JsonElement>(
            $"/api/v1/hospitals/{hospitalA:D}/departments");
        Assert.Equal(1, ownDepartments.GetProperty("totalCount").GetInt32());
        Assert.Equal(
            departmentA,
            ownDepartments.GetProperty("items")[0].GetProperty("id").GetGuid());

        var foreignDepartments = await managerClient.GetAsync(
            $"/api/v1/hospitals/{hospitalB:D}/departments");
        Assert.Equal(HttpStatusCode.NotFound, foreignDepartments.StatusCode);
        Assert.Equal(
            "application/problem+json",
            foreignDepartments.Content.Headers.ContentType?.MediaType);
        using var foreignDepartmentProblem =
            JsonDocument.Parse(await foreignDepartments.Content.ReadAsStringAsync());
        Assert.Equal(404, foreignDepartmentProblem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(
            "Resource not found",
            foreignDepartmentProblem.RootElement.GetProperty("title").GetString());

        var createWard = await managerClient.PostAsJsonAsync(
            $"/api/v1/departments/{departmentA:D}/wards",
            new { name = "Allowed ward" });
        Assert.Equal(HttpStatusCode.Created, createWard.StatusCode);

        var crossDepartmentWard = await managerClient.PostAsJsonAsync(
            $"/api/v1/departments/{departmentB:D}/wards",
            new { name = "Forbidden ward" });
        Assert.Equal(HttpStatusCode.NotFound, crossDepartmentWard.StatusCode);

        var modifyParentHospital = await managerClient.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}",
            new { name = "Attempted parent edit", code = "HOSP-A" });
        Assert.Equal(HttpStatusCode.NotFound, modifyParentHospital.StatusCode);

        var createDepartmentAtParent = await managerClient.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/departments",
            new { name = "Not allowed department", code = "NOPE" });
        Assert.Equal(HttpStatusCode.NotFound, createDepartmentAtParent.StatusCode);

        var managerListMemberships = await managerClient.GetAsync("/api/v1/tenant/memberships");
        Assert.Equal(HttpStatusCode.Forbidden, managerListMemberships.StatusCode);

        var deactivate = await adminClient.PostAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        var inactiveRead = await managerClient.GetAsync("/api/v1/hospitals");
        Assert.Equal(HttpStatusCode.Forbidden, inactiveRead.StatusCode);

        var reactivate = await adminClient.PostAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/reactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);

        var activeRead = await managerClient.GetAsync("/api/v1/hospitals");
        Assert.Equal(HttpStatusCode.OK, activeRead.StatusCode);

        var initialAdminId = await GetInitialAdminIdAsync(tenantId);
        var selfDeactivate = await adminClient.PostAsync(
            $"/api/v1/tenant/memberships/{initialAdminId:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.Conflict, selfDeactivate.StatusCode);

        var selfUpdate = await adminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{initialAdminId:D}",
            new
            {
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Conflict, selfUpdate.StatusCode);
    }

    [Fact]
    public async Task HospitalScopedAdministrator_ListsOnlyMembershipsWithinHospitalScope()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(
            platformClient, "Scoped membership list tenant", "scoped-membership-list");
        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "scoped-list-tenant-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);

        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate", content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        using var tenantAdmin = CreateClient("scoped-list-tenant-admin", tenantId);
        var hospitalA = await CreateHospitalAsync(tenantAdmin, "Scoped List Hospital A", "LIST-A");
        var hospitalB = await CreateHospitalAsync(tenantAdmin, "Scoped List Hospital B", "LIST-B");
        var departmentA = await CreateDepartmentAsync(tenantAdmin, hospitalA, "Scoped List Department A");

        async Task<Guid> CreateMembershipAsync(
            string subject,
            string role,
            object scope)
        {
            var response = await tenantAdmin.PostAsJsonAsync(
                "/api/v1/tenant/memberships",
                new
                {
                    issuer = TestJwtTokenFactory.Issuer,
                    subject,
                    role,
                    scopes = new[] { scope }
                });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var membership = await response.Content.ReadFromJsonAsync<MembershipResponse>();
            Assert.NotNull(membership);
            return membership!.Id;
        }

        var hospitalMemberId = await CreateMembershipAsync(
            "scoped-list-hospital-member",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalA });
        var departmentMemberId = await CreateMembershipAsync(
            "scoped-list-department-member",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentA });
        var otherHospitalMemberId = await CreateMembershipAsync(
            "scoped-list-other-hospital-member",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalB });
        var tenantWideMemberId = await CreateMembershipAsync(
            "scoped-list-tenant-wide-member",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Tenant });

        var scopedAdminResponse = await tenantAdmin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "scoped-list-hospital-admin",
                role = TenantRoles.HospitalAdmin,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalA }
                }
            });
        Assert.Equal(HttpStatusCode.Created, scopedAdminResponse.StatusCode);
        var scopedAdmin = await scopedAdminResponse.Content.ReadFromJsonAsync<MembershipResponse>();
        Assert.NotNull(scopedAdmin);

        using var hospitalAdmin = CreateClient("scoped-list-hospital-admin", tenantId);
        var response = await hospitalAdmin.GetAsync("/api/v1/tenant/memberships?page=1&pageSize=100");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        var items = root.GetProperty("items").EnumerateArray().ToArray();
        var returnedIds = items.Select(item => item.GetProperty("id").GetGuid()).ToHashSet();

        Assert.Equal(3, root.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, items.Length);
        Assert.Contains(hospitalMemberId, returnedIds);
        Assert.Contains(departmentMemberId, returnedIds);
        Assert.Contains(scopedAdmin!.Id, returnedIds);
        Assert.DoesNotContain(otherHospitalMemberId, returnedIds);
        Assert.DoesNotContain(tenantWideMemberId, returnedIds);
    }

    [Fact]
    public async Task DepartmentScopedAdministrator_ListsOnlyMembershipsWithinDepartmentScope()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(
            platformClient, "Department membership list tenant", "department-membership-list");
        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "department-list-tenant-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);
        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate", content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        using var tenantAdmin = CreateClient("department-list-tenant-admin", tenantId);
        var hospital = await CreateHospitalAsync(tenantAdmin, "Department List Hospital", "DEPT-LIST");
        var departmentA = await CreateDepartmentAsync(tenantAdmin, hospital, "Department A");
        var departmentB = await CreateDepartmentAsync(tenantAdmin, hospital, "Department B");

        async Task<Guid> CreateMembershipAsync(string subject, string role, object scope)
        {
            var response = await tenantAdmin.PostAsJsonAsync(
                "/api/v1/tenant/memberships",
                new
                {
                    issuer = TestJwtTokenFactory.Issuer,
                    subject,
                    role,
                    scopes = new[] { scope }
                });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var membership = await response.Content.ReadFromJsonAsync<MembershipResponse>();
            Assert.NotNull(membership);
            return membership!.Id;
        }

        var ownDepartmentMemberId = await CreateMembershipAsync(
            "department-list-own-member",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentA });
        var otherDepartmentMemberId = await CreateMembershipAsync(
            "department-list-other-member",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentB });
        var hospitalWideMemberId = await CreateMembershipAsync(
            "department-list-hospital-member",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospital });

        var scopedAdminRoleResponse = await tenantAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Department Membership Administrator",
                description = "Can manage memberships within one department only.",
                permissionCodes = new[] { TenantPermissions.MembershipManage },
                reason = "Create a department-scoped membership administrator for isolation tests."
            });
        Assert.Equal(HttpStatusCode.Created, scopedAdminRoleResponse.StatusCode);
        using var scopedAdminRoleDocument = JsonDocument.Parse(
            await scopedAdminRoleResponse.Content.ReadAsStringAsync());
        var scopedAdminRoleCode = scopedAdminRoleDocument.RootElement.GetProperty("code").GetString();
        Assert.False(string.IsNullOrWhiteSpace(scopedAdminRoleCode));

        var scopedAdminId = await CreateMembershipAsync(
            "department-list-scoped-admin",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentA });
        var scopedAdminAssignmentResponse = await tenantAdmin.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{scopedAdminId:D}/role-assignments",
            new
            {
                roleCode = scopedAdminRoleCode,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Department, departmentId = departmentA } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "Grant department-scoped membership administration for isolation tests."
            });
        Assert.Equal(HttpStatusCode.Created, scopedAdminAssignmentResponse.StatusCode);

        using var departmentAdmin = CreateClient("department-list-scoped-admin", tenantId);
        var response = await departmentAdmin.GetAsync("/api/v1/tenant/memberships?page=1&pageSize=100");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        var items = root.GetProperty("items").EnumerateArray().ToArray();
        var returnedIds = items.Select(item => item.GetProperty("id").GetGuid()).ToHashSet();

        Assert.Equal(2, root.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, items.Length);
        Assert.Contains(ownDepartmentMemberId, returnedIds);
        Assert.Contains(scopedAdminId, returnedIds);
        Assert.DoesNotContain(otherDepartmentMemberId, returnedIds);
        Assert.DoesNotContain(hospitalWideMemberId, returnedIds);
    }

    [Fact]
    public async Task MembershipAdministration_CannotBorrowLegacyTenantScopeFromHospitalOnlyAssignment()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(
            platformClient,
            "Assignment-scoped membership administration tenant",
            $"membership-assignment-{Guid.NewGuid():N}");
        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "membership-assignment-tenant-admin"
            });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.HospitalAdmin, subject: "membership-assignment-scoped-admin");
        var activateTenant = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, activateTenant.StatusCode);

        using var tenantAdmin = CreateClient("membership-assignment-tenant-admin", tenantId);
        var hospitalA = await CreateHospitalAsync(
            tenantAdmin, "Membership Assignment Hospital A", $"MEM-A-{Guid.NewGuid():N}"[..12]);
        var hospitalB = await CreateHospitalAsync(
            tenantAdmin, "Membership Assignment Hospital B", $"MEM-B-{Guid.NewGuid():N}"[..12]);
        var departmentA = await CreateDepartmentAsync(
            tenantAdmin, hospitalA, "Membership Assignment Department A");

        async Task<Guid> CreateMembershipAsync(string subject, string role, object scope)
        {
            var response = await tenantAdmin.PostAsJsonAsync(
                "/api/v1/tenant/memberships",
                new
                {
                    issuer = TestJwtTokenFactory.Issuer,
                    subject,
                    role,
                    scopes = new[] { scope }
                });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var membership = await response.Content.ReadFromJsonAsync<MembershipResponse>();
            Assert.NotNull(membership);
            return membership!.Id;
        }

        var memberAId = await CreateMembershipAsync(
            "membership-assignment-member-a",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalA });
        var memberBId = await CreateMembershipAsync(
            "membership-assignment-member-b",
            TenantRoles.FacilityViewer,
            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalB });
        Guid scopedAdminId;

        // Retain the broad legacy Tenant scope and HospitalAdmin route claim,
        // while narrowing the active role assignment to Hospital A only.
        using (var setupScope = _factory.Services.CreateScope())
        {
            setupScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var setupDb = setupScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var scopedAdmin = await setupDb.TenantMemberships
                .Include(value => value.Scopes)
                .SingleAsync(value =>
                    value.TenantId == tenantId &&
                    value.Subject == "membership-assignment-scoped-admin");
            scopedAdminId = scopedAdmin.Id;
            Assert.Contains(scopedAdmin.Scopes, value =>
                value.ScopeType == OrganizationScopeTypes.Tenant);

            var assignment = await setupDb.MembershipRoleAssignments
                .Include(value => value.Scopes)
                .SingleAsync(value =>
                    value.TenantId == tenantId &&
                    value.MembershipId == scopedAdminId &&
                    value.Status == MembershipRoleAssignmentStatuses.Active);
            setupDb.MembershipRoleAssignmentScopes.RemoveRange(assignment.Scopes.ToArray());
            await setupDb.SaveChangesAsync();
            setupDb.MembershipRoleAssignmentScopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = assignment.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalA
            });
            await setupDb.SaveChangesAsync();
        }

        using var scopedAdminClient = CreateClient("membership-assignment-scoped-admin", tenantId);
        var listResponse = await scopedAdminClient.GetAsync(
            "/api/v1/tenant/memberships?page=1&pageSize=100");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<MembershipPageResponse>();
        Assert.NotNull(list);
        var onlyVisibleMembership = Assert.Single(list!.Items);
        Assert.Equal(memberAId, onlyVisibleMembership.Id);
        Assert.NotEqual(Guid.Empty, onlyVisibleMembership.UserIdentityId);
        Assert.DoesNotContain(list.Items, value => value.Id == memberBId);
        Assert.DoesNotContain(list.Items, value => value.Id == scopedAdminId);

        var createAtA = await scopedAdminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "membership-assignment-new-a",
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalA }
                }
            });
        Assert.Equal(HttpStatusCode.Created, createAtA.StatusCode);

        var createAtB = await scopedAdminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "membership-assignment-new-b",
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalB }
                }
            });
        Assert.Equal(HttpStatusCode.Forbidden, createAtB.StatusCode);

        var updateAtB = await scopedAdminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{memberBId:D}",
            new
            {
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalA }
                }
            });
        Assert.Equal(HttpStatusCode.NotFound, updateAtB.StatusCode);

        var deactivateAtB = await scopedAdminClient.PostAsync(
            $"/api/v1/tenant/memberships/{memberBId:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, deactivateAtB.StatusCode);

        var updateAtA = await scopedAdminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{memberAId:D}",
            new
            {
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Department,
                        departmentId = departmentA
                    }
                }
            });
        Assert.Equal(HttpStatusCode.OK, updateAtA.StatusCode);
        var updatedMember = await updateAtA.Content.ReadFromJsonAsync<MembershipResponseWithScopes>();
        Assert.NotNull(updatedMember);
        var onlyUpdatedScope = Assert.Single(updatedMember!.Scopes);
        Assert.Equal(OrganizationScopeTypes.Department, onlyUpdatedScope.ScopeType);
        Assert.Equal(hospitalA, onlyUpdatedScope.HospitalId);
        Assert.Equal(departmentA, onlyUpdatedScope.DepartmentId);

        var deactivateAtA = await scopedAdminClient.PostAsync(
            $"/api/v1/tenant/memberships/{memberAId:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivateAtA.StatusCode);
        var reactivateAtA = await scopedAdminClient.PostAsync(
            $"/api/v1/tenant/memberships/{memberAId:D}/reactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, reactivateAtA.StatusCode);

        using var verificationScope = _factory.Services.CreateScope();
        verificationScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var legacyAdmin = await verificationDb.TenantMemberships.AsNoTracking()
            .Include(value => value.Scopes)
            .SingleAsync(value => value.Id == scopedAdminId);
        Assert.Contains(legacyAdmin.Scopes, value =>
            value.ScopeType == OrganizationScopeTypes.Tenant);

        var adminAssignment = await verificationDb.MembershipRoleAssignments.AsNoTracking()
            .Include(value => value.Scopes)
            .SingleAsync(value =>
                value.MembershipId == scopedAdminId &&
                value.Status == MembershipRoleAssignmentStatuses.Active);
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA) },
            adminAssignment.Scopes.Select(value =>
                new OrganizationScope(value.ScopeType, value.HospitalId, value.DepartmentId)));

        var deniedMembershipWasCreated = await verificationDb.TenantMemberships.AnyAsync(
            value => value.Subject == "membership-assignment-new-b");
        Assert.False(deniedMembershipWasCreated);
    }

    [Fact]
    public async Task MembershipCreation_RejectsUnknownOrOutOfTenantOrganizationScope()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(platformClient, "Validation tenant", "validation-tenant");
        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "validation-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);

        await platformClient.PostAsync($"/api/v1/platform/tenants/{tenantId:D}/activate", content: null);
        using var adminClient = CreateClient("validation-admin", tenantId);

        var unknownScope = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "unknown-scope-user",
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = "Global" } }
            });
        Assert.Equal(HttpStatusCode.BadRequest, unknownScope.StatusCode);

        var outOfTenantHospital = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "foreign-hospital-user",
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = Guid.NewGuid() }
                }
            });
        Assert.Equal(HttpStatusCode.NotFound, outOfTenantHospital.StatusCode);
    }

    [Fact]
    public async Task MembershipCreation_RejectsDepartmentPairedWithDifferentHospitalAndPersistsCanonicalParent()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(
            platformClient, "Department scope validation tenant", "department-scope-validation");
        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "department-scope-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);

        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate", content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        using var adminClient = CreateClient("department-scope-admin", tenantId);
        var hospitalA = await CreateHospitalAsync(adminClient, "Scope Hospital A", "SCOPE-A");
        var hospitalB = await CreateHospitalAsync(adminClient, "Scope Hospital B", "SCOPE-B");
        var departmentA = await CreateDepartmentAsync(adminClient, hospitalA, "Department A");
        var departmentB = await CreateDepartmentAsync(adminClient, hospitalB, "Department B");

        var mismatchedParent = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "mismatched-department-scope",
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Department,
                        hospitalId = hospitalA,
                        departmentId = departmentB
                    }
                }
            });
        Assert.Equal(HttpStatusCode.BadRequest, mismatchedParent.StatusCode);

        var canonicalDepartmentScope = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "canonical-department-scope",
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Department,
                        departmentId = departmentA
                    }
                }
            });

        Assert.Equal(HttpStatusCode.Created, canonicalDepartmentScope.StatusCode);
        using var document = JsonDocument.Parse(
            await canonicalDepartmentScope.Content.ReadAsStringAsync());
        var scope = Assert.Single(document.RootElement.GetProperty("scopes").EnumerateArray());
        Assert.Equal(OrganizationScopeTypes.Department,
            scope.GetProperty("scopeType").GetString());
        Assert.Equal(hospitalA, scope.GetProperty("hospitalId").GetGuid());
        Assert.Equal(departmentA, scope.GetProperty("departmentId").GetGuid());
    }

    [Fact]
    public async Task MembershipRoleScopeAndActivationChanges_AreAuditedAsMetadata()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(
            platformClient, "Membership audit tenant", "membership-audit-tenant");
        var provision = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "membership-audit-admin" });
        Assert.Equal(HttpStatusCode.Created, provision.StatusCode);

        var activateTenant = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, activateTenant.StatusCode);

        using var adminClient = CreateClient("membership-audit-admin", tenantId);
        var hospitalId = await CreateHospitalAsync(
            adminClient, "Membership audit hospital", "MEM-AUDIT");
        var departmentId = await CreateDepartmentAsync(
            adminClient, hospitalId, "Membership audit department");

        var createMembership = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "membership-audit-target",
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Department,
                        departmentId
                    }
                }
            });
        Assert.Equal(HttpStatusCode.Created, createMembership.StatusCode);
        var targetMembership = await createMembership.Content.ReadFromJsonAsync<MembershipResponse>();
        Assert.NotNull(targetMembership);

        using (var baselineScope = _factory.Services.CreateScope())
        {
            baselineScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var baselineDb = baselineScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var existingAuditIds = await baselineDb.AuditEvents.IgnoreQueryFilters()
                .Where(value => value.TenantId == tenantId &&
                                value.ActorSubject == "membership-audit-admin")
                .Select(value => value.Id)
                .ToListAsync();

            var update = await adminClient.PutAsJsonAsync(
                $"/api/v1/tenant/memberships/{targetMembership!.Id:D}",
                new
                {
                    role = TenantRoles.FacilityManager,
                    scopes = new[]
                    {
                        new
                        {
                            scopeType = OrganizationScopeTypes.Hospital,
                            hospitalId
                        }
                    }
                });
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);

            var deactivate = await adminClient.PostAsync(
                $"/api/v1/tenant/memberships/{targetMembership.Id:D}/deactivate",
                content: null);
            Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

            var reactivate = await adminClient.PostAsync(
                $"/api/v1/tenant/memberships/{targetMembership.Id:D}/reactivate",
                content: null);
            Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);

            var adminMembershipId = await baselineDb.TenantMemberships.IgnoreQueryFilters()
                .Where(value => value.TenantId == tenantId &&
                                value.Subject == "membership-audit-admin")
                .Select(value => value.Id)
                .SingleAsync();
            var deniedSelfUpdate = await adminClient.PutAsJsonAsync(
                $"/api/v1/tenant/memberships/{adminMembershipId:D}",
                new
                {
                    role = TenantRoles.FacilityViewer,
                    scopes = new[]
                    {
                        new { scopeType = OrganizationScopeTypes.Tenant }
                    }
                });
            Assert.Equal(HttpStatusCode.Conflict, deniedSelfUpdate.StatusCode);

            // Read the audit rows in the same tenant context and exclude fixture
            // activity so this assertion is deterministic even as setup evolves.
            var auditEvents = await baselineDb.AuditEvents.IgnoreQueryFilters()
                .Where(value => value.TenantId == tenantId &&
                                value.ActorSubject == "membership-audit-admin" &&
                                !existingAuditIds.Contains(value.Id))
                .ToListAsync();

            Assert.Equal(4, auditEvents.Count);
            var targetAudits = auditEvents
                .Where(value => value.ResourceId == targetMembership.Id)
                .ToList();
            Assert.Equal(3, targetAudits.Count);

            var updateAudit = Assert.Single(
                targetAudits, value => value.Action == "UpdateTenantMembership");
            var deactivateAudit = Assert.Single(
                targetAudits, value => value.Action == "DeactivateTenantMembership");
            var reactivateAudit = Assert.Single(
                targetAudits, value => value.Action == "ReactivateTenantMembership");

            Assert.Equal("PUT", updateAudit.HttpMethod);
            Assert.Equal("POST", deactivateAudit.HttpMethod);
            Assert.Equal("POST", reactivateAudit.HttpMethod);

            Assert.All(targetAudits, audit =>
            {
                Assert.Equal(tenantId, audit.TenantId);
                Assert.Equal(tenantId, audit.RequestedTenantId);
                Assert.Equal(TestJwtTokenFactory.Issuer, audit.ActorIssuer);
                Assert.Equal("membership-audit-admin", audit.ActorSubject);
                Assert.Equal("Tenant memberships", audit.ResourceType);
                Assert.Equal(targetMembership.Id, audit.ResourceId);
                Assert.Equal("Succeeded", audit.Outcome);
                Assert.Equal((int)HttpStatusCode.OK, audit.StatusCode);
            });

            var selfUpdateAudit = Assert.Single(
                auditEvents, value => value.ResourceId == adminMembershipId);
            Assert.Equal("UpdateTenantMembership", selfUpdateAudit.Action);
            Assert.Equal("PUT", selfUpdateAudit.HttpMethod);
            Assert.Equal(tenantId, selfUpdateAudit.TenantId);
            Assert.Equal(tenantId, selfUpdateAudit.RequestedTenantId);
            Assert.Equal(TestJwtTokenFactory.Issuer, selfUpdateAudit.ActorIssuer);
            Assert.Equal("membership-audit-admin", selfUpdateAudit.ActorSubject);
            Assert.Equal("Tenant memberships", selfUpdateAudit.ResourceType);
            Assert.Equal("Rejected", selfUpdateAudit.Outcome);
            Assert.Equal((int)HttpStatusCode.Conflict, selfUpdateAudit.StatusCode);

            var persistedAdmin = await baselineDb.TenantMemberships.IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(value => value.Id == adminMembershipId);
            Assert.Equal(TenantRoles.TenantAdmin, persistedAdmin.Role);
            Assert.True(persistedAdmin.IsActive);
        }
    }


    [Fact]
    public async Task MembershipCrud_DualWritesRoleAssignmentAndRetainsRevokedHistory()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(
            platformClient, "Role assignment tenant", $"role-assignment-{Guid.NewGuid():N}");
        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "role-assignment-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);

        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        using var adminClient = CreateClient("role-assignment-admin", tenantId);
        var hospitalId = await CreateHospitalAsync(
            adminClient, "Role assignment hospital", "ROLE-ASG");
        var departmentId = await CreateDepartmentAsync(
            adminClient, hospitalId, "Role assignment department");

        const string targetSubject = "role-assignment-target";
        var create = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = targetSubject,
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Department,
                        departmentId
                    }
                }
            });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var membership = await create.Content.ReadFromJsonAsync<MembershipResponse>();
        Assert.NotNull(membership);

        async Task<MembershipRoleAssignment[]> LoadAssignmentsAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            return await db.MembershipRoleAssignments.IgnoreQueryFilters()
                .AsNoTracking()
                .Include(value => value.Scopes)
                .Where(value => value.TenantId == tenantId &&
                                value.MembershipId == membership!.Id)
                .OrderBy(value => value.EffectiveFromUtc)
                .ToArrayAsync();
        }

        async Task<Guid> RoleIdAsync(string roleCode)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            return await db.TenantRoles.IgnoreQueryFilters()
                .Where(value => value.TenantId == tenantId && value.Code == roleCode)
                .Select(value => value.Id)
                .SingleAsync();
        }

        var viewerRoleId = await RoleIdAsync(TenantRoles.FacilityViewer);
        var createdAssignments = await LoadAssignmentsAsync();
        var createdAssignment = Assert.Single(createdAssignments);
        Assert.Equal(viewerRoleId, createdAssignment.RoleId);
        Assert.Equal(MembershipRoleAssignmentStatuses.Active, createdAssignment.Status);
        var createdScope = Assert.Single(createdAssignment.Scopes);
        Assert.Equal(OrganizationScopeTypes.Department, createdScope.ScopeType);
        Assert.Equal(hospitalId, createdScope.HospitalId);
        Assert.Equal(departmentId, createdScope.DepartmentId);
        Assert.Equal(TestJwtTokenFactory.Issuer, createdAssignment.AssignedByIssuer);
        Assert.Equal("role-assignment-admin", createdAssignment.AssignedBySubject);

        var update = await adminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}",
            new
            {
                role = TenantRoles.FacilityManager,
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Hospital,
                        hospitalId
                    }
                }
            });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var managerRoleId = await RoleIdAsync(TenantRoles.FacilityManager);
        var updatedAssignments = await LoadAssignmentsAsync();
        Assert.Equal(2, updatedAssignments.Length);
        var revokedAssignment = Assert.Single(updatedAssignments,
            value => value.Status == MembershipRoleAssignmentStatuses.Revoked);
        var activeAssignment = Assert.Single(updatedAssignments,
            value => value.Status == MembershipRoleAssignmentStatuses.Active);
        Assert.Equal(viewerRoleId, revokedAssignment.RoleId);
        Assert.NotNull(revokedAssignment.EffectiveUntilUtc);
        Assert.True(revokedAssignment.EffectiveUntilUtc > revokedAssignment.EffectiveFromUtc);
        Assert.Equal(managerRoleId, activeAssignment.RoleId);
        Assert.Equal(TestJwtTokenFactory.Issuer, activeAssignment.AssignedByIssuer);
        Assert.Equal("role-assignment-admin", activeAssignment.AssignedBySubject);
        var activeScope = Assert.Single(activeAssignment.Scopes);
        Assert.Equal(OrganizationScopeTypes.Hospital, activeScope.ScopeType);
        Assert.Equal(hospitalId, activeScope.HospitalId);
        Assert.Null(activeScope.DepartmentId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var legacyScopes = await db.TenantMembershipScopes.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(value => value.TenantId == tenantId &&
                                value.MembershipId == membership.Id)
                .Select(value => new OrganizationScope(
                    value.ScopeType, value.HospitalId, value.DepartmentId))
                .ToArrayAsync();
            Assert.Equal(
                new[] { new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId) },
                legacyScopes);
        }

        var deactivate = await adminClient.PostAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        var inactiveAssignments = await LoadAssignmentsAsync();
        Assert.Single(inactiveAssignments,
            value => value.Status == MembershipRoleAssignmentStatuses.Active);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            Assert.False(await db.TenantMemberships.IgnoreQueryFilters()
                .Where(value => value.TenantId == tenantId && value.Id == membership.Id)
                .Select(value => value.IsActive)
                .SingleAsync());
        }

        var reactivate = await adminClient.PostAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/reactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var reactivatedAssignments = await LoadAssignmentsAsync();
        Assert.Equal(2, reactivatedAssignments.Length);
        Assert.Single(reactivatedAssignments,
            value => value.Status == MembershipRoleAssignmentStatuses.Active);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            Assert.True(await db.TenantMemberships.IgnoreQueryFilters()
                .Where(value => value.TenantId == tenantId && value.Id == membership.Id)
                .Select(value => value.IsActive)
                .SingleAsync());
        }
    }


    [Fact]
    public async Task MembershipReader_LoadsActiveRoleAssignmentsWithIndependentPermissionsAndScopes()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);

        var tenantId = await CreateTenantAsync(
            platformClient, "Assignment snapshot tenant", $"assignment-snapshot-{Guid.NewGuid():N}");
        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "assignment-snapshot-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);

        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        using var adminClient = CreateClient("assignment-snapshot-admin", tenantId);
        var hospitalId = await CreateHospitalAsync(
            adminClient, "Assignment snapshot hospital", "ASG-SNAPSHOT");
        var departmentId = await CreateDepartmentAsync(
            adminClient, hospitalId, "Assignment snapshot department");

        const string targetSubject = "assignment-snapshot-target";
        var createMembership = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = targetSubject,
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Department,
                        departmentId
                    }
                }
            });
        Assert.Equal(HttpStatusCode.Created, createMembership.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenantContext.SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.IgnoreQueryFilters()
            .SingleAsync(value =>
                value.TenantId == tenantId &&
                value.Issuer == TestJwtTokenFactory.Issuer &&
                value.Subject == targetSubject);

        var patientRegistrarRoleId = await db.TenantRoles.IgnoreQueryFilters()
            .Where(value =>
                value.TenantId == tenantId &&
                value.Code == TenantRoles.PatientRegistrar &&
                value.IsActive)
            .Select(value => value.Id)
            .SingleAsync();

        var patientRegistrarEntity = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = patientRegistrarRoleId,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-5),
            Reason = "Integration test: separate patient registrar assignment"
        };
        patientRegistrarEntity.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = patientRegistrarEntity.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalId
        });
        db.MembershipRoleAssignments.Add(patientRegistrarEntity);

        var clinicalRoleId = await db.TenantRoles.IgnoreQueryFilters()
            .Where(value =>
                value.TenantId == tenantId &&
                value.Code == TenantRoles.ClinicalUser &&
                value.IsActive)
            .Select(value => value.Id)
            .SingleAsync();
        var futureClinicalAssignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = clinicalRoleId,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(30),
            Reason = "Integration test: future assignment must not be effective yet"
        };
        futureClinicalAssignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = futureClinicalAssignment.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalId
        });
        db.MembershipRoleAssignments.Add(futureClinicalAssignment);
        await db.SaveChangesAsync();

        var reader = scope.ServiceProvider.GetRequiredService<ITenantMembershipReader>();
        var authorization = await reader.FindActiveMembershipAsync(
            tenantId,
            TestJwtTokenFactory.Issuer,
            targetSubject,
            CancellationToken.None);

        Assert.NotNull(authorization);
        Assert.Equal(TenantRoles.FacilityViewer, authorization!.Role);
        Assert.Equal(new[] { TenantPermissions.FacilityRead }, authorization.Permissions);
        Assert.DoesNotContain("patient.read", authorization.Permissions!);

        var assignments = Assert.IsAssignableFrom<IReadOnlyList<TenantRoleAssignmentAuthorization>>(
            authorization.RoleAssignments);
        Assert.Equal(2, assignments.Count);

        var facilityAssignment = Assert.Single(
            assignments, value => value.RoleCode == TenantRoles.FacilityViewer);
        Assert.Equal(MembershipRoleAssignmentStatuses.Active, facilityAssignment.Status);
        Assert.Contains(TenantPermissions.FacilityRead, facilityAssignment.Permissions);
        Assert.DoesNotContain("patient.read", facilityAssignment.Permissions);
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentId) },
            facilityAssignment.Scopes);

        var patientRegistrarAssignment = Assert.Single(
            assignments, value => value.RoleCode == TenantRoles.PatientRegistrar);
        Assert.Equal(MembershipRoleAssignmentStatuses.Active, patientRegistrarAssignment.Status);
        Assert.Contains("patient.read", patientRegistrarAssignment.Permissions);
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId) },
            patientRegistrarAssignment.Scopes);

        // The future ClinicalUser assignment is not part of the effective request snapshot.
        Assert.DoesNotContain(assignments, value => value.RoleCode == TenantRoles.ClinicalUser);
        Assert.NotEqual(facilityAssignment.AssignmentId, patientRegistrarAssignment.AssignmentId);
        Assert.All(assignments, value =>
        {
            Assert.Equal(tenantId, value.TenantId);
            Assert.Equal(membership.Id, value.MembershipId);
            Assert.True(value.EffectiveFromUtc <= DateTimeOffset.UtcNow);
        });
    }

    [Fact]
    public async Task IndependentRoleAssignments_CanBeListedAddedScopedUpdatedAndRevokedWithoutChangingLegacyMembership()
    {
        await _factory.SeedPlatformOperatorAsync();
        using var platformClient = CreateClient(TestJwtTokenFactory.Subject);
        var tenantId = await CreateTenantAsync(
            platformClient, "Independent assignment tenant", $"independent-assignment-{Guid.NewGuid():N}");

        var initialAdmin = await platformClient.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator",
            new { issuer = TestJwtTokenFactory.Issuer, subject = "assignment-lifecycle-admin" });
        Assert.Equal(HttpStatusCode.Created, initialAdmin.StatusCode);
        var activate = await platformClient.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate", content: null);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        using var adminClient = CreateClient("assignment-lifecycle-admin", tenantId);
        var hospitalA = await CreateHospitalAsync(adminClient, "Assignment Hospital A", "ASG-A");
        var hospitalB = await CreateHospitalAsync(adminClient, "Assignment Hospital B", "ASG-B");
        var departmentB = await CreateDepartmentAsync(adminClient, hospitalB, "Assignment Department B");

        const string targetSubject = "assignment-lifecycle-target";
        var createMembership = await adminClient.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = targetSubject,
                role = TenantRoles.FacilityViewer,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalA }
                }
            });
        Assert.Equal(HttpStatusCode.Created, createMembership.StatusCode);
        var membership = await createMembership.Content.ReadFromJsonAsync<MembershipResponse>();
        Assert.NotNull(membership);

        var createAssignment = await adminClient.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}/role-assignments",
            new
            {
                roleCode = TenantRoles.FacilityManager,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalB }
                },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "Approved operational assignment for Hospital B"
            });
        Assert.Equal(HttpStatusCode.Created, createAssignment.StatusCode);
        var created = await createAssignment.Content.ReadFromJsonAsync<TenantRoleAssignmentResponse>();
        Assert.NotNull(created);
        Assert.Equal(TenantRoles.FacilityManager, created!.RoleCode);
        Assert.Equal(MembershipRoleAssignmentStatuses.Active, created.Status);
        Assert.Equal(
            new[] { new MembershipScopeResponse(OrganizationScopeTypes.Hospital, hospitalB, null) },
            created.Scopes);

        // The legacy single-role adapter must reject a role already held as
        // an independent assignment rather than overwriting that assignment's scopes.
        var legacyRoleUpdate = await adminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}",
            new
            {
                role = TenantRoles.FacilityManager,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalA }
                }
            });
        Assert.Equal(HttpStatusCode.Conflict, legacyRoleUpdate.StatusCode);

        var listResponse = await adminClient.GetAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/role-assignments");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var assignments = await listResponse.Content.ReadFromJsonAsync<TenantRoleAssignmentResponse[]>();
        Assert.NotNull(assignments);
        Assert.Equal(2, assignments!.Length);
        Assert.Contains(assignments, value => value.RoleCode == TenantRoles.FacilityViewer);
        Assert.Contains(assignments, value => value.RoleCode == TenantRoles.FacilityManager);

        var updateScopes = await adminClient.PutAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/role-assignments/{created.Id:D}/scopes",
            new
            {
                scopes = new[]
                {
                    new
                    {
                        scopeType = OrganizationScopeTypes.Department,
                        departmentId = departmentB
                    }
                },
                reason = "Narrow operational assignment to Department B"
            });
        Assert.Equal(HttpStatusCode.OK, updateScopes.StatusCode);
        var updated = await updateScopes.Content.ReadFromJsonAsync<TenantRoleAssignmentResponse>();
        Assert.NotNull(updated);
        Assert.Equal(
            new[] { new MembershipScopeResponse(OrganizationScopeTypes.Department, hospitalB, departmentB) },
            updated!.Scopes);

        var revoke = await adminClient.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/role-assignments/{created.Id:D}/revoke",
            new { reason = "Operational assignment no longer required" });
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        var revoked = await revoke.Content.ReadFromJsonAsync<TenantRoleAssignmentResponse>();
        Assert.NotNull(revoked);
        Assert.Equal(MembershipRoleAssignmentStatuses.Revoked, revoked!.Status);
        Assert.NotNull(revoked.EffectiveUntilUtc);

        var historyResponse = await adminClient.GetAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/role-assignments/{created.Id:D}/history?page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var firstHistoryPage = await historyResponse.Content.ReadFromJsonAsync<TenantRoleAssignmentAuditPageResponse>();
        Assert.NotNull(firstHistoryPage);
        Assert.Equal(3, firstHistoryPage!.TotalCount);
        Assert.Equal(2, firstHistoryPage.PageSize);
        Assert.Equal(2, firstHistoryPage.Items.Count);
        Assert.Equal(new[] { "Created", "ScopesUpdated" }, firstHistoryPage.Items.Select(value => value.Action));

        var secondHistoryResponse = await adminClient.GetAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/role-assignments/{created.Id:D}/history?page=2&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, secondHistoryResponse.StatusCode);
        var secondHistoryPage = await secondHistoryResponse.Content.ReadFromJsonAsync<TenantRoleAssignmentAuditPageResponse>();
        Assert.NotNull(secondHistoryPage);
        Assert.Single(secondHistoryPage!.Items);
        Assert.Equal("Revoked", secondHistoryPage.Items[0].Action);

        var history = firstHistoryPage.Items.Concat(secondHistoryPage.Items).ToArray();
        Assert.Null(history[0].PreviousState);
        Assert.Equal(TenantRoles.FacilityManager, history[0].NewState.RoleCode);
        Assert.Equal(MembershipRoleAssignmentStatuses.Active, history[0].NewState.Status);
        Assert.Equal("Approved operational assignment for Hospital B", history[0].Reason);
        Assert.Equal(TestJwtTokenFactory.Issuer, history[0].ActorIssuer);
        Assert.Equal("assignment-lifecycle-admin", history[0].ActorSubject);
        Assert.Equal(
            new[] { new MembershipScopeResponse(OrganizationScopeTypes.Hospital, hospitalB, null) },
            history[0].NewState.Scopes);

        Assert.NotNull(history[1].PreviousState);
        Assert.Equal(
            new[] { new MembershipScopeResponse(OrganizationScopeTypes.Hospital, hospitalB, null) },
            history[1].PreviousState!.Scopes);
        Assert.Equal(
            new[] { new MembershipScopeResponse(OrganizationScopeTypes.Department, hospitalB, departmentB) },
            history[1].NewState.Scopes);
        Assert.Equal("Narrow operational assignment to Department B", history[1].Reason);

        Assert.NotNull(history[2].PreviousState);
        Assert.Equal(MembershipRoleAssignmentStatuses.Active, history[2].PreviousState!.Status);
        Assert.Equal(MembershipRoleAssignmentStatuses.Revoked, history[2].NewState.Status);
        Assert.Equal(
            new[] { new MembershipScopeResponse(OrganizationScopeTypes.Department, hospitalB, departmentB) },
            history[2].NewState.Scopes);
        Assert.Equal("Operational assignment no longer required", history[2].Reason);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var persistedMembership = await db.TenantMemberships.IgnoreQueryFilters()
            .Include(value => value.Scopes)
            .SingleAsync(value => value.TenantId == tenantId && value.Id == membership.Id);
        Assert.Equal(TenantRoles.FacilityViewer, persistedMembership.Role);
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA) },
            persistedMembership.Scopes.Select(value =>
                new OrganizationScope(value.ScopeType, value.HospitalId, value.DepartmentId)));

        var assignmentHistory = await db.MembershipRoleAssignments.IgnoreQueryFilters()
            .Include(value => value.Scopes)
            .Where(value => value.TenantId == tenantId && value.MembershipId == membership.Id)
            .ToArrayAsync();
        var revokedHistory = Assert.Single(
            assignmentHistory, value => value.Id == created.Id);
        Assert.Equal(MembershipRoleAssignmentStatuses.Revoked, revokedHistory.Status);
        Assert.Equal(TestJwtTokenFactory.Issuer, revokedHistory.AssignedByIssuer);
        Assert.Equal("assignment-lifecycle-admin", revokedHistory.AssignedBySubject);
        Assert.Equal("Operational assignment no longer required", revokedHistory.Reason);
        Assert.Equal(
            new[] { new OrganizationScope(OrganizationScopeTypes.Department, hospitalB, departmentB) },
            revokedHistory.Scopes.Select(value =>
                new OrganizationScope(value.ScopeType, value.HospitalId, value.DepartmentId)));

        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenantContext.SetTenant(tenantId);
        var reader = scope.ServiceProvider.GetRequiredService<ITenantMembershipReader>();
        var authorization = await reader.FindActiveMembershipAsync(
            tenantId, TestJwtTokenFactory.Issuer, targetSubject, CancellationToken.None);
        Assert.NotNull(authorization);
        var effectiveAssignments = Assert.IsAssignableFrom<IReadOnlyList<TenantRoleAssignmentAuthorization>>(
            authorization!.RoleAssignments);
        Assert.Single(effectiveAssignments);
        Assert.Equal(TenantRoles.FacilityViewer, effectiveAssignments[0].RoleCode);
        Assert.DoesNotContain(effectiveAssignments, value => value.RoleCode == TenantRoles.FacilityManager);

        var assignmentAudit = await db.AuditEvents.IgnoreQueryFilters()
            .Where(value => value.TenantId == tenantId && value.ResourceId == created.Id)
            .ToArrayAsync();
        Assert.Contains(assignmentAudit, value => value.Action == "CreateTenantMembershipRoleAssignment");
        Assert.Contains(assignmentAudit, value => value.Action == "UpdateTenantMembershipRoleAssignmentScopes");
        Assert.Contains(assignmentAudit, value => value.Action == "RevokeTenantMembershipRoleAssignment");
    }

    private async Task<Guid> CreateTenantAsync(HttpClient platformClient, string name, string slug)
    {
        var response = await platformClient.PostAsJsonAsync(
            "/api/v1/platform/tenants",
            new { name, slug });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var tenant = await response.Content.ReadFromJsonAsync<TenantResponse>();
        Assert.NotNull(tenant);
        return tenant!.Id;
    }

    private async Task<Guid> CreateHospitalAsync(HttpClient client, string name, string code)
    {
        var response = await client.PostAsJsonAsync("/api/v1/hospitals", new { name, code });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var hospital = await response.Content.ReadFromJsonAsync<HospitalResponse>();
        Assert.NotNull(hospital);
        return hospital!.Id;
    }

    private async Task<Guid> CreateDepartmentAsync(HttpClient client, Guid hospitalId, string name)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/departments",
            new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var department = await response.Content.ReadFromJsonAsync<DepartmentResponse>();
        Assert.NotNull(department);
        return department!.Id;
    }

    private async Task<Guid> GetInitialAdminIdAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.IgnoreQueryFilters()
            .SingleAsync(value => value.TenantId == tenantId &&
                                  value.Subject == "tenant-admin");
        return membership.Id;
    }

    private HttpClient CreateClient(string subject, Guid? tenantId = null)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject: subject));
        if (tenantId.HasValue)
        {
            client.DefaultRequestHeaders.Add(
                TenantContextMiddleware.HeaderName,
                tenantId.Value.ToString("D"));
        }
        return client;
    }

    private sealed record TenantResponse(Guid Id, string Name, string Slug, string Status);
    private sealed record HospitalResponse(Guid Id, string Name, string? Code);
    private sealed record DepartmentResponse(Guid Id, Guid HospitalId, string Name, string? Code);
    private sealed record MembershipResponse(Guid Id, string Role, bool IsActive, Guid UserIdentityId);
    private sealed record TenantRoleAssignmentResponse(
        Guid Id,
        Guid RoleId,
        string RoleCode,
        string Status,
        DateTimeOffset EffectiveFromUtc,
        DateTimeOffset? EffectiveUntilUtc,
        IReadOnlyList<MembershipScopeResponse> Scopes,
        string? Reason);
    private sealed record TenantRoleAssignmentSnapshotResponse(
        string RoleCode,
        string Status,
        DateTimeOffset EffectiveFromUtc,
        DateTimeOffset? EffectiveUntilUtc,
        IReadOnlyList<MembershipScopeResponse> Scopes);
    private sealed record TenantRoleAssignmentAuditResponse(
        Guid Id,
        string Action,
        string? ActorIssuer,
        string? ActorSubject,
        string Reason,
        TenantRoleAssignmentSnapshotResponse? PreviousState,
        TenantRoleAssignmentSnapshotResponse NewState,
        DateTimeOffset ChangedAtUtc);
    private sealed record TenantRoleAssignmentAuditPageResponse(
        IReadOnlyList<TenantRoleAssignmentAuditResponse> Items,
        int Page,
        int PageSize,
        int TotalCount);
    private sealed record MembershipScopeResponse(string ScopeType, Guid? HospitalId, Guid? DepartmentId);
    private sealed record MembershipResponseWithScopes(Guid Id, string Role, bool IsActive, IReadOnlyList<MembershipScopeResponse> Scopes);
    private sealed record MembershipPageResponse(IReadOnlyList<MembershipResponse> Items, int Page, int PageSize, int TotalCount);
}
