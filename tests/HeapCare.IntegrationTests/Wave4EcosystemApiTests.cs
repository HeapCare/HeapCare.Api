using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Tenancy;
using HeapCare.Application.Wave4;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class Wave4EcosystemApiTests
{
    private readonly FacilityApiFactory _factory;

    public Wave4EcosystemApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task M03M04M24M25M30_AndGatedM22M23M38M39_EnforceHumanReviewAndActivationGates()
    {
        var tenantId = Guid.NewGuid();
        var reqSub = "w4-requester";
        var revSub = "w4-reviewer";
        Guid hospitalId;
        Guid deptId;
        Guid p1;
        Guid p2;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "W4 Tenant", Slug = $"w4-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
            var hosp = new Hospital { Name = "Wave 4 Hospital", Code = $"W4-{Guid.NewGuid():N}"[..12] };
            db.Hospitals.Add(hosp);
            await db.SaveChangesAsync();
            var dept = new Department { HospitalId = hosp.Id, Name = "Cardiology", Code = "CARD" };
            db.Departments.Add(dept);
            var pat1 = new Patient { GivenName = "Syn1", FamilyName = "Wave4" };
            var pat2 = new Patient { GivenName = "Syn2", FamilyName = "Wave4" };
            db.Patients.AddRange(pat1, pat2);
            await db.SaveChangesAsync();
            hospitalId = hosp.Id;
            deptId = dept.Id;
            p1 = pat1.Id;
            p2 = pat2.Id;
        }

        string[] allPerms =
        [
            Wave4Permissions.MpiMergeManage, Wave4Permissions.WaitlistManage,
            Wave4Permissions.CommunicationManage, Wave4Permissions.TelemedicineManage,
            Wave4Permissions.InteropManage, Wave4Permissions.HrRosterManage,
            Wave4Permissions.PortalManage, Wave4Permissions.AiAssistManage,
            Wave4Permissions.IotTelemetryManage
        ];

        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.FacilityViewer, scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)], subject: reqSub);
        await SeedPermissionsAsync(tenantId, hospitalId, "w4-req-role", allPerms, reqSub);
        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.FacilityViewer, scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)], subject: revSub);
        await SeedPermissionsAsync(tenantId, hospitalId, "w4-rev-role", allPerms, revSub);

        using var reqClient = CreateClient(tenantId, reqSub);
        using var revClient = CreateClient(tenantId, revSub);

        // M03 MPI merge: requester cannot self-approve, independent reviewer can
        var mergeResp = await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/patients/mpi-merges",
            new CreateMpiMergeRequestInput(p1, p2, "Duplicate synthetic demographics"));
        Assert.Equal(HttpStatusCode.Created, mergeResp.StatusCode);
        var merge = (await mergeResp.Content.ReadFromJsonAsync<MpiMergeRequestDto>())!;
        Assert.Equal(HttpStatusCode.Forbidden, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/patients/mpi-merges/{merge.Id:D}/review", new ReviewMpiMergeRequestInput("Approved", "Self"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await revClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/patients/mpi-merges/{merge.Id:D}/review", new ReviewMpiMergeRequestInput("Approved", "Verified"))).StatusCode);

        // M04 Waitlist + M24 CRM + M25 Telemedicine + M30 Interop
        Assert.Equal(HttpStatusCode.Created, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/appointments/waitlist", new CreateWaitlistEntryInput(p1, deptId, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)), "Urgent"))).StatusCode);
        var commNoConsent = await (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/crm/communications", new CreateCommunicationLogInput(p1, "SMS", "Reminder", ConsentVerified: false))).Content.ReadFromJsonAsync<CommunicationLogDto>();
        Assert.Equal("BlockedNoConsent", commNoConsent!.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/telemedicine/sessions", new CreateTelemedicineSessionInput(p1, "dr-sub", DateTimeOffset.UtcNow.AddHours(2), ConsentVerified: false))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/telemedicine/sessions", new CreateTelemedicineSessionInput(p1, "dr-sub", DateTimeOffset.UtcNow.AddHours(2), ConsentVerified: true))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/interoperability/messages", new CreateInteropMessageInput("FHIR_R4", "Outbound", "Patient", "fhir-pat-1"))).StatusCode);

        // M22/M23/M38/M39 blocked (409) when entitlement gate is not Approved
        Assert.Equal(HttpStatusCode.Conflict, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/hr/roster", new CreateHrRosterEntryInput("nurse-1", "DAY", DateOnly.FromDateTime(DateTime.UtcNow)))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/portal/link-requests", new CreatePortalLinkRequestInput(p1, "Mobile"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ai/suggestions", new CreateAiAssistSuggestionInput(p1, "DraftSummary", "Draft text"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await reqClient.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/iot/readings", new RecordIotDeviceReadingInput(p1, "SPO2-01", "SpO2", 97m, "%"))).StatusCode);
    }

    private async Task SeedPermissionsAsync(Guid tenantId, Guid hospitalId, string roleCode, IReadOnlyList<string> permissions, string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = new TenantRole { TenantId = tenantId, Code = roleCode, Name = roleCode, Description = "W4 test", IsSystem = false, IsActive = true };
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
