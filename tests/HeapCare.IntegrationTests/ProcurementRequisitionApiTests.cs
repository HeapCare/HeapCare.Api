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
public sealed class ProcurementRequisitionApiTests
{
    private readonly FacilityApiFactory _factory;

    public ProcurementRequisitionApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task RequisitionDraftLifecycleRequiresCustomPermissionAndStaysHospitalScoped()
    {
        var tenantId = Guid.NewGuid();
        var hospitalId = Guid.NewGuid();
        var otherHospitalId = Guid.NewGuid();
        const string operatorSubject = "procurement-requisition-operator";

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Requisition tenant",
                Slug = $"requisition-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            db.Hospitals.AddRange(
                new Hospital { Id = hospitalId, TenantId = tenantId, Name = "Requisition Hospital A", Code = "REQ-A" },
                new Hospital { Id = otherHospitalId, TenantId = tenantId, Name = "Requisition Hospital B", Code = "REQ-B" });
            await db.SaveChangesAsync();
        }

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)]);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: operatorSubject);

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var membership = await db.TenantMemberships.SingleAsync(value =>
                value.TenantId == tenantId && value.Subject == operatorSubject);
            var role = new TenantRole
            {
                TenantId = tenantId,
                Code = "ProcurementRequisitionManager",
                Name = "Procurement requisition manager",
                Description = "Explicit hospital-scoped requisition draft access",
                IsSystem = false,
                IsActive = true
            };
            db.TenantRoles.Add(role);
            db.TenantRolePermissions.AddRange(
                new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = ProcurementRequisitionPermissions.Read
                },
                new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = ProcurementRequisitionPermissions.Manage
                });
            var assignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = role.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Synthetic requisition lifecycle fixture"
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
        using var operatorClient = CreateClient(operatorSubject, tenantId);
        var collection = $"/api/v1/hospitals/{hospitalId:D}/procurement/requisitions";
        Assert.Equal(HttpStatusCode.Forbidden, (await unprivileged.GetAsync(collection)).StatusCode);

        var create = await operatorClient.PostAsJsonAsync(collection, new ProcurementRequisitionCreateInput(
            "Emergency consumables",
            "Synthetic integration-test requisition",
            [new ProcurementRequisitionLineInput("Examination gloves", 12.3456m, "boxes")]));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var draft = await create.Content.ReadFromJsonAsync<JsonElement>();
        var requisitionId = draft.GetProperty("id").GetGuid();
        Assert.Equal(ProcurementRequisitionStatuses.Draft, draft.GetProperty("status").GetString());
        Assert.Equal(12.346m, draft.GetProperty("lines")[0].GetProperty("quantity").GetDecimal());

        var list = await operatorClient.GetFromJsonAsync<JsonElement>(collection + "?page=1&pageSize=10");
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(requisitionId, list.GetProperty("items")[0].GetProperty("id").GetGuid());

        var submit = await operatorClient.PostAsync(collection + $"/{requisitionId:D}/submit", content: null);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        var submitted = await submit.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(ProcurementRequisitionStatuses.PendingApproval, submitted.GetProperty("status").GetString());

        var invalidCancel = await operatorClient.PostAsJsonAsync(
            collection + $"/{requisitionId:D}/cancel", new ProcurementRequisitionCancelInput("Too late"));
        Assert.Equal(HttpStatusCode.Conflict, invalidCancel.StatusCode);

        var otherHospital = await operatorClient.GetAsync(
            $"/api/v1/hospitals/{otherHospitalId:D}/procurement/requisitions");
        Assert.Equal(HttpStatusCode.NotFound, otherHospital.StatusCode);

        using var auditScope = _factory.Services.CreateScope();
        var auditTenant = auditScope.ServiceProvider.GetRequiredService<ITenantContext>();
        auditTenant.SetTenant(tenantId);
        var auditDb = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await auditDb.AuditEvents.SingleAsync(value =>
            value.TenantId == tenantId &&
            value.Action == "CreateProcurementRequisition" &&
            value.ResourceId == requisitionId);
        Assert.Equal("Succeeded", audit.Outcome);
        Assert.Equal(operatorSubject, audit.ActorSubject);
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
