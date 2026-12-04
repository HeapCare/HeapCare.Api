using System.Linq.Expressions;
using HeapCare.Application.Appointments;
using HeapCare.Application.Clinical;
using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Clinical;

/// <summary>
/// Implements the metadata foundation only. This service does not create a role,
/// authorize a clinical action, or make a pending privilege usable for signing.
/// </summary>
public sealed class ClinicianIdentityService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments,
    IHttpContextAccessor httpContextAccessor) : IClinicianIdentityService
{
    private string? Issuer =>
        httpContextAccessor.HttpContext?.User.FindFirst("heapcare:validated_issuer")?.Value ??
        httpContextAccessor.HttpContext?.User.FindFirst("iss")?.Value;

    private string? Subject =>
        httpContextAccessor.HttpContext?.User.FindFirst("sub")?.Value;

    /// <summary>
    /// Resolves only the authenticated user's explicitly approved staff link
    /// within the active tenant. This is self-context, not staff-directory access
    /// and does not grant clinical authority.
    /// </summary>
    public async Task<ClinicianIdentityResult<CurrentStaffContextDto>> GetCurrentStaffContextAsync(
        CancellationToken ct)
    {
        if (!HasActor())
            return Fail<CurrentStaffContextDto>("Validated actor identity is required.", 401);

        var identityId = await db.UserIdentities.AsNoTracking()
            .Where(x => x.Issuer == Issuer && x.Subject == Subject)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);
        if (!identityId.HasValue)
            return Fail<CurrentStaffContextDto>("No staff profile is linked to this account.", 404);

        // StaffIdentityLinks are tenant-filtered by HeapCareDbContext. Resolve
        // the active link for this exact OIDC issuer+subject; never match by email,
        // name, designation or a client-supplied staff ID.
        var linkedStaffIds = await db.StaffIdentityLinks.AsNoTracking()
            .Where(x => x.UserIdentityId == identityId.Value &&
                        x.Status == StaffIdentityLinkStatuses.Active)
            .Select(x => x.StaffProfileId)
            .Distinct()
            .Take(2)
            .ToListAsync(ct);

        if (linkedStaffIds.Count == 0)
            return Fail<CurrentStaffContextDto>("No active staff profile link is configured for this account.", 404);
        if (linkedStaffIds.Count > 1)
            return Fail<CurrentStaffContextDto>(
                "More than one active staff profile link is configured. Contact the tenant administrator.", 409);

        var staffProfileId = linkedStaffIds[0];
        var profileIsActive = await db.StaffProfiles.AsNoTracking()
            .AnyAsync(x => x.Id == staffProfileId && x.IsActive, ct);
        if (!profileIsActive)
            return Fail<CurrentStaffContextDto>("The linked staff profile is inactive.", 404);

        // Self-context is not a staff-directory permission. Still, a user with
        // scoped memberships must not learn about their assignments outside the
        // effective organization scopes carried by their current role assignments.
        // Do not require staff.read here: ClinicalUser intentionally lacks it.
        // This context exists to support the provider-filtered appointment
        // worklist. Apply the same permission-specific scopes as appointment
        // listing; do not borrow broader scopes from unrelated role assignments.
        // This remains independent of staff.read and clinician-governance grants.
        var authorizedScopes = roleAssignments
            .GetAuthorizedScopes(AppointmentPermissions.AppointmentRead)
            .Distinct()
            .ToArray();
        var authorizedAssignments = db.StaffAssignments.AsNoTracking().Where(_ => false);
        if (authorizedScopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
        {
            authorizedAssignments = db.StaffAssignments.AsNoTracking();
        }
        else
        {
            foreach (var scope in authorizedScopes)
            {
                if (scope.ScopeType == OrganizationScopeTypes.Hospital &&
                    scope.HospitalId is Guid allowedHospitalId)
                {
                    authorizedAssignments = authorizedAssignments.Union(
                        db.StaffAssignments.AsNoTracking().Where(assignment =>
                            assignment.HospitalId == allowedHospitalId));
                }
                else if (scope.ScopeType == OrganizationScopeTypes.Department &&
                         scope.HospitalId is Guid allowedDepartmentHospitalId &&
                         scope.DepartmentId is Guid allowedDepartmentId)
                {
                    authorizedAssignments = authorizedAssignments.Union(
                        db.StaffAssignments.AsNoTracking().Where(assignment =>
                            assignment.HospitalId == allowedDepartmentHospitalId &&
                            assignment.DepartmentId == allowedDepartmentId));
                }
            }
        }

        var assignments = await authorizedAssignments
            .Where(x => x.StaffProfileId == staffProfileId && x.IsActive)
            .OrderBy(x => x.HospitalId)
            .ThenBy(x => x.DepartmentId)
            .ThenBy(x => x.EffectiveFrom)
            .Select(x => new CurrentStaffAssignmentDto(
                x.HospitalId,
                x.DepartmentId,
                x.EffectiveFrom,
                x.EffectiveTo))
            .ToListAsync(ct);

        return Ok(new CurrentStaffContextDto(staffProfileId, assignments));
    }

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RequestLinkAsync(
        ClinicianIdentityLinkRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<ClinicianIdentityLinkDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode)) return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);

        var staff = await ManageableStaff(input.StaffProfileId).FirstOrDefaultAsync(ct);
        if (staff is null || !staff.IsActive)
            return Fail<ClinicianIdentityLinkDto>("Staff profile not found.", 404);

        var identity = await db.UserIdentities.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == input.UserIdentityId, ct);
        if (identity is null)
            return Fail<ClinicianIdentityLinkDto>("Identity not found.", 404);

        var activeMembership = await db.TenantMemberships.AnyAsync(
            x => x.TenantId == db.CurrentTenantId &&
                 x.UserIdentityId == identity.Id &&
                 x.IsActive, ct);
        if (!activeMembership)
            return Fail<ClinicianIdentityLinkDto>("Identity has no active membership in this tenant.", 409);

        var activeLinkExists = await db.StaffIdentityLinks.AnyAsync(
            x => x.Status == StaffIdentityLinkStatuses.Active &&
                 (x.StaffProfileId == staff.Id || x.UserIdentityId == identity.Id), ct);
        if (activeLinkExists)
            return Fail<ClinicianIdentityLinkDto>(
                "The staff profile or identity already has an active link.", 409);

        if (await db.StaffIdentityLinks.AnyAsync(
                x => x.StaffProfileId == staff.Id &&
                     x.Status == StaffIdentityLinkStatuses.Pending, ct) ||
            await db.StaffIdentityLinks.AnyAsync(
                x => x.UserIdentityId == identity.Id &&
                     x.Status == StaffIdentityLinkStatuses.Pending, ct))
            return Fail<ClinicianIdentityLinkDto>("A link request is already pending for this staff profile or identity.", 409);

        var link = new StaffIdentityLink
        {
            StaffProfileId = staff.Id,
            UserIdentityId = identity.Id,
            Status = StaffIdentityLinkStatuses.Pending,
            RequestedAtUtc = DateTimeOffset.UtcNow,
            RequestedByIssuer = Issuer!,
            RequestedBySubject = Subject!,
            ReasonCode = input.ReasonCode.Trim()
        };
        db.StaffIdentityLinks.Add(link);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return Fail<ClinicianIdentityLinkDto>("An active link already exists for this staff profile or identity.", 409);
        }

        return Ok(ToDto(link));
    }

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> ApproveLinkAsync(
        Guid staffId, Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct)
    {
        var found = await GetManageableLinkAsync(staffId, linkId, ct);
        if (!found.IsSuccess) return Fail<ClinicianIdentityLinkDto>(found.Error!, found.StatusCode);
        var link = found.Value!;
        if (link.Status != StaffIdentityLinkStatuses.Pending)
            return Fail<ClinicianIdentityLinkDto>("Only pending links can be approved.", 409);
        if (!ValidReason(input.ReasonCode))
            return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);
        if (SameActor(link.RequestedByIssuer, link.RequestedBySubject))
            return Fail<ClinicianIdentityLinkDto>("The requester cannot approve their own identity link.", 403);

        var identityStillMember = await db.TenantMemberships.AnyAsync(
            x => x.TenantId == db.CurrentTenantId &&
                 x.UserIdentityId == link.UserIdentityId &&
                 x.IsActive, ct);
        var staffStillActive = await ManageableStaff(link.StaffProfileId)
            .AnyAsync(x => x.IsActive, ct);
        if (!identityStillMember || !staffStillActive)
            return Fail<ClinicianIdentityLinkDto>("The identity membership or staff profile is no longer active.", 409);

        link.Status = StaffIdentityLinkStatuses.Active;
        link.ApprovedAtUtc = DateTimeOffset.UtcNow;
        link.ApprovedByIssuer = Issuer!;
        link.ApprovedBySubject = Subject!;
        link.ReasonCode = input.ReasonCode.Trim();

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return Fail<ClinicianIdentityLinkDto>("The staff profile or identity already has an active link.", 409);
        }

        return Ok(ToDto(link));
    }

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RejectLinkAsync(
        Guid staffId, Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct)
    {
        var found = await GetManageableLinkAsync(staffId, linkId, ct);
        if (!found.IsSuccess) return Fail<ClinicianIdentityLinkDto>(found.Error!, found.StatusCode);
        var link = found.Value!;
        if (link.Status != StaffIdentityLinkStatuses.Pending)
            return Fail<ClinicianIdentityLinkDto>("Only pending links can be rejected.", 409);
        if (!ValidReason(input.ReasonCode))
            return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);

        var entity = await db.StaffIdentityLinks
            .FirstAsync(x => x.Id == link.Id && x.StaffProfileId == staffId, ct);
        entity.Status = StaffIdentityLinkStatuses.Rejected;
        entity.RevokedAtUtc = DateTimeOffset.UtcNow;
        entity.RevokedByIssuer = Issuer!;
        entity.RevokedBySubject = Subject!;
        entity.ReasonCode = input.ReasonCode.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(entity));
    }

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RevokeLinkAsync(
        Guid staffId, Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct)
    {
        var found = await GetManageableLinkAsync(staffId, linkId, ct);
        if (!found.IsSuccess) return Fail<ClinicianIdentityLinkDto>(found.Error!, found.StatusCode);
        var link = found.Value!;
        if (link.Status != StaffIdentityLinkStatuses.Active)
            return Fail<ClinicianIdentityLinkDto>("Only active links can be revoked.", 409);
        if (!ValidReason(input.ReasonCode))
            return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);

        var entity = await db.StaffIdentityLinks
            .FirstAsync(x => x.Id == link.Id, ct);
        entity.Status = StaffIdentityLinkStatuses.Revoked;
        entity.RevokedAtUtc = DateTimeOffset.UtcNow;
        entity.RevokedByIssuer = Issuer!;
        entity.RevokedBySubject = Subject!;
        entity.ReasonCode = input.ReasonCode.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(entity));
    }

    public async Task<ClinicianIdentityResult<CredentialEvidenceDto>> RegisterEvidenceAsync(
        CredentialEvidenceRegisterRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<CredentialEvidenceDto>("Validated actor identity is required.", 401);
        if (!IsOpaqueEvidenceReference(input.EvidenceReference))
            return Fail<CredentialEvidenceDto>("Evidence reference must be an opaque restricted-store identifier containing only letters, digits, hyphens or underscores.", 400);
        if (string.IsNullOrWhiteSpace(input.EvidenceType) || input.EvidenceType.Length > 64 ||
            string.IsNullOrWhiteSpace(input.IssuingAuthority) || input.IssuingAuthority.Length > 160)
            return Fail<CredentialEvidenceDto>("Evidence type and issuing authority are required.", 400);
        if (input.ValidFrom.HasValue && input.ValidUntil.HasValue && input.ValidUntil < input.ValidFrom)
            return Fail<CredentialEvidenceDto>("Credential validity end must not precede its start.", 400);

        var staff = await ManageableStaff(input.StaffProfileId).FirstOrDefaultAsync(ct);
        if (staff is null || !staff.IsActive)
            return Fail<CredentialEvidenceDto>("Staff profile not found.", 404);

        var evidence = new ProfessionalCredentialEvidence
        {
            StaffProfileId = staff.Id,
            EvidenceReference = input.EvidenceReference.Trim(),
            EvidenceType = input.EvidenceType.Trim(),
            IssuingAuthority = input.IssuingAuthority.Trim(),
            Status = CredentialEvidenceStatuses.Pending,
            ValidFrom = input.ValidFrom,
            ValidUntil = input.ValidUntil,
            RegisteredAtUtc = DateTimeOffset.UtcNow,
            RegisteredByIssuer = Issuer!,
            RegisteredBySubject = Subject!
        };
        db.ProfessionalCredentialEvidence.Add(evidence);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return Fail<CredentialEvidenceDto>("This evidence reference is already registered in the tenant.", 409);
        }
        return Ok(ToDto(evidence));
    }

    public async Task<ClinicianIdentityResult<CredentialEvidenceDto>> ReviewEvidenceAsync(
        Guid staffId, Guid evidenceId, bool verified, CredentialEvidenceReviewRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<CredentialEvidenceDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode))
            return Fail<CredentialEvidenceDto>("A reason code is required.", 400);

        var evidence = await db.ProfessionalCredentialEvidence
            .FirstOrDefaultAsync(x => x.Id == evidenceId && x.StaffProfileId == staffId, ct);
        if (evidence is null ||
            !await ManageableStaff(staffId).AnyAsync(ct))
            return Fail<CredentialEvidenceDto>("Credential evidence not found.", 404);
        if (evidence.Status != CredentialEvidenceStatuses.Pending)
            return Fail<CredentialEvidenceDto>("Only pending evidence can be reviewed.", 409);
        if (SameActor(evidence.RegisteredByIssuer, evidence.RegisteredBySubject))
            return Fail<CredentialEvidenceDto>("The evidence registrant cannot review or verify their own evidence.", 403);

        evidence.Status = verified
            ? CredentialEvidenceStatuses.Verified
            : CredentialEvidenceStatuses.Rejected;
        evidence.ReviewedAtUtc = DateTimeOffset.UtcNow;
        evidence.ReviewedByIssuer = Issuer!;
        evidence.ReviewedBySubject = Subject!;
        evidence.VerifiedAtUtc = verified ? evidence.ReviewedAtUtc : null;
        evidence.VerifiedByIssuer = verified ? Issuer : null;
        evidence.VerifiedBySubject = verified ? Subject : null;
        evidence.ReviewReasonCode = input.ReasonCode.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(evidence));
    }

    public async Task<ClinicianIdentityResult<CredentialEvidenceDto>> RevokeEvidenceAsync(
        Guid staffId, Guid evidenceId, CredentialEvidenceReviewRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<CredentialEvidenceDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode))
            return Fail<CredentialEvidenceDto>("A reason code is required.", 400);

        var evidence = await db.ProfessionalCredentialEvidence
            .FirstOrDefaultAsync(x => x.Id == evidenceId && x.StaffProfileId == staffId, ct);
        if (evidence is null ||
            !await ManageableStaff(staffId).AnyAsync(ct))
            return Fail<CredentialEvidenceDto>("Credential evidence not found.", 404);
        if (evidence.Status != CredentialEvidenceStatuses.Verified)
            return Fail<CredentialEvidenceDto>("Only verified credential evidence can be revoked.", 409);
        if (SameActor(evidence.RegisteredByIssuer, evidence.RegisteredBySubject))
            return Fail<CredentialEvidenceDto>("The evidence registrant cannot revoke their own credential evidence.", 403);

        // Revocation is a reviewed terminal state for this evidence record.
        // Clearing the verification attribution ensures the evidence cannot
        // satisfy the verified-and-in-date prerequisite for privilege activation.
        evidence.Status = CredentialEvidenceStatuses.Revoked;
        evidence.ReviewedAtUtc = DateTimeOffset.UtcNow;
        evidence.ReviewedByIssuer = Issuer!;
        evidence.ReviewedBySubject = Subject!;
        evidence.VerifiedAtUtc = null;
        evidence.VerifiedByIssuer = null;
        evidence.VerifiedBySubject = null;
        evidence.ReviewReasonCode = input.ReasonCode.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(evidence));
    }

    public async Task<ClinicianIdentityResult<ClinicalPrivilegeDto>> RequestPrivilegeAsync(
        ClinicalPrivilegeRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<ClinicalPrivilegeDto>("Validated actor identity is required.", 401);
        if (string.IsNullOrWhiteSpace(input.CapabilityCode) ||
            input.CapabilityCode.Length > 100 ||
            !ValidReason(input.ReasonCode) ||
            input.EffectiveFrom == default ||
            (input.EffectiveUntil.HasValue && input.EffectiveUntil < input.EffectiveFrom))
            return Fail<ClinicalPrivilegeDto>("A valid capability, reason and effective date range are required.", 400);

        var staff = await ManageableStaff(input.StaffProfileId)
            .FirstOrDefaultAsync(x => x.IsActive, ct);
        if (staff is null)
            return Fail<ClinicalPrivilegeDto>("Staff profile not found.", 404);

        var hospitalAllowed = roleAssignments.CanManageHospital(StaffPermissions.Manage, input.HospitalId);
        if (!hospitalAllowed)
            return Fail<ClinicalPrivilegeDto>("Hospital not found.", 404);

        var hospitalExists = await db.Hospitals.AnyAsync(x => x.Id == input.HospitalId, ct);
        if (!hospitalExists)
            return Fail<ClinicalPrivilegeDto>("Hospital not found.", 404);

        if (input.DepartmentId.HasValue)
        {
            if (!roleAssignments.CanManageDepartment(
                    StaffPermissions.Manage, input.HospitalId, input.DepartmentId.Value))
                return Fail<ClinicalPrivilegeDto>("Department not found.", 404);

            var departmentExists = await db.Departments.AnyAsync(
                x => x.Id == input.DepartmentId.Value && x.HospitalId == input.HospitalId, ct);
            if (!departmentExists)
                return Fail<ClinicalPrivilegeDto>("Department not found.", 404);
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var hasCurrentAssignment = await db.StaffAssignments.AnyAsync(x =>
            x.StaffProfileId == staff.Id &&
            x.HospitalId == input.HospitalId &&
            x.IsActive &&
            x.EffectiveFrom <= today &&
            (!x.EffectiveTo.HasValue || x.EffectiveTo >= today) &&
            (!input.DepartmentId.HasValue || x.DepartmentId == null || x.DepartmentId == input.DepartmentId),
            ct);
        if (!hasCurrentAssignment)
            return Fail<ClinicalPrivilegeDto>(
                "Staff member must have a current assignment at the requested hospital and department scope.", 409);

        var entity = new ClinicalPrivilege
        {
            StaffProfileId = staff.Id,
            HospitalId = input.HospitalId,
            DepartmentId = input.DepartmentId,
            CapabilityCode = input.CapabilityCode.Trim(),
            Status = ClinicalPrivilegeStatuses.Pending,
            EffectiveFrom = input.EffectiveFrom,
            EffectiveUntil = input.EffectiveUntil,
            GrantedByIssuer = Issuer!,
            GrantedBySubject = Subject!,
            ReasonCode = input.ReasonCode.Trim()
        };
        db.ClinicalPrivileges.Add(entity);
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(entity));
    }

    public async Task<ClinicianIdentityResult<ClinicalPrivilegeDto>> ReviewPrivilegeAsync(
        Guid staffId, Guid privilegeId, string status, ClinicalPrivilegeReviewRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<ClinicalPrivilegeDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode))
            return Fail<ClinicalPrivilegeDto>("A reason code is required.", 400);
        if (status is not (ClinicalPrivilegeStatuses.Active or ClinicalPrivilegeStatuses.Suspended or
            ClinicalPrivilegeStatuses.Revoked or ClinicalPrivilegeStatuses.Expired))
            return Fail<ClinicalPrivilegeDto>("Unsupported privilege state.", 400);

        var privilege = await db.ClinicalPrivileges
            .FirstOrDefaultAsync(x => x.Id == privilegeId && x.StaffProfileId == staffId, ct);
        if (privilege is null ||
            !await ManageableStaff(staffId).AnyAsync(ct) ||
            !roleAssignments.CanManageHospital(StaffPermissions.Manage, privilege.HospitalId) ||
            (privilege.DepartmentId.HasValue &&
             !roleAssignments.CanManageDepartment(
                 StaffPermissions.Manage, privilege.HospitalId, privilege.DepartmentId.Value)))
            return Fail<ClinicalPrivilegeDto>("Clinical privilege not found.", 404);

        if (privilege.Status is ClinicalPrivilegeStatuses.Revoked or ClinicalPrivilegeStatuses.Expired)
            return Fail<ClinicalPrivilegeDto>("Terminal privilege state cannot be changed.", 409);

        if (status == ClinicalPrivilegeStatuses.Active)
        {
            if (SameActor(privilege.GrantedByIssuer, privilege.GrantedBySubject))
                return Fail<ClinicalPrivilegeDto>("The privilege requester cannot approve their own clinical privilege.", 403);

            var activeLink = await db.StaffIdentityLinks
                .Where(x => x.StaffProfileId == privilege.StaffProfileId &&
                            x.Status == StaffIdentityLinkStatuses.Active)
                .Select(x => x.UserIdentityId)
                .AnyAsync(identityId => db.TenantMemberships.Any(membership =>
                    membership.TenantId == db.CurrentTenantId &&
                    membership.UserIdentityId == identityId &&
                    membership.IsActive), ct);
            var verifiedEvidence = await db.ProfessionalCredentialEvidence.AnyAsync(
                x => x.StaffProfileId == privilege.StaffProfileId &&
                     x.Status == CredentialEvidenceStatuses.Verified &&
                     (!x.ValidFrom.HasValue || x.ValidFrom <= DateOnly.FromDateTime(DateTime.UtcNow)) &&
                     (!x.ValidUntil.HasValue || x.ValidUntil >= DateOnly.FromDateTime(DateTime.UtcNow)), ct);
            var activeStaff = await db.StaffProfiles.AnyAsync(
                x => x.Id == privilege.StaffProfileId && x.IsActive, ct);
            var activeAssignment = await db.StaffAssignments.AnyAsync(x =>
                x.StaffProfileId == privilege.StaffProfileId &&
                x.HospitalId == privilege.HospitalId &&
                x.IsActive &&
                x.EffectiveFrom <= DateOnly.FromDateTime(DateTime.UtcNow) &&
                (!x.EffectiveTo.HasValue || x.EffectiveTo >= DateOnly.FromDateTime(DateTime.UtcNow)) &&
                (!privilege.DepartmentId.HasValue ||
                 x.DepartmentId == null ||
                 x.DepartmentId == privilege.DepartmentId), ct);
            if (!activeLink || !verifiedEvidence || !activeStaff || !activeAssignment)
                return Fail<ClinicalPrivilegeDto>(
                    "Privilege cannot become active until the identity link, verified credential and matching active staff assignment exist.", 409);
        }

        privilege.Status = status;
        privilege.ReasonCode = input.ReasonCode.Trim();
        if (status == ClinicalPrivilegeStatuses.Active)
        {
            privilege.ApprovedAtUtc = DateTimeOffset.UtcNow;
            privilege.ApprovedByIssuer = Issuer!;
            privilege.ApprovedBySubject = Subject!;
        }
        if (status == ClinicalPrivilegeStatuses.Revoked)
        {
            privilege.RevokedAtUtc = DateTimeOffset.UtcNow;
            privilege.RevokedByIssuer = Issuer!;
            privilege.RevokedBySubject = Subject!;
        }
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(privilege));
    }

    public async Task<IReadOnlyList<ClinicianIdentityLinkDto>> ListLinksAsync(
        Guid staffId, CancellationToken ct) =>
        await db.StaffIdentityLinks.AsNoTracking()
            .Where(x => x.StaffProfileId == staffId &&
                        ReadableStaff(staffId).Any())
            .OrderByDescending(x => x.RequestedAtUtc)
            .Select(x => new ClinicianIdentityLinkDto(
                x.Id, x.StaffProfileId, x.UserIdentityId, x.Status,
                x.RequestedAtUtc, x.ApprovedAtUtc, x.ReasonCode))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CredentialEvidenceDto>> ListEvidenceAsync(
        Guid staffId, CancellationToken ct) =>
        await db.ProfessionalCredentialEvidence.AsNoTracking()
            .Where(x => x.StaffProfileId == staffId &&
                        ReadableStaff(staffId).Any())
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new CredentialEvidenceDto(
                x.Id, x.StaffProfileId, x.EvidenceType, x.IssuingAuthority,
                x.Status, x.ValidFrom, x.ValidUntil, x.VerifiedAtUtc, x.ReviewReasonCode))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ClinicalPrivilegeDto>> ListPrivilegesAsync(
        Guid staffId, CancellationToken ct) =>
        await db.ClinicalPrivileges.AsNoTracking()
            .Where(x => x.StaffProfileId == staffId &&
                        ReadableStaff(staffId).Any())
            .OrderByDescending(x => x.EffectiveFrom)
            .Select(ToDtoProjection())
            .ToListAsync(ct);

    private IQueryable<StaffProfile> ManageableStaff(Guid staffId) =>
        StaffInAuthorizedScopes(staffId, StaffPermissions.Manage);

    private IQueryable<StaffProfile> ReadableStaff(Guid staffId) =>
        StaffInAuthorizedScopes(staffId, StaffPermissions.Read);

    private IQueryable<StaffProfile> StaffInAuthorizedScopes(Guid staffId, string permissionCode)
    {
        var scopes = roleAssignments.GetAuthorizedScopes(permissionCode);
        if (scopes.Any(x => x.ScopeType == OrganizationScopeTypes.Tenant))
            return db.StaffProfiles.Where(x => x.Id == staffId);

        // Identity links, credential evidence and privileges are profile-wide,
        // not assignment-wide. A scoped reader/manager may access these records
        // only when every assignment on the profile is within the same scope set.
        var authorizedAssignments = db.StaffAssignments.Where(_ => false);
        foreach (var scope in scopes)
        {
            if (scope.ScopeType == OrganizationScopeTypes.Hospital &&
                scope.HospitalId is Guid hospitalId)
            {
                authorizedAssignments = authorizedAssignments.Union(
                    db.StaffAssignments.Where(assignment =>
                        assignment.HospitalId == hospitalId));
            }
            else if (scope.ScopeType == OrganizationScopeTypes.Department &&
                     scope.HospitalId is Guid departmentHospitalId &&
                     scope.DepartmentId is Guid departmentId)
            {
                authorizedAssignments = authorizedAssignments.Union(
                    db.StaffAssignments.Where(assignment =>
                        assignment.HospitalId == departmentHospitalId &&
                        assignment.DepartmentId == departmentId));
            }
        }

        return db.StaffProfiles.Where(profile =>
            profile.Id == staffId &&
            authorizedAssignments.Any(assignment =>
                assignment.StaffProfileId == profile.Id) &&
            !db.StaffAssignments.Any(assignment =>
                assignment.StaffProfileId == profile.Id &&
                !authorizedAssignments.Any(allowed =>
                    allowed.Id == assignment.Id)));
    }

    private async Task<ClinicianIdentityResult<StaffIdentityLink>> GetManageableLinkAsync(
        Guid staffId, Guid linkId, CancellationToken ct)
    {
        var link = await db.StaffIdentityLinks
            .FirstOrDefaultAsync(x => x.Id == linkId && x.StaffProfileId == staffId, ct);
        if (link is null || !await ManageableStaff(staffId).AnyAsync(ct))
            return Fail<StaffIdentityLink>("Identity link not found.", 404);
        if (!HasActor())
            return Fail<StaffIdentityLink>("Validated actor identity is required.", 401);
        return Ok(link);
    }

    private bool HasActor() =>
        !string.IsNullOrWhiteSpace(Issuer) &&
        !string.IsNullOrWhiteSpace(Subject);

    private bool SameActor(string? issuer, string? subject) =>
        string.Equals(issuer, Issuer, StringComparison.Ordinal) &&
        string.Equals(subject, Subject, StringComparison.Ordinal);

    private static bool ValidReason(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 64;

    private static bool IsOpaqueEvidenceReference(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length is >= 16 and <= 200 &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) ||
            character is '-' or '_');

    private static ClinicianIdentityResult<T> Ok<T>(T value) =>
        ClinicianIdentityResult<T>.Success(value);

    private static ClinicianIdentityResult<T> Fail<T>(string error, int status) =>
        ClinicianIdentityResult<T>.Failure(error, status);

    private static ClinicianIdentityLinkDto ToDto(StaffIdentityLink value) =>
        new(value.Id, value.StaffProfileId, value.UserIdentityId, value.Status,
            value.RequestedAtUtc, value.ApprovedAtUtc, value.ReasonCode);

    private static CredentialEvidenceDto ToDto(ProfessionalCredentialEvidence value) =>
        new(value.Id, value.StaffProfileId, value.EvidenceType, value.IssuingAuthority,
            value.Status, value.ValidFrom, value.ValidUntil, value.VerifiedAtUtc, value.ReviewReasonCode);

    private static ClinicalPrivilegeDto ToDto(ClinicalPrivilege value) =>
        new(value.Id, value.StaffProfileId, value.HospitalId, value.DepartmentId,
            value.CapabilityCode, value.Status, value.EffectiveFrom, value.EffectiveUntil,
            value.RevokedAtUtc, value.ReasonCode);

    private static Expression<Func<ClinicalPrivilege, ClinicalPrivilegeDto>> ToDtoProjection() =>
        value => new ClinicalPrivilegeDto(
            value.Id, value.StaffProfileId, value.HospitalId, value.DepartmentId,
            value.CapabilityCode, value.Status, value.EffectiveFrom, value.EffectiveUntil,
            value.RevokedAtUtc, value.ReasonCode);
}
