using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Tenancy;
using HeapCare.Application.Wave3;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class Wave3PlatformApiTests
{
    private readonly FacilityApiFactory _factory;

    public Wave3PlatformApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task M18M19M26M27M28M29M33M34M35_WorkEndToEndWithValidationGates()
    {
        var tenantId = Guid.NewGuid();
        var subject = "w3-platform-operator";
        Guid hospitalId;
        Guid patientId;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "W3 Tenant", Slug = $"w3-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
            var hosp = new Hospital { Name = "Wave 3 Hospital", Code = $"W3-{Guid.NewGuid():N}"[..12] };
            db.Hospitals.Add(hosp);
            var pat = new Patient { GivenName = "Synthetic", FamilyName = "Wave3" };
            db.Patients.Add(pat);
            await db.SaveChangesAsync();
            db.HospitalPatientRegistrations.Add(new HospitalPatientRegistration { TenantId = tenantId, HospitalId = hosp.Id, PatientId = pat.Id, RegisteredAtUtc = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            hospitalId = hosp.Id;
            patientId = pat.Id;
        }

        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.FacilityViewer, scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)], subject: subject);
        await SeedPermissionsAsync(tenantId, hospitalId, "w3-role", [
            Wave3Permissions.InsuranceManage,
            Wave3Permissions.AccountingManage,
            Wave3Permissions.QualityManage,
            Wave3Permissions.SafetyManage,
            Wave3Permissions.LegalManage,
            Wave3Permissions.AnalyticsRead,
            Wave3Permissions.WorkflowManage,
            Wave3Permissions.DocumentManage,
            Wave3Permissions.SubscriptionManage
        ], subject);

        using var client = CreateClient(tenantId, subject);

        // M18 Insurance
        var claimResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/insurance/claims",
            new CreateInsuranceClaimInput(patientId, "PMJAY TPA", "GovernmentScheme", 25000m, "PA-9001"));
        Assert.Equal(HttpStatusCode.Created, claimResp.StatusCode);
        var claim = (await claimResp.Content.ReadFromJsonAsync<InsuranceClaimDto>())!;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/insurance/claims/{claim.Id:D}/decide", new DecideInsuranceClaimInput("Approved", 30000m, "Over"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/insurance/claims/{claim.Id:D}/decide", new DecideInsuranceClaimInput("Approved", 22000m, "Verified"))).StatusCode);

        // M19 GL Journal: unbalanced rejected, balanced accepted
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/accounting/journals", new PostGlJournalInput("4001", 1000m, 900m, "Unbalanced"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/accounting/journals", new PostGlJournalInput("4001", 1000m, 1000m, "OPD revenue batch"))).StatusCode);

        // M26 Quality + M27 Safety + M28 Legal + M29 KPIs
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/quality/indicators", new RecordQualityIndicatorInput("NABH-AAC-1", "ER triage < 10m", 98.5m, "Within target"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/safety/events", new ReportSafetyEventInput("CSSD", "Low", "Autoclave spore test pass"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/legal/records", new CreateMedicoLegalRecordInput(patientId, "MLC", "MLC-2026-44", "RTA documentation retained", true))).StatusCode);

        var kpi = await client.GetFromJsonAsync<HospitalKpiSummaryDto>($"/api/v1/hospitals/{hospitalId:D}/analytics/kpis");
        Assert.Equal(1, kpi!.RegisteredPatients);
        Assert.Equal(1, kpi.OpenSafetyEvents);

        // M33 SLA + M34 Templates (auto-versioned) + M35 Subscription
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/platform-ops/sla-rules", new CreateWorkflowSlaRuleInput("M12", "STATLabResult", 30, "LabSupervisor"))).StatusCode);
        var t1 = await (await client.PostAsJsonAsync("/api/v1/platform-ops/templates", new CreateDocumentTemplateInput("OPD_CONSENT", "OPD General Consent", "en-IN", "# Consent v1", true))).Content.ReadFromJsonAsync<DocumentTemplateDto>();
        var t2 = await (await client.PostAsJsonAsync("/api/v1/platform-ops/templates", new CreateDocumentTemplateInput("OPD_CONSENT", "OPD General Consent", "en-IN", "# Consent v2", true))).Content.ReadFromJsonAsync<DocumentTemplateDto>();
        Assert.Equal(1, t1!.VersionNumber);
        Assert.Equal(2, t2!.VersionNumber);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/platform-ops/subscription", new UpsertTenantSubscriptionInput("ENTERPRISE", "Annual", 10, 500, "Active"))).StatusCode);
    }

    private async Task SeedPermissionsAsync(Guid tenantId, Guid hospitalId, string roleCode, IReadOnlyList<string> permissions, string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = new TenantRole { TenantId = tenantId, Code = roleCode, Name = roleCode, Description = "W3 test", IsSystem = false, IsActive = true };
        db.TenantRoles.Add(role);
        foreach (var p in permissions)
            db.TenantRolePermissions.Add(new TenantRolePermission { TenantId = tenantId, RoleId = role.Id, PermissionCode = p });
        var assignment = new MembershipRoleAssignment { TenantId = tenantId, MembershipId = membership.Id, RoleId = role.Id, Status = MembershipRoleAssignmentStatuses.Active, EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1), Reason = "Test" };
        assignment.Scopes.Add(new MembershipRoleAssignmentScope { TenantId = tenantId, RoleAssignmentId = assignment.Id, ScopeType = OrganizationScopeTypes.Hospital, HospitalId = hospitalId });
        db.MembershipRoleAssignments.Add(assignment);
        await db.SaveChangesAsync();
    }

    private HttpClient CreateClient(Guid tenantId, string subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
