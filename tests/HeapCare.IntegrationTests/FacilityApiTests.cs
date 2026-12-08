using System.Net;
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
public sealed class FacilityApiTests
{
    private readonly FacilityApiFactory _factory;

    public FacilityApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task FacilityHierarchyCrud_IsTenantScopedAndPreservesResourceLocations()
    {
        using var client = await CreateTenantClientAsync(Guid.NewGuid());

        var hospitalCollection = "/api/v1/hospitals";
        var hospitalResponse = await client.PostAsJsonAsync(
            hospitalCollection,
            new { name = "Central Hospital", code = "CENTRAL" });
        var hospitalId = await AssertCreatedAsync(hospitalResponse, hospitalCollection);

        var secondHospitalResponse = await client.PostAsJsonAsync(
            hospitalCollection,
            new { name = "West Hospital", code = "WEST" });
        var secondHospitalId = await AssertCreatedAsync(secondHospitalResponse, hospitalCollection);

        var duplicateHospital = await client.PostAsJsonAsync(
            hospitalCollection,
            new { name = "Central Hospital", code = "OTHER" });
        await AssertProblemDetailsAsync(duplicateHospital, HttpStatusCode.Conflict, "Resource conflict");

        var duplicateHospitalUpdate = await client.PutAsJsonAsync(
            $"{hospitalCollection}/{hospitalId:D}",
            new { name = "West Hospital", code = "WEST" });
        Assert.Equal(HttpStatusCode.Conflict, duplicateHospitalUpdate.StatusCode);

        await AssertCollectionCountAsync(client, hospitalCollection, expectedCount: 2);

        var hospitalPage = await client.GetFromJsonAsync<JsonElement>(
            $"{hospitalCollection}?page=1&pageSize=1");
        Assert.Equal(2, hospitalPage.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, hospitalPage.GetProperty("pageSize").GetInt32());
        Assert.Single(hospitalPage.GetProperty("items").EnumerateArray());

        var departmentCollection = $"{hospitalCollection}/{hospitalId:D}/departments";
        var departmentResponse = await client.PostAsJsonAsync(
            departmentCollection,
            new { name = "Cardiology", code = "CARD" });
        var departmentId = await AssertCreatedAsync(departmentResponse, departmentCollection);

        var duplicateDepartment = await client.PostAsJsonAsync(
            departmentCollection,
            new { name = "Cardiology", code = "CARD-2" });
        Assert.Equal(HttpStatusCode.Conflict, duplicateDepartment.StatusCode);

        var wardCollection = $"/api/v1/departments/{departmentId:D}/wards";
        var wardResponse = await client.PostAsJsonAsync(
            wardCollection,
            new { name = "Intensive Care" });
        var wardId = await AssertCreatedAsync(wardResponse, wardCollection);

        var duplicateWard = await client.PostAsJsonAsync(
            wardCollection,
            new { name = "Intensive Care" });
        Assert.Equal(HttpStatusCode.Conflict, duplicateWard.StatusCode);

        var roomCollection = $"/api/v1/wards/{wardId:D}/rooms";
        var roomResponse = await client.PostAsJsonAsync(
            roomCollection,
            new { name = "Room 101" });
        var roomId = await AssertCreatedAsync(roomResponse, roomCollection);

        var duplicateRoom = await client.PostAsJsonAsync(
            roomCollection,
            new { name = "Room 101" });
        Assert.Equal(HttpStatusCode.Conflict, duplicateRoom.StatusCode);

        var bedCollection = $"/api/v1/rooms/{roomId:D}/beds";
        var bedResponse = await client.PostAsJsonAsync(
            bedCollection,
            new { number = "B-01", isActive = true });
        var bedId = await AssertCreatedAsync(bedResponse, bedCollection);

        var duplicateBed = await client.PostAsJsonAsync(
            bedCollection,
            new { number = "B-01", isActive = true });
        Assert.Equal(HttpStatusCode.Conflict, duplicateBed.StatusCode);

        // Exercise reads and page metadata at every hierarchy level.
        await AssertResourceNameAsync(client, $"{hospitalCollection}/{hospitalId:D}", "Central Hospital");
        await AssertResourceNameAsync(client, $"{departmentCollection}/{departmentId:D}", "Cardiology");
        await AssertResourceNameAsync(client, $"{wardCollection}/{wardId:D}", "Intensive Care");
        await AssertResourceNameAsync(client, $"{roomCollection}/{roomId:D}", "Room 101");
        await AssertResourceNumberAsync(client, $"{bedCollection}/{bedId:D}", "B-01");

        await AssertCollectionCountAsync(client, departmentCollection, expectedCount: 1);
        await AssertCollectionCountAsync(client, wardCollection, expectedCount: 1);
        await AssertCollectionCountAsync(client, roomCollection, expectedCount: 1);
        await AssertCollectionCountAsync(client, bedCollection, expectedCount: 1);

        // Exercise updates through the HTTP layer as well as the service/persistence layer.
        var hospitalUpdate = await client.PutAsJsonAsync(
            $"{hospitalCollection}/{hospitalId:D}",
            new { name = "Central City Hospital", code = "CENTRAL-UPDATED" });
        Assert.Equal(HttpStatusCode.OK, hospitalUpdate.StatusCode);

        var departmentUpdate = await client.PutAsJsonAsync(
            $"{departmentCollection}/{departmentId:D}",
            new { name = "Cardiology Updated", code = "CARD-UPDATED" });
        Assert.Equal(HttpStatusCode.OK, departmentUpdate.StatusCode);

        var wardUpdate = await client.PutAsJsonAsync(
            $"{wardCollection}/{wardId:D}",
            new { name = "ICU Updated" });
        Assert.Equal(HttpStatusCode.OK, wardUpdate.StatusCode);

        var roomUpdate = await client.PutAsJsonAsync(
            $"{roomCollection}/{roomId:D}",
            new { name = "Room 102" });
        Assert.Equal(HttpStatusCode.OK, roomUpdate.StatusCode);

        var bedUpdate = await client.PutAsJsonAsync(
            $"{bedCollection}/{bedId:D}",
            new { number = "B-02", isActive = false });
        Assert.Equal(HttpStatusCode.OK, bedUpdate.StatusCode);

        await AssertResourceNameAsync(client, $"{hospitalCollection}/{hospitalId:D}", "Central City Hospital");
        await AssertResourceNameAsync(client, $"{departmentCollection}/{departmentId:D}", "Cardiology Updated");
        await AssertResourceNameAsync(client, $"{wardCollection}/{wardId:D}", "ICU Updated");
        await AssertResourceNameAsync(client, $"{roomCollection}/{roomId:D}", "Room 102");

        var updatedBed = await client.GetFromJsonAsync<JsonElement>($"{bedCollection}/{bedId:D}");
        Assert.Equal("B-02", updatedBed.GetProperty("number").GetString());
        Assert.False(updatedBed.GetProperty("isActive").GetBoolean());

        using var otherTenantClient = await CreateTenantClientAsync(Guid.NewGuid());

        // The same natural keys can be used by another tenant without disclosing
        // or linking to resources owned by the first tenant.
        var otherTenantHospital = await otherTenantClient.PostAsJsonAsync(
            hospitalCollection,
            new { name = "Central City Hospital", code = "CENTRAL-UPDATED" });
        _ = await AssertCreatedAsync(otherTenantHospital, hospitalCollection);

        var crossTenantRead = await otherTenantClient.GetAsync(
            $"{hospitalCollection}/{hospitalId:D}");
        await AssertProblemDetailsAsync(crossTenantRead, HttpStatusCode.NotFound, "Resource not found");

        var crossTenantList = await otherTenantClient.GetFromJsonAsync<JsonElement>(hospitalCollection);
        Assert.Equal(1, crossTenantList.GetProperty("totalCount").GetInt32());

        var crossTenantChildCreate = await otherTenantClient.PostAsJsonAsync(
            departmentCollection,
            new { name = "Unauthorized Department", code = "UNAUTH" });
        Assert.Equal(HttpStatusCode.NotFound, crossTenantChildCreate.StatusCode);

        // Restrictive foreign keys prevent deleting a parent while it has children.
        var deleteHospital = await client.DeleteAsync($"{hospitalCollection}/{hospitalId:D}");
        var deleteHospitalBody = await deleteHospital.Content.ReadAsStringAsync();
        Assert.True(
            deleteHospital.StatusCode == HttpStatusCode.Conflict,
            $"Hospital delete with dependent departments expected 409, received {(int)deleteHospital.StatusCode}: {deleteHospitalBody}");
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await client.DeleteAsync($"{departmentCollection}/{departmentId:D}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await client.DeleteAsync($"{wardCollection}/{wardId:D}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await client.DeleteAsync($"{roomCollection}/{roomId:D}")).StatusCode);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.DeleteAsync($"{bedCollection}/{bedId:D}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.DeleteAsync($"{roomCollection}/{roomId:D}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.DeleteAsync($"{wardCollection}/{wardId:D}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.DeleteAsync($"{departmentCollection}/{departmentId:D}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.DeleteAsync($"{hospitalCollection}/{hospitalId:D}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.DeleteAsync($"{hospitalCollection}/{secondHospitalId:D}")).StatusCode);
    }

    [Fact]
    public async Task HospitalCreate_CreatesTenantScopedCareFacilityAndPrimaryHospitalSite()
    {
        var tenantId = Guid.NewGuid();
        using var client = await CreateTenantClientAsync(tenantId);

        const string hospitals = "/api/v1/hospitals";
        var response = await client.PostAsJsonAsync(
            hospitals,
            new { name = "Mapped Hospital", code = "MAPPED" });
        var hospitalId = await AssertCreatedAsync(response, hospitals);

        using var scope = _factory.Services.CreateScope();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenantContext.SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var careFacility = await db.CareFacilities.SingleAsync(
            facility => facility.LegacyHospitalId == hospitalId);
        Assert.Equal(CareFacilityKinds.Hospital, careFacility.Kind);
        Assert.Equal("Mapped Hospital", careFacility.Name);
        Assert.Equal("MAPPED", careFacility.Code);
        Assert.True(careFacility.IsActive);

        var mapping = await db.CareFacilitySites.SingleAsync(
            link => link.CareFacilityId == careFacility.Id);
        Assert.True(mapping.IsPrimary);

        var site = await db.FacilitySites.SingleAsync(
            value => value.Id == mapping.FacilitySiteId);
        Assert.Equal(hospitalId, site.Id);
        Assert.Equal(FacilitySiteKinds.Hospital, site.SiteKind);
        Assert.Equal("Mapped Hospital", site.Name);
        Assert.Equal("MAPPED", site.Code);
        Assert.Null(site.ParentSiteId);
        Assert.Null(site.TimeZoneId);

        using var update = await client.PutAsJsonAsync(
            $"{hospitals}/{hospitalId:D}",
            new { name = "Renamed Mapped Hospital", code = "MAPPED-UPDATED" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        // The API request updated these rows through a separate request scope.
        // Clear this test scope's tracked pre-update entities before re-reading PostgreSQL.
        db.ChangeTracker.Clear();
        var updatedCareFacility = await db.CareFacilities.SingleAsync(
            facility => facility.LegacyHospitalId == hospitalId);
        var updatedSite = await db.FacilitySites.SingleAsync(
            value => value.Id == mapping.FacilitySiteId);
        Assert.Equal("Renamed Mapped Hospital", updatedCareFacility.Name);
        Assert.Equal("MAPPED-UPDATED", updatedCareFacility.Code);
        Assert.Equal("Renamed Mapped Hospital", updatedSite.Name);
        Assert.Equal("MAPPED-UPDATED", updatedSite.Code);
    }

    [Fact]
    public async Task DepartmentList_ReturnsNotFoundForHospitalsOutsideTenantOrMembershipScope()
    {
        var tenantId = Guid.NewGuid();
        var (authorizedHospitalId, otherHospitalId) = await SeedTenantAndTwoHospitalsAsync(tenantId);
        var foreignTenantId = Guid.NewGuid();
        var (foreignHospitalId, _) = await SeedTenantAndTwoHospitalsAsync(foreignTenantId);

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, authorizedHospitalId)]);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer", TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));

        var authorized = await client.GetAsync($"/api/v1/hospitals/{authorizedHospitalId:D}/departments");
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);

        var outOfScope = await client.GetAsync($"/api/v1/hospitals/{otherHospitalId:D}/departments");
        await AssertProblemDetailsAsync(outOfScope, HttpStatusCode.NotFound, "Resource not found");

        var foreignTenant = await client.GetAsync($"/api/v1/hospitals/{foreignHospitalId:D}/departments");
        await AssertProblemDetailsAsync(foreignTenant, HttpStatusCode.NotFound, "Resource not found");
    }

