using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Inpatient;

public sealed class InpatientService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IInpatientService
{
    public async Task<InpatientOperationResult<InpatientAdmissionPage>> ListAsync(
        Guid hospitalId,
        InpatientAdmissionPageRequest request,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || request is null)
            return InpatientOperationResult<InpatientAdmissionPage>.Failure(
                "A valid hospital and admission-list request are required.", 400);

        var status = string.IsNullOrWhiteSpace(request.Status) ? null : request.Status.Trim();
        if (status is not null)
        {
            status = status.ToUpperInvariant() switch
            {
                "ACTIVE" => InpatientAdmissionStatuses.Active,
                "CANCELLED" => InpatientAdmissionStatuses.Cancelled,
                "DISCHARGED" => InpatientAdmissionStatuses.Discharged,
                _ => null
            };

            if (status is null)
                return InpatientOperationResult<InpatientAdmissionPage>.Failure(
                    "Admission status must be Active, Cancelled or Discharged.", 400);
        }

        var readScopes = GetAuthorizedScopes(InpatientPermissions.Read);
        var hasHospitalWideScope = HasHospitalWideScope(readScopes, hospitalId);
        var visibleDepartmentIds = GetDepartmentIds(readScopes, hospitalId);

        // The permission and its scopes must come from the same active role
        // assignment. The legacy membership-scope union is intentionally not
        // used for inpatient patient discovery.
        if (!hasHospitalWideScope && visibleDepartmentIds.Length == 0)
            return InpatientOperationResult<InpatientAdmissionPage>.Failure(
                "Hospital not found.", 404);

        var query = db.InpatientAdmissions.AsNoTracking()
            .Where(admission => admission.HospitalId == hospitalId);

        if (status is not null)
            query = query.Where(admission => admission.Status == status);

        if (!hasHospitalWideScope)
        {
            query = query.Where(admission =>
                db.InpatientBedPlacements.Any(placement =>
                    placement.HospitalId == hospitalId &&
                    placement.AdmissionId == admission.Id &&
                    placement.EndedAtUtc == null &&
                    visibleDepartmentIds.Contains(placement.DepartmentId)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var page = request.SafePage;
        var pageSize = request.SafePageSize;
        var admissions = await query
            .OrderByDescending(admission => admission.AdmittedAtUtc)
            .ThenBy(admission => admission.Id)
            .Skip(request.Skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var admissionIds = admissions.Select(admission => admission.Id).ToArray();
        var placementQuery = db.InpatientBedPlacements.AsNoTracking()
            .Where(placement => placement.HospitalId == hospitalId &&
                                admissionIds.Contains(placement.AdmissionId));

        if (!hasHospitalWideScope)
            placementQuery = placementQuery.Where(
                placement => visibleDepartmentIds.Contains(placement.DepartmentId));

        var placements = await placementQuery
            .OrderBy(placement => placement.StartedAtUtc)
            .ThenBy(placement => placement.Id)
            .ToListAsync(cancellationToken);

        var placementsByAdmission = placements
            .GroupBy(placement => placement.AdmissionId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<InpatientBedPlacement>)group.ToArray());

        var items = admissions.Select(admission =>
        {
            IReadOnlyList<InpatientBedPlacement> history =
                placementsByAdmission.TryGetValue(admission.Id, out var visibleHistory)
                    ? visibleHistory
                    : Array.Empty<InpatientBedPlacement>();
            var current = history.SingleOrDefault(placement => placement.EndedAtUtc is null);
            return ToDto(admission, history, current);
        }).ToArray();

        return InpatientOperationResult<InpatientAdmissionPage>.Success(
            new InpatientAdmissionPage(items, page, pageSize, totalCount));
    }

    public async Task<InpatientOperationResult<InpatientAdmissionDto>> CreateAdmissionAsync(
        Guid hospitalId,
        InpatientAdmissionInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "A validated inpatient actor is required.", 401);
        if (hospitalId == Guid.Empty || input is null || input.PatientId == Guid.Empty)
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "A valid hospital and patient identifier are required.", 400);

        // Admission is hospital-level. Require the operation permission and read
        // permission on one active assignment so the returned DTO is readable
        // without borrowing a scope from another role.
        var admissionScopes = GetAuthorizedScopes(
            InpatientPermissions.Admit,
            InpatientPermissions.Read);
        if (!HasHospitalWideScope(admissionScopes, hospitalId))
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "Hospital not found.", 404);

