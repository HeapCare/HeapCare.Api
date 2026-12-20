using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class HospitalVendorApiTests
{
    private readonly FacilityApiFactory _factory;

    public HospitalVendorApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task HospitalVendorDirectory_RequiresExplicitCustomPermissionAndEnforcesHospitalScope()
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
                Name = "Procurement tenant",
                Slug = $"procurement-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            db.Hospitals.AddRange(
                new Hospital { Id = hospitalId, TenantId = tenantId, Name = "Procurement Hospital A", Code = "PROC-A" },
                new Hospital { Id = otherHospitalId, TenantId = tenantId, Name = "Procurement Hospital B", Code = "PROC-B" });
            await db.SaveChangesAsync();
        }

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)]);
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: "vendor-directory-operator");

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var membership = await db.TenantMemberships.SingleAsync(value =>
                value.TenantId == tenantId &&
                value.Issuer == TestJwtTokenFactory.Issuer &&
                value.Subject == "vendor-directory-operator");

            var role = new TenantRole
            {
                TenantId = tenantId,
                Code = "HospitalVendorManager",
                Name = "Hospital vendor manager",
                Description = "Explicit hospital-scoped vendor master access",
                IsSystem = false,
                IsActive = true
            };
            db.TenantRoles.Add(role);
            db.TenantRolePermissions.AddRange(
                new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = ProcurementVendorPermissions.Read
                },
                new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = ProcurementVendorPermissions.Manage
                });

            var assignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = role.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Explicit test grant for the procurement vendor directory"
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

        using var unprivileged = CreateClient(TestJwtTokenFactory.Subject, tenantId);
        var denied = await unprivileged.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/procurement/vendors");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using var vendorOperator = CreateClient("vendor-directory-operator", tenantId);
        var collection = $"/api/v1/hospitals/{hospitalId:D}/procurement/vendors";
        var create = await vendorOperator.PostAsJsonAsync(collection,
            new HospitalVendorInput("acme-sup-01", "Acme Medical Supplies", "Medical supplies", true));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var vendorId = created.GetProperty("id").GetGuid();
        Assert.Equal("ACME-SUP-01", created.GetProperty("code").GetString());

        var list = await vendorOperator.GetFromJsonAsync<JsonElement>(
            collection + "?query=acme&page=1&pageSize=10");
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(vendorId, list.GetProperty("items")[0].GetProperty("id").GetGuid());

        var duplicate = await vendorOperator.PostAsJsonAsync(collection,
            new HospitalVendorInput("ACME-SUP-01", "Another Acme Entry", "Medical supplies", true));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var invalid = await vendorOperator.PostAsJsonAsync(collection,
            new HospitalVendorInput(" ", "Invalid Vendor", "Other", true));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var update = await vendorOperator.PutAsJsonAsync(collection + $"/{vendorId:D}",
            new HospitalVendorInput("ACME-SUP-01", "Acme Supplies - Inactive", "Medical supplies", false));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Acme Supplies - Inactive", updated.GetProperty("name").GetString());
        Assert.False(updated.GetProperty("isActive").GetBoolean());

        var crossHospital = await vendorOperator.GetAsync(
            $"/api/v1/hospitals/{otherHospitalId:D}/procurement/vendors");
        Assert.Equal(HttpStatusCode.NotFound, crossHospital.StatusCode);

        using var auditScope = _factory.Services.CreateScope();
        var auditTenant = auditScope.ServiceProvider.GetRequiredService<ITenantContext>();
        auditTenant.SetTenant(tenantId);
        var auditDb = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await auditDb.AuditEvents.SingleAsync(value =>
            value.TenantId == tenantId &&
            value.Action == "CreateHospitalVendor" &&
            value.ResourceId == vendorId &&
            value.Outcome == "Succeeded");
        Assert.Equal(vendorId, audit.ResourceId);
        Assert.Equal(TestJwtTokenFactory.Issuer, audit.ActorIssuer);
        Assert.Equal("vendor-directory-operator", audit.ActorSubject);
        Assert.Equal("Succeeded", audit.Outcome);
    }

    private HttpClient CreateClient(string subject, Guid tenantId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtTokenFactory.CreateToken(subject: subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
