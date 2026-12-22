using HeapCare.Application.Clinical;
using HeapCare.Application.Nursing;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Nursing;

public sealed class NursingService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : INursingService
{
    public async Task<NursingOperationResult<IReadOnlyList<NursingAdmissionCensusItemDto>>> ListAdmissionsCensusAsync(
        Guid hospitalId, Guid? wardId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !CanReadCare(hospitalId))
            return NursingOperationResult<IReadOnlyList<NursingAdmissionCensusItemDto>>.Failure("Hospital not found.", 404);

        var admissions = await db.InpatientAdmissions.AsNoTracking()
            .Include(a => a.BedPlacements)
            .Where(a => a.HospitalId == hospitalId && a.Status == InpatientAdmissionStatuses.Active)
            .OrderByDescending(a => a.AdmittedAtUtc)
            .ToListAsync(cancellationToken);

        var depts = await db.Departments.AsNoTracking().Where(d => d.HospitalId == hospitalId).ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken);
        var wards = await db.Wards.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);
        var rooms = await db.Rooms.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken);
        var beds = await db.Beds.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Number, cancellationToken);

        var admIds = admissions.Select(a => a.Id).ToArray();
        var patIds = admissions.Select(a => a.PatientId).Distinct().ToArray();

        var openTasks = await db.NursingTasks.AsNoTracking()
            .Where(t => t.HospitalId == hospitalId && admIds.Contains(t.AdmissionId) && t.Status != NursingTaskStatuses.Completed)
            .GroupBy(t => t.AdmissionId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var pendingHandovers = await db.NursingShiftHandovers.AsNoTracking()
            .Where(h => h.HospitalId == hospitalId && admIds.Contains(h.AdmissionId) && h.Status == NursingHandoverStatuses.PendingAck)
            .GroupBy(h => h.AdmissionId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var activeAllergies = await db.PatientAllergies.AsNoTracking()
            .Where(a => a.HospitalId == hospitalId && patIds.Contains(a.PatientId) && a.ClinicalStatus == PatientAllergyClinicalStatuses.Active)
            .GroupBy(a => a.PatientId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var result = new List<NursingAdmissionCensusItemDto>();
        foreach (var adm in admissions)
        {
            var cur = adm.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null);
            if (wardId is Guid wId && wId != Guid.Empty && cur?.WardId != wId)
                continue;
            result.Add(new NursingAdmissionCensusItemDto(
                adm.Id, adm.HospitalId, adm.PatientId, adm.Status, adm.AdmittedAtUtc,
                cur?.DepartmentId, cur is null ? null : depts.GetValueOrDefault(cur.DepartmentId),
                cur?.WardId, cur is null ? null : wards.GetValueOrDefault(cur.WardId),
                cur?.RoomId, cur is null ? null : rooms.GetValueOrDefault(cur.RoomId),
                cur?.BedId, cur is null ? null : beds.GetValueOrDefault(cur.BedId),
                openTasks.GetValueOrDefault(adm.Id),
                pendingHandovers.GetValueOrDefault(adm.Id),
                activeAllergies.GetValueOrDefault(adm.PatientId),
                null));
        }
        return NursingOperationResult<IReadOnlyList<NursingAdmissionCensusItemDto>>.Success(result);
    }

    public async Task<NursingOperationResult<NursingAdmissionWorkspaceDto>> GetAdmissionWorkspaceAsync(
        Guid hospitalId, Guid admissionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !CanReadCare(hospitalId))
            return NursingOperationResult<NursingAdmissionWorkspaceDto>.Failure("Admission not found.", 404);

        var census = await ListAdmissionsCensusAsync(hospitalId, null, cancellationToken);
        var admItem = census.Value?.FirstOrDefault(x => x.AdmissionId == admissionId);
        if (admItem is null)
            return NursingOperationResult<NursingAdmissionWorkspaceDto>.Failure("Active inpatient admission not found.", 404);

        var assessments = (await ListAssessmentsAsync(hospitalId, admissionId, cancellationToken)).Value ?? [];
        var plansRaw = await db.NursingCarePlans.AsNoTracking()
            .Include(p => p.Tasks)
            .Where(p => p.HospitalId == hospitalId && p.AdmissionId == admissionId)
            .OrderByDescending(p => p.StartedAtUtc)
            .ToListAsync(cancellationToken);
        var plans = plansRaw.Select(p => new NursingCarePlanDto(
            p.Id, p.HospitalId, p.AdmissionId, p.PatientId, p.Title, p.CareGoal, p.InterventionsSummary,
            p.Status, p.StartedAtUtc, p.ClosedAtUtc, p.CreatedByIssuer, p.CreatedBySubject,
            p.Tasks.Select(MapTask).ToList())).ToList();

        var standaloneTasks = await db.NursingTasks.AsNoTracking()
            .Where(t => t.HospitalId == hospitalId && t.AdmissionId == admissionId && t.CarePlanId == null)
            .OrderBy(t => t.DueWindowEndUtc)
            .Select(t => MapTask(t))
            .ToListAsync(cancellationToken);

        var flowsheets = (await ListFlowsheetsAsync(hospitalId, admissionId, cancellationToken)).Value ?? [];
        var handovers = (await ListHandoversAsync(hospitalId, admissionId, cancellationToken)).Value ?? [];
        var mar = (await ListMarEntriesAsync(hospitalId, admissionId, cancellationToken)).Value ?? [];

        return NursingOperationResult<NursingAdmissionWorkspaceDto>.Success(
            new NursingAdmissionWorkspaceDto(admItem, assessments, plans, standaloneTasks, flowsheets, handovers, mar));
    }

    public async Task<NursingOperationResult<IReadOnlyList<NursingAssessmentDto>>> ListAssessmentsAsync(
        Guid hospitalId, Guid admissionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !CanReadCare(hospitalId))
            return NursingOperationResult<IReadOnlyList<NursingAssessmentDto>>.Failure("Admission not found.", 404);

        var rows = await db.NursingAssessments.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.AdmissionId == admissionId)
            .OrderByDescending(x => x.AssessedAtUtc)
            .Select(x => MapAssessment(x))
            .ToListAsync(cancellationToken);
        return NursingOperationResult<IReadOnlyList<NursingAssessmentDto>>.Success(rows);
    }

    public async Task<NursingOperationResult<NursingAssessmentDto>> CreateAssessmentAsync(
        Guid hospitalId, Guid admissionId, NursingAssessmentCreateInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !roleAssignments.CanManageHospital(NursingPermissions.CareManage, hospitalId))
            return NursingOperationResult<NursingAssessmentDto>.Failure("Admission not found.", 404);

        var type = NursingAssessmentTypes.Normalize(input?.AssessmentType);
        var shift = NursingShiftNames.Normalize(input?.ShiftName);
        var fallLevel = NursingFallRiskLevels.Normalize(input?.FallRiskLevel);
        var acuity = NursingAcuityLevels.Normalize(input?.AcuityLevel);
        var consciousness = NursingConsciousnessLevels.Normalize(input?.ConsciousnessLevel);
        if (input is null || type is null || shift is null || fallLevel is null || acuity is null || consciousness == string.Empty ||
            string.IsNullOrWhiteSpace(input.SummaryNotes) || db.CurrentTenantId is not Guid tenantId)
            return NursingOperationResult<NursingAssessmentDto>.Failure("Valid assessment type, shift, risk level, acuity and notes are required.", 400);

        var adm = await LoadActiveAdmissionAsync(hospitalId, admissionId, cancellationToken);
        if (adm is null) return NursingOperationResult<NursingAssessmentDto>.Failure("Active admission not found.", 404);

        var entity = new NursingAssessment
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            PatientId = adm.PatientId,
            DepartmentId = adm.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null)?.DepartmentId,
            AssessmentType = type,
            ShiftName = shift,
            FallRiskScore = input.FallRiskScore,
            FallRiskLevel = fallLevel,
            PainScore = input.PainScore,
            AcuityLevel = acuity,
            ConsciousnessLevel = consciousness,
            SummaryNotes = input.SummaryNotes.Trim(),
            IsolationRequired = input.IsolationRequired,
            IsolationType = input.IsolationType?.Trim(),
            AssessedAtUtc = DateTimeOffset.UtcNow,
            AssessedByIssuer = actor.Issuer.Trim(),
            AssessedBySubject = actor.Subject.Trim()
        };
        db.NursingAssessments.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingAssessmentDto>.Success(MapAssessment(entity));
    }

    public async Task<NursingOperationResult<NursingCarePlanDto>> CreateCarePlanAsync(
        Guid hospitalId, Guid admissionId, NursingCarePlanCreateInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !roleAssignments.CanManageHospital(NursingPermissions.CareManage, hospitalId))
            return NursingOperationResult<NursingCarePlanDto>.Failure("Admission not found.", 404);
        if (input is null || string.IsNullOrWhiteSpace(input.Title) || string.IsNullOrWhiteSpace(input.CareGoal) ||
            string.IsNullOrWhiteSpace(input.InterventionsSummary) || db.CurrentTenantId is not Guid tenantId)
            return NursingOperationResult<NursingCarePlanDto>.Failure("Title, care goal and interventions summary are required.", 400);

        var adm = await LoadActiveAdmissionAsync(hospitalId, admissionId, cancellationToken);
        if (adm is null) return NursingOperationResult<NursingCarePlanDto>.Failure("Active admission not found.", 404);

        var entity = new NursingCarePlan
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            PatientId = adm.PatientId,
            DepartmentId = adm.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null)?.DepartmentId,
            Title = input.Title.Trim(),
            CareGoal = input.CareGoal.Trim(),
            InterventionsSummary = input.InterventionsSummary.Trim(),
            Status = NursingCarePlanStatuses.Active,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CreatedByIssuer = actor.Issuer.Trim(),
            CreatedBySubject = actor.Subject.Trim()
        };
        db.NursingCarePlans.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingCarePlanDto>.Success(new NursingCarePlanDto(
            entity.Id, entity.HospitalId, entity.AdmissionId, entity.PatientId, entity.Title, entity.CareGoal,
            entity.InterventionsSummary, entity.Status, entity.StartedAtUtc, entity.ClosedAtUtc,
            entity.CreatedByIssuer, entity.CreatedBySubject, []));
    }

    public async Task<NursingOperationResult<NursingTaskDto>> CreateTaskAsync(
        Guid hospitalId, Guid admissionId, NursingTaskCreateInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !roleAssignments.CanManageHospital(NursingPermissions.CareManage, hospitalId))
            return NursingOperationResult<NursingTaskDto>.Failure("Admission not found.", 404);

        var category = NursingTaskCategories.Normalize(input?.Category);
        var priority = NursingTaskPriorities.Normalize(input?.Priority);
        if (input is null || category is null || priority is null || string.IsNullOrWhiteSpace(input.Title) ||
            input.DueWindowEndUtc <= input.DueWindowStartUtc || db.CurrentTenantId is not Guid tenantId)
            return NursingOperationResult<NursingTaskDto>.Failure("Valid title, category, priority and due window are required.", 400);

        var adm = await LoadActiveAdmissionAsync(hospitalId, admissionId, cancellationToken);
        if (adm is null) return NursingOperationResult<NursingTaskDto>.Failure("Active admission not found.", 404);

        var entity = new NursingTask
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            PatientId = adm.PatientId,
            CarePlanId = input.CarePlanId,
            DepartmentId = adm.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null)?.DepartmentId,
            Title = input.Title.Trim(),
            Category = category,
            Priority = priority,
            DueWindowStartUtc = input.DueWindowStartUtc,
            DueWindowEndUtc = input.DueWindowEndUtc,
            Status = NursingTaskStatuses.Open,
            AssignedNurseSubject = input.AssignedNurseSubject?.Trim(),
            CreatedByIssuer = actor.Issuer.Trim(),
            CreatedBySubject = actor.Subject.Trim()
        };
        db.NursingTasks.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingTaskDto>.Success(MapTask(entity));
    }

    public async Task<NursingOperationResult<NursingTaskDto>> TransitionTaskAsync(
        Guid hospitalId, Guid admissionId, Guid taskId, NursingTaskTransitionInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || taskId == Guid.Empty ||
            !roleAssignments.CanManageHospital(NursingPermissions.CareManage, hospitalId))
            return NursingOperationResult<NursingTaskDto>.Failure("Task not found.", 404);

        var status = NursingTaskStatuses.Normalize(input?.Status);
        if (input is null || status is null)
            return NursingOperationResult<NursingTaskDto>.Failure("Valid task status is required.", 400);
        if (status == NursingTaskStatuses.Escalated && string.IsNullOrWhiteSpace(input.Note))
            return NursingOperationResult<NursingTaskDto>.Failure("Escalation reason is required.", 400);

        var entity = await db.NursingTasks.FirstOrDefaultAsync(
            t => t.Id == taskId && t.HospitalId == hospitalId && t.AdmissionId == admissionId, cancellationToken);
        if (entity is null) return NursingOperationResult<NursingTaskDto>.Failure("Task not found.", 404);

        var now = DateTimeOffset.UtcNow;
        entity.Status = status;
        if (status == NursingTaskStatuses.Completed)
        {
            entity.CompletedAtUtc = now;
            entity.CompletionNote = input.Note?.Trim();
            entity.CompletedByIssuer = actor.Issuer.Trim();
            entity.CompletedBySubject = actor.Subject.Trim();
        }
        else if (status == NursingTaskStatuses.Escalated)
        {
            entity.EscalatedAtUtc = now;
            entity.EscalationReason = input.Note!.Trim();
            entity.EscalatedByIssuer = actor.Issuer.Trim();
            entity.EscalatedBySubject = actor.Subject.Trim();
        }

        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingTaskDto>.Success(MapTask(entity));
    }

    public async Task<NursingOperationResult<IReadOnlyList<NursingFlowsheetDto>>> ListFlowsheetsAsync(
        Guid hospitalId, Guid admissionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !CanReadCare(hospitalId))
            return NursingOperationResult<IReadOnlyList<NursingFlowsheetDto>>.Failure("Admission not found.", 404);

        var rows = await db.NursingObservationFlowsheets.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.AdmissionId == admissionId)
            .OrderByDescending(x => x.ObservedAtUtc)
            .Select(x => MapFlowsheet(x))
            .ToListAsync(cancellationToken);
        return NursingOperationResult<IReadOnlyList<NursingFlowsheetDto>>.Success(rows);
    }

    public async Task<NursingOperationResult<NursingFlowsheetDto>> CreateFlowsheetAsync(
        Guid hospitalId, Guid admissionId, NursingFlowsheetCreateInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !roleAssignments.CanManageHospital(NursingPermissions.CareManage, hospitalId))
            return NursingOperationResult<NursingFlowsheetDto>.Failure("Admission not found.", 404);
        if (input is null || (input.EscalatedToClinician && string.IsNullOrWhiteSpace(input.EscalationReason)) || db.CurrentTenantId is not Guid tenantId)
            return NursingOperationResult<NursingFlowsheetDto>.Failure("Valid flowsheet vitals and escalation reason (when escalated) are required.", 400);

        var adm = await LoadActiveAdmissionAsync(hospitalId, admissionId, cancellationToken);
        if (adm is null) return NursingOperationResult<NursingFlowsheetDto>.Failure("Active admission not found.", 404);

        var now = DateTimeOffset.UtcNow;
        var entity = new NursingObservationFlowsheet
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            PatientId = adm.PatientId,
            DepartmentId = adm.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null)?.DepartmentId,
            ObservedAtUtc = input.ObservedAtUtc ?? now,
            TemperatureCelsius = input.TemperatureCelsius,
            SystolicBpMmHg = input.SystolicBpMmHg,
            DiastolicBpMmHg = input.DiastolicBpMmHg,
            HeartRateBpm = input.HeartRateBpm,
            RespiratoryRatePerMin = input.RespiratoryRatePerMin,
            SpO2Percent = input.SpO2Percent,
            PainScore = input.PainScore,
            FluidIntakeMl = input.FluidIntakeMl,
            FluidOutputMl = input.FluidOutputMl,
            ShiftNotes = input.ShiftNotes?.Trim(),
            EscalatedToClinician = input.EscalatedToClinician,
            EscalationReason = input.EscalationReason?.Trim(),
            EscalatedAtUtc = input.EscalatedToClinician ? now : null,
            RecordedByIssuer = actor.Issuer.Trim(),
            RecordedBySubject = actor.Subject.Trim()
        };
        db.NursingObservationFlowsheets.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingFlowsheetDto>.Success(MapFlowsheet(entity));
    }

    public async Task<NursingOperationResult<IReadOnlyList<NursingShiftHandoverDto>>> ListHandoversAsync(
        Guid hospitalId, Guid admissionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !CanReadCare(hospitalId))
            return NursingOperationResult<IReadOnlyList<NursingShiftHandoverDto>>.Failure("Admission not found.", 404);

        var rows = await db.NursingShiftHandovers.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.AdmissionId == admissionId)
            .OrderByDescending(x => x.HandedOverAtUtc)
            .Select(x => MapHandover(x))
            .ToListAsync(cancellationToken);
        return NursingOperationResult<IReadOnlyList<NursingShiftHandoverDto>>.Success(rows);
    }

    public async Task<NursingOperationResult<NursingShiftHandoverDto>> CreateHandoverAsync(
        Guid hospitalId, Guid admissionId, NursingShiftHandoverCreateInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !roleAssignments.CanManageHospital(NursingPermissions.CareManage, hospitalId))
            return NursingOperationResult<NursingShiftHandoverDto>.Failure("Admission not found.", 404);

        var from = NursingShiftNames.Normalize(input?.FromShift);
        var to = NursingShiftNames.Normalize(input?.ToShift);
        if (input is null || from is null || to is null || string.IsNullOrWhiteSpace(input.Situation) ||
            string.IsNullOrWhiteSpace(input.Recommendation) || db.CurrentTenantId is not Guid tenantId)
            return NursingOperationResult<NursingShiftHandoverDto>.Failure("Valid shifts and SBAR situation/recommendation are required.", 400);

        var adm = await LoadActiveAdmissionAsync(hospitalId, admissionId, cancellationToken);
        if (adm is null) return NursingOperationResult<NursingShiftHandoverDto>.Failure("Active admission not found.", 404);

        var entity = new NursingShiftHandover
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            PatientId = adm.PatientId,
            DepartmentId = adm.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null)?.DepartmentId,
            FromShift = from,
            ToShift = to,
            Situation = input.Situation.Trim(),
            Background = input.Background?.Trim() ?? string.Empty,
            Assessment = input.Assessment?.Trim() ?? string.Empty,
            Recommendation = input.Recommendation.Trim(),
            Status = NursingHandoverStatuses.PendingAck,
            HandedOverAtUtc = DateTimeOffset.UtcNow,
            OutgoingByIssuer = actor.Issuer.Trim(),
            OutgoingBySubject = actor.Subject.Trim()
        };
        db.NursingShiftHandovers.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingShiftHandoverDto>.Success(MapHandover(entity));
    }

    public async Task<NursingOperationResult<NursingShiftHandoverDto>> AcknowledgeHandoverAsync(
        Guid hospitalId, Guid admissionId, Guid handoverId, NursingShiftHandoverAckInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || handoverId == Guid.Empty ||
            !roleAssignments.CanManageHospital(NursingPermissions.CareManage, hospitalId))
            return NursingOperationResult<NursingShiftHandoverDto>.Failure("Shift handover not found.", 404);

        var entity = await db.NursingShiftHandovers.FirstOrDefaultAsync(
            x => x.Id == handoverId && x.HospitalId == hospitalId && x.AdmissionId == admissionId, cancellationToken);
        if (entity is null) return NursingOperationResult<NursingShiftHandoverDto>.Failure("Shift handover not found.", 404);
        if (entity.Status != NursingHandoverStatuses.PendingAck)
            return NursingOperationResult<NursingShiftHandoverDto>.Failure("Shift handover has already been acknowledged.", 409);

        entity.Status = NursingHandoverStatuses.Acknowledged;
        entity.AcknowledgedAtUtc = DateTimeOffset.UtcNow;
        entity.AcknowledgedByIssuer = actor.Issuer.Trim();
        entity.AcknowledgedBySubject = actor.Subject.Trim();
        entity.AcknowledgementNote = input?.AcknowledgementNote?.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingShiftHandoverDto>.Success(MapHandover(entity));
    }

    public async Task<NursingOperationResult<IReadOnlyList<NursingMarEntryDto>>> ListMarEntriesAsync(
        Guid hospitalId, Guid admissionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty || !CanReadCare(hospitalId))
            return NursingOperationResult<IReadOnlyList<NursingMarEntryDto>>.Failure("Admission not found.", 404);

        var rows = await db.MedicationAdministrationRecords.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.AdmissionId == admissionId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => MapMar(x))
            .ToListAsync(cancellationToken);
        return NursingOperationResult<IReadOnlyList<NursingMarEntryDto>>.Success(rows);
    }

    public async Task<NursingOperationResult<NursingMarEntryDto>> RecordMarEntryAsync(
        Guid hospitalId, Guid admissionId, NursingMarCreateInput input, NursingActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(NursingPermissions.MarManage, hospitalId))
            return NursingOperationResult<NursingMarEntryDto>.Failure("Admission not found.", 404);

        var status = NursingMarStatuses.Normalize(input?.AdministrationStatus);
        if (input is null || status is null || string.IsNullOrWhiteSpace(input.OrderReference) ||
            string.IsNullOrWhiteSpace(input.MedicationName) || string.IsNullOrWhiteSpace(input.Dose) ||
            string.IsNullOrWhiteSpace(input.Route) || string.IsNullOrWhiteSpace(input.ScheduleSlotKey) ||
            db.CurrentTenantId is not Guid tenantId)
            return NursingOperationResult<NursingMarEntryDto>.Failure("Valid order reference, medication, dose, route, slot and MAR status are required.", 400);

        if (!input.IdentityConfirmed)
            return NursingOperationResult<NursingMarEntryDto>.Failure("Bedside patient identity confirmation is mandatory before recording MAR.", 400);

        if (status != NursingMarStatuses.Given && string.IsNullOrWhiteSpace(input.ExceptionReason))
            return NursingOperationResult<NursingMarEntryDto>.Failure("An exception reason is required when medication is Held, Refused, Missed or Delayed.", 400);

        if (input.IsHighAlert && string.IsNullOrWhiteSpace(input.WitnessNote))
            return NursingOperationResult<NursingMarEntryDto>.Failure("A witness note is required for high-alert medication administration.", 400);

        var adm = await LoadActiveAdmissionAsync(hospitalId, admissionId, cancellationToken);
        if (adm is null) return NursingOperationResult<NursingMarEntryDto>.Failure("Active admission not found.", 404);

        if (db.Database.IsNpgsql())
        {
            var lockKey = $"nursing-mar:{tenantId:N}:{admissionId:N}:{input.OrderReference.Trim()}:{input.ScheduleSlotKey.Trim()}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);
        }

        if (!input.IsPrn && await db.MedicationAdministrationRecords.AsNoTracking().AnyAsync(
            m => m.HospitalId == hospitalId && m.AdmissionId == admissionId &&
                 m.OrderReference == input.OrderReference.Trim() && m.ScheduleSlotKey == input.ScheduleSlotKey.Trim(), cancellationToken))
            return NursingOperationResult<NursingMarEntryDto>.Failure("This scheduled MAR slot has already been documented.", 409);

        var entity = new MedicationAdministrationRecord
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            AdmissionId = admissionId,
            PatientId = adm.PatientId,
            DepartmentId = adm.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null)?.DepartmentId,
            SourcePrescriptionId = input.SourcePrescriptionId,
            SourcePrescriptionItemId = input.SourcePrescriptionItemId,
            OrderReference = input.OrderReference.Trim(),
            MedicationName = input.MedicationName.Trim(),
            Dose = input.Dose.Trim(),
            Route = input.Route.Trim(),
            ScheduleSlotKey = input.ScheduleSlotKey.Trim(),
            ScheduledForUtc = input.ScheduledForUtc,
            AdministrationStatus = status,
            IsPrn = input.IsPrn,
            IsHighAlert = input.IsHighAlert,
            IdentityConfirmed = input.IdentityConfirmed,
            ExceptionReason = input.ExceptionReason?.Trim(),
            WitnessNote = input.WitnessNote?.Trim(),
            ClinicalObservationNote = input.ClinicalObservationNote?.Trim(),
            RecordedAtUtc = DateTimeOffset.UtcNow,
            AdministeredByIssuer = actor.Issuer.Trim(),
            AdministeredBySubject = actor.Subject.Trim()
        };
        db.MedicationAdministrationRecords.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return NursingOperationResult<NursingMarEntryDto>.Success(MapMar(entity));
    }

    private bool CanReadCare(Guid hospitalId) =>
        roleAssignments.CanAccessHospital(NursingPermissions.CareRead, hospitalId) ||
        roleAssignments.CanAccessHospital(NursingPermissions.CareManage, hospitalId) ||
        roleAssignments.CanAccessHospital(NursingPermissions.MarManage, hospitalId);

    private Task<InpatientAdmission?> LoadActiveAdmissionAsync(Guid hospitalId, Guid admissionId, CancellationToken ct) =>
        db.InpatientAdmissions.AsNoTracking()
            .Include(a => a.BedPlacements)
            .FirstOrDefaultAsync(a => a.Id == admissionId && a.HospitalId == hospitalId && a.Status == InpatientAdmissionStatuses.Active, ct);

    private static NursingAssessmentDto MapAssessment(NursingAssessment x) => new(
        x.Id, x.HospitalId, x.AdmissionId, x.PatientId, x.DepartmentId, x.AssessmentType, x.ShiftName,
        x.FallRiskScore, x.FallRiskLevel, x.PainScore, x.AcuityLevel, x.ConsciousnessLevel,
        x.SummaryNotes, x.IsolationRequired, x.IsolationType, x.AssessedAtUtc, x.AssessedByIssuer, x.AssessedBySubject);

    private static NursingTaskDto MapTask(NursingTask x) => new(
        x.Id, x.HospitalId, x.AdmissionId, x.PatientId, x.CarePlanId, x.Title, x.Category, x.Priority,
        x.DueWindowStartUtc, x.DueWindowEndUtc, x.Status, x.AssignedNurseSubject, x.CompletionNote,
        x.CompletedAtUtc, x.EscalationReason, x.EscalatedAtUtc, x.CreatedAtUtc);

    private static NursingFlowsheetDto MapFlowsheet(NursingObservationFlowsheet x) => new(
        x.Id, x.HospitalId, x.AdmissionId, x.PatientId, x.ObservedAtUtc, x.TemperatureCelsius,
        x.SystolicBpMmHg, x.DiastolicBpMmHg, x.HeartRateBpm, x.RespiratoryRatePerMin, x.SpO2Percent,
        x.PainScore, x.FluidIntakeMl, x.FluidOutputMl, x.ShiftNotes, x.EscalatedToClinician,
        x.EscalationReason, x.EscalatedAtUtc, x.RecordedByIssuer, x.RecordedBySubject);

    private static NursingShiftHandoverDto MapHandover(NursingShiftHandover x) => new(
        x.Id, x.HospitalId, x.AdmissionId, x.PatientId, x.FromShift, x.ToShift, x.Situation,
        x.Background, x.Assessment, x.Recommendation, x.Status, x.HandedOverAtUtc, x.OutgoingByIssuer,
        x.OutgoingBySubject, x.AcknowledgedAtUtc, x.AcknowledgedByIssuer, x.AcknowledgedBySubject, x.AcknowledgementNote);

    private static NursingMarEntryDto MapMar(MedicationAdministrationRecord x) => new(
        x.Id, x.HospitalId, x.AdmissionId, x.PatientId, x.SourcePrescriptionId, x.SourcePrescriptionItemId,
        x.OrderReference, x.MedicationName, x.Dose, x.Route, x.ScheduleSlotKey, x.ScheduledForUtc,
        x.AdministrationStatus, x.IsPrn, x.IsHighAlert, x.IdentityConfirmed, x.ExceptionReason,
        x.WitnessNote, x.ClinicalObservationNote, x.RecordedAtUtc, x.AdministeredByIssuer, x.AdministeredBySubject);
}
