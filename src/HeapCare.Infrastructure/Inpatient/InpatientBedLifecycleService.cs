using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Inpatient;

public sealed class InpatientBedLifecycleService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IInpatientBedLifecycleService
{
    public async Task<InpatientOperationResult<WardOccupancySummaryResponse>> GetWardOccupancySummaryAsync(
        Guid hospitalId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !CanReadBedBoard(hospitalId))
            return InpatientOperationResult<WardOccupancySummaryResponse>.Failure("Hospital not found.", 404);

        var rows = await (
            from bed in db.Beds.AsNoTracking()
            join room in db.Rooms.AsNoTracking() on new { bed.TenantId, Id = bed.RoomId } equals new { room.TenantId, Id = room.Id }
            join ward in db.Wards.AsNoTracking() on new { room.TenantId, Id = room.WardId } equals new { ward.TenantId, Id = ward.Id }
            join dept in db.Departments.AsNoTracking() on new { ward.TenantId, Id = ward.DepartmentId } equals new { dept.TenantId, Id = dept.Id }
            where dept.HospitalId == hospitalId
            select new { DeptId = dept.Id, DeptName = dept.Name, WardId = ward.Id, WardName = ward.Name, bed.OperationalStatus })
            .ToListAsync(cancellationToken);

        var wards = rows
            .GroupBy(x => new { x.DeptId, x.DeptName, x.WardId, x.WardName })
            .Select(g => new WardOccupancySummaryItemDto(
                g.Key.DeptId,
                g.Key.DeptName,
                g.Key.WardId,
                g.Key.WardName,
                g.Count(),
                g.Count(x => x.OperationalStatus == BedOperationalStatuses.Available),
                g.Count(x => x.OperationalStatus == BedOperationalStatuses.Reserved),
                g.Count(x => x.OperationalStatus == BedOperationalStatuses.Occupied),
                g.Count(x => x.OperationalStatus == BedOperationalStatuses.Cleaning),
                g.Count(x => x.OperationalStatus == BedOperationalStatuses.Blocked),
                g.Count(x => x.OperationalStatus == BedOperationalStatuses.OutOfService)))
            .OrderBy(w => w.DepartmentName)
            .ThenBy(w => w.WardName)
            .ToList();

