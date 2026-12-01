using HeapCare.Application.Clinical;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HeapCare.IntegrationTests;

/// <summary>
/// Seeds synthetic, independently reviewed clinician identity/credential/privilege
/// state for integration tests. This bypasses administrative APIs only at the
/// database fixture boundary; production flows must use reviewed APIs.
/// </summary>
public static class VerifiedClinicianTestData
{
    public static async Task SeedAsync(
        FacilityApiFactory factory,
        Guid tenantId,
        Guid hospitalId,
        Guid departmentId,
        string subject,
        params string[] capabilities)
    {
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(x =>
            x.TenantId == tenantId &&
            x.Subject == subject &&
            x.Issuer == TestJwtTokenFactory.Issuer &&
            x.IsActive);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTimeOffset.UtcNow;
        var issuer = TestJwtTokenFactory.Issuer;
        var suffix = Guid.NewGuid().ToString("N");
        var reviewerSubject = $"medical-director-{suffix}";
        var staff = new StaffProfile
        {
            StaffCode = $"DOC-{suffix[..12]}",
            GivenName = "Synthetic",
            FamilyName = "Doctor",
            ProviderDesignation = "Consultant",
            IsActive = true
        };
        db.StaffProfiles.Add(staff);
        db.StaffAssignments.Add(new StaffAssignment
        {
            StaffProfileId = staff.Id,
            HospitalId = hospitalId,
            DepartmentId = departmentId,
            EffectiveFrom = today.AddDays(-30),
            IsActive = true
        });
        db.StaffIdentityLinks.Add(new StaffIdentityLink
        {
            StaffProfileId = staff.Id,
            UserIdentityId = membership.UserIdentityId,
            Status = StaffIdentityLinkStatuses.Active,
            RequestedAtUtc = now,
            RequestedByIssuer = issuer,
            RequestedBySubject = $"identity-requester-{suffix}",
            ApprovedAtUtc = now,
            ApprovedByIssuer = issuer,
            ApprovedBySubject = reviewerSubject,
            ReasonCode = "integration-test-approved-link"
        });
        db.ProfessionalCredentialEvidence.Add(new ProfessionalCredentialEvidence
        {
            StaffProfileId = staff.Id,
            EvidenceReference = $"test-evidence-{suffix}",
            EvidenceType = "ProfessionalRegistration",
            IssuingAuthority = "ApprovedTestAuthority",
            Status = CredentialEvidenceStatuses.Verified,
            ValidFrom = today.AddDays(-30),
            ValidUntil = today.AddDays(365),
            RegisteredAtUtc = now,
            RegisteredByIssuer = issuer,
            RegisteredBySubject = $"credential-registrar-{suffix}",
            ReviewedAtUtc = now,
            ReviewedByIssuer = issuer,
            ReviewedBySubject = reviewerSubject,
            VerifiedAtUtc = now,
            VerifiedByIssuer = issuer,
            VerifiedBySubject = reviewerSubject,
            ReviewReasonCode = "integration-test-verified"
        });

        string[] approvedCapabilities = capabilities.Length == 0
            ? new[] { ClinicianCapabilityCodes.OpdEncounterSign, ClinicianCapabilityCodes.OpdEncounterAmend }
            : capabilities.Distinct(StringComparer.Ordinal).ToArray();

        foreach (var capability in approvedCapabilities)
        {
            db.ClinicalPrivileges.Add(new ClinicalPrivilege
            {
                StaffProfileId = staff.Id,
                HospitalId = hospitalId,
                DepartmentId = departmentId,
                CapabilityCode = capability,
                Status = ClinicalPrivilegeStatuses.Active,
                EffectiveFrom = today.AddDays(-1),
                EffectiveUntil = today.AddDays(365),
                GrantedByIssuer = issuer,
                GrantedBySubject = $"privilege-requester-{suffix}",
                ApprovedAtUtc = now,
                ApprovedByIssuer = issuer,
                ApprovedBySubject = reviewerSubject,
                ReasonCode = "integration-test-approved-privilege"
            });
        }

        await db.SaveChangesAsync();
    }
}
