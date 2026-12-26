using HeapCare.Application.Tenancy;
using HeapCare.Application.Wave4;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Wave4;

internal sealed class Wave4EcosystemService(
    HeapCareDbContext db,
    ITenantContext tenantContext,
    ITenantRoleAssignmentContext roleAssignmentContext) : IWave4EcosystemService
{
    private Guid RequireTenantId() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private bool HasPerm(Guid hospitalId, string perm) =>
        roleAssignmentContext.Assignments.Any(a =>
            a.Permissions.Contains(perm, StringComparer.Ordinal) &&
            a.Scopes.Any(s => s.ScopeType == OrganizationScopeTypes.Tenant ||
                              (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId)));

    private async Task<bool> IsModuleApprovedAndEnabledAsync(Guid tenantId, string moduleCode, CancellationToken ct) =>
        await db.TenantEntitlements.AsNoTracking()
            .AnyAsync(e => e.TenantId == tenantId && e.ModuleCode == moduleCode && e.IsEnabled && e.ActivationGateStatus == "Approved", ct);

    public async Task<Wave4Result<MpiMergeRequestDto>> CreateMpiMergeAsync(Guid hospitalId, CreateMpiMergeRequestInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.MpiMergeManage)) return Wave4Result<MpiMergeRequestDto>.Fail("MPI merge permission required.", 403);
        if (input.SourcePatientId == input.TargetPatientId) return Wave4Result<MpiMergeRequestDto>.Fail("Source and target patients must differ.");
        var tenantId = RequireTenantId();
        var entity = new MpiMergeRequest
        {
            TenantId = tenantId, HospitalId = hospitalId,
            SourcePatientId = input.SourcePatientId, TargetPatientId = input.TargetPatientId,
            Status = "PendingReview", Reason = input.Reason.Trim(), RequestedBySubject = actor
        };
        db.MpiMergeRequests.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<MpiMergeRequestDto>.Created(new MpiMergeRequestDto(entity.Id, entity.HospitalId, entity.SourcePatientId, entity.TargetPatientId, entity.Status, entity.Reason, entity.RequestedBySubject, entity.ReviewedBySubject));
    }

    public async Task<Wave4Result<MpiMergeRequestDto>> ReviewMpiMergeAsync(Guid hospitalId, Guid mergeId, ReviewMpiMergeRequestInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.MpiMergeManage)) return Wave4Result<MpiMergeRequestDto>.Fail("MPI merge permission required.", 403);
        if (input.Decision is not ("Approved" or "Rejected")) return Wave4Result<MpiMergeRequestDto>.Fail("Decision must be Approved or Rejected.");
        var tenantId = RequireTenantId();
        var entity = await db.MpiMergeRequests.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == mergeId, ct);
        if (entity is null) return Wave4Result<MpiMergeRequestDto>.Fail("MPI merge request not found.", 404);
        if (string.Equals(entity.RequestedBySubject, actor, StringComparison.OrdinalIgnoreCase))
            return Wave4Result<MpiMergeRequestDto>.Fail("Independent human reviewer required; requester cannot self-approve MPI merge.", 403);
        entity.Status = input.Decision;
        entity.ReviewedBySubject = actor;
        entity.ReviewNotes = input.Notes?.Trim();
        await db.SaveChangesAsync(ct);
        return Wave4Result<MpiMergeRequestDto>.Ok(new MpiMergeRequestDto(entity.Id, entity.HospitalId, entity.SourcePatientId, entity.TargetPatientId, entity.Status, entity.Reason, entity.RequestedBySubject, entity.ReviewedBySubject));
    }

    public async Task<Wave4Result<IReadOnlyList<WaitlistEntryDto>>> ListWaitlistAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.WaitlistManage)) return Wave4Result<IReadOnlyList<WaitlistEntryDto>>.Fail("Waitlist permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.AppointmentWaitlistEntries.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderBy(x => x.PreferredDate)
            .Select(x => new WaitlistEntryDto(x.Id, x.HospitalId, x.PatientId, x.DepartmentId, x.PreferredDate, x.Priority, x.Status))
            .ToListAsync(ct);
        return Wave4Result<IReadOnlyList<WaitlistEntryDto>>.Ok(items);
    }

    public async Task<Wave4Result<WaitlistEntryDto>> CreateWaitlistAsync(Guid hospitalId, CreateWaitlistEntryInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.WaitlistManage)) return Wave4Result<WaitlistEntryDto>.Fail("Waitlist permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new AppointmentWaitlistEntry
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId, DepartmentId = input.DepartmentId,
            PreferredDate = input.PreferredDate, Priority = string.IsNullOrWhiteSpace(input.Priority) ? "Routine" : input.Priority.Trim(),
            Status = "Waiting", CreatedBySubject = actor
        };
        db.AppointmentWaitlistEntries.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<WaitlistEntryDto>.Created(new WaitlistEntryDto(entity.Id, entity.HospitalId, entity.PatientId, entity.DepartmentId, entity.PreferredDate, entity.Priority, entity.Status));
    }

    public async Task<Wave4Result<CommunicationLogDto>> LogCommunicationAsync(Guid hospitalId, CreateCommunicationLogInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.CommunicationManage)) return Wave4Result<CommunicationLogDto>.Fail("CRM communication permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new PatientCommunicationLog
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId,
            Channel = input.Channel.Trim(), PurposeCode = input.PurposeCode.Trim(),
            ConsentVerified = input.ConsentVerified,
            Status = input.ConsentVerified ? "Queued" : "BlockedNoConsent",
            LoggedAtUtc = DateTimeOffset.UtcNow, LoggedBySubject = actor
        };
        db.PatientCommunicationLogs.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<CommunicationLogDto>.Created(new CommunicationLogDto(entity.Id, entity.HospitalId, entity.PatientId, entity.Channel, entity.PurposeCode, entity.ConsentVerified, entity.Status, entity.LoggedAtUtc));
    }

    public async Task<Wave4Result<TelemedicineSessionDto>> CreateTelemedicineSessionAsync(Guid hospitalId, CreateTelemedicineSessionInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.TelemedicineManage)) return Wave4Result<TelemedicineSessionDto>.Fail("Telemedicine permission required.", 403);
        if (!input.ConsentVerified) return Wave4Result<TelemedicineSessionDto>.Fail("Telemedicine requires verified patient consent.", 409);
        var tenantId = RequireTenantId();
        var entity = new TelemedicineSession
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId,
            ClinicianSubject = input.ClinicianSubject.Trim(), ScheduledAtUtc = input.ScheduledAtUtc,
            ConsentVerified = input.ConsentVerified, Status = "Scheduled", CreatedBySubject = actor
        };
        db.TelemedicineSessions.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<TelemedicineSessionDto>.Created(new TelemedicineSessionDto(entity.Id, entity.HospitalId, entity.PatientId, entity.ClinicianSubject, entity.ScheduledAtUtc, entity.ConsentVerified, entity.Status));
    }

    public async Task<Wave4Result<InteropMessageDto>> QueueInteropMessageAsync(Guid hospitalId, CreateInteropMessageInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.InteropManage)) return Wave4Result<InteropMessageDto>.Fail("Interoperability permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new InteroperabilityExchangeMessage
        {
            TenantId = tenantId, HospitalId = hospitalId, Standard = input.Standard.Trim(),
            Direction = input.Direction.Trim(), ResourceType = input.ResourceType.Trim(),
            ExternalRef = input.ExternalRef.Trim(), Status = "Queued", CreatedBySubject = actor
        };
        db.InteroperabilityExchangeMessages.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<InteropMessageDto>.Created(new InteropMessageDto(entity.Id, entity.HospitalId, entity.Standard, entity.Direction, entity.ResourceType, entity.ExternalRef, entity.Status, entity.CreatedAtUtc));
    }

    public async Task<Wave4Result<IReadOnlyList<HrRosterEntryDto>>> ListHrRosterAsync(Guid hospitalId, DateOnly? shiftDate, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.HrRosterManage)) return Wave4Result<IReadOnlyList<HrRosterEntryDto>>.Fail("HR roster permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M22", ct))
            return Wave4Result<IReadOnlyList<HrRosterEntryDto>>.Fail("Module M22 (HR & Payroll) is disabled pending activation gate approval.", 409);
        var query = db.HrRosterEntries.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId);
        if (shiftDate.HasValue) query = query.Where(x => x.ShiftDate == shiftDate.Value);
        var items = await query.OrderBy(x => x.ShiftDate).ThenBy(x => x.ShiftCode)
            .Select(x => new HrRosterEntryDto(x.Id, x.HospitalId, x.StaffSubject, x.ShiftCode, x.ShiftDate, x.Status))
            .ToListAsync(ct);
        return Wave4Result<IReadOnlyList<HrRosterEntryDto>>.Ok(items);
    }

    public async Task<Wave4Result<HrRosterEntryDto>> CreateHrRosterAsync(Guid hospitalId, CreateHrRosterEntryInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.HrRosterManage)) return Wave4Result<HrRosterEntryDto>.Fail("HR roster permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M22", ct))
            return Wave4Result<HrRosterEntryDto>.Fail("Module M22 (HR & Payroll) is disabled pending activation gate approval.", 409);
        if (string.IsNullOrWhiteSpace(input.StaffSubject)) return Wave4Result<HrRosterEntryDto>.Fail("StaffSubject is required.");
        if (string.IsNullOrWhiteSpace(input.ShiftCode)) return Wave4Result<HrRosterEntryDto>.Fail("ShiftCode is required.");
        var entity = new HrRosterEntry
        {
            TenantId = tenantId, HospitalId = hospitalId, StaffSubject = input.StaffSubject.Trim(),
            ShiftCode = input.ShiftCode.Trim(), ShiftDate = input.ShiftDate, Status = "Scheduled", CreatedBySubject = actor
        };
        db.HrRosterEntries.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<HrRosterEntryDto>.Created(new HrRosterEntryDto(entity.Id, entity.HospitalId, entity.StaffSubject, entity.ShiftCode, entity.ShiftDate, entity.Status));
    }

    public async Task<Wave4Result<HrRosterEntryDto>> UpdateHrRosterStatusAsync(Guid hospitalId, Guid entryId, UpdateHrRosterStatusInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.HrRosterManage)) return Wave4Result<HrRosterEntryDto>.Fail("HR roster permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M22", ct))
            return Wave4Result<HrRosterEntryDto>.Fail("Module M22 (HR & Payroll) is disabled pending activation gate approval.", 409);
        if (input.Status is not ("Completed" or "Absent" or "Cancelled"))
            return Wave4Result<HrRosterEntryDto>.Fail("Status must be Completed, Absent, or Cancelled.");
        var entity = await db.HrRosterEntries.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == entryId, ct);
        if (entity is null) return Wave4Result<HrRosterEntryDto>.Fail("Roster entry not found.", 404);
        if (entity.Status != "Scheduled")
            return Wave4Result<HrRosterEntryDto>.Fail($"Only Scheduled roster entries can transition (current status: '{entity.Status}').", 409);
        entity.Status = input.Status;
        await db.SaveChangesAsync(ct);
        return Wave4Result<HrRosterEntryDto>.Ok(new HrRosterEntryDto(entity.Id, entity.HospitalId, entity.StaffSubject, entity.ShiftCode, entity.ShiftDate, entity.Status));
    }

    public async Task<Wave4Result<IReadOnlyList<PortalLinkRequestDto>>> ListPortalLinksAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.PortalManage)) return Wave4Result<IReadOnlyList<PortalLinkRequestDto>>.Fail("Portal link permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M23", ct))
            return Wave4Result<IReadOnlyList<PortalLinkRequestDto>>.Fail("Module M23 (Patient Portal) is disabled pending activation gate approval.", 409);
        var items = await db.PatientPortalLinkRequests.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.Id)
            .Select(x => new PortalLinkRequestDto(x.Id, x.HospitalId, x.PatientId, x.Channel, x.Status))
            .ToListAsync(ct);
        return Wave4Result<IReadOnlyList<PortalLinkRequestDto>>.Ok(items);
    }

    public async Task<Wave4Result<PortalLinkRequestDto>> CreatePortalLinkAsync(Guid hospitalId, CreatePortalLinkRequestInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.PortalManage)) return Wave4Result<PortalLinkRequestDto>.Fail("Portal link permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M23", ct))
            return Wave4Result<PortalLinkRequestDto>.Fail("Module M23 (Patient Portal) is disabled pending activation gate approval.", 409);
        if (input.Channel is not ("App" or "Web"))
            return Wave4Result<PortalLinkRequestDto>.Fail("Channel must be App or Web.");
        var entity = new PatientPortalLinkRequest
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId,
            Channel = input.Channel.Trim(), Status = "PendingApproval", RequestedBySubject = actor
        };
        db.PatientPortalLinkRequests.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<PortalLinkRequestDto>.Created(new PortalLinkRequestDto(entity.Id, entity.HospitalId, entity.PatientId, entity.Channel, entity.Status));
    }

    public async Task<Wave4Result<PortalLinkRequestDto>> ReviewPortalLinkAsync(Guid hospitalId, Guid requestId, ReviewPortalLinkRequestInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.PortalManage)) return Wave4Result<PortalLinkRequestDto>.Fail("Portal link permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M23", ct))
            return Wave4Result<PortalLinkRequestDto>.Fail("Module M23 (Patient Portal) is disabled pending activation gate approval.", 409);
        if (input.Decision is not ("Approved" or "Rejected"))
            return Wave4Result<PortalLinkRequestDto>.Fail("Decision must be Approved or Rejected.");
        var entity = await db.PatientPortalLinkRequests.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == requestId, ct);
        if (entity is null) return Wave4Result<PortalLinkRequestDto>.Fail("Portal link request not found.", 404);
        if (entity.Status != "PendingApproval")
            return Wave4Result<PortalLinkRequestDto>.Fail($"Portal link request already decided (current status: '{entity.Status}').", 409);
        if (string.Equals(entity.RequestedBySubject, actor, StringComparison.Ordinal))
            return Wave4Result<PortalLinkRequestDto>.Fail("Requester cannot self-approve their own portal link request.", 403);
        entity.Status = input.Decision;
        await db.SaveChangesAsync(ct);
        return Wave4Result<PortalLinkRequestDto>.Ok(new PortalLinkRequestDto(entity.Id, entity.HospitalId, entity.PatientId, entity.Channel, entity.Status));
    }

    public async Task<Wave4Result<IReadOnlyList<PatientPortalAppointmentSummaryDto>>> ListPatientPortalAppointmentsAsync(Guid hospitalId, Guid patientId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.PortalManage)) return Wave4Result<IReadOnlyList<PatientPortalAppointmentSummaryDto>>.Fail("Portal link permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M23", ct))
            return Wave4Result<IReadOnlyList<PatientPortalAppointmentSummaryDto>>.Fail("Module M23 (Patient Portal) is disabled pending activation gate approval.", 409);
        var items = await db.Appointments.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.SlotStartsAtUtc)
            .Join(db.Departments.AsNoTracking(), a => a.DepartmentId, d => d.Id,
                (a, d) => new PatientPortalAppointmentSummaryDto(a.Id, a.HospitalId, d.Name, a.SlotStartsAtUtc, a.Status))
            .ToListAsync(ct);
        return Wave4Result<IReadOnlyList<PatientPortalAppointmentSummaryDto>>.Ok(items);
    }

    public async Task<Wave4Result<AiAssistSuggestionDto>> CreateAiSuggestionAsync(Guid hospitalId, CreateAiAssistSuggestionInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.AiAssistManage)) return Wave4Result<AiAssistSuggestionDto>.Fail("AI assist permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M38", ct))
            return Wave4Result<AiAssistSuggestionDto>.Fail("Module M38 (AI-Assisted Ops) is disabled pending activation gate approval.", 409);
        var entity = new AiAssistSuggestion
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId,
            Category = input.Category.Trim(), SuggestionText = input.SuggestionText.Trim(),
            HumanReviewStatus = "PendingReview", CreatedBySubject = actor
        };
        db.AiAssistSuggestions.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<AiAssistSuggestionDto>.Created(new AiAssistSuggestionDto(entity.Id, entity.HospitalId, entity.PatientId, entity.Category, entity.SuggestionText, entity.HumanReviewStatus, entity.ReviewedBySubject));
    }

    public async Task<Wave4Result<AiAssistSuggestionDto>> ReviewAiSuggestionAsync(Guid hospitalId, Guid suggestionId, ReviewAiAssistSuggestionInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.AiAssistManage)) return Wave4Result<AiAssistSuggestionDto>.Fail("AI assist permission required.", 403);
        if (input.Decision is not ("Accepted" or "Rejected")) return Wave4Result<AiAssistSuggestionDto>.Fail("Decision must be Accepted or Rejected.");
        var tenantId = RequireTenantId();
        var entity = await db.AiAssistSuggestions.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == suggestionId, ct);
        if (entity is null) return Wave4Result<AiAssistSuggestionDto>.Fail("AI suggestion not found.", 404);
        entity.HumanReviewStatus = input.Decision;
        entity.ReviewedBySubject = actor;
        entity.ReviewNotes = input.ReviewNotes?.Trim();
        await db.SaveChangesAsync(ct);
        return Wave4Result<AiAssistSuggestionDto>.Ok(new AiAssistSuggestionDto(entity.Id, entity.HospitalId, entity.PatientId, entity.Category, entity.SuggestionText, entity.HumanReviewStatus, entity.ReviewedBySubject));
    }

    public async Task<Wave4Result<IotDeviceReadingDto>> RecordIotReadingAsync(Guid hospitalId, RecordIotDeviceReadingInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, Wave4Permissions.IotTelemetryManage)) return Wave4Result<IotDeviceReadingDto>.Fail("IoT telemetry permission required.", 403);
        var tenantId = RequireTenantId();
        if (!await IsModuleApprovedAndEnabledAsync(tenantId, "M39", ct))
            return Wave4Result<IotDeviceReadingDto>.Fail("Module M39 (Smart Hospital/IoT) is disabled pending activation gate approval.", 409);
        var entity = new IotDeviceReading
        {
            TenantId = tenantId, HospitalId = hospitalId, PatientId = input.PatientId,
            DeviceCode = input.DeviceCode.Trim(), MetricType = input.MetricType.Trim(),
            Value = input.Value, Unit = input.Unit.Trim(), ReviewStatus = "PendingHumanReview", RecordedBySubject = actor
        };
        db.IotDeviceReadings.Add(entity);
        await db.SaveChangesAsync(ct);
        return Wave4Result<IotDeviceReadingDto>.Created(new IotDeviceReadingDto(entity.Id, entity.HospitalId, entity.PatientId, entity.DeviceCode, entity.MetricType, entity.Value, entity.Unit, entity.ReviewStatus));
    }
}