        return InpatientOperationResult<WardOccupancySummaryResponse>.Success(
            new WardOccupancySummaryResponse(hospitalId, DateTimeOffset.UtcNow, wards));
    }

    public async Task<InpatientOperationResult<InpatientBedOperationalPage>> ListOperationalBedsAsync(
        Guid hospitalId, Guid? wardId, string? operationalStatus, InpatientBedBoardPageRequest request, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || request is null || !CanReadBedBoard(hospitalId))
            return InpatientOperationResult<InpatientBedOperationalPage>.Failure("Hospital not found.", 404);

        var query =
            from bed in db.Beds.AsNoTracking()
            join room in db.Rooms.AsNoTracking() on new { bed.TenantId, Id = bed.RoomId } equals new { room.TenantId, Id = room.Id }
            join ward in db.Wards.AsNoTracking() on new { room.TenantId, Id = room.WardId } equals new { ward.TenantId, Id = ward.Id }
            join dept in db.Departments.AsNoTracking() on new { ward.TenantId, Id = ward.DepartmentId } equals new { dept.TenantId, Id = dept.Id }
            where dept.HospitalId == hospitalId
            select new { Dept = dept, Ward = ward, Room = room, Bed = bed };

        if (wardId is Guid wId && wId != Guid.Empty)
            query = query.Where(x => x.Ward.Id == wId);
        if (!string.IsNullOrWhiteSpace(operationalStatus))
            query = query.Where(x => x.Bed.OperationalStatus == operationalStatus.Trim());

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.Dept.Name)
            .ThenBy(x => x.Ward.Name)
            .ThenBy(x => x.Room.Name)
            .ThenBy(x => x.Bed.Number)
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .Select(x => new
            {
                x.Dept.Id,
                DeptName = x.Dept.Name,
                WardId = x.Ward.Id,
                WardName = x.Ward.Name,
                RoomId = x.Room.Id,
                RoomName = x.Room.Name,
                BedId = x.Bed.Id,
                x.Bed.Number,
                x.Bed.IsActive,
                x.Bed.OperationalStatus,
                x.Bed.OperationalStatusReason,
                x.Bed.OperationalStatusUpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var bedIds = items.Select(i => i.BedId).ToArray();
        var activeRes = await db.InpatientBedReservations.AsNoTracking()
            .Where(r => r.HospitalId == hospitalId && bedIds.Contains(r.BedId) && r.Status == InpatientBedReservationStatuses.Active)
            .ToDictionaryAsync(r => r.BedId, cancellationToken);

        var result = items.Select(i =>
        {
            activeRes.TryGetValue(i.BedId, out var res);
            return new InpatientBedOperationalItemDto(
                i.Id, i.DeptName, i.WardId, i.WardName, i.RoomId, i.RoomName, i.BedId, i.Number,
                i.IsActive, i.OperationalStatus == BedOperationalStatuses.Occupied,
                i.OperationalStatus, i.OperationalStatusReason, i.OperationalStatusUpdatedAtUtc,
                res?.Id, res?.ExpiresAtUtc);
        }).ToList();

        return InpatientOperationResult<InpatientBedOperationalPage>.Success(
            new InpatientBedOperationalPage(result, request.SafePage, request.SafePageSize, total));
    }

    public async Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> ReserveBedAsync(
        Guid hospitalId, Guid bedId, InpatientBedReservationInput input, InpatientActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || bedId == Guid.Empty ||
            !roleAssignments.CanManageHospital(InpatientPermissions.BedReserve, hospitalId))
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Bed not found.", 404);
        if (input is null || input.HoldMinutes is < 5 or > 1440 || string.IsNullOrWhiteSpace(input.Reason))
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("HoldMinutes (5-1440) and reason are required.", 400);

        var resolved = await LoadBedAsync(hospitalId, bedId, cancellationToken);
        if (resolved is null) return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Bed not found.", 404);
        var (bed, room, ward, dept) = resolved.Value;
        if (!bed.IsActive || bed.OperationalStatus != BedOperationalStatuses.Available)
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Only active Available beds can be reserved.", 409);

        var now = DateTimeOffset.UtcNow;
        var res = new InpatientBedReservation
        {
            TenantId = bed.TenantId,
            HospitalId = hospitalId,
            DepartmentId = dept.Id,
            WardId = ward.Id,
            RoomId = room.Id,
            BedId = bed.Id,
            PatientId = input.PatientId,
            AdmissionId = input.AdmissionId,
            Status = InpatientBedReservationStatuses.Active,
            ReservedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(input.HoldMinutes),
            Reason = input.Reason.Trim(),
            ReservedByIssuer = actor.Issuer.Trim(),
            ReservedBySubject = actor.Subject.Trim()
        };
        db.InpatientBedReservations.Add(res);
        bed.OperationalStatus = BedOperationalStatuses.Reserved;
        bed.OperationalStatusReason = input.Reason.Trim();
        bed.OperationalStatusUpdatedAtUtc = now;
        bed.OperationalStatusUpdatedByIssuer = actor.Issuer.Trim();
        bed.OperationalStatusUpdatedBySubject = actor.Subject.Trim();
        AddAudit(bed.TenantId, hospitalId, dept.Id, ward.Id, room.Id, bed.Id, input.AdmissionId, res.Id,
            InpatientBedLifecycleEventTypes.Reserved, BedOperationalStatuses.Available, BedOperationalStatuses.Reserved,
            input.Reason.Trim(), actor, now);
        await db.SaveChangesAsync(cancellationToken);

        return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Success(MapLifecycleDto(hospitalId, dept.Id, ward.Id, room.Id, bed, res));
    }

    public async Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> ReleaseReservationAsync(
        Guid hospitalId, Guid bedId, InpatientBedReasonInput input, InpatientActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || bedId == Guid.Empty ||
            !roleAssignments.CanManageHospital(InpatientPermissions.BedReserve, hospitalId))
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Bed not found.", 404);
        if (input is null || string.IsNullOrWhiteSpace(input.Reason))
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Release reason is required.", 400);

        var resolved = await LoadBedAsync(hospitalId, bedId, cancellationToken);
        if (resolved is null) return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Bed not found.", 404);
        var (bed, room, ward, dept) = resolved.Value;
        if (bed.OperationalStatus != BedOperationalStatuses.Reserved)
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Bed is not reserved.", 409);

        var now = DateTimeOffset.UtcNow;
        var res = await db.InpatientBedReservations.FirstOrDefaultAsync(
            r => r.HospitalId == hospitalId && r.BedId == bedId && r.Status == InpatientBedReservationStatuses.Active, cancellationToken);
        if (res is not null)
        {
            res.Status = InpatientBedReservationStatuses.Released;
            res.ReleasedAtUtc = now;
            res.ReleaseReason = input.Reason.Trim();
            res.ReleasedByIssuer = actor.Issuer.Trim();
            res.ReleasedBySubject = actor.Subject.Trim();
        }
        bed.OperationalStatus = BedOperationalStatuses.Available;
        bed.OperationalStatusReason = input.Reason.Trim();
        bed.OperationalStatusUpdatedAtUtc = now;
        AddAudit(bed.TenantId, hospitalId, dept.Id, ward.Id, room.Id, bed.Id, res?.AdmissionId, res?.Id,
            InpatientBedLifecycleEventTypes.ReservationReleased, BedOperationalStatuses.Reserved, BedOperationalStatuses.Available,
            input.Reason.Trim(), actor, now);
        await db.SaveChangesAsync(cancellationToken);

        return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Success(MapLifecycleDto(hospitalId, dept.Id, ward.Id, room.Id, bed, null));
    }

    public Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> CompleteCleaningAsync(
        Guid hospitalId, Guid bedId, InpatientBedReasonInput input, InpatientActor actor, CancellationToken cancellationToken) =>
        TransitionBedAsync(hospitalId, bedId, InpatientPermissions.BedHousekeeping,
            BedOperationalStatuses.Cleaning, BedOperationalStatuses.Available,
            InpatientBedLifecycleEventTypes.CleaningCompleted, input, actor, cancellationToken);

    public Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> BlockBedAsync(
        Guid hospitalId, Guid bedId, InpatientBedReasonInput input, InpatientActor actor, CancellationToken cancellationToken) =>
        TransitionBedAsync(hospitalId, bedId, InpatientPermissions.BedBlockManage,
            BedOperationalStatuses.Available, BedOperationalStatuses.Blocked,
            InpatientBedLifecycleEventTypes.Blocked, input, actor, cancellationToken);

    public Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> UnblockBedAsync(
        Guid hospitalId, Guid bedId, InpatientBedReasonInput input, InpatientActor actor, CancellationToken cancellationToken) =>
        TransitionBedAsync(hospitalId, bedId, InpatientPermissions.BedBlockManage,
            BedOperationalStatuses.Blocked, BedOperationalStatuses.Available,
            InpatientBedLifecycleEventTypes.Unblocked, input, actor, cancellationToken);

    public Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> MarkOutOfServiceAsync(
        Guid hospitalId, Guid bedId, InpatientBedReasonInput input, InpatientActor actor, CancellationToken cancellationToken) =>
        TransitionBedAsync(hospitalId, bedId, InpatientPermissions.BedBlockManage,
            BedOperationalStatuses.Available, BedOperationalStatuses.OutOfService,
            InpatientBedLifecycleEventTypes.OutOfService, input, actor, cancellationToken);

    public Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> ReturnToServiceAsync(
        Guid hospitalId, Guid bedId, InpatientBedReasonInput input, InpatientActor actor, CancellationToken cancellationToken) =>
        TransitionBedAsync(hospitalId, bedId, InpatientPermissions.BedBlockManage,
            BedOperationalStatuses.OutOfService, BedOperationalStatuses.Available,
            InpatientBedLifecycleEventTypes.ReturnedToService, input, actor, cancellationToken);

    private async Task<InpatientOperationResult<InpatientBedLifecycleStatusDto>> TransitionBedAsync(
        Guid hospitalId, Guid bedId, string permission, string expectedFrom, string targetTo,
        string eventType, InpatientBedReasonInput input, InpatientActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || bedId == Guid.Empty || !roleAssignments.CanManageHospital(permission, hospitalId))
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Bed not found.", 404);
        if (input is null || string.IsNullOrWhiteSpace(input.Reason))
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Reason is required.", 400);

        var resolved = await LoadBedAsync(hospitalId, bedId, cancellationToken);
        if (resolved is null) return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure("Bed not found.", 404);
        var (bed, room, ward, dept) = resolved.Value;
        if (bed.OperationalStatus != expectedFrom)
            return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Failure($"Bed must be in {expectedFrom} state to transition to {targetTo}.", 409);

        var now = DateTimeOffset.UtcNow;
        bed.OperationalStatus = targetTo;
        bed.OperationalStatusReason = input.Reason.Trim();
        bed.OperationalStatusUpdatedAtUtc = now;
        bed.OperationalStatusUpdatedByIssuer = actor.Issuer.Trim();
        bed.OperationalStatusUpdatedBySubject = actor.Subject.Trim();
        AddAudit(bed.TenantId, hospitalId, dept.Id, ward.Id, room.Id, bed.Id, null, null, eventType, expectedFrom, targetTo, input.Reason.Trim(), actor, now);
        await db.SaveChangesAsync(cancellationToken);

        return InpatientOperationResult<InpatientBedLifecycleStatusDto>.Success(MapLifecycleDto(hospitalId, dept.Id, ward.Id, room.Id, bed, null));
    }

    private bool CanReadBedBoard(Guid hospitalId) =>
        roleAssignments.CanAccessHospital(InpatientPermissions.Read, hospitalId) ||
        roleAssignments.CanAccessHospital(InpatientPermissions.BedBoardRead, hospitalId) ||
        roleAssignments.CanAccessHospital(InpatientPermissions.BedReserve, hospitalId) ||
        roleAssignments.CanAccessHospital(InpatientPermissions.BedHousekeeping, hospitalId) ||
        roleAssignments.CanAccessHospital(InpatientPermissions.BedBlockManage, hospitalId);

    private async Task<(Bed Bed, Room Room, Ward Ward, Department Dept)?> LoadBedAsync(
        Guid hospitalId, Guid bedId, CancellationToken cancellationToken)
    {
        var row = await (
            from bed in db.Beds
            join room in db.Rooms on new { bed.TenantId, Id = bed.RoomId } equals new { room.TenantId, Id = room.Id }
            join ward in db.Wards on new { room.TenantId, Id = room.WardId } equals new { ward.TenantId, Id = ward.Id }
            join dept in db.Departments on new { ward.TenantId, Id = ward.DepartmentId } equals new { dept.TenantId, Id = dept.Id }
            where dept.HospitalId == hospitalId && bed.Id == bedId
            select new { bed, room, ward, dept })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.bed, row.room, row.ward, row.dept);
    }

    private void AddAudit(Guid tenantId, Guid hospitalId, Guid deptId, Guid wardId, Guid roomId, Guid bedId,
        Guid? admissionId, Guid? resId, string eventType, string prev, string next, string reason,
        InpatientActor actor, DateTimeOffset now) =>
        db.InpatientBedLifecycleAudits.Add(new InpatientBedLifecycleAudit
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            DepartmentId = deptId,
            WardId = wardId,
            RoomId = roomId,
            BedId = bedId,
            AdmissionId = admissionId,
            ReservationId = resId,
            EventType = eventType,
            PreviousStatus = prev,
            NewStatus = next,
            Reason = reason,
            IsBlockedOverride = false,
            ActorIssuer = actor.Issuer.Trim(),
            ActorSubject = actor.Subject.Trim(),
            OccurredAtUtc = now
        });

    private static InpatientBedLifecycleStatusDto MapLifecycleDto(
        Guid hospitalId, Guid deptId, Guid wardId, Guid roomId, Bed bed, InpatientBedReservation? res) =>
        new(bed.Id, hospitalId, deptId, wardId, roomId, bed.Number, bed.IsActive,
            bed.OperationalStatus, bed.OperationalStatusReason, bed.OperationalStatusUpdatedAtUtc,
            res is null ? null : new InpatientBedReservationDto(
                res.Id, hospitalId, deptId, wardId, roomId, bed.Id, res.PatientId, res.AdmissionId,
                res.Status, res.ReservedAtUtc, res.ExpiresAtUtc, res.ReleasedAtUtc, res.FulfilledAtUtc,
                res.Reason, res.ReleaseReason));
}
