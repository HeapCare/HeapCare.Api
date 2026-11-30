using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Clinical;
using HeapCare.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class ClinicianIdentityAuthorizationApiTests
{
    private readonly FacilityApiFactory _factory;

    public ClinicianIdentityAuthorizationApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task ExistingHospitalAdmin_CannotAccessClinicianIdentityCredentialOrPrivilegeRoutesByDefault()
    {
        var tenantId = Guid.NewGuid();
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)]);

        using var client = CreateClient(tenantId);
        var staffId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var privilegeId = Guid.NewGuid();
        var prefix = $"/api/v1/staff/{staffId:D}/clinical";

        var responses = new[]
        {
            await client.GetAsync($"{prefix}/identity-links"),
            await client.PostAsJsonAsync(
                $"{prefix}/identity-links",
                new ClinicianIdentityLinkCreateInput(Guid.NewGuid(), "test-link")),
            await client.PostAsJsonAsync(
                $"{prefix}/identity-links/{linkId:D}/approve",
                new ClinicianIdentityLinkReview("test-approve")),
            await client.PostAsJsonAsync(
                $"{prefix}/identity-links/{linkId:D}/reject",
                new ClinicianIdentityLinkReview("test-reject")),
            await client.PostAsJsonAsync(
                $"{prefix}/identity-links/{linkId:D}/revoke",
                new ClinicianIdentityLinkReview("test-revoke")),
            await client.GetAsync($"{prefix}/credentials"),
            await client.PostAsJsonAsync(
                $"{prefix}/credentials",
                new CredentialEvidenceCreateInput(
                    "opaque_evidence_reference_0001",
                    "ProfessionalRegistration",
                    "ApprovedAuthority",
                    new DateOnly(2026, 1, 1),
                    new DateOnly(2028, 1, 1))),
            await client.PostAsJsonAsync(
                $"{prefix}/credentials/{evidenceId:D}/review",
                new CredentialEvidenceReviewInput(true, "test-credential")),
            await client.PostAsJsonAsync(
                $"{prefix}/credentials/{evidenceId:D}/revoke",
                new CredentialEvidenceRevokeInput("test-credential-revocation")),
            await client.GetAsync($"{prefix}/privileges"),
            await client.PostAsJsonAsync(
                $"{prefix}/privileges",
                new ClinicalPrivilegeCreateInput(
                    Guid.NewGuid(),
                    null,
                    "opd.encounter.review",
                    new DateOnly(2026, 1, 1),
                    new DateOnly(2027, 1, 1),
                    "test-privilege")),
            await client.PostAsJsonAsync(
                $"{prefix}/privileges/{privilegeId:D}/review",
                new ClinicalPrivilegeReviewInput("Active", "test-privilege-review"))
        };

        Assert.All(responses, response =>
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));

        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCare.Infrastructure.Persistence.HeapCareDbContext>();
        Assert.Empty(db.StaffIdentityLinks);
        Assert.Empty(db.ProfessionalCredentialEvidence);
        Assert.Empty(db.ClinicalPrivileges);

        var deniedAudits = db.AuditEvents
            .Where(item => item.TenantId == tenantId &&
                           item.ActorSubject == TestJwtTokenFactory.Subject &&
                           item.Outcome == "Denied")
            .ToList();
        Assert.Equal(responses.Length, deniedAudits.Count);
        Assert.All(deniedAudits, audit =>
        {
            Assert.Equal((int)HttpStatusCode.Forbidden, audit.StatusCode);
            Assert.Equal(TestJwtTokenFactory.Issuer, audit.ActorIssuer);
        });
    }

    private HttpClient CreateClient(Guid tenantId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(
            TenantContextMiddleware.HeaderName,
            tenantId.ToString("D"));
        return client;
    }
}
