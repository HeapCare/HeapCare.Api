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
public sealed class FacilitySiteApiTests
{
    private readonly FacilityApiFactory _factory;

    public FacilitySiteApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task TenantAdmin_CanManageSiteRegistryAndLinkAdditionalSitesWithoutChangingPrimaryMapping()
    {
        var tenantId = Guid.NewGuid();
        using var client = await CreateTenantClientAsync(tenantId, TenantRoles.TenantAdmin);

        var hospitalResponse = await client.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Central Hospital", code = "CENTRAL" });
        Assert.Equal(HttpStatusCode.Created, hospitalResponse.StatusCode);
        using var hospitalJson = JsonDocument.Parse(
            await hospitalResponse.Content.ReadAsStringAsync());
        var hospitalId = hospitalJson.RootElement.GetProperty("id").GetGuid();
        var careFacilityId = await GetCareFacilityIdAsync(tenantId, hospitalId);

        var primarySiteResponse = await client.GetAsync($"/api/v1/facility-sites/{hospitalId:D}");
        Assert.Equal(HttpStatusCode.OK, primarySiteResponse.StatusCode);
        using (var primaryJson = JsonDocument.Parse(await primarySiteResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal("Hospital", primaryJson.RootElement.GetProperty("siteKind").GetString());
            var primaryLink = Assert.Single(
                primaryJson.RootElement.GetProperty("careFacilities").EnumerateArray());
            Assert.True(primaryLink.GetProperty("isPrimary").GetBoolean());
            Assert.Equal(careFacilityId, primaryLink.GetProperty("careFacilityId").GetGuid());
        }

        var campusResponse = await client.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new
            {
                name = "East Campus",
                code = "EAST-01",
                siteKind = "Campus",
                parentSiteId = hospitalId,
                timeZoneId = "Asia/Kolkata"
            });
        Assert.Equal(HttpStatusCode.Created, campusResponse.StatusCode);
        using var campusJson = JsonDocument.Parse(await campusResponse.Content.ReadAsStringAsync());
        var campusId = campusJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(hospitalId, campusJson.RootElement.GetProperty("parentSiteId").GetGuid());

        var branchResponse = await client.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new
            {
                name = "North Branch",
                code = "NORTH-01",
                siteKind = "Branch",
                parentSiteId = campusId
            });
        Assert.Equal(HttpStatusCode.Created, branchResponse.StatusCode);
        using var branchJson = JsonDocument.Parse(await branchResponse.Content.ReadAsStringAsync());
        var branchId = branchJson.RootElement.GetProperty("id").GetGuid();

        var duplicateCode = await client.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new
            {
                name = "Duplicate Code Site",
                code = "north-01",
                siteKind = "Branch"
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicateCode.StatusCode);

