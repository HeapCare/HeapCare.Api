using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class UserTenantContextApiTests
{
    private readonly FacilityApiFactory _factory;

    public UserTenantContextApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task CurrentUserTenantContexts_ReturnOnlyActiveMembershipsForValidatedIdentity_AndAreAudited()
    {
        var firstTenantId = Guid.NewGuid();
        var secondTenantId = Guid.NewGuid();
        var inactiveTenantId = Guid.NewGuid();

        await _factory.SeedTenantMembershipAsync(firstTenantId, TenantRoles.HospitalAdmin);
        await _factory.SeedTenantMembershipAsync(secondTenantId, TenantRoles.PatientRegistrar);
        await _factory.SeedTenantMembershipAsync(
            inactiveTenantId, TenantRoles.HospitalAdmin, isActive: false);

        using var client = CreateAuthenticatedClient(
            new System.Security.Claims.Claim("role", "PlatformOperator"),
            new System.Security.Claims.Claim("permission", "tenant:all"));

        var response = await client.GetAsync("/api/v1/me/tenant-contexts?page=1&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<TenantContextPageResponse>();
        Assert.NotNull(page);
        Assert.Equal(2, page!.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.Contains(page.Items, value =>
            value.TenantId == firstTenantId && value.Role == TenantRoles.HospitalAdmin);
        Assert.Contains(page.Items, value =>
            value.TenantId == secondTenantId && value.Role == TenantRoles.PatientRegistrar);
        Assert.DoesNotContain(page.Items, value => value.TenantId == inactiveTenantId);
        Assert.All(page.Items, value =>
            Assert.Contains(value.Scopes, scope => scope.ScopeType == OrganizationScopeTypes.Tenant));
        var administrator = Assert.Single(page.Items, value => value.TenantId == firstTenantId);
        Assert.Contains("billing.catalogue.manage", administrator.Permissions);
        Assert.Contains("patient.identity.read", administrator.Permissions);
        var registrar = Assert.Single(page.Items, value => value.TenantId == secondTenantId);
        Assert.Contains("patient.register", registrar.Permissions);
        Assert.DoesNotContain("billing.catalogue.manage", registrar.Permissions);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await db.AuditEvents.SingleAsync();

        Assert.Null(audit.TenantId);
        Assert.Null(audit.RequestedTenantId);
        Assert.Equal(TestJwtTokenFactory.Issuer, audit.ActorIssuer);
        Assert.Equal(TestJwtTokenFactory.Subject, audit.ActorSubject);
        Assert.Equal("ListCurrentUserTenantContexts", audit.Action);
        Assert.Equal("User context", audit.ResourceType);
        Assert.Equal("Succeeded", audit.Outcome);
        Assert.Equal((int)HttpStatusCode.OK, audit.StatusCode);
    }

    [Fact]
    public async Task CurrentUserTenantContexts_IncludeActiveScopedCustomRoleAssignmentsWithoutChangingLegacyMembershipGrants()
    {
        var tenantId = Guid.NewGuid();
        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.HospitalAdmin);

        using var admin = CreateAuthenticatedClient();
        admin.DefaultRequestHeaders.Add(
            TenantContextMiddleware.HeaderName,
            tenantId.ToString("D"));
        var permissions = new[] { "prescription.read", "prescription.manage" };
        var createRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Prescription UI Context",
                description = "Synthetic role used to verify scoped user-context projection.",
                permissionCodes = permissions,
                reason = "Verify active scoped assignments are returned to the authenticated user context."
            });
        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var role = await createRole.Content.ReadFromJsonAsync<TenantRoleCreateResponse>();
        Assert.NotNull(role);

        const string targetSubject = "scoped-role-context-clinician";
        var createMembership = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = targetSubject,
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, createMembership.StatusCode);
        using var membershipDocument = await createMembership.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(membershipDocument);
        var membershipId = membershipDocument!.RootElement.GetProperty("id").GetGuid();

        var assignRole = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{membershipId:D}/role-assignments",
            new
            {
                roleCode = role!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "Synthetic tenant-scoped prescription UI context."
            });
        Assert.Equal(HttpStatusCode.Created, assignRole.StatusCode);

        using var clinician = _factory.CreateClient();
        clinician.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtTokenFactory.CreateToken(subject: targetSubject));
        clinician.DefaultRequestHeaders.Add(
            TenantContextMiddleware.HeaderName,
            tenantId.ToString("D"));
        var response = await clinician.GetAsync("/api/v1/me/tenant-contexts?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<TenantContextPageResponse>();
        Assert.NotNull(page);
        var context = Assert.Single(page!.Items);
        Assert.Equal(tenantId, context.TenantId);
        Assert.DoesNotContain("prescription.manage", context.Permissions);

        var assignment = Assert.Single(context.RoleAssignments, value => value.RoleCode == role.Code);
        Assert.Equal("Active", assignment.Status);
        Assert.Contains(permissions[0], assignment.Permissions);
        Assert.Contains(permissions[1], assignment.Permissions);
        Assert.Contains(assignment.Scopes, value => value.ScopeType == OrganizationScopeTypes.Tenant);
    }

    [Fact]
    public async Task AnonymousCurrentUserTenantContextRequest_IsAuditedAsDenied()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/me/tenant-contexts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await db.AuditEvents.SingleAsync();

        Assert.Null(audit.TenantId);
        Assert.Null(audit.RequestedTenantId);
        Assert.Null(audit.ActorIssuer);
        Assert.Null(audit.ActorSubject);
        Assert.Equal("ListCurrentUserTenantContexts", audit.Action);
        Assert.Equal("Denied", audit.Outcome);
        Assert.Equal((int)HttpStatusCode.Unauthorized, audit.StatusCode);
    }

    private HttpClient CreateAuthenticatedClient(params System.Security.Claims.Claim[] additionalClaims)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken(additionalClaims: additionalClaims));
        return client;
    }

    private sealed record TenantRoleResponse(string Code);

    private sealed record TenantContextPageResponse(
        IReadOnlyList<TenantContextResponse> Items,
        int Page,
        int PageSize,
        int TotalCount,
        int TotalPages);

    private sealed record TenantContextResponse(
        Guid TenantId,
        string TenantName,
        string TenantSlug,
        string Role,
        IReadOnlyList<OrganizationScope> Scopes,
        IReadOnlyList<string> Permissions,
        IReadOnlyList<TenantRoleAssignmentAuthorization> RoleAssignments);

    private sealed record TenantRoleCreateResponse(
        Guid Id,
        string Code,
        string Name,
        string Description,
        bool IsSystem,
        bool IsActive,
        IReadOnlyList<string> PermissionCodes);
}