    [Fact]
    public async Task FacilityOperations_RequirePermissionAndScopeFromSameRoleAssignment()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalA, hospitalB) = await SeedTenantAndTwoHospitalsAsync(tenantId);
        await _factory.SeedSystemRolesAsync(tenantId);
        var departmentB = Guid.NewGuid();
        var siblingDepartmentB = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Departments.AddRange(
                new Department
                {
                    Id = departmentB,
                    TenantId = tenantId,
                    HospitalId = hospitalB,
                    Name = "Authorized department",
                    Code = "AUTH-DEPT"
                },
                new Department
                {
                    Id = siblingDepartmentB,
                    TenantId = tenantId,
                    HospitalId = hospitalB,
                    Name = "Sibling department",
                    Code = "SIBLING-DEPT"
                });
            await db.SaveChangesAsync();

            var identity = await UserIdentityResolver.ResolveAsync(
                db,
                TestJwtTokenFactory.Issuer,
                TestJwtTokenFactory.Subject,
                CancellationToken.None);

            // Keep the old single-role context deliberately broad during the
            // compatibility period. The assignment context must still enforce
            // the permission and scope from the same role assignment.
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

            var viewerAssignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = roleIds[TenantRoles.FacilityViewer],
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Facility scope-borrowing integration test"
            };
            viewerAssignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = viewerAssignment.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalA
            });

            var managerAssignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = roleIds[TenantRoles.FacilityManager],
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Facility scope-borrowing integration test"
            };
            managerAssignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = managerAssignment.Id,
                ScopeType = OrganizationScopeTypes.Department,
                HospitalId = hospitalB,
                DepartmentId = departmentB
            });

            db.TenantMemberships.Add(membership);
            db.MembershipRoleAssignments.AddRange(viewerAssignment, managerAssignment);
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));

        // Both assignments grant facility.read, so both hospitals are visible.
        var hospitals = await client.GetFromJsonAsync<JsonElement>("/api/v1/hospitals");
        Assert.Equal(2, hospitals.GetProperty("totalCount").GetInt32());

        // The legacy HospitalAdmin permission/scope union would allow this write.
        // The new evaluator denies it because only FacilityViewer covers Hospital A.
        var deniedDepartment = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/departments",
            new { name = "Forbidden Department", code = "FORBIDDEN" });
        Assert.Equal(HttpStatusCode.NotFound, deniedDepartment.StatusCode);

        // A Department-scoped FacilityManager cannot create a new Department
        // at Hospital B; it can only manage descendants of its assigned Department.
        var deniedSiblingDepartment = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/departments",
            new { name = "Forbidden New Department", code = "FORBIDDEN-NEW" });
        Assert.Equal(HttpStatusCode.NotFound, deniedSiblingDepartment.StatusCode);

        var visibleDepartments = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/hospitals/{hospitalB:D}/departments");
        Assert.Equal(1, visibleDepartments.GetProperty("totalCount").GetInt32());
        Assert.Equal(
            departmentB,
            visibleDepartments.GetProperty("items")[0].GetProperty("id").GetGuid());

        var allowedWard = await client.PostAsJsonAsync(
            $"/api/v1/departments/{departmentB:D}/wards",
            new { name = "Authorized Ward" });
        _ = await AssertCreatedAsync(
            allowedWard,
            $"/api/v1/departments/{departmentB:D}/wards");

        var deniedSiblingWard = await client.PostAsJsonAsync(
            $"/api/v1/departments/{siblingDepartmentB:D}/wards",
            new { name = "Forbidden Ward" });
        Assert.Equal(HttpStatusCode.NotFound, deniedSiblingWard.StatusCode);

        // Neither assignment has Tenant scope, so a hospital-scoped write cannot
        // be borrowed to create a tenant-level hospital.
        var deniedHospital = await client.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Forbidden Tenant Hospital", code = "FORBIDDEN-TENANT" });
        Assert.Equal(HttpStatusCode.Forbidden, deniedHospital.StatusCode);
    }

    [Fact]
    public async Task TenantOwnedPersistence_RejectsStaleUpdatesAndCrossTenantAssignments()
    {
        var tenantId = Guid.NewGuid();
        using var client = await CreateTenantClientAsync(tenantId);

        var createResponse = await client.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Concurrency Hospital", code = "CONCURRENT" });
        var hospitalId = await AssertCreatedAsync(createResponse, "/api/v1/hospitals");

        using var firstScope = _factory.Services.CreateScope();
        var firstTenant = firstScope.ServiceProvider.GetRequiredService<ITenantContext>();
        firstTenant.SetTenant(tenantId);
        var firstDb = firstScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var firstCopy = await firstDb.Hospitals.SingleAsync(hospital => hospital.Id == hospitalId);

        using var secondScope = _factory.Services.CreateScope();
        var secondTenant = secondScope.ServiceProvider.GetRequiredService<ITenantContext>();
        secondTenant.SetTenant(tenantId);
        var secondDb = secondScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var staleCopy = await secondDb.Hospitals.SingleAsync(hospital => hospital.Id == hospitalId);

        var originalVersion = firstCopy.Version;
        Assert.NotEqual(Guid.Empty, originalVersion);
        Assert.NotEqual(default, firstCopy.CreatedAtUtc);
        Assert.NotEqual(default, firstCopy.UpdatedAtUtc);

        firstCopy.Name = "First successful update";
        await firstDb.SaveChangesAsync();

        Assert.NotEqual(originalVersion, firstCopy.Version);
        staleCopy.Name = "Stale update";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => secondDb.SaveChangesAsync());

        using var invalidScope = _factory.Services.CreateScope();
        var invalidTenant = invalidScope.ServiceProvider.GetRequiredService<ITenantContext>();
        invalidTenant.SetTenant(tenantId);
        var invalidDb = invalidScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        invalidDb.Hospitals.Add(new Hospital
        {
            TenantId = Guid.NewGuid(),
            Name = "Cross-tenant assignment"
        });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => invalidDb.SaveChangesAsync());
    }

    private async Task<(Guid FirstHospitalId, Guid SecondHospitalId)> SeedTenantAndTwoHospitalsAsync(Guid tenantId)
    {
        var firstHospitalId = Guid.NewGuid();
        var secondHospitalId = Guid.NewGuid();

        using var scope = _factory.Services.CreateScope();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenantContext.SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "Test tenant",
            Slug = $"test-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        db.Hospitals.AddRange(
            new Hospital
            {
                Id = firstHospitalId,
                TenantId = tenantId,
                Name = "Authorized hospital",
                Code = $"AUTH-{tenantId:N}"[..13]
            },
            new Hospital
            {
                Id = secondHospitalId,
                TenantId = tenantId,
                Name = "Out-of-scope hospital",
                Code = $"OTHER-{tenantId:N}"[..13]
            });

        await db.SaveChangesAsync();
        return (firstHospitalId, secondHospitalId);
    }

    private async Task<HttpClient> CreateTenantClientAsync(Guid tenantId)
    {
        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.HospitalAdmin);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }


    private static async Task AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedTitle)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var problem = document.RootElement;
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        Assert.Equal(expectedTitle, problem.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("detail").GetString()));
    }

    private static async Task<Guid> AssertCreatedAsync(
        HttpResponseMessage response,
        string collectionLocation)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = body.GetProperty("id").GetGuid();

        Assert.Equal($"{collectionLocation}/{id:D}", response.Headers.Location?.OriginalString);
        return id;
    }

    private static async Task AssertResourceNameAsync(
        HttpClient client,
        string resourceLocation,
        string expectedName)
    {
        var response = await client.GetAsync(resourceLocation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedName, body.GetProperty("name").GetString());
    }

    private static async Task AssertResourceNumberAsync(
        HttpClient client,
        string resourceLocation,
        string expectedNumber)
    {
        var response = await client.GetAsync(resourceLocation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedNumber, body.GetProperty("number").GetString());
    }

    private static async Task AssertCollectionCountAsync(
        HttpClient client,
        string collectionLocation,
        int expectedCount)
    {
        var response = await client.GetFromJsonAsync<JsonElement>(collectionLocation);
        Assert.Equal(expectedCount, response.GetProperty("totalCount").GetInt32());
        Assert.Equal(expectedCount, response.GetProperty("items").GetArrayLength());
    }
}
