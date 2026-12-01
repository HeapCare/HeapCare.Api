using HeapCare.Application.Clinical;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Clinical;

/// <summary>
/// Resolves the authenticated OIDC identity to one active clinician and verifies
/// current credential and hospital/department-scoped clinical capability before
/// allowing a clinical action. This policy is deliberately shared by clinical
/// modules so a generic tenant role can never substitute for clinician verification.
/// </summary>
public sealed class ClinicalPrivilegeAuthorizationService(HeapCareDbContext db)
    : IClinicalPrivilegeAuthorizationService
{
    public async Task<bool> HasEffectivePrivilegeAsync(
        string issuer,
        string subject,
        Guid hospitalId,
        Guid departmentId,
        string capabilityCode,
        CancellationToken cancellationToken)
    {
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty ||
            string.IsNullOrWhiteSpace(issuer) || issuer.Trim().Length > 255 ||
            string.IsNullOrWhiteSpace(subject) || subject.Trim().Length > 255 ||
            hospitalId == Guid.Empty || departmentId == Guid.Empty ||
            string.IsNullOrWhiteSpace(capabilityCode) || capabilityCode.Trim().Length > 100)
            return false;

        var normalizedIssuer = issuer.Trim();
        var normalizedSubject = subject.Trim();
        var normalizedCapability = capabilityCode.Trim();

        // The OIDC issuer + subject is the identity key. Email, staff code and
        // ProviderDesignation are deliberately not used for clinician matching.
        var userIdentityId = await db.UserIdentities.AsNoTracking()
            .Where(identity =>
                identity.Issuer == normalizedIssuer &&
                identity.Subject == normalizedSubject)
            .Select(identity => (Guid?)identity.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!userIdentityId.HasValue)
            return false;

        var hasActiveMembership = await db.TenantMemberships.AsNoTracking().AnyAsync(membership =>
            membership.TenantId == tenantId &&
            membership.UserIdentityId == userIdentityId.Value &&
            membership.Issuer == normalizedIssuer &&
            membership.Subject == normalizedSubject &&
            membership.IsActive,
            cancellationToken);
        if (!hasActiveMembership)
            return false;

        var linkedStaffProfileIds = await db.StaffIdentityLinks.AsNoTracking()
            .Where(link =>
                link.TenantId == tenantId &&
                link.UserIdentityId == userIdentityId.Value &&
                link.Status == StaffIdentityLinkStatuses.Active &&
                link.ApprovedAtUtc != null &&
                link.ApprovedByIssuer != null &&
                link.ApprovedBySubject != null &&
                link.RevokedAtUtc == null)
            .Select(link => link.StaffProfileId)
            .Take(2)
            .ToArrayAsync(cancellationToken);

        // Fail closed for missing or ambiguous active clinician links.
        if (linkedStaffProfileIds.Length != 1)
            return false;

        var staffProfileId = linkedStaffProfileIds[0];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var activeStaffAssignment = await db.StaffAssignments.AsNoTracking().AnyAsync(assignment =>
            assignment.TenantId == tenantId &&
            assignment.StaffProfileId == staffProfileId &&
            assignment.HospitalId == hospitalId &&
            assignment.IsActive &&
            assignment.EffectiveFrom <= today &&
            (!assignment.EffectiveTo.HasValue || assignment.EffectiveTo >= today) &&
            (!assignment.DepartmentId.HasValue || assignment.DepartmentId == departmentId),
            cancellationToken);
        if (!activeStaffAssignment)
            return false;

        var activeStaffProfile = await db.StaffProfiles.AsNoTracking().AnyAsync(staff =>
            staff.TenantId == tenantId &&
            staff.Id == staffProfileId &&
            staff.IsActive,
            cancellationToken);
        if (!activeStaffProfile)
            return false;

        var verifiedCredential = await db.ProfessionalCredentialEvidence.AsNoTracking().AnyAsync(evidence =>
            evidence.TenantId == tenantId &&
            evidence.StaffProfileId == staffProfileId &&
            evidence.Status == CredentialEvidenceStatuses.Verified &&
            evidence.VerifiedAtUtc != null &&
            evidence.VerifiedByIssuer != null &&
            evidence.VerifiedBySubject != null &&
            (!evidence.ValidFrom.HasValue || evidence.ValidFrom <= today) &&
            (!evidence.ValidUntil.HasValue || evidence.ValidUntil >= today),
            cancellationToken);
        if (!verifiedCredential)
            return false;

        return await db.ClinicalPrivileges.AsNoTracking().AnyAsync(privilege =>
            privilege.TenantId == tenantId &&
            privilege.StaffProfileId == staffProfileId &&
            privilege.HospitalId == hospitalId &&
            (!privilege.DepartmentId.HasValue || privilege.DepartmentId == departmentId) &&
            privilege.CapabilityCode == normalizedCapability &&
            privilege.Status == ClinicalPrivilegeStatuses.Active &&
            privilege.ApprovedAtUtc != null &&
            privilege.ApprovedByIssuer != null &&
            privilege.ApprovedBySubject != null &&
            privilege.RevokedAtUtc == null &&
            privilege.EffectiveFrom <= today &&
            (!privilege.EffectiveUntil.HasValue || privilege.EffectiveUntil >= today),
            cancellationToken);
    }
}