        // A patient master is not sufficient: the patient must already have an
        // explicit registration at this exact hospital within the current tenant.
        var hasHospitalRegistration = await db.HospitalPatientRegistrations.AnyAsync(
            registration => registration.HospitalId == hospitalId &&
                            registration.PatientId == input.PatientId,
            cancellationToken);
        if (!hasHospitalRegistration)
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "The patient is not registered at the selected hospital.", 404);

        var hasActiveAdmission = await db.InpatientAdmissions.AnyAsync(
            admission => admission.HospitalId == hospitalId &&
                         admission.PatientId == input.PatientId &&
                         admission.Status == InpatientAdmissionStatuses.Active,
            cancellationToken);
        if (hasActiveAdmission)
            return Conflict("The patient already has an active inpatient admission at this hospital.");

        var admission = new InpatientAdmission
        {
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            Status = InpatientAdmissionStatuses.Active,
            AdmittedAtUtc = DateTimeOffset.UtcNow
        };
        db.InpatientAdmissions.Add(admission);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("The admission changed concurrently. Reload and retry.");
        }
        catch (DbUpdateException exception) when (
            FindPostgresError(exception) is { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The filtered unique index is the final arbiter when simultaneous
            // admission requests pass the pre-check at the same time.
            return Conflict("The patient already has an active inpatient admission at this hospital.");
        }
        catch (DbUpdateException exception) when (
            FindPostgresError(exception) is { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // The registration may have become unavailable between validation
            // and persistence. Do not disclose patient or hospital existence.
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "The patient is not registered at the selected hospital.", 404);
        }

        return await GetAsync(hospitalId, admission.Id, cancellationToken);
    }

    public async Task<InpatientOperationResult<InpatientAdmissionDto>> GetAsync(
        Guid hospitalId,
        Guid admissionId,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty)
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "A valid hospital and admission identifier are required.", 400);

        var readScopes = GetAuthorizedScopes(InpatientPermissions.Read);
        var hasHospitalWideScope = HasHospitalWideScope(readScopes, hospitalId);
        var visibleDepartmentIds = GetDepartmentIds(readScopes, hospitalId);
        if (!hasHospitalWideScope && visibleDepartmentIds.Length == 0)
            return NotFound();

        var admission = await db.InpatientAdmissions.AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.Id == admissionId && item.HospitalId == hospitalId,
                cancellationToken);
        if (admission is null)
            return NotFound();

        var placements = await db.InpatientBedPlacements.AsNoTracking()
            .Where(item => item.HospitalId == hospitalId && item.AdmissionId == admissionId)
            .OrderBy(item => item.StartedAtUtc)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);

        var current = placements.SingleOrDefault(item => item.EndedAtUtc is null);
        if (!hasHospitalWideScope)
        {
            // Department-scoped access requires the current placement to be in a
            // department covered by an assignment that also grants inpatient.read.
            // Unplaced admissions are intentionally not visible to department-only readers.
            if (current is null ||
                !HasDepartmentScope(readScopes, hospitalId, current.DepartmentId))
                return NotFound();

            // Never disclose movement history from departments outside the same
            // permission-authorized scope.
            placements = placements
                .Where(item => HasDepartmentScope(readScopes, hospitalId, item.DepartmentId))
                .ToList();
        }

        var visibleCurrent = placements.SingleOrDefault(item => item.EndedAtUtc is null);
        return InpatientOperationResult<InpatientAdmissionDto>.Success(ToDto(admission, placements, visibleCurrent));
    }

    public async Task<InpatientOperationResult<InpatientAdmissionDto>> AssignBedAsync(
        Guid hospitalId,
        Guid admissionId,
        InpatientBedLocation location,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "A validated inpatient actor is required.", 401);
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !IsValidLocation(location))
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "A valid hospital, admission and bed location are required.", 400);

        // The same assignment must authorize both bed placement and reading
        // the admission returned by this operation.
        var bedAssignScopes = GetAuthorizedScopes(
            InpatientPermissions.BedAssign,
            InpatientPermissions.Read);
        if (!HasDepartmentScope(bedAssignScopes, hospitalId, location.DepartmentId))
            return NotFound();

        var admission = await db.InpatientAdmissions.FirstOrDefaultAsync(
            item => item.Id == admissionId && item.HospitalId == hospitalId,
            cancellationToken);
        if (admission is null)
            return NotFound();

        var currentPlacement = await db.InpatientBedPlacements.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.AdmissionId == admissionId &&
                        item.HospitalId == hospitalId &&
                        item.EndedAtUtc == null,
                cancellationToken);

        // A department-scoped caller must be authorized for an existing
        // placement before the service discloses the admission's lifecycle state.
        if (!HasHospitalWideScope(bedAssignScopes, hospitalId) &&
            ((currentPlacement is null &&
              admission.Status != InpatientAdmissionStatuses.Active) ||
             (currentPlacement is not null &&
              !HasDepartmentScope(bedAssignScopes, hospitalId, currentPlacement.DepartmentId))))
            return NotFound();

        if (admission.Status != InpatientAdmissionStatuses.Active)
            return Conflict("A bed can only be assigned to an active inpatient admission.");

        if (currentPlacement is not null)
            return Conflict("The admission already has an active bed placement. Use the transfer operation.");

        var destination = await ResolveBedAsync(hospitalId, location, cancellationToken);
        if (destination is null)
            return NotFound();
        if (!HasDepartmentScope(bedAssignScopes, hospitalId, destination.DepartmentId))
            return NotFound();
        if (!destination.IsActive)
            return Conflict("The selected bed is inactive.");

        var now = DateTimeOffset.UtcNow;
        var targetBed = await db.Beds.FirstOrDefaultAsync(b => b.Id == destination.BedId, cancellationToken);
        if (targetBed is not null)
        {
            if (targetBed.OperationalStatus is BedOperationalStatuses.OutOfService or BedOperationalStatuses.Cleaning)
                return Conflict($"The selected bed is currently {targetBed.OperationalStatus} and cannot be assigned.");
            if (targetBed.OperationalStatus == BedOperationalStatuses.Blocked)
            {
                if (!location.OverrideBlocked || string.IsNullOrWhiteSpace(location.OverrideReason) ||
                    !roleAssignments.CanManageDepartment(InpatientPermissions.BedBlockedOverride, hospitalId, destination.DepartmentId))
                    return Conflict("The selected bed is Blocked; an explicit blocked-bed override permission and reason are required.");
            }
            var prev = targetBed.OperationalStatus;
            targetBed.OperationalStatus = BedOperationalStatuses.Occupied;
            targetBed.OperationalStatusReason = location.OverrideBlocked ? location.OverrideReason?.Trim() : "Assigned to admission";
            targetBed.OperationalStatusUpdatedAtUtc = now;
            targetBed.OperationalStatusUpdatedByIssuer = actor.Issuer.Trim();
            targetBed.OperationalStatusUpdatedBySubject = actor.Subject.Trim();
            db.InpatientBedLifecycleAudits.Add(new InpatientBedLifecycleAudit
            {
                TenantId = admission.TenantId,
                HospitalId = hospitalId,
                DepartmentId = destination.DepartmentId,
                WardId = destination.WardId,
                RoomId = destination.RoomId,
                BedId = destination.BedId,
                AdmissionId = admissionId,
                EventType = prev == BedOperationalStatuses.Blocked ? InpatientBedLifecycleEventTypes.BlockedOverrideAssigned : InpatientBedLifecycleEventTypes.Occupied,
                PreviousStatus = prev,
                NewStatus = BedOperationalStatuses.Occupied,
                Reason = location.OverrideBlocked ? location.OverrideReason!.Trim() : "Bed assigned to admission",
                IsBlockedOverride = prev == BedOperationalStatuses.Blocked,
                ActorIssuer = actor.Issuer.Trim(),
                ActorSubject = actor.Subject.Trim(),
                OccurredAtUtc = now
            });
        }

        db.InpatientBedPlacements.Add(new InpatientBedPlacement
        {
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            DepartmentId = destination.DepartmentId,
            WardId = destination.WardId,
            RoomId = destination.RoomId,
            BedId = destination.BedId,
            StartedAtUtc = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("The admission changed concurrently. Reload and retry.");
        }
        catch (DbUpdateException exception) when (IsPlacementConstraintViolation(exception))
        {
            return Conflict("The admission or selected bed has already received an active placement.");
        }

        return await GetAsync(hospitalId, admissionId, cancellationToken);
    }

    public async Task<InpatientOperationResult<InpatientAdmissionDto>> TransferBedAsync(
        Guid hospitalId,
        Guid admissionId,
        InpatientBedTransferInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "A validated inpatient actor is required.", 401);
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || input is null ||
            !IsValidLocation(input.Destination) ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 250)
            return InpatientOperationResult<InpatientAdmissionDto>.Failure(
                "A valid destination bed and transfer reason (1–250 characters) are required.", 400);

        // A transfer reads and changes both the source and destination placement.
        // Require transfer + read on one assignment and prove that it covers the
        // hospital/department context before loading the admission.
        var transferScopes = GetAuthorizedScopes(
            InpatientPermissions.BedTransfer,
            InpatientPermissions.Read);
        var hasHospitalWideScope = HasHospitalWideScope(transferScopes, hospitalId);
        if (!hasHospitalWideScope &&
            GetDepartmentIds(transferScopes, hospitalId).Length == 0)
            return NotFound();

        var admission = await db.InpatientAdmissions.FirstOrDefaultAsync(
            item => item.Id == admissionId && item.HospitalId == hospitalId,
            cancellationToken);
        if (admission is null)
            return NotFound();

        var current = await db.InpatientBedPlacements.FirstOrDefaultAsync(
            item => item.AdmissionId == admissionId && item.HospitalId == hospitalId &&
                    item.EndedAtUtc == null,
            cancellationToken);

        // A department-scoped caller must be authorized for the current placement
        // before the service discloses admission status or placement state.
        if (!hasHospitalWideScope &&
            (current is null ||
             !HasDepartmentScope(transferScopes, hospitalId, current.DepartmentId)))
            return NotFound();

        if (admission.Status != InpatientAdmissionStatuses.Active)
            return Conflict("Only an active inpatient admission can be transferred.");
        if (current is null)
            return Conflict("The admission has no active bed placement to transfer.");

        var destination = await ResolveBedAsync(hospitalId, input.Destination, cancellationToken);
        if (destination is null)
            return NotFound();
        if (!HasDepartmentScope(transferScopes, hospitalId, destination.DepartmentId))
            return NotFound();
        if (!destination.IsActive)
            return Conflict("The selected destination bed is inactive.");
        if (destination.BedId == current.BedId)
            return Conflict("The destination bed is already the current bed.");

        var transferAtUtc = DateTimeOffset.UtcNow;
        if (transferAtUtc <= current.StartedAtUtc)
            transferAtUtc = current.StartedAtUtc.AddTicks(1);

        current.EndedAtUtc = transferAtUtc;
        current.EndReason = input.Reason.Trim();
        db.InpatientBedPlacements.Add(new InpatientBedPlacement
        {
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            DepartmentId = destination.DepartmentId,
            WardId = destination.WardId,
            RoomId = destination.RoomId,
            BedId = destination.BedId,
            StartedAtUtc = transferAtUtc
        });

        try
        {
            // One SaveChanges call persists the old placement closure and the new
            // placement creation atomically. The filtered unique indexes arbitrate
            // concurrent transfers and bed occupancy in PostgreSQL.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("The current bed placement changed concurrently. Reload and retry.");
        }
        catch (DbUpdateException exception) when (IsPlacementConstraintViolation(exception))
        {
            return Conflict("The destination bed or inpatient placement changed concurrently.");
        }

        return await GetAsync(hospitalId, admissionId, cancellationToken);
    }

    private IReadOnlyList<OrganizationScope> GetAuthorizedScopes(params string[] permissionCodes)
    {
        // TenantContextMiddleware initializes this immutable snapshot from the
        // persisted active assignments for the same X-Tenant-ID request context.
        // Direct/uninitialized or mismatched contexts fail closed.
        if (!roleAssignments.IsInitialized ||
            !roleAssignments.TenantId.HasValue ||
            roleAssignments.TenantId.Value != db.CurrentTenantId)
            return Array.Empty<OrganizationScope>();

        return roleAssignments.GetAuthorizedScopes(permissionCodes);
    }

    private static bool HasHospitalWideScope(
        IReadOnlyList<OrganizationScope> scopes,
        Guid hospitalId) =>
        scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant) ||
        scopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Hospital &&
            scope.HospitalId == hospitalId);

    private static Guid[] GetDepartmentIds(
        IReadOnlyList<OrganizationScope> scopes,
        Guid hospitalId) =>
        scopes
            .Where(scope =>
                scope.ScopeType == OrganizationScopeTypes.Department &&
                scope.HospitalId == hospitalId &&
                scope.DepartmentId.HasValue)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

    private static bool HasDepartmentScope(
        IReadOnlyList<OrganizationScope> scopes,
        Guid hospitalId,
        Guid departmentId) =>
        HasHospitalWideScope(scopes, hospitalId) ||
        scopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Department &&
            scope.HospitalId == hospitalId &&
            scope.DepartmentId == departmentId);

    private async Task<ResolvedBed?> ResolveBedAsync(
        Guid hospitalId,
        InpatientBedLocation location,
        CancellationToken cancellationToken)
    {
        return await (
            from bed in db.Beds.AsNoTracking()
            join room in db.Rooms.AsNoTracking()
                on new { bed.TenantId, ParentId = bed.RoomId }
                equals new { room.TenantId, ParentId = room.Id }
            join ward in db.Wards.AsNoTracking()
                on new { room.TenantId, ParentId = room.WardId }
                equals new { ward.TenantId, ParentId = ward.Id }
            join department in db.Departments.AsNoTracking()
                on new { ward.TenantId, ParentId = ward.DepartmentId }
                equals new { department.TenantId, ParentId = department.Id }
            where department.HospitalId == hospitalId &&
                  department.Id == location.DepartmentId &&
                  ward.Id == location.WardId &&
                  room.Id == location.RoomId &&
                  bed.Id == location.BedId
            select new ResolvedBed(
                department.Id,
                ward.Id,
                room.Id,
                bed.Id,
                bed.IsActive))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private static InpatientAdmissionDto ToDto(
        InpatientAdmission admission,
        IReadOnlyList<InpatientBedPlacement> placements,
        InpatientBedPlacement? currentPlacement)
    {
        var history = placements.Select(ToDto).ToArray();
        var current = currentPlacement is null ? null : ToDto(currentPlacement);
        return new InpatientAdmissionDto(
            admission.Id,
            admission.HospitalId,
            admission.PatientId,
            admission.Status,
            admission.AdmittedAtUtc,
            admission.CancelledAtUtc,
            admission.DischargedAtUtc,
            current,
            history);
    }

    private static InpatientBedPlacementDto ToDto(InpatientBedPlacement placement) =>
        new(
            placement.Id,
            placement.AdmissionId,
            placement.HospitalId,
            new InpatientBedLocation(
                placement.DepartmentId,
                placement.WardId,
                placement.RoomId,
                placement.BedId),
            placement.StartedAtUtc,
            placement.EndedAtUtc,
            placement.EndReason);

    private static bool IsValidActor(InpatientActor? actor) =>
        actor is not null &&
        !string.IsNullOrWhiteSpace(actor.Issuer) &&
        actor.Issuer.Trim().Length <= 255 &&
        !string.IsNullOrWhiteSpace(actor.Subject) &&
        actor.Subject.Trim().Length <= 255;

    private static bool IsValidLocation(InpatientBedLocation? location) =>
        location is not null &&
        location.DepartmentId != Guid.Empty &&
        location.WardId != Guid.Empty &&
        location.RoomId != Guid.Empty &&
        location.BedId != Guid.Empty;

    private static bool IsPlacementConstraintViolation(DbUpdateException exception) =>
        FindPostgresError(exception) is { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation };

    private static PostgresException? FindPostgresError(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is PostgresException postgresException)
                return postgresException;

        return null;
    }

    private static InpatientOperationResult<InpatientAdmissionDto> NotFound() =>
        InpatientOperationResult<InpatientAdmissionDto>.Failure("Inpatient admission not found.", 404);

    public async Task<InpatientOperationResult<InpatientAdmissionDto>> CancelAdmissionAsync(
        Guid hospitalId,
        Guid admissionId,
        InpatientAdmissionCancelInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return InpatientOperationResult<InpatientAdmissionDto>.Failure("A validated inpatient actor is required.", 401);
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || input is null ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 300)
            return InpatientOperationResult<InpatientAdmissionDto>.Failure("A valid cancellation reason (1-300 characters) is required.", 400);

        var scopes = GetAuthorizedScopes(InpatientPermissions.CancelAdmission, InpatientPermissions.Read);
        if (!HasHospitalWideScope(scopes, hospitalId) && GetDepartmentIds(scopes, hospitalId).Length == 0)
            return NotFound();

        var admission = await db.InpatientAdmissions.FirstOrDefaultAsync(
            a => a.Id == admissionId && a.HospitalId == hospitalId, cancellationToken);
        if (admission is null)
            return NotFound();

        var currentPlacement = await db.InpatientBedPlacements.FirstOrDefaultAsync(
            p => p.AdmissionId == admissionId && p.HospitalId == hospitalId && p.EndedAtUtc == null, cancellationToken);

        if (!HasHospitalWideScope(scopes, hospitalId) &&
            (currentPlacement is null || !HasDepartmentScope(scopes, hospitalId, currentPlacement.DepartmentId)))
            return NotFound();

        if (admission.Status != InpatientAdmissionStatuses.Active)
            return Conflict("Only active admissions can be cancelled.");

        var now = DateTimeOffset.UtcNow;
        var reason = input.Reason.Trim();
        admission.Status = InpatientAdmissionStatuses.Cancelled;
        admission.CancelledAtUtc = now;
        admission.CancelledByIssuer = actor.Issuer.Trim();
        admission.CancelledBySubject = actor.Subject.Trim();
        admission.CancellationReason = reason;

        if (currentPlacement is not null)
        {
            currentPlacement.EndedAtUtc = now;
            currentPlacement.EndReason = $"Admission cancelled: {reason}";
            var bed = await db.Beds.FirstOrDefaultAsync(b => b.Id == currentPlacement.BedId, cancellationToken);
            if (bed is not null)
            {
                var prev = bed.OperationalStatus;
                bed.OperationalStatus = BedOperationalStatuses.Cleaning;
                bed.OperationalStatusReason = "Admission cancelled";
                bed.OperationalStatusUpdatedAtUtc = now;
                bed.OperationalStatusUpdatedByIssuer = actor.Issuer.Trim();
                bed.OperationalStatusUpdatedBySubject = actor.Subject.Trim();
                db.InpatientBedLifecycleAudits.Add(new InpatientBedLifecycleAudit
                {
                    TenantId = admission.TenantId,
                    HospitalId = hospitalId,
                    DepartmentId = currentPlacement.DepartmentId,
                    WardId = currentPlacement.WardId,
                    RoomId = currentPlacement.RoomId,
                    BedId = currentPlacement.BedId,
                    AdmissionId = admission.Id,
                    EventType = InpatientBedLifecycleEventTypes.CancelledReleased,
                    PreviousStatus = prev,
                    NewStatus = BedOperationalStatuses.Cleaning,
                    Reason = reason,
                    IsBlockedOverride = false,
                    ActorIssuer = actor.Issuer.Trim(),
                    ActorSubject = actor.Subject.Trim(),
                    OccurredAtUtc = now
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(hospitalId, admissionId, cancellationToken);
    }

    public async Task<InpatientOperationResult<InpatientAdmissionDto>> DischargeAdmissionAsync(
        Guid hospitalId,
        Guid admissionId,
        InpatientAdmissionDischargeInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return InpatientOperationResult<InpatientAdmissionDto>.Failure("A validated inpatient actor is required.", 401);
        var disposition = InpatientDischargeDispositions.Normalize(input?.Disposition);
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || input is null || disposition is null ||
            string.IsNullOrWhiteSpace(input.Summary) || input.Summary.Trim().Length > 2000)
            return InpatientOperationResult<InpatientAdmissionDto>.Failure("Valid discharge disposition and summary (1-2000 chars) are required.", 400);

        var scopes = GetAuthorizedScopes(InpatientPermissions.Discharge, InpatientPermissions.Read);
        if (!HasHospitalWideScope(scopes, hospitalId) && GetDepartmentIds(scopes, hospitalId).Length == 0)
            return NotFound();

        var admission = await db.InpatientAdmissions.FirstOrDefaultAsync(
            a => a.Id == admissionId && a.HospitalId == hospitalId, cancellationToken);
        if (admission is null)
            return NotFound();

        var currentPlacement = await db.InpatientBedPlacements.FirstOrDefaultAsync(
            p => p.AdmissionId == admissionId && p.HospitalId == hospitalId && p.EndedAtUtc == null, cancellationToken);

        if (!HasHospitalWideScope(scopes, hospitalId) &&
            (currentPlacement is null || !HasDepartmentScope(scopes, hospitalId, currentPlacement.DepartmentId)))
            return NotFound();

        if (admission.Status != InpatientAdmissionStatuses.Active)
            return Conflict("Only active admissions can be discharged.");

        var now = DateTimeOffset.UtcNow;
        admission.Status = InpatientAdmissionStatuses.Discharged;
        admission.DischargedAtUtc = now;
        admission.DischargedByIssuer = actor.Issuer.Trim();
        admission.DischargedBySubject = actor.Subject.Trim();
        admission.DischargeDisposition = disposition;
        admission.DischargeSummary = input.Summary.Trim();
        admission.ClinicalDischargeClearedAtUtc = now;
        admission.BillingSettlementStatus ??= InpatientBillingSettlementStatuses.PendingSettlement;

        if (currentPlacement is not null)
        {
            currentPlacement.EndedAtUtc = now;
            currentPlacement.EndReason = $"Clinical discharge ({disposition})";
            var bed = await db.Beds.FirstOrDefaultAsync(b => b.Id == currentPlacement.BedId, cancellationToken);
            if (bed is not null)
            {
                var prev = bed.OperationalStatus;
                bed.OperationalStatus = BedOperationalStatuses.Cleaning;
                bed.OperationalStatusReason = $"Discharged ({disposition}) - cleaning required";
                bed.OperationalStatusUpdatedAtUtc = now;
                bed.OperationalStatusUpdatedByIssuer = actor.Issuer.Trim();
                bed.OperationalStatusUpdatedBySubject = actor.Subject.Trim();
                db.InpatientBedLifecycleAudits.Add(new InpatientBedLifecycleAudit
                {
                    TenantId = admission.TenantId,
                    HospitalId = hospitalId,
                    DepartmentId = currentPlacement.DepartmentId,
                    WardId = currentPlacement.WardId,
                    RoomId = currentPlacement.RoomId,
                    BedId = currentPlacement.BedId,
                    AdmissionId = admission.Id,
                    EventType = InpatientBedLifecycleEventTypes.DischargeReleased,
                    PreviousStatus = prev,
                    NewStatus = BedOperationalStatuses.Cleaning,
                    Reason = $"Clinical discharge ({disposition})",
                    IsBlockedOverride = false,
                    ActorIssuer = actor.Issuer.Trim(),
                    ActorSubject = actor.Subject.Trim(),
                    OccurredAtUtc = now
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(hospitalId, admissionId, cancellationToken);
    }

    private static InpatientOperationResult<InpatientAdmissionDto> Conflict(string error) =>
        InpatientOperationResult<InpatientAdmissionDto>.Failure(error, 409);

    private sealed record ResolvedBed(
        Guid DepartmentId,
        Guid WardId,
        Guid RoomId,
        Guid BedId,
        bool IsActive);
}
