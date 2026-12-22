using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Governance;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class GovernanceAndFacilityOpsW2ApiTests
{
    private readonly FacilityApiFactory _factory;

    public GovernanceAndFacilityOpsW2ApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task M01M31M32_EntitlementGatesBreakGlassAccessReviewAndPrivacyWorkEndToEnd()
    {
        var tenantId = Guid.NewGuid();
        var subject = "w2-gov-operator";
        Guid hospitalId;
        Guid patientId;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "W2 Gov Tenant", Slug = $"w2gov-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
            var hosp = new Hospital { Name = "Gov Test Hospital", Code = $"GOV-{Guid.NewGuid():N}"[..12] };
            db.Hospitals.Add(hosp);
            var pat = new Patient { GivenName = "Synthetic", FamilyName = "Privacy" };
            db.Patients.Add(pat);
            await db.SaveChangesAsync();
            hospitalId = hosp.Id;
            patientId = pat.Id;
        }

        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.FacilityViewer, scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)], subject: subject);
        await SeedPermissionsAsync(tenantId, hospitalId, "w2-gov-role", [
            GovernancePermissions.EntitlementRead,
            GovernancePermissions.EntitlementManage,
            GovernancePermissions.BreakGlassManage,
            GovernancePermissions.AccessReviewManage,
            GovernancePermissions.PrivacyConsentManage,
            GovernancePermissions.PrivacyDsrManage
        ], subject);

        using var client = CreateClient(tenantId, subject);

        // M22/M23/M38/M39 cannot be enabled without ActivationGateStatus == Approved
        var gatedFail = await client.PutAsJsonAsync("/api/v1/governance/entitlements",
            new UpsertTenantEntitlementInput("M22", IsEnabled: true, ActivationGateStatus: "Gated", GateNotes: "HR gate pending"));
        Assert.Equal(HttpStatusCode.Conflict, gatedFail.StatusCode);

        var gatedOk = await client.PutAsJsonAsync("/api/v1/governance/entitlements",
            new UpsertTenantEntitlementInput("M22", IsEnabled: false, ActivationGateStatus: "Gated", GateNotes: "Disabled until HR approval"));
        Assert.Equal(HttpStatusCode.OK, gatedOk.StatusCode);

        // Break-glass session start + revoke
        var bgStart = await client.PostAsJsonAsync("/api/v1/governance/break-glass",
            new BreakGlassRequestInput(hospitalId, patientId, "Emergency trauma unconscious patient lookup", 30));
        Assert.Equal(HttpStatusCode.Created, bgStart.StatusCode);
        var bg = (await bgStart.Content.ReadFromJsonAsync<BreakGlassSessionDto>())!;
        var bgRevoke = await client.PostAsJsonAsync($"/api/v1/governance/break-glass/{bg.Id:D}/revoke",
            new BreakGlassRevokeInput("Emergency stabilization completed"));
        Assert.Equal(HttpStatusCode.OK, bgRevoke.StatusCode);

        // Access review prevents self-review (403) and allows reviewing another subject
        var campResp = await client.PostAsJsonAsync("/api/v1/governance/access-reviews",
            new CreateAccessReviewCampaignInput("Q4 Clinical Access Review", "All clinical roles", [
                new CreateAccessReviewTargetInput(subject, "custom-self"),
                new CreateAccessReviewTargetInput("other-user", "pharmacist")
            ]));
        Assert.Equal(HttpStatusCode.Created, campResp.StatusCode);
        var camp = (await campResp.Content.ReadFromJsonAsync<AccessReviewCampaignDto>())!;
        var selfItem = camp.Items.Single(i => i.TargetSubject == subject);
        var otherItem = camp.Items.Single(i => i.TargetSubject == "other-user");

        var selfReview = await client.PostAsJsonAsync($"/api/v1/governance/access-reviews/{camp.Id:D}/items/{selfItem.Id:D}/decide",
            new DecideAccessReviewItemInput("Keep", "Trying self approval"));
        Assert.Equal(HttpStatusCode.Forbidden, selfReview.StatusCode);

        var validReview = await client.PostAsJsonAsync($"/api/v1/governance/access-reviews/{camp.Id:D}/items/{otherItem.Id:D}/decide",
            new DecideAccessReviewItemInput("Keep", "Verified active assignment"));
        Assert.Equal(HttpStatusCode.OK, validReview.StatusCode);

        // Privacy consent + DSR
        var consentResp = await client.PostAsJsonAsync($"/api/v1/governance/hospitals/{hospitalId:D}/consents",
            new RecordPrivacyConsentInput(patientId, "Treatment", "Granted", "DPDP-v1.0", "Signed at desk"));
        Assert.Equal(HttpStatusCode.Created, consentResp.StatusCode);

        var dsrResp = await client.PostAsJsonAsync("/api/v1/governance/data-subject-requests",
            new CreateDataSubjectRequestInput(patientId, "Access", "Patient requested discharge summary copy"));
        Assert.Equal(HttpStatusCode.Created, dsrResp.StatusCode);
    }

    [Fact]
    public async Task M21_WorkOrdersCalibrationsAndUtilityInspectionsWorkEndToEnd()
    {
        var tenantId = Guid.NewGuid();
        var subject = "w2-fac-operator";
        Guid hospitalId;
        Guid assetId;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "W2 Fac Tenant", Slug = $"w2fac-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
            var hosp = new Hospital { Name = "Facility Test Hospital", Code = $"FAC-{Guid.NewGuid():N}"[..12] };
            db.Hospitals.Add(hosp);
            await db.SaveChangesAsync();
            var asset = new HospitalAsset { TenantId = tenantId, HospitalId = hosp.Id, AssetTag = "VENT-01", Name = "ICU Ventilator", Category = "Biomedical", IsActive = true };
            db.HospitalAssets.Add(asset);
            await db.SaveChangesAsync();
            hospitalId = hosp.Id;
            assetId = asset.Id;
        }

        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.FacilityViewer, scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)], subject: subject);
        await SeedPermissionsAsync(tenantId, hospitalId, "w2-fac-role", [
            "asset.read",
            "facility.read",
            GovernancePermissions.AssetWorkOrderManage,
            GovernancePermissions.AssetCalibrationManage,
            GovernancePermissions.FacilityInspectionManage
        ], subject);

        using var client = CreateClient(tenantId, subject);

        var woResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/facility-ops/work-orders",
            new CreateAssetWorkOrderInput(assetId, "Preventive", "Quarterly ventilator filter & valve PM", DateTimeOffset.UtcNow.AddDays(7), "biomed-tech"));
        Assert.Equal(HttpStatusCode.Created, woResp.StatusCode);
        var wo = (await woResp.Content.ReadFromJsonAsync<AssetMaintenanceWorkOrderDto>())!;

        var woDone = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/facility-ops/work-orders/{wo.Id:D}/complete",
            new CompleteAssetWorkOrderInput("HEPA filter replaced and flow sensor verified."));
        Assert.Equal(HttpStatusCode.OK, woDone.StatusCode);

        var calResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/facility-ops/calibrations",
            new RecordAssetCalibrationInput(assetId, "CAL-2026-0091", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1), "NABL BioMed Labs", "Pass"));
        Assert.Equal(HttpStatusCode.Created, calResp.StatusCode);

        var inspResp = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId:D}/facility-ops/inspections",
            new RecordFacilityUtilityInspectionInput("MedicalGas", "ICU Wing A", "Pass", "Oxygen manifold pressure 4.2 bar nominal."));
        Assert.Equal(HttpStatusCode.Created, inspResp.StatusCode);
    }

    private async Task SeedPermissionsAsync(Guid tenantId, Guid hospitalId, string roleCode, IReadOnlyList<string> permissions, string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = new TenantRole { TenantId = tenantId, Code = roleCode, Name = roleCode, Description = "W2 test", IsSystem = false, IsActive = true };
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
