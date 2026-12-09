using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Tenancy;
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
    public async Task TenantAdmin_CanCreateUpdateAndAssociateSites_WithoutChangingPatientAccess()
    {
        var tenantId = Guid.NewGuid();
        using var client = await CreateTenantClientAsync(tenantId, TenantRoles.TenantAdmin);

        var hospitalResponse = await client.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Central Hospital", code = "CENTRAL" });
        var hospitalId = await ReadCreatedIdAsync(hospitalResponse);

        var sites = await client.GetFromJsonAsync<JsonElement>("/api/v1/facility-sites");
        Assert.Equal(1, sites.GetProperty("totalCount").GetInt32());
        var hospitalSite = Assert.Single(sites.GetProperty("items").EnumerateArray());
        Assert.Equal(hospitalId, hospitalSite.GetProperty("id").GetGuid());
        var hospitalCareFacility = Assert.Single(hospitalSite.GetProperty("careFacilities").EnumerateArray());
        var careFacilityId = hospitalCareFacility.GetProperty("careFacilityId").GetGuid();
        Assert.NotEqual(Guid.Empty, careFacilityId);
        Assert.True(hospitalCareFacility.GetProperty("isPrimary").GetBoolean());

        var createResponse = await client.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new
            {
                name = "North Branch",
                code = "NORTH",
                siteKind = "Branch",
                parentSiteId = hospitalId,
                timeZoneId = "Asia/Kolkata",
                isActive = true
            });
        var siteId = await ReadCreatedIdAsync(createResponse);

        var site = await client.GetFromJsonAsync<JsonElement>($"/api/v1/facility-sites/{siteId:D}");
        var siteValue = site;
        Assert.Equal("North Branch", siteValue.GetProperty("name").GetString());
        Assert.Equal("Branch", siteValue.GetProperty("siteKind").GetString());
        Assert.Equal(hospitalId, siteValue.GetProperty("parentSiteId").GetGuid());
        Assert.Empty(siteValue.GetProperty("careFacilities").EnumerateArray());

        var linkResponse = await client.PutAsJsonAsync(
            $"/api/v1/facility-sites/{siteId:D}/care-facilities/{careFacilityId:D}",
            new { isPrimary = true });
        Assert.Equal(HttpStatusCode.OK, linkResponse.StatusCode);

        var linkedSite = await client.GetFromJsonAsync<JsonElement>($"/api/v1/facility-sites/{siteId:D}");
        var linkedFacility = Assert.Single(
            linkedSite.GetProperty("careFacilities").EnumerateArray());
        Assert.Equal(careFacilityId, linkedFacility.GetProperty("careFacilityId").GetGuid());
        Assert.True(linkedFacility.GetProperty("isPrimary").GetBoolean());

        // Promoting the new site demotes the old primary mapping without removing it.
        var originalSite = await client.GetFromJsonAsync<JsonElement>($"/api/v1/facility-sites/{hospitalId:D}");
        var oldLink = Assert.Single(
            originalSite.GetProperty("careFacilities").EnumerateArray());
        Assert.False(oldLink.GetProperty("isPrimary").GetBoolean());

        var updateResponse = await client.PutAsJsonAsync(
            $"/api/v1/facility-sites/{siteId:D}",
            new
            {
                name = "North Outpatient Branch",
                code = "NORTH",
                siteKind = "Branch",
                parentSiteId = hospitalId,
                timeZoneId = "Asia/Kolkata",
                isActive = false
            });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        using (var updated = JsonDocument.Parse(await updateResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal(
                "North Outpatient Branch",
                updated.RootElement.GetProperty("name").GetString());
            Assert.False(updated.RootElement.GetProperty("isActive").GetBoolean());
        }

        var duplicateCode = await client.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new { name = "Duplicate", code = "NORTH", siteKind = "Branch", isActive = true });
        Assert.Equal(HttpStatusCode.Conflict, duplicateCode.StatusCode);

        var childResponse = await client.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new { name = "North Annex", code = "ANNEX", siteKind = "Campus", parentSiteId = siteId, isActive = true });
        var childId = await ReadCreatedIdAsync(childResponse);

        var cycleUpdate = await client.PutAsJsonAsync(
            $"/api/v1/facility-sites/{siteId:D}",
            new
            {
                name = "North Outpatient Branch",
                code = "NORTH",
                siteKind = "Branch",
                parentSiteId = childId,
                timeZoneId = "Asia/Kolkata",
                isActive = false
            });
        Assert.Equal(HttpStatusCode.BadRequest, cycleUpdate.StatusCode);

        // The administrative API deliberately retains records; physical deletion is not exposed.
        var deleteResponse = await client.DeleteAsync($"/api/v1/facility-sites/{siteId:D}");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleteResponse.StatusCode);

        // Assert the exact location-only DTO contract. Avoid substring checks:
        // legitimate site names such as "Outpatient Branch" contain the word "patient".
        using var siteJson = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/facility-sites/{siteId:D}"));
        var siteFields = siteJson.RootElement
            .EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { "careFacilities", "code", "id", "isActive", "name", "parentSiteId", "siteKind", "timeZoneId" }
                .OrderBy(name => name, StringComparer.Ordinal),
            siteFields);

        var association = Assert.Single(siteJson.RootElement.GetProperty("careFacilities").EnumerateArray());
        var associationFields = association.EnumerateObject()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { "careFacilityId", "isPrimary", "kind", "name" }
                .OrderBy(name => name, StringComparer.Ordinal),
            associationFields);
    }

    [Fact]
    public async Task FacilitySites_AreIsolatedByTenantAndRejectCrossTenantParents()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        using var clientA = await CreateTenantClientAsync(tenantA, TenantRoles.TenantAdmin);
        using var clientB = await CreateTenantClientAsync(tenantB, TenantRoles.TenantAdmin);

        var siteBResponse = await clientB.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new { name = "Tenant B Branch", code = "TENANT-B", siteKind = "Branch", isActive = true });
        var siteBId = await ReadCreatedIdAsync(siteBResponse);

        var crossTenantRead = await clientA.GetAsync($"/api/v1/facility-sites/{siteBId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossTenantRead.StatusCode);

        var crossTenantUpdate = await clientA.PutAsJsonAsync(
            $"/api/v1/facility-sites/{siteBId:D}",
            new { name = "Attempted update", code = "TENANT-B", siteKind = "Branch", isActive = true });
        Assert.Equal(HttpStatusCode.NotFound, crossTenantUpdate.StatusCode);

        var crossTenantParent = await clientA.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new { name = "Invalid Child", code = "INVALID-CHILD", siteKind = "Branch", parentSiteId = siteBId, isActive = true });
        Assert.Equal(HttpStatusCode.NotFound, crossTenantParent.StatusCode);

        var tenantASites = await clientA.GetFromJsonAsync<JsonElement>("/api/v1/facility-sites");
        Assert.Equal(0, tenantASites.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task HospitalScopedAssignment_CannotReadOrManageTenantOwnedSiteRegistry()
    {
        var tenantId = Guid.NewGuid();
        using var tenantAdminClient = await CreateTenantClientAsync(tenantId, TenantRoles.TenantAdmin);

        var hospitalResponse = await tenantAdminClient.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Scoped Access Hospital", code = "SCOPED" });
        var hospitalId = await ReadCreatedIdAsync(hospitalResponse);

        using var client = await CreateTenantClientAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: "facility-site-hospital-scoped-user");

        var listResponse = await client.GetAsync("/api/v1/facility-sites");
        Assert.Equal(HttpStatusCode.Forbidden, listResponse.StatusCode);

        var createResponse = await client.PostAsJsonAsync(
            "/api/v1/facility-sites",
            new { name = "Blocked Site", code = "BLOCKED", siteKind = "Branch", isActive = true });
        Assert.Equal(HttpStatusCode.Forbidden, createResponse.StatusCode);
    }

    private async Task<HttpClient> CreateTenantClientAsync(
        Guid tenantId,
        string role,
        IReadOnlyList<OrganizationScope>? scopes = null,
        string? subject = null)
    {
        var memberSubject = subject ?? TestJwtTokenFactory.Subject;
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            role,
            scopes: scopes ?? [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: memberSubject);

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken(memberSubject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }

    private static async Task<Guid> ReadCreatedIdAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = document.RootElement.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        return id;
    }
}
