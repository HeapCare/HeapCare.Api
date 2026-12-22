using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Clinical;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class StructuredDiagnosisAdr022ApiTests
{
    private readonly FacilityApiFactory _factory;

    public StructuredDiagnosisAdr022ApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task Adr022StructuredDiagnoses_And_UnlockedIpdRoleAssignment_WorkEndToEnd()
    {
        var tenantId = Guid.NewGuid();
        var subject = "standards-clinician-ipd";
        Guid hospitalId;
        Guid patientId;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "Standards Tenant", Slug = $"std-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
            var hosp = new Hospital { Name = "Standards Hospital", Code = $"STD-{Guid.NewGuid():N}"[..12] };
            db.Hospitals.Add(hosp);
            var pat = new Patient { GivenName = "Synthetic", FamilyName = "Diagnosis" };
            db.Patients.Add(pat);
            await db.SaveChangesAsync();
            db.HospitalPatientRegistrations.Add(new HospitalPatientRegistration { TenantId = tenantId, HospitalId = hosp.Id, PatientId = pat.Id, RegisteredAtUtc = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            hospitalId = hosp.Id;
            patientId = pat.Id;
        }

        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.FacilityViewer, scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)], subject: subject);
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var membership = await db.TenantMemberships.SingleAsync(m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
            var role = new TenantRole { TenantId = tenantId, Code = "std-clin-ipd", Name = "Standards Clinician+IPD", Description = "ADR-022 + #200", IsSystem = false, IsActive = true };
            db.TenantRoles.Add(role);
            foreach (var p in new[] { ClinicalChartPermissions.Read, ClinicalChartPermissions.Manage, InpatientPermissions.Read, InpatientPermissions.Admit })
                db.TenantRolePermissions.Add(new TenantRolePermission { TenantId = tenantId, RoleId = role.Id, PermissionCode = p });
            var assignment = new MembershipRoleAssignment { TenantId = tenantId, MembershipId = membership.Id, RoleId = role.Id, Status = MembershipRoleAssignmentStatuses.Active, EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1), Reason = "Standards approval" };
            assignment.Scopes.Add(new MembershipRoleAssignmentScope { TenantId = tenantId, RoleAssignmentId = assignment.Id, ScopeType = OrganizationScopeTypes.Hospital, HospitalId = hospitalId });
            db.MembershipRoleAssignments.Add(assignment);
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));

        // 1. Unlocked IPD Admit works via HTTP custom role
        var admResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/ipd/admissions", new InpatientAdmissionInput(patientId));
        Assert.Equal(HttpStatusCode.Created, admResp.StatusCode);

        // 2. ADR-022 ICD-10 structured diagnosis + append-only correction
        var invalidSys = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/diagnoses",
            new CreateStructuredDiagnosisInput(null, null, "LOCAL-CUSTOM", "X99", "Invalid", "Primary", "Confirmed"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidSys.StatusCode);

        var createResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/diagnoses",
            new CreateStructuredDiagnosisInput(null, null, "ICD-10", "J18.9", "Pneumonia, unspecified organism", "Primary", "Provisional"));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var d1 = (await createResp.Content.ReadFromJsonAsync<StructuredDiagnosisDto>())!;

        var corrResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/diagnoses/{d1.Id:D}/correct",
            new CorrectStructuredDiagnosisInput("SNOMED-CT", "233604007", "Pneumonia", "Primary", "Confirmed", "Culture confirmed"));
        Assert.Equal(HttpStatusCode.Created, corrResp.StatusCode);
        var d2 = (await corrResp.Content.ReadFromJsonAsync<StructuredDiagnosisDto>())!;
        Assert.Equal(d1.Id, d2.AmendsDiagnosisId);

        var list = await client.GetFromJsonAsync<StructuredDiagnosisDto[]>($"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/diagnoses");
        Assert.Equal(2, list!.Length);
        Assert.Contains(list, x => x.Id == d1.Id && x.ClinicalStatus == "EnteredInError");
        Assert.Contains(list, x => x.Id == d2.Id && x.ClinicalStatus == "Confirmed");
    }
}
