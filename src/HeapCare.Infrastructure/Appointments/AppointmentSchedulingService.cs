using HeapCare.Application.Appointments;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Appointments;

public sealed class AppointmentSchedulingService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IAppointmentSchedulingService
{
    public async Task<AppointmentResult<AvailabilitySessionDto>> CreateAvailabilityAsync(
        Guid hospitalId, AvailabilitySessionCreateInput input, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || input.DepartmentId == Guid.Empty ||
            input.ProviderStaffId == Guid.Empty || !roleAssignmentContext.CanManageDepartment(AppointmentPermissions.AvailabilityManage, hospitalId, input.DepartmentId))
            return AppointmentResult<AvailabilitySessionDto>.Failure("Hospital or department not found.", 404);

        if (input.SlotDurationMinutes is < 5 or > 120)
            return AppointmentResult<AvailabilitySessionDto>.Failure("Slot duration must be between 5 and 120 minutes.", 400);
        if (string.IsNullOrWhiteSpace(input.TimeZoneId) || input.TimeZoneId.Length > 100)
            return AppointmentResult<AvailabilitySessionDto>.Failure("A valid hospital time zone is required.", 400);

        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(input.TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return AppointmentResult<AvailabilitySessionDto>.Failure("The supplied IANA time zone is not recognized.", 400);
        }
        catch (InvalidTimeZoneException)
        {
            return AppointmentResult<AvailabilitySessionDto>.Failure("The supplied time zone is invalid.", 400);
        }

        var localStart = DateTime.SpecifyKind(input.LocalDate.ToDateTime(input.StartLocalTime), DateTimeKind.Unspecified);
        var localEnd = DateTime.SpecifyKind(input.LocalDate.ToDateTime(input.EndLocalTime), DateTimeKind.Unspecified);
        if (localEnd <= localStart)
            return AppointmentResult<AvailabilitySessionDto>.Failure("Availability must start and end on the same local date, with end after start.", 400);
        if (timeZone.IsInvalidTime(localStart) || timeZone.IsInvalidTime(localEnd) ||
            timeZone.IsAmbiguousTime(localStart) || timeZone.IsAmbiguousTime(localEnd))
            return AppointmentResult<AvailabilitySessionDto>.Failure("The local availability time is ambiguous or does not exist in the selected time zone.", 400);

        var duration = (localEnd - localStart).TotalMinutes;
        if (duration > 12 * 60 || duration % input.SlotDurationMinutes != 0)
            return AppointmentResult<AvailabilitySessionDto>.Failure("The session must be at most 12 hours and evenly divisible by its slot duration.", 400);

