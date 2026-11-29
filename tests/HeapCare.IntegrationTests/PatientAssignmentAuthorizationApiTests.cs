using System.Net;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class PatientAssignmentAuthorizationApiTests
{
    private readonly FacilityApiFactory _factory;

    public PatientAssignmentAuthorizationApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task PatientAndIdentifierOperations_CannotBorrowHospitalScopeFromAnotherAssignment()
    {
        var (tenantId, hospitalA, hospitalB) = await SeedTwoHospitalAssignmentMembershipAsync();
        using var client = CreateClient(tenantId);

        // The single legacy membership is deliberately broad across both Hospitals.
        // The new assignments split the permissions and scopes: HospitalAdmin at A,
        // FacilityViewer at B. A permission from A must not borrow B's scope.
        var registrationResponse = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patients",
            new PatientRegistrationInput("Asha", "R.", "Patil", new DateOnly(1990, 4, 12)));
        Assert.Equal(HttpStatusCode.Created, registrationResponse.StatusCode);
        var patient = await registrationResponse.Content.ReadFromJsonAsync<PatientDto>();
        Assert.NotNull(patient);

        var registrationAtB = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/patients",
            new PatientRegistrationInput("Borrowed", null, "Scope", new DateOnly(1988, 3, 2)));
        Assert.Equal(HttpStatusCode.NotFound, registrationAtB.StatusCode);

        var searchAtA = await client.GetAsync($"/api/v1/hospitals/{hospitalA:D}/patients?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, searchAtA.StatusCode);
        var searchAtB = await client.GetAsync($"/api/v1/hospitals/{hospitalB:D}/patients?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.NotFound, searchAtB.StatusCode);

        var detailAtA = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patients/{patient!.Id:D}");
        Assert.Equal(HttpStatusCode.OK, detailAtA.StatusCode);

        var duplicateRequest = new PatientDuplicateCheckRequest(
            "Asha", "R.", "Patil", new DateOnly(1990, 4, 12));
        var duplicateAtA = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patients/duplicate-candidates",
            duplicateRequest);
        Assert.Equal(HttpStatusCode.OK, duplicateAtA.StatusCode);
        var duplicateAtB = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/patients/duplicate-candidates",
            duplicateRequest);
        Assert.Equal(HttpStatusCode.NotFound, duplicateAtB.StatusCode);

        var policyInput = new PatientIdentifierPolicyInput("HOSP-A", 4);
        var createPolicyAtA = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patient-identifier-policy",
            policyInput);
        Assert.Equal(HttpStatusCode.Created, createPolicyAtA.StatusCode);
        var createPolicyAtB = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/patient-identifier-policy",
            new PatientIdentifierPolicyInput("HOSP-B", 4));
        Assert.Equal(HttpStatusCode.NotFound, createPolicyAtB.StatusCode);

        var getPolicyAtA = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patient-identifier-policy");
        Assert.Equal(HttpStatusCode.OK, getPolicyAtA.StatusCode);
        var getPolicyAtB = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalB:D}/patient-identifier-policy");
        Assert.Equal(HttpStatusCode.NotFound, getPolicyAtB.StatusCode);

        var assignMrnAtA = await client.PostAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patients/{patient.Id:D}/identifiers/mrn",
            content: null);
        Assert.Equal(HttpStatusCode.OK, assignMrnAtA.StatusCode);
        var identifier = await assignMrnAtA.Content.ReadFromJsonAsync<PatientIdentifierDto>();
        Assert.NotNull(identifier);

        var assignMrnAtB = await client.PostAsync(
            $"/api/v1/hospitals/{hospitalB:D}/patients/{patient.Id:D}/identifiers/mrn",
            content: null);
        Assert.Equal(HttpStatusCode.NotFound, assignMrnAtB.StatusCode);

        var identifiersAtA = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patients/{patient.Id:D}/identifiers");
        Assert.Equal(HttpStatusCode.OK, identifiersAtA.StatusCode);
        var identifiersAtB = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalB:D}/patients/{patient.Id:D}/identifiers");
        Assert.Equal(HttpStatusCode.NotFound, identifiersAtB.StatusCode);

        var lookupAtA = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/patients/by-mrn/{Uri.EscapeDataString(identifier!.Value)}");
        Assert.Equal(HttpStatusCode.OK, lookupAtA.StatusCode);
        var lookupAtB = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalB:D}/patients/by-mrn/{Uri.EscapeDataString(identifier.Value)}");
        Assert.Equal(HttpStatusCode.NotFound, lookupAtB.StatusCode);
    }

    private async Task<(Guid TenantId, Guid HospitalA, Guid HospitalB)> SeedTwoHospitalAssignmentMembershipAsync()
    {
        var tenantId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Patient assignment test tenant",
                Slug = $"patient-assignment-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            await db.SaveChangesAsync();
        }

        await _factory.SeedSystemRolesAsync(tenantId);

        Guid hospitalA;
        Guid hospitalB;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var first = new Hospital
            {
                Name = "Assignment Hospital A",
                Code = $"A-{Guid.NewGuid():N}"[..10]
            };
            var second = new Hospital
            {
                Name = "Assignment Hospital B",
                Code = $"B-{Guid.NewGuid():N}"[..10]
            };
            db.Hospitals.AddRange(first, second);
            await db.SaveChangesAsync();
            hospitalA = first.Id;
            hospitalB = second.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var identity = await UserIdentityResolver.ResolveAsync(
                db,
                TestJwtTokenFactory.Issuer,
                TestJwtTokenFactory.Subject,
                CancellationToken.None);

            var membership = new TenantMembership
            {
                TenantId = tenantId,
                UserIdentityId = identity.Id,
                Issuer = TestJwtTokenFactory.Issuer,
                Subject = TestJwtTokenFactory.Subject,
                Role = TenantRoles.HospitalAdmin,
                IsActive = true
            };
            membership.Scopes.Add(new TenantMembershipScope
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalA
            });
            membership.Scopes.Add(new TenantMembershipScope
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalB
            });

            var roleIds = await db.TenantRoles
                .Where(role => role.TenantId == tenantId)
                .ToDictionaryAsync(role => role.Code, role => role.Id);

            var hospitalAdmin = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = roleIds[TenantRoles.HospitalAdmin],
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Hospital A patient authorization regression"
            };
            hospitalAdmin.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = hospitalAdmin.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalA
            });

            var facilityViewer = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = roleIds[TenantRoles.FacilityViewer],
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Hospital B patient authorization regression"
            };
            facilityViewer.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = facilityViewer.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalB
            });

            db.TenantMemberships.Add(membership);
            db.MembershipRoleAssignments.AddRange(hospitalAdmin, facilityViewer);
            await db.SaveChangesAsync();
        }

        return (tenantId, hospitalA, hospitalB);
    }

    private HttpClient CreateClient(Guid tenantId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
