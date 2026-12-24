using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Billing;
using HeapCare.Application.Governance;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class PreCommercialGovernanceApiTests
{
    private readonly FacilityApiFactory _factory;

    public PreCommercialGovernanceApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task PreCommercialGovernance_EnforcesFailClosedApprovals_TerminologyGate_RetentionLegalHold_TaxDemoWatermark_AndKmsCustody()
    {
        var tenantId = Guid.NewGuid();
        var subject = "gov-tenant-admin";
        Guid hospitalId;

        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "Gov Tenant", Slug = $"gov-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();

            var hosp = new Hospital { Name = "Gov Hospital", Code = $"GOV-{Guid.NewGuid():N}"[..12] };
            db.Hospitals.Add(hosp);
            var pat = new Patient { GivenName = "Synthetic", FamilyName = "LegalHoldPatient" };
            db.Patients.Add(pat);
            await db.SaveChangesAsync();
            db.MedicoLegalRecords.Add(new MedicoLegalRecord
            {
                HospitalId = hosp.Id,
                PatientId = pat.Id,
                RecordType = "MLC",
                ReferenceNumber = "MLC-SYN-001",
                Summary = "Synthetic legal hold record",
                LegalHoldActive = true,
                RecordedAtUtc = DateTimeOffset.UtcNow,
                RecordedBySubject = subject
            });
            await db.SaveChangesAsync();
            hospitalId = hosp.Id;
        }

        await _factory.SeedTenantMembershipAsync(tenantId, TenantRoles.TenantAdmin, subject: subject);
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var membership = db.TenantMemberships.Single(m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
            var role = new TenantRole { TenantId = tenantId, Code = "gov-admin", Name = "Gov Admin", Description = "Pre-commercial gov test", IsSystem = false, IsActive = true };
            db.TenantRoles.Add(role);
            db.TenantRolePermissions.Add(new TenantRolePermission { TenantId = tenantId, RoleId = role.Id, PermissionCode = TenantPermissions.MembershipManage });
            var assignment = new MembershipRoleAssignment { TenantId = tenantId, MembershipId = membership.Id, RoleId = role.Id, Status = MembershipRoleAssignmentStatuses.Active, EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1), Reason = "Test" };
            assignment.Scopes.Add(new MembershipRoleAssignmentScope { TenantId = tenantId, RoleAssignmentId = assignment.Id, ScopeType = OrganizationScopeTypes.Tenant });
            db.MembershipRoleAssignments.Add(assignment);
            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));

        // 1. Approval fail-closed checks
        var missingResp = await client.GetAsync("/api/v1/governance/approvals/GOV-01/validate?scope=Tenant");
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);

        var badApproveResp = await client.PutAsJsonAsync("/api/v1/governance/approvals", new UpsertGovernanceApprovalInput(
            "GOV-01", "M08", GovernanceScopes.Tenant, null, GovernanceCategories.Terminology,
            "NRCeS Affiliate Licence", null, null, GovernanceApprovalStatuses.Approved, null, null, null, null, "Attempt without evidence"));
        Assert.Equal(HttpStatusCode.Conflict, badApproveResp.StatusCode);

        var now = DateTimeOffset.UtcNow;
        var expiredApproveResp = await client.PutAsJsonAsync("/api/v1/governance/approvals", new UpsertGovernanceApprovalInput(
            "GOV-01", "M08", GovernanceScopes.Tenant, null, GovernanceCategories.Terminology,
            "NRCeS Affiliate Licence", "lic-officer", "Medical Board", GovernanceApprovalStatuses.Approved,
            "doc://licence-v1", now.AddDays(-10), now.AddDays(-1), now.AddDays(30), "Expired test"));
        Assert.Equal(HttpStatusCode.OK, expiredApproveResp.StatusCode);

        var expiredValidate = await client.GetAsync("/api/v1/governance/approvals/GOV-01/validate?scope=Tenant");
        Assert.Equal(HttpStatusCode.Conflict, expiredValidate.StatusCode);

        var validApproveResp = await client.PutAsJsonAsync("/api/v1/governance/approvals", new UpsertGovernanceApprovalInput(
            "GOV-01", "M08", GovernanceScopes.Tenant, null, GovernanceCategories.Terminology,
            "NRCeS Affiliate Licence", "lic-officer", "Medical Board", GovernanceApprovalStatuses.Approved,
            "doc://licence-v2", now.AddDays(-1), now.AddDays(90), now.AddDays(30), "Valid evidence"));
        Assert.Equal(HttpStatusCode.OK, validApproveResp.StatusCode);

        var validValidate = await client.GetAsync("/api/v1/governance/approvals/GOV-01/validate?scope=Tenant");
        Assert.Equal(HttpStatusCode.OK, validValidate.StatusCode);

        var audits = await client.GetFromJsonAsync<List<GovernanceApprovalAuditDto>>("/api/v1/governance/approvals/GOV-01/audits");
        Assert.NotNull(audits);
        Assert.True(audits.Count >= 2);

        // 2. Terminology licensing gate
        var blockedImport = await client.PutAsJsonAsync("/api/v1/governance/terminology-licenses", new UpsertTerminologyLicenseInput(
            "SNOMED-CT-IN-NRCES", "2026-09", "NRCeS India", GovernanceApprovalStatuses.AwaitingEvidence,
            null, RequestContentImport: true, ExpiresAtUtc: null));
        Assert.Equal(HttpStatusCode.Conflict, blockedImport.StatusCode);

        // 3. IPD Policy defaults & cross-hospital guard
        var defaultIpd = await client.GetFromJsonAsync<HospitalIpdPolicyDto>($"/api/v1/hospitals/{hospitalId}/governance/ipd-policy");
        Assert.NotNull(defaultIpd);
        Assert.False(defaultIpd.AllowCrossHospitalTransfer);
        Assert.False(defaultIpd.PolicyApproved);

        var unapprovedCrossHosp = await client.PutAsJsonAsync($"/api/v1/hospitals/{hospitalId}/governance/ipd-policy",
            new UpsertHospitalIpdPolicyInput(true, true, AllowCrossHospitalTransfer: true, PolicyApproved: false, "1.0"));
        Assert.Equal(HttpStatusCode.Conflict, unapprovedCrossHosp.StatusCode);

        // 4. Clinician 7-state lifecycle constants
        Assert.Equal("NotSubmitted", CredentialEvidenceStatuses.NotSubmitted);
        Assert.Equal("PendingReview", CredentialEvidenceStatuses.PendingReview);
        Assert.Equal("Suspended", CredentialEvidenceStatuses.Suspended);

        // 5. Retention rule, dry-run, and legal hold block
        var ruleResp = await client.PutAsJsonAsync("/api/v1/governance/retention-rules", new UpsertRetentionPolicyRuleInput(
            "ClinicalRecord", "Draft Policy Pending Legal Sign-Off", 3650, "EncounterClosed", "ProductOwner", "1.0-draft", now, now.AddMonths(6), IsApproved: false));
        Assert.Equal(HttpStatusCode.OK, ruleResp.StatusCode);

        var dryRun = await client.GetFromJsonAsync<List<RetentionDryRunItemDto>>($"/api/v1/hospitals/{hospitalId}/governance/retention/dry-run");
        Assert.NotNull(dryRun);
        Assert.Single(dryRun);
        Assert.Equal(1, dryRun[0].HeldByLegalHoldCount);

        Guid heldPatientId;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            heldPatientId = db.MedicoLegalRecords.Select(x => x.PatientId).First();
        }

        var blockedDisposal = await client.PostAsJsonAsync($"/api/v1/hospitals/{hospitalId}/governance/retention/disposals",
            new CreateRetentionDisposalInput("ClinicalRecord", heldPatientId, "Routine test"));
        Assert.Equal(HttpStatusCode.Conflict, blockedDisposal.StatusCode);

        // 6. Tax profile & professional non-statutory Invoice classification (no DEMO watermark)
        var defaultTax = await client.GetFromJsonAsync<HospitalTaxProfileDto>($"/api/v1/hospitals/{hospitalId}/governance/tax-profile");
        Assert.NotNull(defaultTax);
        Assert.False(defaultTax.IsActive);
        Assert.Equal(BillingDocumentNotices.OperationalInvoiceClassification, defaultTax.InvoiceWatermark);
        Assert.DoesNotContain("DEMO", BillingDocumentNotices.NonStatutoryInvoice, StringComparison.OrdinalIgnoreCase);

        var blockedStatutory = await client.PutAsJsonAsync($"/api/v1/hospitals/{hospitalId}/governance/tax-profile",
            new UpsertHospitalTaxProfileInput(null, null, "2026-27", "INV", null, null, null, ActivateStatutoryInvoicing: true));
        Assert.Equal(HttpStatusCode.Conflict, blockedStatutory.StatusCode);

        // 7. KMS metadata & two-person recovery enforcement
        var kmsMeta = await client.GetFromJsonAsync<KeyEnvelopeMetadataDto>("/api/v1/governance/kms/metadata");
        Assert.NotNull(kmsMeta);
        Assert.True(kmsMeta.IsLocalDevelopmentOnly);

        var selfRecovery = await client.PostAsJsonAsync("/api/v1/governance/kms/events",
            new RecordKeyCustodyEventInput("Recovery", "local-dev-kek-v1", "v1", subject, "Self-approval attempt"));
        Assert.Equal(HttpStatusCode.Conflict, selfRecovery.StatusCode);

        var dualRecovery = await client.PostAsJsonAsync("/api/v1/governance/kms/events",
            new RecordKeyCustodyEventInput("Recovery", "local-dev-kek-v1", "v1", "second-custodian", "Dual-custody drill"));
        Assert.Equal(HttpStatusCode.Created, dualRecovery.StatusCode);
    }
}
