using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Assets;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class HospitalAssetApiTests
{
    private readonly FacilityApiFactory _factory;

    public HospitalAssetApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task HospitalAssets_CrudIsHospitalScopedAndAuditedWithCustomRolePermission()
    {
        var tenantId = Guid.NewGuid();
        var hospitalId = Guid.NewGuid();
        var otherHospitalId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Asset inventory tenant",
                Slug = $"asset-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            db.Hospitals.AddRange(
                new Hospital { Id = hospitalId, TenantId = tenantId, Name = "Asset Hospital", Code = "ASSET" },
                new Hospital { Id = otherHospitalId, TenantId = tenantId, Name = "Other Hospital", Code = "OTHER" });
            await db.SaveChangesAsync();
        }

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)]);

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var membership = await db.TenantMemberships.SingleAsync(value =>
                value.TenantId == tenantId &&
                value.Issuer == TestJwtTokenFactory.Issuer &&
                value.Subject == TestJwtTokenFactory.Subject);
            var assetRole = new TenantRole
            {
                TenantId = tenantId,
                Code = "AssetInventoryManager",
                Name = "Asset inventory manager",
                Description = "Hospital-scoped asset register access",
                IsSystem = false,
                IsActive = true
            };
            db.TenantRoles.Add(assetRole);
            db.TenantRolePermissions.AddRange(
                new TenantRolePermission { TenantId = tenantId, RoleId = assetRole.Id, PermissionCode = AssetPermissions.Read },
                new TenantRolePermission { TenantId = tenantId, RoleId = assetRole.Id, PermissionCode = AssetPermissions.Manage });
            var assignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = assetRole.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Explicit asset module integration-test grant"
            };
            assignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = assignment.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalId
            });
            db.MembershipRoleAssignments.Add(assignment);
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));

        var collection = $"/api/v1/hospitals/{hospitalId:D}/assets";
        var create = await client.PostAsJsonAsync(collection, new HospitalAssetInput(
            "CT-001", "CT scanner", "Imaging", "Acme", "CT-64", "SER-001",
            new DateOnly(2025, 8, 12), "Radiology", true));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var assetId = created.GetProperty("id").GetGuid();

        var list = await client.GetFromJsonAsync<JsonElement>(collection + "?query=CT-001&page=1&pageSize=10");
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(assetId, list.GetProperty("items")[0].GetProperty("id").GetGuid());

        var update = await client.PutAsJsonAsync(collection + $"/{assetId:D}", new HospitalAssetInput(
            "CT-001", "CT scanner - main", "Imaging", "Acme", "CT-64", "SER-001",
            new DateOnly(2025, 8, 12), "Radiology / Room 2", false));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CT scanner - main", updated.GetProperty("name").GetString());
        Assert.False(updated.GetProperty("isActive").GetBoolean());

        var crossHospital = await client.GetAsync($"/api/v1/hospitals/{otherHospitalId:D}/assets");
        Assert.Equal(HttpStatusCode.Forbidden, crossHospital.StatusCode);

        using var auditScope = _factory.Services.CreateScope();
        var auditTenant = auditScope.ServiceProvider.GetRequiredService<ITenantContext>();
        auditTenant.SetTenant(tenantId);
        var auditDb = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var createAudit = await auditDb.AuditEvents.SingleAsync(value =>
            value.TenantId == tenantId && value.Action == "CreateHospitalAsset");
        Assert.Equal(assetId, createAudit.ResourceId);
        Assert.Equal(TestJwtTokenFactory.Issuer, createAudit.ActorIssuer);
        Assert.Equal(TestJwtTokenFactory.Subject, createAudit.ActorSubject);
        Assert.Equal("Succeeded", createAudit.Outcome);
    }
}