        // PostgreSQL timestamps have microsecond precision. Canonicalize before
        // persisting and returning the session so a round-trip through the database
        // cannot shift the slot start by sub-microsecond ticks.
        var startsAtUtc = ToPostgresPrecisionUtc(TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone));
        var endsAtUtc = ToPostgresPrecisionUtc(TimeZoneInfo.ConvertTimeToUtc(localEnd, timeZone));
        if ((endsAtUtc - startsAtUtc).TotalMinutes != duration)
            return AppointmentResult<AvailabilitySessionDto>.Failure(
                "Availability sessions cannot cross a time-zone offset transition; publish separate sessions instead.", 400);

        var departmentExists = await db.Departments.AnyAsync(
            x => x.Id == input.DepartmentId && x.HospitalId == hospitalId, cancellationToken);
        if (!departmentExists)
            return AppointmentResult<AvailabilitySessionDto>.Failure("Hospital or department not found.", 404);

        var providerAssigned = await (
            from staff in db.StaffProfiles
            join assignment in db.StaffAssignments on staff.Id equals assignment.StaffProfileId
            where staff.Id == input.ProviderStaffId && staff.IsActive &&
                  staff.ProviderDesignation != null && assignment.HospitalId == hospitalId &&
                  assignment.DepartmentId == input.DepartmentId && assignment.IsActive &&
                  assignment.EffectiveFrom <= input.LocalDate &&
                  (assignment.EffectiveTo == null || assignment.EffectiveTo >= input.LocalDate)
            select staff.Id).AnyAsync(cancellationToken);
        if (!providerAssigned)
            return AppointmentResult<AvailabilitySessionDto>.Failure(
                "The provider must be active and assigned to this hospital and department for the selected date.", 409);

        var overlaps = await db.ProviderAvailabilitySessions.AnyAsync(x =>
            x.ProviderStaffId == input.ProviderStaffId && x.LocalDate == input.LocalDate &&
            x.StartsAtUtc < endsAtUtc && x.EndsAtUtc > startsAtUtc, cancellationToken);
        if (overlaps)
            return AppointmentResult<AvailabilitySessionDto>.Failure("The provider already has an overlapping availability session.", 409);

        var session = new ProviderAvailabilitySession
        {
            HospitalId = hospitalId,
            DepartmentId = input.DepartmentId,
            ProviderStaffId = input.ProviderStaffId,
            LocalDate = input.LocalDate,
            StartsAtUtc = startsAtUtc,
            EndsAtUtc = endsAtUtc,
            SlotDurationMinutes = input.SlotDurationMinutes,
            TimeZoneId = input.TimeZoneId
        };
        db.ProviderAvailabilitySessions.Add(session);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: "23P01" or "23505" or "40P01" })
        {
            return AppointmentResult<AvailabilitySessionDto>.Failure("The provider already has overlapping availability.", 409);
        }

        return AppointmentResult<AvailabilitySessionDto>.Success(
            await ToAvailabilityDtoAsync(session, cancellationToken));
    }

    public async Task<AppointmentResult<AvailabilitySessionPage>> ListAvailabilityAsync(
        Guid hospitalId, DateOnly localDate, Guid? departmentId, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        if (!CanReadHospital(AppointmentPermissions.AvailabilityRead, hospitalId, departmentId))
            return AppointmentResult<AvailabilitySessionPage>.Failure("Availability not found.", 404);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);
        var query = db.ProviderAvailabilitySessions.Where(x =>
            x.HospitalId == hospitalId && x.LocalDate == localDate);
        if (departmentId.HasValue)
            query = query.Where(x => x.DepartmentId == departmentId.Value);

        var total = await query.CountAsync(cancellationToken);
        var providerSessions = await (
            from session in query
            join provider in db.StaffProfiles.AsNoTracking()
                on session.ProviderStaffId equals provider.Id
            orderby session.StartsAtUtc, session.ProviderStaffId
            select new
            {
                Session = session,
                provider.GivenName,
                provider.MiddleName,
                provider.FamilyName,
                provider.ProviderDesignation
            })
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = providerSessions.Select(item => new AvailabilitySessionDto(
            item.Session.Id,
            item.Session.HospitalId,
            item.Session.DepartmentId,
            item.Session.ProviderStaffId,
            item.Session.LocalDate,
            item.Session.StartsAtUtc,
            item.Session.EndsAtUtc,
            item.Session.SlotDurationMinutes,
            item.Session.TimeZoneId,
            item.Session.CreatedAtUtc,
            ProviderDisplayName(item.GivenName, item.MiddleName, item.FamilyName),
            item.ProviderDesignation)).ToArray();

        return AppointmentResult<AvailabilitySessionPage>.Success(new(items, page, pageSize, total));
    }

    public async Task<AppointmentResult<IReadOnlyList<AppointmentSlotDto>>> GetSlotsAsync(
        Guid hospitalId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || sessionId == Guid.Empty)
            return AppointmentResult<IReadOnlyList<AppointmentSlotDto>>.Failure("Availability session not found.", 404);
        var session = await db.ProviderAvailabilitySessions.FirstOrDefaultAsync(
            x => x.Id == sessionId && x.HospitalId == hospitalId, cancellationToken);
        if (session is null || !CanReadHospital(AppointmentPermissions.AvailabilityRead, hospitalId, session.DepartmentId))
            return AppointmentResult<IReadOnlyList<AppointmentSlotDto>>.Failure("Availability session not found.", 404);

        var bookedStarts = await db.Appointments
            .Where(x => x.AvailabilitySessionId == sessionId && x.Status == AppointmentStatuses.Booked)
            .Select(x => x.SlotStartsAtUtc)
            .ToListAsync(cancellationToken);
        var booked = bookedStarts.ToHashSet();
        var slots = new List<AppointmentSlotDto>();
        for (var start = session.StartsAtUtc; start < session.EndsAtUtc;
             start = start.AddMinutes(session.SlotDurationMinutes))
        {
            var end = start.AddMinutes(session.SlotDurationMinutes);
            if (end > session.EndsAtUtc) break;
            slots.Add(new(start, end, !booked.Contains(start)));
        }
        return AppointmentResult<IReadOnlyList<AppointmentSlotDto>>.Success(slots);
    }

    public async Task<AppointmentResult<AppointmentDto>> BookAsync(
        Guid hospitalId, AppointmentBookInput input, CancellationToken cancellationToken,
        Guid? rescheduledFromAppointmentId = null)
    {
        if (input.AvailabilitySessionId == Guid.Empty || input.PatientId == Guid.Empty)
            return AppointmentResult<AppointmentDto>.Failure("A valid availability session and patient are required.", 400);

        var session = await db.ProviderAvailabilitySessions.FirstOrDefaultAsync(
            x => x.Id == input.AvailabilitySessionId && x.HospitalId == hospitalId, cancellationToken);
        if (session is null || !roleAssignmentContext.CanManageDepartment(AppointmentPermissions.AppointmentManage, hospitalId, session.DepartmentId))
            return AppointmentResult<AppointmentDto>.Failure("Availability session not found.", 404);

        if (input.Reason?.Length > 250)
            return AppointmentResult<AppointmentDto>.Failure("Appointment reason must be at most 250 characters.", 400);

        var slotStart = input.SlotStartsAtUtc.ToUniversalTime();
        var slotEnd = slotStart.AddMinutes(session.SlotDurationMinutes);
        if (slotStart <= DateTimeOffset.UtcNow)
            return AppointmentResult<AppointmentDto>.Failure("Appointments must be booked for a future time.", 400);
        var offsetTicks = (slotStart - session.StartsAtUtc).Ticks;
        var slotDurationTicks = TimeSpan.FromMinutes(session.SlotDurationMinutes).Ticks;
        if (slotStart < session.StartsAtUtc || slotEnd > session.EndsAtUtc ||
            offsetTicks < 0 || offsetTicks % slotDurationTicks != 0)
            return AppointmentResult<AppointmentDto>.Failure("The selected start time is not a slot in this availability session.", 400);

        var registered = await db.HospitalPatientRegistrations.AnyAsync(
            x => x.HospitalId == hospitalId && x.PatientId == input.PatientId, cancellationToken);
        if (!registered)
            return AppointmentResult<AppointmentDto>.Failure(
                "The patient must have an active registration at this hospital before booking.", 409);

        // Booking requests for the same tenant/patient must not race through the
        // overlap check. PostgreSQL's exclusion constraint remains the final
        // integrity guard, but concurrent checks against that constraint can
        // deadlock when both transactions insert overlapping ranges at once.
        // The middleware normally owns the audited request transaction; create
        // one here only when this service is invoked outside that HTTP pipeline.
        await using var bookingTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var tenantId = db.CurrentTenantId
            ?? throw new InvalidOperationException("A tenant context is required to book an appointment.");
        var bookingLockKey = $"compilecare:appointment-booking:{tenantId:N}:{input.PatientId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({bookingLockKey}, 0))",
            cancellationToken);

        var patientOverlap = await db.Appointments.AnyAsync(x =>
            x.PatientId == input.PatientId && x.Status == AppointmentStatuses.Booked &&
            x.SlotStartsAtUtc < slotEnd && x.SlotEndsAtUtc > slotStart, cancellationToken);
        if (patientOverlap)
            return AppointmentResult<AppointmentDto>.Failure("The patient already has an overlapping active appointment.", 409);

        var appointment = new Appointment
        {
            HospitalId = hospitalId,
            DepartmentId = session.DepartmentId,
            PatientId = input.PatientId,
            ProviderStaffId = session.ProviderStaffId,
            AvailabilitySessionId = session.Id,
            SlotStartsAtUtc = slotStart,
            SlotEndsAtUtc = slotEnd,
            Status = AppointmentStatuses.Booked,
            Reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim(),
            RescheduledFromAppointmentId = rescheduledFromAppointmentId
        };
        db.Appointments.Add(appointment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: "23505" or "23P01" or "40P01" })
        {
            return AppointmentResult<AppointmentDto>.Failure("The selected slot is no longer available or overlaps an active appointment.", 409);
        }

        if (bookingTransaction is not null)
            await bookingTransaction.CommitAsync(cancellationToken);

        return AppointmentResult<AppointmentDto>.Success(ToDto(appointment));
    }

    public Task<AppointmentResult<AppointmentPage>> ListAppointmentsAsync(
        Guid hospitalId, Guid departmentId, DateOnly localDate, string? status, int page, int pageSize,
        CancellationToken cancellationToken) =>
        ListAppointmentsAsync(hospitalId, departmentId, localDate, localDate, status, null, page, pageSize, cancellationToken);

    public async Task<AppointmentResult<AppointmentPage>> ListAppointmentsAsync(
        Guid hospitalId, Guid departmentId, DateOnly fromDate, DateOnly toDate, string? status,
        Guid? providerStaffId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (!CanReadHospital(AppointmentPermissions.AppointmentRead, hospitalId, departmentId))
            return AppointmentResult<AppointmentPage>.Failure("Appointments not found.", 404);

        if (toDate < fromDate)
            return AppointmentResult<AppointmentPage>.Failure("The appointment date range end must be on or after its start.", 400);
        if (toDate.DayNumber - fromDate.DayNumber + 1 > 31)
            return AppointmentResult<AppointmentPage>.Failure("Appointment searches are limited to 31 inclusive local calendar days.", 400);
        if (providerStaffId == Guid.Empty)
            return AppointmentResult<AppointmentPage>.Failure("The provider filter is invalid.", 400);

        if (!string.IsNullOrWhiteSpace(status))
        {
            status = new[] { AppointmentStatuses.Booked, AppointmentStatuses.Cancelled, AppointmentStatuses.Completed, AppointmentStatuses.NoShow }
                .FirstOrDefault(value => string.Equals(value, status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (status is null)
                return AppointmentResult<AppointmentPage>.Failure("The appointment status filter is invalid.", 400);
        }

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query =
            from appointment in db.Appointments.AsNoTracking()
            join session in db.ProviderAvailabilitySessions.AsNoTracking()
                on appointment.AvailabilitySessionId equals session.Id
            where appointment.HospitalId == hospitalId &&
                  appointment.DepartmentId == departmentId &&
                  session.HospitalId == hospitalId &&
                  session.DepartmentId == departmentId &&
                  session.LocalDate >= fromDate &&
                  session.LocalDate <= toDate
            select new { Appointment = appointment, Session = session };

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(x => x.Appointment.Status == status);
        if (providerStaffId.HasValue)
            query = query.Where(x => x.Appointment.ProviderStaffId == providerStaffId.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.Appointment.SlotStartsAtUtc)
            .ThenBy(x => x.Appointment.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AppointmentDto(
                x.Appointment.Id,
                x.Appointment.HospitalId,
                x.Appointment.DepartmentId,
                x.Appointment.PatientId,
                x.Appointment.ProviderStaffId,
                x.Appointment.AvailabilitySessionId,
                x.Appointment.SlotStartsAtUtc,
                x.Appointment.SlotEndsAtUtc,
                x.Appointment.Status,
                x.Appointment.Reason,
                x.Appointment.CreatedAtUtc,
                x.Appointment.RescheduledFromAppointmentId,
                x.Session.TimeZoneId))
            .ToListAsync(cancellationToken);

        return AppointmentResult<AppointmentPage>.Success(new(items, page, pageSize, total));
    }

    public async Task<AppointmentResult<AppointmentDto>> GetAppointmentAsync(
        Guid hospitalId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var appointment = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == appointmentId && x.HospitalId == hospitalId, cancellationToken);
        if (appointment is null || !CanReadHospital(AppointmentPermissions.AppointmentRead, hospitalId, appointment.DepartmentId))
            return AppointmentResult<AppointmentDto>.Failure("Appointment not found.", 404);
        return AppointmentResult<AppointmentDto>.Success(ToDto(appointment));
    }

    public async Task<AppointmentResult<AppointmentDto>> CancelAsync(
        Guid hospitalId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var candidate = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == appointmentId && x.HospitalId == hospitalId, cancellationToken);
        if (candidate is null || !roleAssignmentContext.CanManageDepartment(AppointmentPermissions.AppointmentManage, hospitalId, candidate.DepartmentId))
            return AppointmentResult<AppointmentDto>.Failure("Appointment not found.", 404);

        var tenantId = db.CurrentTenantId
            ?? throw new InvalidOperationException("A tenant context is required to cancel an appointment.");
        var lifecycleLockKey = $"heapcare:appointment-lifecycle:{tenantId:N}:{hospitalId:N}:{appointmentId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lifecycleLockKey}, 0))",
            cancellationToken);

        // Re-read under the shared lifecycle lock: a concurrent check-in or
        // reschedule must finish before cancellation evaluates the current state.
        var appointment = await db.Appointments.FirstOrDefaultAsync(
            x => x.Id == appointmentId && x.HospitalId == hospitalId, cancellationToken);
        if (appointment is null || !roleAssignmentContext.CanManageDepartment(AppointmentPermissions.AppointmentManage, hospitalId, appointment.DepartmentId))
            return AppointmentResult<AppointmentDto>.Failure("Appointment not found.", 404);
        if (appointment.Status != AppointmentStatuses.Booked)
            return AppointmentResult<AppointmentDto>.Failure("Only booked appointments can be cancelled.", 409);
        if (await db.QueueEntries.AnyAsync(x => x.AppointmentId == appointmentId, cancellationToken))
            return AppointmentResult<AppointmentDto>.Failure("A checked-in appointment cannot be cancelled.", 409);

        appointment.Status = AppointmentStatuses.Cancelled;
        await db.SaveChangesAsync(cancellationToken);
        return AppointmentResult<AppointmentDto>.Success(ToDto(appointment));
    }

    private bool CanReadHospital(string permissionCode, Guid hospitalId, Guid? departmentId)
    {
        if (hospitalId == Guid.Empty) return false;
        if (departmentId is Guid scopedDepartmentId)
            return roleAssignmentContext.CanAccessDepartment(permissionCode, hospitalId, scopedDepartmentId);

        // A Department-scoped assignment may read its parent Hospital only
        // when the endpoint supplies that exact Department. A hospital-wide
        // availability list without a Department filter requires Tenant or
        // Hospital scope, matching the previous membership behavior.
        return roleAssignmentContext.GetAuthorizedScopes(permissionCode).Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Tenant ||
            (scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId == hospitalId));
    }

    private async Task<AvailabilitySessionDto> ToAvailabilityDtoAsync(
        ProviderAvailabilitySession session,
        CancellationToken cancellationToken)
    {
        var provider = await db.StaffProfiles.AsNoTracking()
            .Where(value => value.Id == session.ProviderStaffId)
            .Select(value => new
            {
                value.GivenName,
                value.MiddleName,
                value.FamilyName,
                value.ProviderDesignation
            })
            .SingleAsync(cancellationToken);

        return new AvailabilitySessionDto(
            session.Id,
            session.HospitalId,
            session.DepartmentId,
            session.ProviderStaffId,
            session.LocalDate,
            session.StartsAtUtc,
            session.EndsAtUtc,
            session.SlotDurationMinutes,
            session.TimeZoneId,
            session.CreatedAtUtc,
            ProviderDisplayName(provider.GivenName, provider.MiddleName, provider.FamilyName),
            provider.ProviderDesignation);
    }

    private static DateTimeOffset ToPostgresPrecisionUtc(DateTime utcDateTime)
    {
        var ticks = utcDateTime.Ticks - (utcDateTime.Ticks % 10);
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    private static string ProviderDisplayName(
        string givenName,
        string? middleName,
        string? familyName) =>
        string.Join(" ", new[] { givenName, middleName, familyName }
            .Where(value => !string.IsNullOrWhiteSpace(value)));

    private static AppointmentDto ToDto(Appointment x) =>
        new(x.Id, x.HospitalId, x.DepartmentId, x.PatientId, x.ProviderStaffId,
            x.AvailabilitySessionId, x.SlotStartsAtUtc, x.SlotEndsAtUtc,
            x.Status, x.Reason, x.CreatedAtUtc, x.RescheduledFromAppointmentId);
}
