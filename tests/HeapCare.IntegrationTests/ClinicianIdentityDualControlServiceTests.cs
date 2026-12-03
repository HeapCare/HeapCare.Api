using System.Net;
using System.Security.Claims;
using HeapCare.Api.Security;
using HeapCare.Application.Clinical;
using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class ClinicianIdentityDualControlServiceTests
{
    private readonly FacilityApiFactory _factory;

    public ClinicianIdentityDualControlServiceTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task CredentialVerificationAndPrivilegeActivation_RequireIndependentReviewer()
    {
        var tenantId = Guid.NewGuid();
        const string clinicianSubject = "dual-control-clinician";
        const string requesterSubject = "dual-control-requester";
        const string reviewerSubject = "dual-control-reviewer";

        // A target identity needs an active membership in this tenant before it
        // can be linked to the tenant-owned staff profile.
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            subject: clinicianSubject);

        Guid hospitalId;
        Guid departmentId;
        Guid staffId;
        Guid userIdentityId;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        using (var seedScope = _factory.Services.CreateScope())
        {
            seedScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

            var hospital = new Hospital
            {
                Name = "Dual Control Test Hospital",
                Code = $"DCT-{Guid.NewGuid():N}"[..12]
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

            var staff = new StaffProfile
            {
                StaffCode = $"STAFF-{Guid.NewGuid():N}"[..18],
                GivenName = "Asha",
                FamilyName = "Patil",
                ProviderDesignation = "Consultant"
            };
            db.StaffProfiles.Add(staff);
            await db.SaveChangesAsync();

            db.StaffAssignments.Add(new StaffAssignment
            {
                StaffProfileId = staff.Id,
                HospitalId = hospital.Id,
                DepartmentId = department.Id,
                EffectiveFrom = today,
                IsActive = true
            });
            await db.SaveChangesAsync();

            hospitalId = hospital.Id;
            departmentId = department.Id;
            staffId = staff.Id;
            userIdentityId = await db.UserIdentities
                .Where(value => value.Issuer == TestJwtTokenFactory.Issuer &&
                                value.Subject == clinicianSubject)
                .Select(value => value.Id)
                .SingleAsync();
        }

        Guid linkId;
        using (var requesterScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = requesterScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var requested = await service.RequestLinkAsync(
                new ClinicianIdentityLinkRequest(staffId, userIdentityId, "identity-link"),
                CancellationToken.None);

            Assert.True(requested.IsSuccess, requested.Error);
            linkId = requested.Value!.Id;
        }

        using (var mismatchedLinkParentScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = mismatchedLinkParentScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var mismatchedParent = await service.ApproveLinkAsync(
                Guid.NewGuid(),
                linkId,
                new ClinicianIdentityLinkReview("wrong-parent"),
                CancellationToken.None);
            Assert.False(mismatchedParent.IsSuccess);
            Assert.Equal(404, mismatchedParent.StatusCode);
        }

        using (var selfApprovalScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = selfApprovalScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var selfApproval = await service.ApproveLinkAsync(
                staffId,
                linkId,
                new ClinicianIdentityLinkReview("self-approval"),
                CancellationToken.None);

            Assert.False(selfApproval.IsSuccess);
            Assert.Equal((int)HttpStatusCode.Forbidden, selfApproval.StatusCode);
        }

        using (var reviewerScope = CreateAuthorizedActorScope(tenantId, reviewerSubject))
        {
            var service = reviewerScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var approval = await service.ApproveLinkAsync(
                staffId,
                linkId,
                new ClinicianIdentityLinkReview("independent-approval"),
                CancellationToken.None);

            Assert.True(approval.IsSuccess, approval.Error);
            Assert.Equal(StaffIdentityLinkStatuses.Active, approval.Value!.Status);
        }

        Guid evidenceId;
        using (var requesterScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = requesterScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var registered = await service.RegisterEvidenceAsync(
                new CredentialEvidenceRegisterRequest(
                    staffId,
                    "credential-evidence-00000001",
                    "ProfessionalRegistration",
                    "ApprovedMedicalCouncil",
                    today.AddYears(-1),
                    today.AddYears(1)),
                CancellationToken.None);

            Assert.True(registered.IsSuccess, registered.Error);
            evidenceId = registered.Value!.Id;
        }

        using (var mismatchedEvidenceParentScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = mismatchedEvidenceParentScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var mismatchedParent = await service.ReviewEvidenceAsync(
                Guid.NewGuid(),
                evidenceId,
                true,
                new CredentialEvidenceReviewRequest("wrong-parent"),
                CancellationToken.None);
            Assert.False(mismatchedParent.IsSuccess);
            Assert.Equal(404, mismatchedParent.StatusCode);
        }

        using (var selfReviewScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = selfReviewScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var selfReview = await service.ReviewEvidenceAsync(
                staffId,
                evidenceId,
                true,
                new CredentialEvidenceReviewRequest("self-verification"),
                CancellationToken.None);

            Assert.False(selfReview.IsSuccess);
            Assert.Equal((int)HttpStatusCode.Forbidden, selfReview.StatusCode);
        }

        using (var reviewerScope = CreateAuthorizedActorScope(tenantId, reviewerSubject))
        {
            var service = reviewerScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var verification = await service.ReviewEvidenceAsync(
                staffId,
                evidenceId,
                true,
                new CredentialEvidenceReviewRequest("independent-verification"),
                CancellationToken.None);

            Assert.True(verification.IsSuccess, verification.Error);
            Assert.Equal(CredentialEvidenceStatuses.Verified, verification.Value!.Status);
        }

        using (var selfRevokeScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = selfRevokeScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var selfRevoke = await service.RevokeEvidenceAsync(
                staffId,
                evidenceId,
                new CredentialEvidenceReviewRequest("self-revocation"),
                CancellationToken.None);

            Assert.False(selfRevoke.IsSuccess);
            Assert.Equal((int)HttpStatusCode.Forbidden, selfRevoke.StatusCode);
        }

        using (var mismatchedEvidenceRevokeScope = CreateAuthorizedActorScope(tenantId, reviewerSubject))
        {
            var service = mismatchedEvidenceRevokeScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var mismatchedParent = await service.RevokeEvidenceAsync(
                Guid.NewGuid(),
                evidenceId,
                new CredentialEvidenceReviewRequest("wrong-parent"),
                CancellationToken.None);

            Assert.False(mismatchedParent.IsSuccess);
            Assert.Equal(404, mismatchedParent.StatusCode);
        }

        Guid privilegeId;
        using (var requesterScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = requesterScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var requested = await service.RequestPrivilegeAsync(
                new ClinicalPrivilegeRequest(
                    staffId,
                    hospitalId,
                    departmentId,
                    "opd.encounter.sign",
                    today,
                    today.AddYears(1),
                    "privilege-request"),
                CancellationToken.None);

            Assert.True(requested.IsSuccess, requested.Error);
            Assert.Equal(ClinicalPrivilegeStatuses.Pending, requested.Value!.Status);
            privilegeId = requested.Value.Id;
        }

        using (var mismatchedPrivilegeParentScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = mismatchedPrivilegeParentScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var mismatchedParent = await service.ReviewPrivilegeAsync(
                Guid.NewGuid(),
                privilegeId,
                ClinicalPrivilegeStatuses.Active,
                new ClinicalPrivilegeReviewRequest("wrong-parent"),
                CancellationToken.None);
            Assert.False(mismatchedParent.IsSuccess);
            Assert.Equal(404, mismatchedParent.StatusCode);
        }

        using (var selfApprovalScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = selfApprovalScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var selfApproval = await service.ReviewPrivilegeAsync(
                staffId,
                privilegeId,
                ClinicalPrivilegeStatuses.Active,
                new ClinicalPrivilegeReviewRequest("self-activation"),
                CancellationToken.None);

            Assert.False(selfApproval.IsSuccess);
            Assert.Equal((int)HttpStatusCode.Forbidden, selfApproval.StatusCode);
        }

        using (var reviewerScope = CreateAuthorizedActorScope(tenantId, reviewerSubject))
        {
            var service = reviewerScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var activation = await service.ReviewPrivilegeAsync(
                staffId,
                privilegeId,
                ClinicalPrivilegeStatuses.Active,
                new ClinicalPrivilegeReviewRequest("independent-activation"),
                CancellationToken.None);

            Assert.True(activation.IsSuccess, activation.Error);
            Assert.Equal(ClinicalPrivilegeStatuses.Active, activation.Value!.Status);
        }

        // An approved privilege is effective only while all linked identity,
        // credential, staff assignment and scope prerequisites remain current.
        using (var authorizationScope = _factory.Services.CreateScope())
        {
            authorizationScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var authorization = authorizationScope.ServiceProvider
                .GetRequiredService<IClinicalPrivilegeAuthorizationService>();
            var effectiveBeforeCredentialRevocation = await authorization.HasEffectivePrivilegeAsync(
                TestJwtTokenFactory.Issuer,
                clinicianSubject,
                hospitalId,
                departmentId,
                ClinicianCapabilityCodes.OpdEncounterSign,
                CancellationToken.None);

            Assert.True(effectiveBeforeCredentialRevocation);
        }

        Guid secondPrivilegeId;
        using (var requesterScope = CreateAuthorizedActorScope(tenantId, requesterSubject))
        {
            var service = requesterScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var requested = await service.RequestPrivilegeAsync(
                new ClinicalPrivilegeRequest(
                    staffId,
                    hospitalId,
                    departmentId,
                    "opd.encounter.amend",
                    today,
                    today.AddYears(1),
                    "privilege-after-revocation"),
                CancellationToken.None);

            Assert.True(requested.IsSuccess, requested.Error);
            secondPrivilegeId = requested.Value!.Id;
        }

        using (var reviewerScope = CreateAuthorizedActorScope(tenantId, reviewerSubject))
        {
            var service = reviewerScope.ServiceProvider.GetRequiredService<IClinicianIdentityService>();
            var revoked = await service.RevokeEvidenceAsync(
                staffId,
                evidenceId,
                new CredentialEvidenceReviewRequest("registration-suspended-by-authority"),
                CancellationToken.None);

            Assert.True(revoked.IsSuccess, revoked.Error);
            Assert.Equal(CredentialEvidenceStatuses.Revoked, revoked.Value!.Status);
            Assert.Null(revoked.Value.VerifiedAtUtc);

            var activationAfterRevocation = await service.ReviewPrivilegeAsync(
                staffId,
                secondPrivilegeId,
                ClinicalPrivilegeStatuses.Active,
                new ClinicalPrivilegeReviewRequest("must-fail-after-credential-revocation"),
                CancellationToken.None);

            Assert.False(activationAfterRevocation.IsSuccess);
            Assert.Equal(409, activationAfterRevocation.StatusCode);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            verifyScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = verifyScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

            var evidence = await db.ProfessionalCredentialEvidence
                .AsNoTracking()
                .SingleAsync(value => value.Id == evidenceId);
            Assert.Equal(requesterSubject, evidence.RegisteredBySubject);
            Assert.Equal(reviewerSubject, evidence.ReviewedBySubject);
            Assert.Equal(CredentialEvidenceStatuses.Revoked, evidence.Status);
            Assert.Equal(reviewerSubject, evidence.ReviewedBySubject);
            Assert.Null(evidence.VerifiedBySubject);
            Assert.Null(evidence.VerifiedAtUtc);
            Assert.Equal("registration-suspended-by-authority", evidence.ReviewReasonCode);

            var privilege = await db.ClinicalPrivileges
                .AsNoTracking()
                .SingleAsync(value => value.Id == privilegeId);
            Assert.Equal(requesterSubject, privilege.GrantedBySubject);
            Assert.Equal(reviewerSubject, privilege.ApprovedBySubject);
            Assert.NotNull(privilege.ApprovedAtUtc);
            // The privilege record remains Active for audit/history, but new
            // clinical actions must fail immediately after credential revocation.
            Assert.Equal(ClinicalPrivilegeStatuses.Active, privilege.Status);

            var authorization = verifyScope.ServiceProvider
                .GetRequiredService<IClinicalPrivilegeAuthorizationService>();
            var effectiveAfterCredentialRevocation = await authorization.HasEffectivePrivilegeAsync(
                TestJwtTokenFactory.Issuer,
                clinicianSubject,
                hospitalId,
                departmentId,
                ClinicianCapabilityCodes.OpdEncounterSign,
                CancellationToken.None);

            Assert.False(effectiveAfterCredentialRevocation);
        }
    }

    private IServiceScope CreateAuthorizedActorScope(Guid tenantId, string subject)
    {
        var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);

        var membershipId = Guid.NewGuid();
        scope.ServiceProvider.GetRequiredService<ITenantRoleAssignmentContext>()
            .SetAssignments(
                tenantId,
                membershipId,
                [
                    new TenantRoleAssignmentAuthorization(
                        tenantId,
                        membershipId,
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        "test-clinical-authority",
                        MembershipRoleAssignmentStatuses.Active,
                        DateTimeOffset.UtcNow.AddMinutes(-1),
                        null,
                        [new OrganizationScope(OrganizationScopeTypes.Tenant)],
                        [StaffPermissions.Read, StaffPermissions.Manage])
                ]);

        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(AuthorizationPolicies.ValidatedIssuerClaim, TestJwtTokenFactory.Issuer),
                    new Claim("sub", subject)
                ],
                authenticationType: "DualControlIntegrationTest"))
        };

        return scope;
    }
}
