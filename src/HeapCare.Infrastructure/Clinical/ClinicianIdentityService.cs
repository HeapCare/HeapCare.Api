using HeapCare.Application.Clinical;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Clinical;

public sealed class ClinicianIdentityService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext assignments,
    IHttpContextAccessor httpContextAccessor) : IClinicianIdentityService
{
    private string? Issuer => httpContextAccessor.HttpContext?.User.FindFirst("iss")?.Value;
    private string? Subject => httpContextAccessor.HttpContext?.User.FindFirst("sub")?.Value;

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RequestLinkAsync(ClinicianIdentityLinkRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<ClinicianIdentityLinkDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode)) return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);
        var profile = await ManageableStaff(input.StaffProfileId).FirstOrDefaultAsync(ct);
        if (profile is null || !profile.IsActive) return Fail<ClinicianIdentityLinkDto>("Staff profile not found.", 404);
        var identity = await db.UserIdentities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == input.UserIdentityId, ct);
        if (identity is null) return Fail<ClinicianIdentityLinkDto>("Identity not found.", 404);
        var memberships = await db.TenantMemberships.AsNoTracking()
            .Where(x => x.UserIdentityId == identity.Id && x.TenantId == db.CurrentTenantId && x.IsActive)
            .Select(x => x.Id).ToListAsync(ct);
        if (memberships.Count == 0) return Fail<ClinicianIdentityLinkDto>("Identity has no active membership in this tenant.", 409);
        if (await db.StaffIdentityLinks.AnyAsync(x => x.StaffProfileId == input.StaffProfileId &&
                x.Status == StaffIdentityLinkStatuses.Pending, ct))
            return Fail<ClinicianIdentityLinkDto>("A staff identity link request is already pending.", 409);
        if (await db.StaffIdentityLinks.AnyAsync(x => x.UserIdentityId == identity.Id &&
                x.Status == StaffIdentityLinkStatuses.Pending, ct))
            return Fail<ClinicianIdentityLinkDto>("An identity link request is already pending.", 409);

        var link = new StaffIdentityLink
        {
            StaffProfileId = profile.Id,
            UserIdentityId = identity.Id,
            Status = StaffIdentityLinkStatuses.Pending,
            RequestedAtUtc = DateTimeOffset.UtcNow,
            RequestedByIssuer = Issuer!,
            RequestedBySubject = Subject!,
            ReasonCode = input.ReasonCode.Trim()
        };
        db.StaffIdentityLinks.Add(link);
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(link));
    }

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> ApproveLinkAsync(Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<ClinicianIdentityLinkDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode)) return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);
        var link = await db.StaffIdentityLinks.FirstOrDefaultAsync(x => x.Id == linkId && x.Status == StaffIdentityLinkStatuses.Pending, ct);
        if (link is null) return Fail<ClinicianIdentityLinkDto>("Pending link not found.", 404);
        var staff = await ManageableStaff(link.StaffProfileId).FirstOrDefaultAsync(ct);
        if (staff is null || !staff.IsActive) return Fail<ClinicianIdentityLinkDto>("Staff profile not found.", 404);
        if (link.RequestedByIssuer == Issuer && link.RequestedBySubject == Subject)
            return Fail<ClinicianIdentityLinkDto>("The requester cannot approve their own identity link.", 403);
        var identity = await db.UserIdentities.AsNoTracking().FirstOrDefaultAsync(x => x.Id == link.UserIdentityId, ct);
        if (identity is null || !await db.TenantMemberships.AnyAsync(x =>
                x.UserIdentityId == identity.Id && x.TenantId == db.CurrentTenantId && x.IsActive, ct))
            return Fail<ClinicianIdentityLinkDto>("Identity no longer has an active tenant membership.", 409);
        link.Status = StaffIdentityLinkStatuses.Active;
        link.ApprovedAtUtc = DateTimeOffset.UtcNow;
        link.ApprovedByIssuer = Issuer!;
        link.ApprovedBySubject = Subject!;
        link.ReasonCode = input.ReasonCode.Trim();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        { return Fail<ClinicianIdentityLinkDto>("Staff or identity is already linked to another active profile.", 409); }
        return Ok(ToDto(link));
    }

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RejectLinkAsync(Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct)
    {
        var result = await FindManageableLink(linkId, ct);
        if (!result.IsSuccess) return result;
        var link = result.Value!;
        if (link.Status != StaffIdentityLinkStatuses.Pending) return Fail<ClinicianIdentityLinkDto>("Link is not pending.", 409);
        if (!ValidReason(input.ReasonCode)) return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);
        link.Status = StaffIdentityLinkStatuses.Rejected;
        link.RevokedAtUtc = DateTimeOffset.UtcNow;
        link.RevokedByIssuer = Issuer!;
        link.RevokedBySubject = Subject!;
        link.ReasonCode = input.ReasonCode.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(link));
    }

    public async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RevokeLinkAsync(Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct)
    {
        var result = await FindManageableLink(linkId, ct);
        if (!result.IsSuccess) return result;
        var link = result.Value!;
        if (link.Status != StaffIdentityLinkStatuses.Active) return Fail<ClinicianIdentityLinkDto>("Only active links can be revoked.", 409);
        if (!ValidReason(input.ReasonCode)) return Fail<ClinicianIdentityLinkDto>("A reason code is required.", 400);
        link.Status = StaffIdentityLinkStatuses.Revoked;
        link.RevokedAtUtc = DateTimeOffset.UtcNow;
        link.RevokedByIssuer = Issuer!;
        link.RevokedBySubject = Subject!;
        link.ReasonCode = input.ReasonCode.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(link));
    }

    public async Task<ClinicianIdentityResult<CredentialEvidenceDto>> RegisterEvidenceAsync(CredentialEvidenceRegisterRequest input, CancellationToken ct)
    {
        if (!ValidReason(input.EvidenceReference) || input.EvidenceReference.Length > 200 ||
            input.EvidenceReference.Contains("://", StringComparison.Ordinal))
            return Fail<CredentialEvidenceDto>("Evidence reference must be an opaque restricted-store reference, not a URL.", 400);
        if (string.IsNullOrWhiteSpace(input.EvidenceType) || input.EvidenceType.Length > 64 ||
            string.IsNullOrWhiteSpace(input.IssuingAuthority) || input.IssuingAuthority.Length > 160)
            return Fail<CredentialEvidenceDto>("Evidence type and issuing authority are required.", 400);
        if (input.ValidFrom.HasValue && input.ValidUntil.HasValue && input.ValidUntil < input.ValidFrom)
            return Fail<CredentialEvidenceDto>("Credential validity end must not precede its start.", 400);
        var staff = await ManageableStaff(input.StaffProfileId).FirstOrDefaultAsync(ct);
        if (staff is null || !staff.IsActive) return Fail<CredentialEvidenceDto>("Staff profile not found.", 404);
        var entity = new ProfessionalCredentialEvidence
        {
            StaffProfileId = staff.Id, EvidenceReference = input.EvidenceReference.Trim(),
            EvidenceType = input.EvidenceType.Trim(), IssuingAuthority = input.IssuingAuthority.Trim(),
            Status = CredentialEvidenceStatuses.Pending, ValidFrom = input.ValidFrom, ValidUntil = input.ValidUntil
        };
        db.ProfessionalCredentialEvidence.Add(entity);
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(entity));
    }

    public async Task<ClinicianIdentityResult<CredentialEvidenceDto>> ReviewEvidenceAsync(Guid evidenceId, bool verified, CredentialEvidenceReviewRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<CredentialEvidenceDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode)) return Fail<CredentialEvidenceDto>("A reason code is required.", 400);
        var evidence = await db.ProfessionalCredentialEvidence.FirstOrDefaultAsync(x => x.Id == evidenceId, ct);
        if (evidence is null || await ManageableStaff(evidence.StaffProfileId).AnyAsync(ct) is false)
            return Fail<CredentialEvidenceDto>("Credential evidence not found.", 404);
        if (evidence.Status != CredentialEvidenceStatuses.Pending)
            return Fail<CredentialEvidenceDto>("Only pending evidence can be reviewed.", 409);
        evidence.Status = verified ? CredentialEvidenceStatuses.Verified : CredentialEvidenceStatuses.Rejected;
        evidence.VerifiedAtUtc = verified ? DateTimeOffset.UtcNow : null;
        evidence.VerifiedByIssuer = Issuer;
        evidence.VerifiedBySubject = Subject;
        evidence.ReviewReasonCode = input.ReasonCode.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(evidence));
    }

    public async Task<ClinicianIdentityResult<ClinicalPrivilegeDto>> RequestPrivilegeAsync(ClinicalPrivilegeRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<ClinicalPrivilegeDto>("Validated actor identity is required.", 401);
        if (string.IsNullOrWhiteSpace(input.CapabilityCode) || input.CapabilityCode.Length > 100 ||
            !ValidReason(input.ReasonCode) || input.EffectiveFrom == default ||
            (input.EffectiveUntil.HasValue && input.EffectiveUntil < input.EffectiveFrom))
            return Fail<ClinicalPrivilegeDto>("A valid capability, reason and effective date range are required.", 400);
        var staff = await ManageableStaff(input.StaffProfileId).FirstOrDefaultAsync(ct);
        if (staff is null || !staff.IsActive) return Fail<ClinicalPrivilegeDto>("Staff profile not found.", 404);
        var hospital = await db.Hospitals.AsNoTracking().FirstOrDefaultAsync(x => x.Id == input.HospitalId, ct);
        if (hospital is null || !roleScopes().Any(s => s.ScopeType == OrganizationScopeTypes.Tenant ||
            (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == input.HospitalId)))
            return Fail<ClinicalPrivilegeDto>("Hospital not found.", 404);
        if (input.DepartmentId.HasValue && !assignments.CanAccessDepartment(ClinicianIdentityPermissions.Read, input.HospitalId, input.DepartmentId.Value))
            return Fail<ClinicalPrivilegeDto>("Department not found.", 404);
        var entity = new ClinicalPrivilege
        {
            StaffProfileId = staff.Id, HospitalId = input.HospitalId, DepartmentId = input.DepartmentId,
            CapabilityCode = input.CapabilityCode.Trim(), Status = ClinicalPrivilegeStatuses.Pending,
            EffectiveFrom = input.EffectiveFrom, EffectiveUntil = input.EffectiveUntil,
            GrantedByIssuer = Issuer!, GrantedBySubject = Subject!, ReasonCode = input.ReasonCode.Trim()
        };
        db.ClinicalPrivileges.Add(entity);
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(entity));
    }

    public async Task<ClinicianIdentityResult<ClinicalPrivilegeDto>> ReviewPrivilegeAsync(Guid privilegeId, string status, ClinicalPrivilegeReviewRequest input, CancellationToken ct)
    {
        if (!HasActor()) return Fail<ClinicalPrivilegeDto>("Validated actor identity is required.", 401);
        if (!ValidReason(input.ReasonCode)) return Fail<ClinicalPrivilegeDto>("A reason code is required.", 400);
        if (status is not (ClinicalPrivilegeStatuses.Active or ClinicalPrivilegeStatuses.Suspended or ClinicalPrivilegeStatuses.Revoked or ClinicalPrivilegeStatuses.Expired))
            return Fail<ClinicalPrivilegeDto>("Unsupported privilege state.", 400);
        var item = await db.ClinicalPrivileges.FirstOrDefaultAsync(x => x.Id == privilegeId, ct);
        if (item is null || !await CanManageHospitalScope(item.HospitalId, item.DepartmentId, ct))
            return Fail<ClinicalPrivilegeDto>("Clinical privilege not found.", 404);
        if (item.Status is ClinicalPrivilegeStatuses.Revoked or ClinicalPrivilegeStatuses.Expired)
            return Fail<ClinicalPrivilegeDto>("Terminal privilege state cannot be changed.", 409);
        item.Status = status;
        item.ReasonCode = input.ReasonCode.Trim();
        if (status == ClinicalPrivilegeStatuses.Revoked)
        {
            item.RevokedAtUtc = DateTimeOffset.UtcNow;
            item.RevokedByIssuer = Issuer;
            item.RevokedBySubject = Subject;
        }
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(item));
    }

    public async Task<IReadOnlyList<ClinicianIdentityLinkDto>> ListLinksAsync(Guid staffId, CancellationToken ct) =>
        await db.StaffIdentityLinks.AsNoTracking().Where(x => x.StaffProfileId == staffId && ManageableStaff(staffId).Any())
            .OrderByDescending(x => x.RequestedAtUtc).Select(x => new ClinicianIdentityLinkDto(
                x.Id, x.StaffProfileId, x.UserIdentityId, x.Status, x.RequestedAtUtc, x.ApprovedAtUtc, x.ReasonCode)).ToListAsync(ct);

    public async Task<IReadOnlyList<CredentialEvidenceDto>> ListEvidenceAsync(Guid staffId, CancellationToken ct) =>
        await db.ProfessionalCredentialEvidence.AsNoTracking().Where(x => x.StaffProfileId == staffId && ManageableStaff(staffId).Any())
            .OrderByDescending(x => x.CreatedAtUtc).Select(x => new CredentialEvidenceDto(
                x.Id, x.StaffProfileId, x.EvidenceType, x.IssuingAuthority, x.Status, x.ValidFrom, x.ValidUntil, x.VerifiedAtUtc, x.ReviewReasonCode)).ToListAsync(ct);

    public async Task<IReadOnlyList<ClinicalPrivilegeDto>> ListPrivilegesAsync(Guid staffId, CancellationToken ct) =>
        await db.ClinicalPrivileges.AsNoTracking().Where(x => x.StaffProfileId == staffId && ManageableStaff(staffId).Any())
            .OrderByDescending(x => x.EffectiveFrom).Select(ToDtoProjection()).ToListAsync(ct);

    private IQueryable<StaffProfile> ManageableStaff(Guid staffId)
    {
        var scopes = assignments.GetAuthorizedScopes(StaffPermissions.Manage);
        if (scopes.Any(x => x.ScopeType == OrganizationScopeTypes.Tenant))
            return db.StaffProfiles.Where(x => x.Id == staffId);
        var hospitals = scopes.Where(x => x.ScopeType == OrganizationScopeTypes.Hospital).Select(x => x.HospitalId).Distinct().ToArray();
        var departments = scopes.Where(x => x.ScopeType == OrganizationScopeTypes.Department).ToArray();
        return db.StaffProfiles.Where(x => x.Id == staffId &&
            db.StaffAssignments.Any(a => a.StaffProfileId == x.Id &&
                (hospitals.Contains(a.HospitalId) ||
                 departments.Any(s => s.HospitalId == a.HospitalId && s.DepartmentId == a.DepartmentId))));
    }

    private IReadOnlyList<OrganizationScope> roleScopes() => assignments.GetAuthorizedScopes(StaffPermissions.Manage);
    private async Task<bool> CanManageHospitalScope(Guid hospitalId, Guid? departmentId, CancellationToken ct)
    {
        if (!assignments.CanManageHospital(StaffPermissions.Manage, hospitalId)) return false;
        return !departmentId.HasValue || assignments.CanManageDepartment(StaffPermissions.Manage, hospitalId, departmentId.Value);
    }
    private async Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> FindManageableLink(Guid id, CancellationToken ct)
    {
        var link = await db.StaffIdentityLinks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (link is null || !await ManageableStaff(link.StaffProfileId).AnyAsync(ct))
            return Fail<ClinicianIdentityLinkDto>("Link not found.", 404);
        return Ok(ToDto(link));
    }
    private bool HasActor() => !string.IsNullOrWhiteSpace(Issuer) && !string.IsNullOrWhiteSpace(Subject);
    private static bool ValidReason(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static ClinicianIdentityResult<T> Ok<T>(T value) => ClinicianIdentityResult<T>.Success(value);
    private static ClinicianIdentityResult<T> Fail<T>(string error, int status) => ClinicianIdentityResult<T>.Failure(error, status);
    private static ClinicianIdentityLinkDto ToDto(StaffIdentityLink x) => new(x.Id, x.StaffProfileId, x.UserIdentityId, x.Status, x.RequestedAtUtc, x.ApprovedAtUtc, x.ReasonCode);
    private static CredentialEvidenceDto ToDto(ProfessionalCredentialEvidence x) => new(x.Id, x.StaffProfileId, x.EvidenceType, x.IssuingAuthority, x.Status, x.ValidFrom, x.ValidUntil, x.VerifiedAtUtc, x.ReviewReasonCode);
    private static ClinicalPrivilegeDto ToDto(ClinicalPrivilege x) => new(x.Id, x.StaffProfileId, x.HospitalId, x.DepartmentId, x.CapabilityCode, x.Status, x.EffectiveFrom, x.EffectiveUntil, x.RevokedAtUtc, x.ReasonCode);
    private static System.Linq.Expressions.Expression<Func<ClinicalPrivilege, ClinicalPrivilegeDto>> ToDtoProjection() =>
        x => new Clin
