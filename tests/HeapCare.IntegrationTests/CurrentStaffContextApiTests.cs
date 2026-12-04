using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Clinical;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class CurrentStaffContextApiTests
{
    private readonly FacilityApiFactory _factory;

    public CurrentStaffContextApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task CurrentStaffContextReturnsOnlyTheAuthenticatedUsersActiveLinkWithoutStaffRead()
    {
        var tenantId = Guid.NewGuid();
        const string currentSubject = "current-staff-context-clinician";
        const string otherSubject = "other-staff-context-clinician";

        // PatientRegistrar has appointment.read but does not have staff.read or
        // clinician.identity.read. The caller still receives only their own profile.
        var hospitalId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();
        var otherDepartmentId = Guid.NewGuid();

        // Membership scope rows reference the hospital and department through
        // tenant-aware foreign keys, so seed the hierarchy before memberships.
        using (var facilityScope = _factory.Services.CreateScope())
        {
            facilityScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var facilityDb = facilityScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            facilityDb.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Current Staff Context Test Tenant",
                Slug = $"csc-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            await facilityDb.SaveChangesAsync();

            facilityDb.Hospitals.Add(new Hospital
            {
                Id = hospitalId,
                Name = "Current Staff Context Test Hospital",
                Code = $"CSC-{Guid.NewGuid():N}"[..12]
            });
            await facilityDb.SaveChangesAsync();

            facilityDb.Departments.AddRange(
                new Department
                {
                    Id = departmentId,
                    HospitalId = hospitalId,
                    Name = "Medicine",
                    Code = $"MED-{Guid.NewGuid():N}"[..10]
                },
                new Department
                {
                    Id = otherDepartmentId,
                    HospitalId = hospitalId,
                    Name = "Cardiology",
                    Code = $"CAR-{Guid.NewGuid():N}"[..10]
                });
            await facilityDb.SaveChangesAsync();
        }

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentId)],
            subject: currentSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentId)],
            subject: otherSubject);

        Guid currentStaffId;
        Guid otherStaffId;

        using (var seedScope = _factory.Services.CreateScope())
        {
            seedScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

            var currentProfile = new StaffProfile
            {
                StaffCode = $"CSC-{Guid.NewGuid():N}"[..18],
                GivenName = "Synthetic",
                FamilyName = "Current User",
                ProviderDesignation = "Consultant",
                IsActive = true
            };
            var otherProfile = new StaffProfile
            {
                StaffCode = $"CSC-{Guid.NewGuid():N}"[..18],
                GivenName = "Synthetic",
                FamilyName = "Other User",
                ProviderDesignation = "Consultant",
                IsActive = true
            };
            db.StaffProfiles.AddRange(currentProfile, otherProfile);
            await db.SaveChangesAsync();

            var effectiveFrom = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30);
            db.StaffAssignments.AddRange(
                new StaffAssignment
                {
                    StaffProfileId = currentProfile.Id,
                    HospitalId = hospitalId,
                    DepartmentId = departmentId,
                    EffectiveFrom = effectiveFrom,
                    IsActive = true
                },
                new StaffAssignment
                {
                    StaffProfileId = otherProfile.Id,
                    HospitalId = hospitalId,
                    DepartmentId = departmentId,
                    EffectiveFrom = effectiveFrom,
                    IsActive = true
                },
                new StaffAssignment
                {
                    StaffProfileId = currentProfile.Id,
                    HospitalId = hospitalId,
                    DepartmentId = otherDepartmentId,
                    EffectiveFrom = effectiveFrom,
                    IsActive = true
                },
                new StaffAssignment
                {
                    StaffProfileId = otherProfile.Id,
                    HospitalId = hospitalId,
                    DepartmentId = otherDepartmentId,
                    EffectiveFrom = effectiveFrom,
                    IsActive = true
                });

            var identities = await db.UserIdentities.AsNoTracking()
                .Where(x => x.Issuer == TestJwtTokenFactory.Issuer &&
                            (x.Subject == currentSubject || x.Subject == otherSubject))
                .ToDictionaryAsync(x => x.Subject, x => x.Id);

            var now = DateTimeOffset.UtcNow;
            db.StaffIdentityLinks.AddRange(
                new StaffIdentityLink
                {
                    StaffProfileId = currentProfile.Id,
                    UserIdentityId = identities[currentSubject],
                    Status = StaffIdentityLinkStatuses.Active,
                    RequestedAtUtc = now,
                    RequestedByIssuer = TestJwtTokenFactory.Issuer,
                    RequestedBySubject = "independent-link-requester",
                    ApprovedAtUtc = now,
                    ApprovedByIssuer = TestJwtTokenFactory.Issuer,
                    ApprovedBySubject = "independent-link-reviewer",
                    ReasonCode = "integration-test-approved"
                },
                new StaffIdentityLink
                {
                    StaffProfileId = otherProfile.Id,
                    UserIdentityId = identities[otherSubject],
                    Status = StaffIdentityLinkStatuses.Active,
                    RequestedAtUtc = now,
                    RequestedByIssuer = TestJwtTokenFactory.Issuer,
                    RequestedBySubject = "independent-link-requester",
                    ApprovedAtUtc = now,
                    ApprovedByIssuer = TestJwtTokenFactory.Issuer,
                    ApprovedBySubject = "independent-link-reviewer",
                    ReasonCode = "integration-test-approved"
                });

            await db.SaveChangesAsync();
            currentStaffId = currentProfile.Id;
            otherStaffId = otherProfile.Id;
        }

        using var currentClient = CreateClient(tenantId, currentSubject);
        using var otherClient = CreateClient(tenantId, otherSubject);

        var currentResponse = await currentClient.GetAsync("/api/v1/me/staff-context");
        Assert.Equal(HttpStatusCode.OK, currentResponse.StatusCode);
        var currentContext = await currentResponse.Content.ReadFromJsonAsync<CurrentStaffContextDto>();
        Assert.NotNull(currentContext);
        Assert.Equal(currentStaffId, currentContext!.StaffProfileId);
        var currentAssignment = Assert.Single(currentContext.Assignments);
        Assert.Equal(hospitalId, currentAssignment.HospitalId);
        Assert.Equal(departmentId, currentAssignment.DepartmentId);

        var payload = await currentResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("staffCode", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("givenName", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userIdentityId", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(currentSubject, payload, StringComparison.Ordinal);

        // A second authenticated user receives their own link, never the first
        // user's staff profile. No client-supplied staff ID is accepted.
        var otherResponse = await otherClient.GetAsync("/api/v1/me/staff-context");
        Assert.Equal(HttpStatusCode.OK, otherResponse.StatusCode);
        var otherContext = await otherResponse.Content.ReadFromJsonAsync<CurrentStaffContextDto>();
        Assert.NotNull(otherContext);
        Assert.Equal(otherStaffId, otherContext!.StaffProfileId);
        Assert.NotEqual(currentStaffId, otherContext.StaffProfileId);
    }

    [Fact]
    public async Task CurrentStaffContextDoesNotResolveRevokedLinksOrInactiveProfiles()
    {
        var tenantId = Guid.NewGuid();
        const string revokedSubject = "revoked-staff-context-clinician";
        const string inactiveSubject = "inactive-staff-context-clinician";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser, subject: revokedSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser, subject: inactiveSubject);

        using (var seedScope = _factory.Services.CreateScope())
        {
            seedScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

            var hospital = new Hospital
            {
                Name = "Staff Context Lifecycle Test Hospital",
                Code = $"SCL-{Guid.NewGuid():N}"[..12]
            };
            db.Hospitals.Add(hospital);
            await db.SaveChangesAsync();

            var revokedProfile = new StaffProfile
            {
                StaffCode = $"SCL-{Guid.NewGuid():N}"[..18],
                GivenName = "Synthetic",
                FamilyName = "Revoked",
                IsActive = true
            };
            var inactiveProfile = new StaffProfile
            {
                StaffCode = $"SCL-{Guid.NewGuid():N}"[..18],
                GivenName = "Synthetic",
                FamilyName = "Inactive",
                IsActive = false
            };
            db.StaffProfiles.AddRange(revokedProfile, inactiveProfile);

            var identities = await db.UserIdentities.AsNoTracking()
                .Where(x => x.Issuer == TestJwtTokenFactory.Issuer &&
                            (x.Subject == revokedSubject || x.Subject == inactiveSubject))
                .ToDictionaryAsync(x => x.Subject, x => x.Id);
            var now = DateTimeOffset.UtcNow;

            db.StaffIdentityLinks.AddRange(
                new StaffIdentityLink
                {
                    StaffProfileId = revokedProfile.Id,
                    UserIdentityId = identities[revokedSubject],
                    Status = StaffIdentityLinkStatuses.Revoked,
                    RequestedAtUtc = now,
                    RequestedByIssuer = TestJwtTokenFactory.Issuer,
                    RequestedBySubject = "independent-link-requester",
                    ApprovedAtUtc = now,
                    ApprovedByIssuer = TestJwtTokenFactory.Issuer,
                    ApprovedBySubject = "independent-link-reviewer",
                    RevokedAtUtc = now,
                    RevokedByIssuer = TestJwtTokenFactory.Issuer,
                    RevokedBySubject = "independent-link-reviewer",
                    ReasonCode = "integration-test-revoked"
                },
                new StaffIdentityLink
                {
                    StaffProfileId = inactiveProfile.Id,
                    UserIdentityId = identities[inactiveSubject],
                    Status = StaffIdentityLinkStatuses.Active,
                    RequestedAtUtc = now,
                    RequestedByIssuer = TestJwtTokenFactory.Issuer,
                    RequestedBySubject = "independent-link-requester",
                    ApprovedAtUtc = now,
                    ApprovedByIssuer = TestJwtTokenFactory.Issuer,
                    ApprovedBySubject = "independent-link-reviewer",
                    ReasonCode = "integration-test-approved"
                });

            await db.SaveChangesAsync();
        }

        using var revokedClient = CreateClient(tenantId, revokedSubject);
        using var inactiveClient = CreateClient(tenantId, inactiveSubject);

        var revokedResponse = await revokedClient.GetAsync("/api/v1/me/staff-context");
        var inactiveResponse = await inactiveClient.GetAsync("/api/v1/me/staff-context");

        Assert.Equal(HttpStatusCode.NotFound, revokedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inactiveResponse.StatusCode);
    }

    [Fact]
    public async Task CurrentStaffContextReturnsNoAssignmentsWithoutAppointmentRead()
    {
        var tenantId = Guid.NewGuid();
        const string subject = "staff-context-without-appointment-read";

        Guid hospitalId;
        Guid departmentId;
        Guid staffProfileId;

        using (var seedScope = _factory.Services.CreateScope())
        {
            seedScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Staff Context Without Appointment Read Tenant",
                Slug = $"sca-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            await db.SaveChangesAsync();

            var hospital = new Hospital
            {
                Name = "Staff Context Without Appointment Read Hospital",
                Code = $"SCA-{Guid.NewGuid():N}"[..12]
            };
            db.Hospitals.Add(hospital);
            await db.SaveChangesAsync();

            var department = new Department
            {
                HospitalId = hospital.Id,
                Name = "Medicine",
                Code = $"MED-{Guid.NewGuid():N}"[..10]
            };
            db.Departments.Add(department);
            await db.SaveChangesAsync();

            hospitalId = hospital.Id;
            departmentId = department.Id;
        }

        // ClinicalUser has no appointment.read grant. A broad tenant membership
        // must not expose the linked clinician's appointment assignments.
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: subject);

        using (var seedScope = _factory.Services.CreateScope())
        {
            seedScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var profile = new StaffProfile
            {
                StaffCode = $"SCA-{Guid.NewGuid():N}"[..18],
                GivenName = "Synthetic",
                FamilyName = "Unassigned",
                ProviderDesignation = "Consultant",
                IsActive = true
            };
            db.StaffProfiles.Add(profile);
            await db.SaveChangesAsync();

            db.StaffAssignments.Add(new StaffAssignment
            {
                StaffProfileId = profile.Id,
                HospitalId = hospitalId,
                DepartmentId = departmentId,
                EffectiveFrom = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30),
                IsActive = true
            });

            var identityId = await db.UserIdentities.AsNoTracking()
                .Where(x => x.Issuer == TestJwtTokenFactory.Issuer && x.Subject == subject)
                .Select(x => x.Id)
                .SingleAsync();
            var now = DateTimeOffset.UtcNow;
            db.StaffIdentityLinks.Add(new StaffIdentityLink
            {
                StaffProfileId = profile.Id,
                UserIdentityId = identityId,
                Status = StaffIdentityLinkStatuses.Active,
                RequestedAtUtc = now,
                RequestedByIssuer = TestJwtTokenFactory.Issuer,
                RequestedBySubject = "independent-link-requester",
                ApprovedAtUtc = now,
                ApprovedByIssuer = TestJwtTokenFactory.Issuer,
                ApprovedBySubject = "independent-link-reviewer",
                ReasonCode = "integration-test-approved-without-appointment-read"
            });
            await db.SaveChangesAsync();
            staffProfileId = profile.Id;
        }

        using var client = CreateClient(tenantId, subject);
        var response = await client.GetAsync("/api/v1/me/staff-context");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var context = await response.Content.ReadFromJsonAsync<CurrentStaffContextDto>();
        Assert.NotNull(context);
        Assert.Equal(staffProfileId, context!.StaffProfileId);
        Assert.Empty(context.Assignments);
    }

    private HttpClient CreateClient(Guid tenantId, string subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(
            TenantContextMiddleware.HeaderName,
            tenantId.ToString("D"));
        return client;
    }
}
