using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.DiagnosticsAcute;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class DiagnosticsAcuteW2ApiTests
{
    private readonly FacilityApiFactory _factory;

    public DiagnosticsAcuteW2ApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task M12M13M15M07M10M11M16_DiagnosticsAndAcuteWorkflowsEnforceSafetyGates()
    {
        var tenantId = Guid.NewGuid();
        var subject = "w2-diag-acute-operator";
        Guid hospitalId;
        Guid patientId;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "W2 Diag Tenant", Slug = $"w2diag-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
            var hosp = new Hospital { Name = "Acute Care Hospital", Code = $"ACU-{Guid.NewGuid():N}"[..12] };
            db.Hospitals.Add(hosp);
            var pat = new Patient { GivenName = "Synthetic", FamilyName = "Acute" };
            db.Patients.Add(pat);
            await db.SaveChangesAsync();
            hospitalId = hosp.Id;
            patientId = pat.Id;
        }

        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.FacilityViewer, scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)], subject: subject);
        await SeedPermissionsAsync(tenantId, hospitalId, "w2-diag-role", [
            DiagnosticsAcutePermissions.LisManage,
            DiagnosticsAcutePermissions.RisManage,
            DiagnosticsAcutePermissions.BloodBankManage,
            DiagnosticsAcutePermissions.EmergencyManage,
            DiagnosticsAcutePermissions.OtManage,
            DiagnosticsAcutePermissions.IcuManage,
            DiagnosticsAcutePermissions.SpecialtyManage
        ], subject);

        using var client = CreateClient(tenantId, subject);

        // M12 LIS: create -> verify blocked before collect -> collect -> dup collect blocked -> verify -> dup verify/collect blocked (DEF-LIS-STATE-001)
        var labResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/lis/orders",
            new CreateLabOrderInput(patientId, "CBC", "Complete Blood Count", "STAT"));
        Assert.Equal(HttpStatusCode.Created, labResp.StatusCode);
        var lab = (await labResp.Content.ReadFromJsonAsync<LabOrderDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/lis/orders/{lab.Id:D}/verify", new VerifyLabResultInput("Premature", "Normal"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/lis/orders/{lab.Id:D}/collect", new CollectLabSpecimenInput("BAR-1001"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/lis/orders/{lab.Id:D}/collect", new CollectLabSpecimenInput("BAR-1002"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/lis/orders/{lab.Id:D}/verify", new VerifyLabResultInput("WBC 8.4 x10^9/L", "Normal"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/lis/orders/{lab.Id:D}/verify", new VerifyLabResultInput("Overwrite", "High"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/lis/orders/{lab.Id:D}/collect", new CollectLabSpecimenInput("BAR-1003"))).StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var saved = await db.LabOrders.AsNoTracking().SingleAsync(x => x.Id == lab.Id);
            Assert.Equal("Verified", saved.Status);
            Assert.Equal("BAR-1001", saved.SpecimenBarcode);
            Assert.Equal("WBC 8.4 x10^9/L", saved.ResultSummary);
        }

        // M13 RIS: create -> verify blocked before acquire -> acquire -> dup acquire blocked -> verify -> dup verify/acquire blocked
        var risResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ris/orders",
            new CreateImagingOrderInput(patientId, "CT", "CT Chest w/ Contrast"));
        Assert.Equal(HttpStatusCode.Created, risResp.StatusCode);
        var ris = (await risResp.Content.ReadFromJsonAsync<ImagingOrderDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ris/orders/{ris.Id:D}/verify", new VerifyRadiologyReportInput("Premature"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ris/orders/{ris.Id:D}/acquire", new CompleteImagingAcquisitionInput("1.2.840.113619.2.1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ris/orders/{ris.Id:D}/acquire", new CompleteImagingAcquisitionInput("1.2.840.113619.2.2"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ris/orders/{ris.Id:D}/verify", new VerifyRadiologyReportInput("No acute pulmonary embolism."))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ris/orders/{ris.Id:D}/verify", new VerifyRadiologyReportInput("Overwrite"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ris/orders/{ris.Id:D}/acquire", new CompleteImagingAcquisitionInput("1.2.840.113619.2.3"))).StatusCode);

        // M15 Blood Bank: reaction/issue blocked before proper state -> crossmatch -> issue -> re-crossmatch blocked
        var bbResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/blood-bank/units",
            new RegisterBloodUnitInput("UNIT-O-POS-1", "PRBC", "O", "Positive", DateTimeOffset.UtcNow.AddDays(21)));
        Assert.Equal(HttpStatusCode.Created, bbResp.StatusCode);
        var unit = (await bbResp.Content.ReadFromJsonAsync<BloodBankUnitDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/blood-bank/units/{unit.Id:D}/issue", new IssueBloodUnitInput(patientId, "Unmatched"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/blood-bank/units/{unit.Id:D}/reaction", new TransfusionReactionInput("Premature reaction"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/blood-bank/units/{unit.Id:D}/crossmatch", new CrossmatchBloodUnitInput(patientId, "Compatible"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/blood-bank/units/{unit.Id:D}/issue", new IssueBloodUnitInput(patientId, "Issued to OT-1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/blood-bank/units/{unit.Id:D}/crossmatch", new CrossmatchBloodUnitInput(patientId, "Compatible"))).StatusCode);

        // M07 ED
        var edResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/emergency/visits",
            new CreateEmergencyVisitInput(patientId, "ESI-2", "Acute chest discomfort", "Bay-3"));
        Assert.Equal(HttpStatusCode.Created, edResp.StatusCode);

        // M10 OT: completion blocked before WHO checklist
        var otResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ot/bookings",
            new CreateOtBookingInput(patientId, "OT-2", "Laparoscopic Appendectomy", DateTimeOffset.UtcNow.AddHours(1)));
        Assert.Equal(HttpStatusCode.Created, otResp.StatusCode);
        var ot = (await otResp.Content.ReadFromJsonAsync<OtBookingDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ot/bookings/{ot.Id:D}/complete", new CompleteOtSurgeryInput("Skipped"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ot/bookings/{ot.Id:D}/checklist", new CompleteOtChecklistInput("WHO Sign-In/Time-Out verified"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ot/bookings/{ot.Id:D}/complete", new CompleteOtSurgeryInput("Uncomplicated procedure"))).StatusCode);

        // M11 ICU + M16 Specialty
        var icuResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/icu/stays",
            new CreateIcuStayInput(patientId, "ICU-04", "ICU"));
        Assert.Equal(HttpStatusCode.Created, icuResp.StatusCode);
        var icu = (await icuResp.Content.ReadFromJsonAsync<IcuStayDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/icu/stays/{icu.Id:D}/flowsheet", new RecordIcuFlowsheetInput("SIMV", 40m, 6, "Hemodynamically stable"))).StatusCode);

        var specResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/specialty/sessions",
            new CreateSpecialtySessionInput(patientId, "Dialysis", "4h hemodialysis session completed without hypotension."));
        Assert.Equal(HttpStatusCode.Created, specResp.StatusCode);
    }

    private async Task SeedPermissionsAsync(Guid tenantId, Guid hospitalId, string roleCode, IReadOnlyList<string> permissions, string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = new TenantRole { TenantId = tenantId, Code = roleCode, Name = roleCode, Description = "W2B test", IsSystem = false, IsActive = true };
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
