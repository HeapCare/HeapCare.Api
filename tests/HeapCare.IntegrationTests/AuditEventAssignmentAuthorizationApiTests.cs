using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using HeapCare.Api.Middleware;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class AuditEventAssignmentAuthorizationApiTests
{
    private readonly FacilityApiFactory _factory;

    public AuditEventAssignmentAuthorizationApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task AuditReadAndExport_RequireTenantScopeOnTheSameAssignment()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var (hospitalA, hospitalB) = await SeedAuditDataAsync(tenantId, otherTenantId);

        // A legacy HospitalAdmin membership with two Hospital scopes still
        // passes the existing route policy. Its assignments have audit.read,
        // but neither assignment is Tenant-scoped, so the service must deny it.
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes:
            [
                new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalA),
                new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalB)
            ]);
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: "audit-tenant-wide-admin");

        using var hospitalScoped = CreateClient(tenantId);
        using var tenantWide = CreateClient(tenantId, "audit-tenant-wide-admin");

        var query = BuildQuery(
            DateTimeOffset.UtcNow.AddHours(-1),
            DateTimeOffset.UtcNow.AddMinutes(1),
            "ScopeMigrationVisible");

        var deniedList = await hospitalScoped.GetAsync($"/api/v1/audit/events/?{query}");
        Assert.Equal(HttpStatusCode.Forbidden, deniedList.StatusCode);

        var deniedExport = await hospitalScoped.GetAsync($"/api/v1/audit/events/export?{query}");
        Assert.Equal(HttpStatusCode.Forbidden, deniedExport.StatusCode);

        var listResponse = await tenantWide.GetAsync($"/api/v1/audit/events/?{query}");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var page = await listResponse.Content.ReadFromJsonAsync<AuditPageResponse>();
        Assert.NotNull(page);
        Assert.Equal(1, page!.TotalCount);
        Assert.Equal("ScopeMigrationVisible", Assert.Single(page.Items).Action);
        Assert.All(page.Items, item => Assert.Equal(tenantId, item.TenantId));

        var exportResponse = await tenantWide.GetAsync($"/api/v1/audit/events/export?{query}");
        Assert.Equal(HttpStatusCode.OK, exportResponse.StatusCode);
        var csv = await exportResponse.Content.ReadAsStringAsync();
        Assert.Contains("ScopeMigrationVisible", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("OtherTenantOnlyAction", csv, StringComparison.Ordinal);
    }

    private async Task<(Guid HospitalA, Guid HospitalB)> SeedAuditDataAsync(
        Guid tenantId,
        Guid otherTenantId)
    {
        using var scope = _factory.Services.CreateScope();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenantContext.SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        db.Tenants.AddRange(
            new Tenant
            {
                Id = tenantId,
                Name = "Audit assignment test tenant",
                Slug = $"audit-assignment-{tenantId:N}",
                Status = TenantStatuses.Active
            },
            new Tenant
            {
                Id = otherTenantId,
                Name = "Other audit tenant",
                Slug = $"audit-other-{otherTenantId:N}",
                Status = TenantStatuses.Active
            });
        await db.SaveChangesAsync();
        await _factory.SeedSystemRolesAsync(tenantId);

        var hospitalA = new Hospital
        {
            Name = "Audit Assignment Hospital A",
            Code = $"A-{Guid.NewGuid():N}"[..10]
        };
        var hospitalB = new Hospital
        {
            Name = "Audit Assignment Hospital B",
            Code = $"B-{Guid.NewGuid():N}"[..10]
        };
        db.Hospitals.AddRange(hospitalA, hospitalB);

        var now = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(CreateAuditEvent(tenantId, "ScopeMigrationVisible", now));
        await db.SaveChangesAsync();

        // AuditEvent persistence validates TenantId against the current
        // DbContext tenant. Seed the other tenant through its own validated
        // tenant context instead of attempting a cross-tenant write.
        using (var otherScope = _factory.Services.CreateScope())
        {
            otherScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(otherTenantId);
            var otherDb = otherScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            otherDb.AuditEvents.Add(
                CreateAuditEvent(otherTenantId, "OtherTenantOnlyAction", now));
            await otherDb.SaveChangesAsync();
        }

        return (hospitalA.Id, hospitalB.Id);
    }

    private static AuditEvent CreateAuditEvent(Guid tenantId, string action, DateTimeOffset occurredAtUtc) =>
        new()
        {
            TenantId = tenantId,
            RequestedTenantId = tenantId,
            ActorIssuer = TestJwtTokenFactory.Issuer,
            ActorSubject = "audit-seed",
            Action = action,
            ResourceType = "AuthorizationTest",
            ResourceId = Guid.NewGuid(),
            HttpMethod = "GET",
            RouteTemplate = "/api/v1/authorization-test",
            Outcome = "Succeeded",
            StatusCode = (int)HttpStatusCode.OK,
            CorrelationId = Guid.NewGuid().ToString("N"),
            OccurredAtUtc = occurredAtUtc
        };

    private static string BuildQuery(DateTimeOffset fromUtc, DateTimeOffset toUtc, string action) =>
        $"fromUtc={Uri.EscapeDataString(fromUtc.ToString("O"))}" +
        $"&toUtc={Uri.EscapeDataString(toUtc.ToString("O"))}" +
        $"&action={Uri.EscapeDataString(action)}";

    private HttpClient CreateClient(Guid tenantId, string subject = TestJwtTokenFactory.Subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }

    public sealed record AuditEventDto(Guid Id, Guid? TenantId, string Action);
    public sealed record AuditPageResponse(
        IReadOnlyList<AuditEventDto> Items,
        int Page,
        int PageSize,
        int TotalCount);
}