        var linkResponse = await client.PostAsJsonAsync(
            $"/api/v1/facility-sites/{branchId:D}/care-facilities",
            new { careFacilityId });
        Assert.Equal(HttpStatusCode.Created, linkResponse.StatusCode);
        using (var linkJson = JsonDocument.Parse(await linkResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal(careFacilityId, linkJson.RootElement.GetProperty("careFacilityId").GetGuid());
            Assert.False(linkJson.RootElement.GetProperty("isPrimary").GetBoolean());
        }

        var duplicateLink = await client.PostAsJsonAsync(
            $"/api/v1/facility-sites/{branchId:D}/care-facilities",
            new { careFacilityId });
        Assert.Equal(HttpStatusCode.Conflict, duplicateLink.StatusCode);

        var branchUpdate = await client.PutAsJsonAsync(
            $"/api/v1/facility-sites/{branchId:D}",
            new
            {
                name = "North Branch Updated",
                code = "NORTH-02",
                siteKind = "Branch",
                parentSiteId = campusId,
                timeZoneId = "Asia/Kolkata",
                isActive = true
            });
        Assert.Equal(HttpStatusCode.OK, branchUpdate.StatusCode);

        var cycleAttempt = await client.PutAsJsonAsync(
            $"/api/v1/facility-sites/{hospitalId:D}",
            new
            {
                name = "Central Hospital",
                code = "CENTRAL",
                siteKind = "Hospital",
                parentSiteId = branchId,
                isActive = true
            });
        Assert.Equal(HttpStatusCode.Conflict, cycleAttempt.StatusCode);

        var deactivatePrimary = await client.PutAsJsonAsync(
            $"/api/v1/facility-sites/{hospitalId:D}",
            new
            {
                name = "Central Hospital",
                code = "CENTRAL",
                siteKind = "Hospital",
                isActive = false
            });
        Assert.Equal(HttpStatusCode.Conflict, deactivatePrimary.StatusCode);

        var independentPrimarySiteLabel = await client.PutAsJsonAsync(
            $"/api/v1/facility-sites/{hospitalId:D}",
            new
            {
                name = "Central Hospital Main Entrance",
                code = "CENTRAL-ENTRY",
                siteKind = "Hospital",
                isActive = true
            });
        Assert.Equal(HttpStatusCode.OK, independentPrimarySiteLabel.StatusCode);

        var hospitalUpdate = await client.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}",
            new { name = "Central City Hospital", code = "CENTRAL-CITY" });
        Assert.Equal(HttpStatusCode.OK, hospitalUpdate.StatusCode);

        var finalPrimarySite = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/facility-sites/{hospitalId:D}");
        Assert.Equal(
            "Central Hospital Main Entrance",
            finalPrimarySite.GetProperty("name").GetString());
        Assert.Equal(
            "CENTRAL-ENTRY",
            finalPrimarySite.GetProperty("code").GetString());

        var finalBranch = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/facility-sites/{branchId:D}");
        Assert.Equal("North Branch Updated", finalBranch.GetProperty("name").GetString());
        Assert.Equal(campusId, finalBranch.GetProperty("parentSiteId").GetGuid());
        var association = Assert.Single(finalBranch.GetProperty("careFacilities").EnumerateArray());
        Assert.Equal(careFacilityId, association.GetProperty("careFacilityId").GetGuid());
        Assert.False(association.GetProperty("isPrimary").GetBoolean());

        var page = await client.GetFromJsonAsync<JsonElement>(
            "/api/v1/facility-sites?page=1&pageSize=2");
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, page.GetProperty("pageSize").GetInt32());
        Assert.Equal(2, page.GetProperty("items").GetArrayLength());

        var deleteAttempt = await client.DeleteAsync($"/api/v1/facility-sites/{branchId:D}");
        Assert.NotEqual(HttpStatusCode.NoContent, deleteAttempt.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, deleteAttempt.StatusCode);
        Assert.NotEqual(HttpStatusCode.Accepted, deleteAttempt.StatusCode);
    }

    [Fact]
    public async Task SiteRegistry_RequiresTenantScopeAndDoesNotExposeOtherTenantsSites()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        using var clientA = await CreateTenantClientAsync(tenantA, TenantRoles.TenantAdmin);
        using var clientB = await CreateTenantClientAsync(tenantB, TenantRoles.TenantAdmin);

        var siteBResponse = await clientB.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new { name = "Tenant B Campus", code = "TENANT-B", siteKind = "Campus" });
        Assert.Equal(HttpStatusCode.Created, siteBResponse.StatusCode);
        using var siteBJson = JsonDocument.Parse(await siteBResponse.Content.ReadAsStringAsync());
        var siteBId = siteBJson.RootElement.GetProperty("id").GetGuid();

        var crossTenantRead = await clientA.GetAsync($"/api/v1/facility-sites/{siteBId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossTenantRead.StatusCode);
        var tenantAList = await clientA.GetFromJsonAsync<JsonElement>("/api/v1/facility-sites");
        Assert.Equal(0, tenantAList.GetProperty("totalCount").GetInt32());

        var hospitalResponse = await clientA.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Tenant A Hospital", code = "TENANT-A" });
        Assert.Equal(HttpStatusCode.Created, hospitalResponse.StatusCode);
        using var hospitalJson = JsonDocument.Parse(await hospitalResponse.Content.ReadAsStringAsync());
        var hospitalId = hospitalJson.RootElement.GetProperty("id").GetGuid();

        const string hospitalOnlySubject = "hospital-scoped-site-admin";
        await _factory.SeedTenantMembershipAsync(
            tenantA,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: hospitalOnlySubject);

        using var hospitalScopedClient = _factory.CreateClient();
        hospitalScopedClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken(subject: hospitalOnlySubject));
        hospitalScopedClient.DefaultRequestHeaders.Add(
            TenantContextMiddleware.HeaderName,
            tenantA.ToString("D"));

        var deniedList = await hospitalScopedClient.GetAsync("/api/v1/facility-sites");
        Assert.Equal(HttpStatusCode.Forbidden, deniedList.StatusCode);

        var deniedCreate = await hospitalScopedClient.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new { name = "Not Allowed", code = "DENIED", siteKind = "Branch" });
        Assert.Equal(HttpStatusCode.Forbidden, deniedCreate.StatusCode);
    }

    private async Task<HttpClient> CreateTenantClientAsync(Guid tenantId, string role)
    {
        await _factory.SeedTenantMembershipAsync(tenantId, role);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(
            TenantContextMiddleware.HeaderName,
            tenantId.ToString("D"));
        return client;
    }

    private async Task<Guid> GetCareFacilityIdAsync(Guid tenantId, Guid hospitalId)
    {
        using var scope = _factory.Services.CreateScope();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenantContext.SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        return await db.CareFacilities
            .Where(careFacility => careFacility.LegacyHospitalId == hospitalId)
            .Select(careFacility => careFacility.Id)
            .SingleAsync();
    }
}
