using HeapCare.Application.Clinical;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Clinical;

public sealed class OpdEncounterService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IOpdEncounterService
{
    public async Task<OpdEncounterResult<OpdEncounterDto>> CreateFromQueueAsync(
        Guid hospitalId, Guid queueEntryId, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return OpdEncounterResult<OpdEncounterDto>.Failure("A validated clinical actor is required.", 401);

        var queueEntry = await db.QueueEntries.FirstOrDefaultAsync(
            x => x.Id == queueEntryId && x.HospitalId == hospitalId, cancellationToken);
        if (queueEntry is null || !roleAssignmentContext.CanManageDepartment(
                OpdEncounterPermissions.Manage, hospitalId, queueEntry.DepartmentId))
            return OpdEncounterResult<OpdEncounterDto>.Failure("Queue entry not found.", 404);
        if (queueEntry.Status != QueueEntryStatuses.InProgress)
            return OpdEncounterResult<OpdEncounterDto>.Failure("An encounter can only be started from an in-progress queue entry.", 409);
        if (await db.OpdEncounters.AnyAsync(x => x.QueueEntryId == queueEntryId, cancellationToken))
            return OpdEncounterResult<OpdEncounterDto>.Failure("An encounter already exists for this queue entry.", 409);

        var encounter = new OpdEncounter
        {
            HospitalId = queueEntry.HospitalId,
            DepartmentId = queueEntry.DepartmentId,
            PatientId = queueEntry.PatientId,
            QueueEntryId = queueEntry.Id,
            Status = OpdEncounterStatuses.InProgress,
            CreatedByIssuer = actor.Issuer.Trim(),
            CreatedBySubject = actor.Subject.Trim(),
            StartedAtUtc = DateTimeOffset.UtcNow
        };
        db.OpdEncounters.Add(encounter);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: "23505" })
        {
            return OpdEncounterResult<OpdEncounterDto>.Failure(
                "An encounter already exists for this queue entry.", 409);
        }

        return await GetAuthorizedAsync(hospitalId, encounter.Id, OpdEncounterPermissions.Manage, cancellationToken);
    }

    public Task<OpdEncounterResult<OpdEncounterDto>> GetAsync(
        Guid hospitalId, Guid encounterId, CancellationToken cancellationToken) =>
        GetAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Read, cancellationToken);

    private async Task<OpdEncounterResult<OpdEncounterDto>> GetAuthorizedAsync(
        Guid hospitalId,
        Guid encounterId,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        var encounter = await db.OpdEncounters.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == encounterId && x.HospitalId == hospitalId, cancellationToken);
        if (encounter is null ||
            !roleAssignmentContext.CanAccessDepartment(permissionCode, hospitalId, encounter.DepartmentId))
        {
            return OpdEncounterResult<OpdEncounterDto>.Failure("Encounter not found.", 404);
        }

        var amendments = await db.OpdEncounterAmendments.AsNoTracking()
            .Where(x => x.EncounterId == encounterId)
            .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Select(x => new OpdEncounterAmendmentDto(
                x.Id, x.Reason, x.Content, x.AuthorIssuer, x.AuthorSubject, x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return OpdEncounterResult<OpdEncounterDto>.Success(ToDto(encounter, amendments));
    }

    public async Task<OpdEncounterResult<OpdEncounterDto>> GetByQueueEntryAsync(
        Guid hospitalId, Guid queueEntryId, CancellationToken cancellationToken)
    {
        var encounterId = await db.OpdEncounters.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.QueueEntryId == queueEntryId)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return encounterId.HasValue
            ? await GetAsync(hospitalId, encounterId.Value, cancellationToken)
            : OpdEncounterResult<OpdEncounterDto>.Failure("Encounter not found.", 404);
    }

    public async Task<OpdEncounterResult<OpdEncounterHistoryPage>> ListPatientHistoryAsync(
        Guid hospitalId,
        Guid patientId,
        OpdEncounterHistoryQuery query,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty)
            return OpdEncounterResult<OpdEncounterHistoryPage>.Failure("Patient not found.", 404);

        // Both permissions must come from the same active role assignment. A
        // caller cannot combine patient identity from one assignment with
        // clinical encounter access from another assignment or hospital scope.
        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(
            PatientPermissions.IdentityRead,
            OpdEncounterPermissions.Read);

        var hasHospitalWideAccess = authorizedScopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Tenant ||
            (scope.ScopeType == OrganizationScopeTypes.Hospital &&
             scope.HospitalId == hospitalId));

        var permittedDepartmentIds = authorizedScopes
            .Where(scope =>
                scope.ScopeType == OrganizationScopeTypes.Department &&
                scope.HospitalId == hospitalId &&
                scope.DepartmentId.HasValue)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalWideAccess && permittedDepartmentIds.Length == 0)
            return OpdEncounterResult<OpdEncounterHistoryPage>.Failure("Patient not found.", 404);

        if (query.DepartmentId is Guid requestedDepartmentId)
        {
            if (requestedDepartmentId == Guid.Empty ||
                (!hasHospitalWideAccess && !permittedDepartmentIds.Contains(requestedDepartmentId)))
            {
                return OpdEncounterResult<OpdEncounterHistoryPage>.Failure("Patient not found.", 404);
            }

            var departmentExists = await db.Departments.AsNoTracking().AnyAsync(
                department =>
                    department.Id == requestedDepartmentId &&
                    department.HospitalId == hospitalId,
                cancellationToken);
            if (!departmentExists)
                return OpdEncounterResult<OpdEncounterHistoryPage>.Failure("Patient not found.", 404);
        }

        var registrationExists = await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(
            registration =>
                registration.HospitalId == hospitalId &&
                registration.PatientId == patientId,
            cancellationToken);
        if (!registrationExists)
            return OpdEncounterResult<OpdEncounterHistoryPage>.Failure("Patient not found.", 404);

        if (!hasHospitalWideAccess)
        {
            // Department-scoped identity access is relationship-based: a
            // hospital registration alone must not disclose that the patient
            // exists to an unrelated department. Match the established
            // GetDepartmentPatient rule before returning history (including an
            // empty timeline).
            var hasDepartmentQueueHistory = await db.QueueEntries.AsNoTracking().AnyAsync(
                queue =>
                    queue.HospitalId == hospitalId &&
                    queue.PatientId == patientId &&
                    (query.DepartmentId.HasValue
                        ? queue.DepartmentId == query.DepartmentId.Value
                        : permittedDepartmentIds.Contains(queue.DepartmentId)),
                cancellationToken);
            if (!hasDepartmentQueueHistory)
                return OpdEncounterResult<OpdEncounterHistoryPage>.Failure("Patient not found.", 404);
        }

        var filtered = db.OpdEncounters.AsNoTracking()
            .Where(encounter =>
                encounter.HospitalId == hospitalId &&
                encounter.PatientId == patientId);

        if (query.DepartmentId is Guid departmentId)
        {
            filtered = filtered.Where(encounter => encounter.DepartmentId == departmentId);
        }
        else if (!hasHospitalWideAccess)
        {
            filtered = filtered.Where(encounter =>
                permittedDepartmentIds.Contains(encounter.DepartmentId));
        }

        var page = query.SafePage;
        var pageSize = query.SafePageSize;
        var totalCount = await filtered.CountAsync(cancellationToken);

        var items = await (
            from encounter in filtered
            join department in db.Departments.AsNoTracking()
                on new
                {
                    encounter.TenantId,
                    encounter.HospitalId,
                    DepartmentId = encounter.DepartmentId
                }
                equals new
                {
                    department.TenantId,
                    department.HospitalId,
                    DepartmentId = department.Id
                }
            orderby encounter.StartedAtUtc descending, encounter.Id descending
            select new OpdEncounterHistoryItemDto(
                encounter.Id,
                encounter.DepartmentId,
                department.Name,
                encounter.Status,
                encounter.StartedAtUtc,
                encounter.SignedAtUtc,
                encounter.ClosedAtUtc,
                db.OpdEncounterAmendments.AsNoTracking()
                    .Any(amendment => amendment.EncounterId == encounter.Id)))
            .Skip(query.Skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return OpdEncounterResult<OpdEncounterHistoryPage>.Success(
            new OpdEncounterHistoryPage(items, page, pageSize, totalCount));
    }

    public async Task<OpdEncounterResult<OpdEncounterDto>> UpdateNoteAsync(
        Guid hospitalId, Guid encounterId, OpdEncounterNoteInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return OpdEncounterResult<OpdEncounterDto>.Failure("A validated clinical actor is required.", 401);
        if (Exceeds(input.ChiefComplaint, 500) || Exceeds(input.History, 4000) ||
            Exceeds(input.Examination, 4000) || Exceeds(input.Assessment, 2000) || Exceeds(input.Plan, 4000))
            return OpdEncounterResult<OpdEncounterDto>.Failure("One or more note sections exceed their allowed length.", 400);

        var encounter = await FindAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Manage, cancellationToken);
        if (encounter is null)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Encounter not found.", 404);
        if (encounter.Status != OpdEncounterStatuses.InProgress)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Only an in-progress encounter can be edited.", 409);

        encounter.ChiefComplaint = Normalize(input.ChiefComplaint);
        encounter.History = Normalize(input.History);
        encounter.Examination = Normalize(input.Examination);
        encounter.Assessment = Normalize(input.Assessment);
        encounter.Plan = Normalize(input.Plan);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Manage, cancellationToken);
    }

    public async Task<OpdEncounterResult<OpdEncounterDto>> SignAsync(
        Guid hospitalId, Guid encounterId, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return OpdEncounterResult<OpdEncounterDto>.Failure("A validated clinical actor is required.", 401);

        var encounter = await FindAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Sign, cancellationToken);
        if (encounter is null)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Encounter not found.", 404);
        if (encounter.Status != OpdEncounterStatuses.InProgress)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Only an in-progress encounter can be signed.", 409);
        if (!await HasEffectiveClinicalPrivilegeAsync(
                actor,
                hospitalId,
                encounter.DepartmentId,
                ClinicianCapabilityCodes.OpdEncounterSign,
                cancellationToken))
            return OpdEncounterResult<OpdEncounterDto>.Failure(
                "An active verified clinician identity and OPD encounter signing privilege are required.", 403);
        if (string.IsNullOrWhiteSpace(encounter.ChiefComplaint) ||
            string.IsNullOrWhiteSpace(encounter.Assessment))
            return OpdEncounterResult<OpdEncounterDto>.Failure(
                "Chief complaint and assessment are required before signing.", 400);

        encounter.Status = OpdEncounterStatuses.Signed;
        encounter.SignedAtUtc = DateTimeOffset.UtcNow;
        encounter.SignedByIssuer = actor.Issuer.Trim();
        encounter.SignedBySubject = actor.Subject.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return await GetAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Sign, cancellationToken);
    }

    public async Task<OpdEncounterResult<OpdEncounterDto>> AddAmendmentAsync(
        Guid hospitalId, Guid encounterId, OpdEncounterAmendmentInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return OpdEncounterResult<OpdEncounterDto>.Failure("A validated clinical actor is required.", 401);
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 250 ||
            string.IsNullOrWhiteSpace(input.Content) || input.Content.Trim().Length > 4000)
            return OpdEncounterResult<OpdEncounterDto>.Failure(
                "An amendment reason (1–250 characters) and content (1–4000 characters) are required.", 400);

        var encounter = await FindAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Amend, cancellationToken);
        if (encounter is null)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Encounter not found.", 404);
        if (!await HasEffectiveClinicalPrivilegeAsync(
                actor,
                hospitalId,
                encounter.DepartmentId,
                ClinicianCapabilityCodes.OpdEncounterAmend,
                cancellationToken))
            return OpdEncounterResult<OpdEncounterDto>.Failure(
                "An active verified clinician identity and OPD encounter amendment privilege are required.", 403);
        if (encounter.Status is not (OpdEncounterStatuses.Signed or OpdEncounterStatuses.Closed))
            return OpdEncounterResult<OpdEncounterDto>.Failure("Only a signed encounter can be amended.", 409);

        db.OpdEncounterAmendments.Add(new OpdEncounterAmendment
        {
            EncounterId = encounter.Id,
            HospitalId = encounter.HospitalId,
            DepartmentId = encounter.DepartmentId,
            Reason = input.Reason.Trim(),
            Content = input.Content.Trim(),
            AuthorIssuer = actor.Issuer.Trim(),
            AuthorSubject = actor.Subject.Trim()
        });
        await db.SaveChangesAsync(cancellationToken);
        return await GetAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Amend, cancellationToken);
    }

    public async Task<OpdEncounterResult<OpdEncounterDto>> CloseAsync(
        Guid hospitalId, Guid encounterId, CancellationToken cancellationToken)
    {
        var encounter = await FindAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Manage, cancellationToken);
        if (encounter is null)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Encounter not found.", 404);
        if (encounter.Status != OpdEncounterStatuses.Signed)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Only a signed encounter can be closed.", 409);

        encounter.Status = OpdEncounterStatuses.Closed;
        encounter.ClosedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await GetAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Manage, cancellationToken);
    }

    public async Task<OpdEncounterResult<OpdEncounterDto>> CancelAsync(
        Guid hospitalId, Guid encounterId, string reason, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 250)
            return OpdEncounterResult<OpdEncounterDto>.Failure("A cancellation reason (1–250 characters) is required.", 400);

        var encounter = await FindAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Manage, cancellationToken);
        if (encounter is null)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Encounter not found.", 404);
        if (encounter.Status != OpdEncounterStatuses.InProgress)
            return OpdEncounterResult<OpdEncounterDto>.Failure("Only an unsigned in-progress encounter can be cancelled.", 409);

        encounter.Status = OpdEncounterStatuses.Cancelled;
        encounter.CancellationReason = reason.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return await GetAuthorizedAsync(hospitalId, encounterId, OpdEncounterPermissions.Manage, cancellationToken);
    }

    private async Task<bool> HasEffectiveClinicalPrivilegeAsync(
        OpdEncounterActor actor,
        Guid hospitalId,
        Guid departmentId,
        string capabilityCode,
        CancellationToken cancellationToken)
    {
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty ||
            !IsValidActor(actor) || hospitalId == Guid.Empty || departmentId == Guid.Empty ||
            string.IsNullOrWhiteSpace(capabilityCode))
            return false;

        // The OIDC issuer + subject is the identity key. Email, staff code and
        // ProviderDesignation are deliberately not used for clinician matching.
        var userIdentityId = await db.UserIdentities.AsNoTracking()
            .Where(identity =>
                identity.Issuer == actor.Issuer.Trim() &&
                identity.Subject == actor.Subject.Trim())
            .Select(identity => (Guid?)identity.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!userIdentityId.HasValue)
            return false;

        var hasActiveMembership = await db.TenantMemberships.AsNoTracking().AnyAsync(membership =>
            membership.TenantId == tenantId &&
            membership.UserIdentityId == userIdentityId.Value &&
            membership.Issuer == actor.Issuer.Trim() &&
            membership.Subject == actor.Subject.Trim() &&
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
        // Fail closed for missing or ambiguous active provider links.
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
            staff.TenantId == tenantId && staff.Id == staffProfileId && staff.IsActive,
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
            privilege.CapabilityCode == capabilityCode &&
            privilege.Status == ClinicalPrivilegeStatuses.Active &&
            privilege.ApprovedAtUtc != null &&
            privilege.ApprovedByIssuer != null &&
            privilege.ApprovedBySubject != null &&
            privilege.RevokedAtUtc == null &&
            privilege.EffectiveFrom <= today &&
            (!privilege.EffectiveUntil.HasValue || privilege.EffectiveUntil >= today),
            cancellationToken);
    }

    private async Task<OpdEncounter?> FindAuthorizedAsync(
        Guid hospitalId,
        Guid encounterId,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        var encounter = await db.OpdEncounters.FirstOrDefaultAsync(
            x => x.Id == encounterId && x.HospitalId == hospitalId, cancellationToken);
        return encounter is not null &&
               roleAssignmentContext.CanAccessDepartment(permissionCode, hospitalId, encounter.DepartmentId)
            ? encounter
            : null;
    }

    private static bool IsValidActor(OpdEncounterActor actor) =>
        !string.IsNullOrWhiteSpace(actor.Issuer) && actor.Issuer.Length <= 255 &&
        !string.IsNullOrWhiteSpace(actor.Subject) && actor.Subject.Length <= 255;

    private static bool Exceeds(string? value, int maxLength) => value?.Length > maxLength;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static OpdEncounterDto ToDto(
        OpdEncounter x, IReadOnlyList<OpdEncounterAmendmentDto> amendments) =>
        new(x.Id, x.HospitalId, x.DepartmentId, x.PatientId, x.QueueEntryId, x.Status,
            x.ChiefComplaint, x.History, x.Examination, x.Assessment, x.Plan,
            x.CreatedByIssuer, x.CreatedBySubject, x.StartedAtUtc,
            x.SignedByIssuer, x.SignedBySubject, x.SignedAtUtc, x.ClosedAtUtc,
            x.CancellationReason, amendments);
}
