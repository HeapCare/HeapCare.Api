using HeapCare.Application.Clinical;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Clinical;

public sealed class PatientChartService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IPatientChartService
{
    public async Task<PatientChartResult<PatientLongitudinalChartDto>> GetLongitudinalChartAsync(
        Guid hospitalId, Guid patientId, string? categoryFilter, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ClinicalChartPermissions.Read, hospitalId))
            return PatientChartResult<PatientLongitudinalChartDto>.Failure("Patient chart not found.", 404);

        var registered = await db.HospitalPatientRegistrations.AsNoTracking()
            .AnyAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken);
        if (!registered)
            return PatientChartResult<PatientLongitudinalChartDto>.Failure("Patient chart not found.", 404);

        var allergies = await db.PatientAllergies.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => MapAllergy(x))
            .ToListAsync(cancellationToken);

        var problems = await db.PatientProblems.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => MapProblem(x))
            .ToListAsync(cancellationToken);

        var medHistory = await db.PatientMedicationHistory.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => MapMedHistory(x))
            .ToListAsync(cancellationToken);

        var deptNames = await db.Departments.AsNoTracking()
            .Where(d => d.HospitalId == hospitalId)
            .ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken);

        var opdEncounters = await db.OpdEncounters.AsNoTracking()
            .Where(e => e.HospitalId == hospitalId && e.PatientId == patientId)
            .OrderByDescending(e => e.StartedAtUtc)
            .ToListAsync(cancellationToken);

        var encIds = opdEncounters.Select(e => e.Id).ToArray();
        var amendmentCounts = await db.OpdEncounterAmendments.AsNoTracking()
            .Where(a => encIds.Contains(a.EncounterId))
            .GroupBy(a => a.EncounterId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var opdVisits = opdEncounters.Select(e => new PatientChartOpdNoteSummaryDto(
            e.Id, e.DepartmentId, deptNames.GetValueOrDefault(e.DepartmentId, "OPD"),
            e.Status, e.ChiefComplaint, e.Assessment, e.Plan, e.StartedAtUtc, e.SignedAtUtc,
            amendmentCounts.GetValueOrDefault(e.Id))).ToList();

        var rxList = await db.OpdPrescriptions.AsNoTracking()
            .Where(p => p.HospitalId == hospitalId && p.PatientId == patientId)
            .OrderByDescending(p => p.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var rxIds = rxList.Select(p => p.Id).ToArray();
        var rxItemsMap = (await db.OpdPrescriptionItems.AsNoTracking()
            .Where(i => rxIds.Contains(i.PrescriptionId))
            .OrderBy(i => i.SortOrder)
            .ToListAsync(cancellationToken))
            .GroupBy(i => i.PrescriptionId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var prescriptions = rxList.Select(p => new PatientChartPrescriptionSummaryDto(
            p.Id, p.DepartmentId, p.PrescriptionNumber, p.Status, p.SignedAtUtc, p.CancelledAtUtc,
            (rxItemsMap.GetValueOrDefault(p.Id) ?? []).Select(i => new OpdPrescriptionHistoryLineDto(
                i.Id, i.MedicationDisplayName, i.GenericName, i.BrandName,
                i.DosageForm, i.Strength, i.Dose, i.Route, i.Frequency, i.DurationDays,
                i.Quantity, i.Instructions)).ToList())).ToList();

        var admissionsRaw = await db.InpatientAdmissions.AsNoTracking()
            .Include(a => a.BedPlacements)
            .Where(a => a.HospitalId == hospitalId && a.PatientId == patientId)
            .OrderByDescending(a => a.AdmittedAtUtc)
            .ToListAsync(cancellationToken);

        var wardNames = await db.Wards.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);
        var bedNumbers = await db.Beds.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Number, cancellationToken);

        var admissions = admissionsRaw.Select(a =>
        {
            var cur = a.BedPlacements.FirstOrDefault(p => p.EndedAtUtc == null) ?? a.BedPlacements.OrderByDescending(p => p.StartedAtUtc).FirstOrDefault();
            return new PatientChartAdmissionSummaryDto(
                a.Id, a.Status, a.AdmittedAtUtc, a.CancelledAtUtc, a.DischargedAtUtc,
                a.DischargeDisposition, a.DischargeSummary, a.BillingSettlementStatus,
                cur?.DepartmentId,
                cur is null ? null : deptNames.GetValueOrDefault(cur.DepartmentId),
                cur is null ? null : wardNames.GetValueOrDefault(cur.WardId),
                cur is null ? null : bedNumbers.GetValueOrDefault(cur.BedId));
        }).ToList();

        var vitals = await db.NursingObservationFlowsheets.AsNoTracking()
            .Where(v => v.HospitalId == hospitalId && v.PatientId == patientId)
            .OrderByDescending(v => v.ObservedAtUtc)
            .Select(v => new PatientChartVitalSummaryDto(
                v.Id, v.AdmissionId, v.ObservedAtUtc, v.TemperatureCelsius,
                v.SystolicBpMmHg, v.DiastolicBpMmHg, v.HeartRateBpm, v.RespiratoryRatePerMin,
                v.SpO2Percent, v.PainScore, v.FluidIntakeMl, v.FluidOutputMl, v.EscalatedToClinician))
            .ToListAsync(cancellationToken);

        var timeline = new List<PatientChartTimelineItemDto>();
        foreach (var a in allergies)
            timeline.Add(new PatientChartTimelineItemDto(a.Id, "Allergy", a.Allergen, $"{a.Severity} · {a.Reaction}", a.ClinicalStatus, a.RecordedAtUtc, null, null, a.VerificationStatus));
        foreach (var p in problems)
            timeline.Add(new PatientChartTimelineItemDto(p.Id, "Problem", p.ProblemDescription, p.TerminologyGovernanceNote ?? "Hospital clinical narrative", p.ClinicalStatus, p.RecordedAtUtc, null, null, p.TerminologyGovernanceStatus));
        foreach (var m in medHistory)
            timeline.Add(new PatientChartTimelineItemDto(m.Id, "Medication", m.MedicationName, $"{m.Dosage ?? ""} {m.Frequency ?? ""}".Trim(), m.ReconciliationStatus, m.RecordedAtUtc, null, null, m.SourceKind));
        foreach (var o in opdVisits)
            timeline.Add(new PatientChartTimelineItemDto(o.Id, "OPD", o.DepartmentName, o.ChiefComplaint ?? "OPD Encounter", o.Status, o.SignedAtUtc ?? o.StartedAtUtc, o.DepartmentId, o.DepartmentName, null));
        foreach (var rx in prescriptions)
            timeline.Add(new PatientChartTimelineItemDto(rx.Id, "Prescription", rx.PrescriptionNumber, $"{rx.Items.Count} medication(s)", rx.Status, rx.SignedAtUtc ?? DateTimeOffset.UtcNow, rx.DepartmentId, deptNames.GetValueOrDefault(rx.DepartmentId), null));
        foreach (var adm in admissions)
            timeline.Add(new PatientChartTimelineItemDto(adm.Id, "Admission", adm.CurrentWardName ?? "Inpatient", adm.DischargeSummary ?? "Inpatient admission", adm.Status, adm.DischargedAtUtc ?? adm.AdmittedAtUtc, adm.CurrentDepartmentId, adm.CurrentDepartmentName, adm.BillingSettlementStatus));
        foreach (var v in vitals)
            timeline.Add(new PatientChartTimelineItemDto(v.Id, "Vitals", "Nursing observation", $"HR {v.HeartRateBpm?.ToString() ?? "-"} · SpO2 {v.SpO2Percent?.ToString() ?? "-"}%", v.EscalatedToClinician ? "Escalated" : "Recorded", v.ObservedAtUtc, null, null, null));

        if (!string.IsNullOrWhiteSpace(categoryFilter))
        {
            var cat = categoryFilter.Trim();
            timeline = timeline.Where(t => string.Equals(t.Category, cat, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        timeline = timeline.OrderByDescending(t => t.OccurredAtUtc).ToList();

        return PatientChartResult<PatientLongitudinalChartDto>.Success(new PatientLongitudinalChartDto(
            hospitalId, patientId, DateTimeOffset.UtcNow, TerminologyGovernanceStatuses.Adr022Notice,
            allergies, problems, medHistory, opdVisits, prescriptions, admissions, vitals, timeline));
    }

    public async Task<PatientChartResult<IReadOnlyList<PatientAllergyDto>>> ListAllergiesAsync(
        Guid hospitalId, Guid patientId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ClinicalChartPermissions.Read, hospitalId))
            return PatientChartResult<IReadOnlyList<PatientAllergyDto>>.Failure("Patient not found.", 404);

        var rows = await db.PatientAllergies.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => MapAllergy(x))
            .ToListAsync(cancellationToken);
        return PatientChartResult<IReadOnlyList<PatientAllergyDto>>.Success(rows);
    }

    public async Task<PatientChartResult<PatientAllergyDto>> CreateAllergyAsync(
        Guid hospitalId, Guid patientId, PatientAllergyCreateInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<PatientAllergyDto>.Failure("Patient not found.", 404);

        var category = PatientAllergyCategories.Normalize(input?.Category);
        var severity = PatientAllergySeverities.Normalize(input?.Severity);
        var criticality = PatientAllergyCriticalities.Normalize(input?.Criticality);
        if (input is null || string.IsNullOrWhiteSpace(input.Allergen) || string.IsNullOrWhiteSpace(input.Reaction) ||
            category is null || severity is null || criticality is null || db.CurrentTenantId is not Guid tenantId)
            return PatientChartResult<PatientAllergyDto>.Failure("Valid allergen, category, reaction, severity and criticality are required.", 400);

        if (!await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken))
            return PatientChartResult<PatientAllergyDto>.Failure("Patient not found.", 404);

        var now = DateTimeOffset.UtcNow;
        var entity = new PatientAllergy
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = patientId,
            Allergen = input.Allergen.Trim(),
            Category = category,
            Reaction = input.Reaction.Trim(),
            Severity = severity,
            Criticality = criticality,
            VerificationStatus = input.VerifyNow ? PatientAllergyVerificationStatuses.Confirmed : PatientAllergyVerificationStatuses.Unconfirmed,
            ClinicalStatus = PatientAllergyClinicalStatuses.Active,
            OnsetAtUtc = input.OnsetAtUtc,
            RecordedAtUtc = now,
            RecordedByIssuer = actor.Issuer.Trim(),
            RecordedBySubject = actor.Subject.Trim(),
            VerifiedAtUtc = input.VerifyNow ? now : null,
            VerifiedByIssuer = input.VerifyNow ? actor.Issuer.Trim() : null,
            VerifiedBySubject = input.VerifyNow ? actor.Subject.Trim() : null
        };
        db.PatientAllergies.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<PatientAllergyDto>.Success(MapAllergy(entity));
    }

    public async Task<PatientChartResult<PatientAllergyDto>> UpdateAllergyStatusAsync(
        Guid hospitalId, Guid patientId, Guid allergyId, PatientAllergyStatusInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty || allergyId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<PatientAllergyDto>.Failure("Allergy not found.", 404);

        var clinStatus = PatientAllergyClinicalStatuses.Normalize(input?.ClinicalStatus);
        var verStatus = PatientAllergyVerificationStatuses.Normalize(input?.VerificationStatus);
        if (input is null || clinStatus is null || verStatus is null || string.IsNullOrWhiteSpace(input.Reason))
            return PatientChartResult<PatientAllergyDto>.Failure("Valid clinical status, verification status and reason are required.", 400);

        var entity = await db.PatientAllergies.FirstOrDefaultAsync(
            x => x.Id == allergyId && x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken);
        if (entity is null) return PatientChartResult<PatientAllergyDto>.Failure("Allergy not found.", 404);

        var now = DateTimeOffset.UtcNow;
        entity.ClinicalStatus = clinStatus;
        entity.VerificationStatus = verStatus;
        entity.StatusTransitionReason = input.Reason.Trim();
        if (verStatus == PatientAllergyVerificationStatuses.Confirmed && entity.VerifiedAtUtc is null)
        {
            entity.VerifiedAtUtc = now;
            entity.VerifiedByIssuer = actor.Issuer.Trim();
            entity.VerifiedBySubject = actor.Subject.Trim();
        }
        if (clinStatus is PatientAllergyClinicalStatuses.Resolved or PatientAllergyClinicalStatuses.Inactive)
            entity.ResolvedAtUtc ??= now;

        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<PatientAllergyDto>.Success(MapAllergy(entity));
    }

    public async Task<PatientChartResult<IReadOnlyList<PatientProblemDto>>> ListProblemsAsync(
        Guid hospitalId, Guid patientId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ClinicalChartPermissions.Read, hospitalId))
            return PatientChartResult<IReadOnlyList<PatientProblemDto>>.Failure("Patient not found.", 404);

        var rows = await db.PatientProblems.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => MapProblem(x))
            .ToListAsync(cancellationToken);
        return PatientChartResult<IReadOnlyList<PatientProblemDto>>.Success(rows);
    }

    public async Task<PatientChartResult<PatientProblemDto>> CreateProblemAsync(
        Guid hospitalId, Guid patientId, PatientProblemCreateInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<PatientProblemDto>.Failure("Patient not found.", 404);

        var verStatus = PatientProblemVerificationStatuses.Normalize(input?.VerificationStatus);
        var govStatus = TerminologyGovernanceStatuses.Normalize(input?.TerminologyGovernanceStatus);
        if (input is null || string.IsNullOrWhiteSpace(input.ProblemDescription) || verStatus is null || govStatus is null || db.CurrentTenantId is not Guid tenantId)
            return PatientChartResult<PatientProblemDto>.Failure("Valid problem description, verification status and ADR-022 governance status are required.", 400);

        if (!await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken))
            return PatientChartResult<PatientProblemDto>.Failure("Patient not found.", 404);

        var now = DateTimeOffset.UtcNow;
        var entity = new PatientProblem
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = patientId,
            SourceOpdEncounterId = input.SourceOpdEncounterId,
            SourceAdmissionId = input.SourceAdmissionId,
            ProblemDescription = input.ProblemDescription.Trim(),
            ClinicalStatus = PatientProblemClinicalStatuses.Active,
            VerificationStatus = verStatus,
            TerminologyGovernanceStatus = govStatus,
            TerminologyGovernanceNote = string.IsNullOrWhiteSpace(input.TerminologyGovernanceNote) ? TerminologyGovernanceStatuses.Adr022Notice : input.TerminologyGovernanceNote.Trim(),
            OnsetDate = input.OnsetDate,
            RecordedAtUtc = now,
            RecordedByIssuer = actor.Issuer.Trim(),
            RecordedBySubject = actor.Subject.Trim(),
            VerifiedAtUtc = verStatus == PatientProblemVerificationStatuses.Confirmed ? now : null,
            VerifiedByIssuer = verStatus == PatientProblemVerificationStatuses.Confirmed ? actor.Issuer.Trim() : null,
            VerifiedBySubject = verStatus == PatientProblemVerificationStatuses.Confirmed ? actor.Subject.Trim() : null
        };
        db.PatientProblems.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<PatientProblemDto>.Success(MapProblem(entity));
    }

    public async Task<PatientChartResult<PatientProblemDto>> UpdateProblemStatusAsync(
        Guid hospitalId, Guid patientId, Guid problemId, PatientProblemStatusInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty || problemId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<PatientProblemDto>.Failure("Problem not found.", 404);

        var clinStatus = PatientProblemClinicalStatuses.Normalize(input?.ClinicalStatus);
        var verStatus = PatientProblemVerificationStatuses.Normalize(input?.VerificationStatus);
        if (input is null || clinStatus is null || verStatus is null || string.IsNullOrWhiteSpace(input.Reason))
            return PatientChartResult<PatientProblemDto>.Failure("Valid clinical status, verification status and reason are required.", 400);

        var entity = await db.PatientProblems.FirstOrDefaultAsync(
            x => x.Id == problemId && x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken);
        if (entity is null) return PatientChartResult<PatientProblemDto>.Failure("Problem not found.", 404);

        var now = DateTimeOffset.UtcNow;
        entity.ClinicalStatus = clinStatus;
        entity.VerificationStatus = verStatus;
        entity.StatusTransitionReason = input.Reason.Trim();
        if (clinStatus == PatientProblemClinicalStatuses.Resolved)
            entity.ResolvedAtUtc ??= now;

        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<PatientProblemDto>.Success(MapProblem(entity));
    }

    public async Task<PatientChartResult<IReadOnlyList<PatientMedicationHistoryDto>>> ListMedicationHistoryAsync(
        Guid hospitalId, Guid patientId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ClinicalChartPermissions.Read, hospitalId))
            return PatientChartResult<IReadOnlyList<PatientMedicationHistoryDto>>.Failure("Patient not found.", 404);

        var rows = await db.PatientMedicationHistory.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => MapMedHistory(x))
            .ToListAsync(cancellationToken);
        return PatientChartResult<IReadOnlyList<PatientMedicationHistoryDto>>.Success(rows);
    }

    public async Task<PatientChartResult<PatientMedicationHistoryDto>> CreateMedicationHistoryAsync(
        Guid hospitalId, Guid patientId, PatientMedicationHistoryCreateInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<PatientMedicationHistoryDto>.Failure("Patient not found.", 404);

        var sourceKind = MedicationHistorySourceKinds.Normalize(input?.SourceKind);
        var recStatus = MedicationReconciliationStatuses.Normalize(input?.ReconciliationStatus);
        if (input is null || string.IsNullOrWhiteSpace(input.MedicationName) || sourceKind is null || recStatus is null || db.CurrentTenantId is not Guid tenantId)
            return PatientChartResult<PatientMedicationHistoryDto>.Failure("Valid medication name, source kind and reconciliation status are required.", 400);

        if (!await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken))
            return PatientChartResult<PatientMedicationHistoryDto>.Failure("Patient not found.", 404);

        var now = DateTimeOffset.UtcNow;
        var entity = new PatientMedicationHistory
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = patientId,
            SourceOpdPrescriptionId = input.SourceOpdPrescriptionId,
            SourceKind = sourceKind,
            MedicationName = input.MedicationName.Trim(),
            Dosage = input.Dosage?.Trim(),
            Route = input.Route?.Trim(),
            Frequency = input.Frequency?.Trim(),
            Instructions = input.Instructions?.Trim(),
            ReconciliationStatus = recStatus,
            ReconciliationNote = input.ReconciliationNote?.Trim(),
            StartedOn = input.StartedOn,
            StoppedOn = input.StoppedOn,
            RecordedAtUtc = now,
            RecordedByIssuer = actor.Issuer.Trim(),
            RecordedBySubject = actor.Subject.Trim(),
            ReconciledAtUtc = recStatus == MedicationReconciliationStatuses.Verified ? now : null,
            ReconciledByIssuer = recStatus == MedicationReconciliationStatuses.Verified ? actor.Issuer.Trim() : null,
            ReconciledBySubject = recStatus == MedicationReconciliationStatuses.Verified ? actor.Subject.Trim() : null
        };
        db.PatientMedicationHistory.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<PatientMedicationHistoryDto>.Success(MapMedHistory(entity));
    }

    public async Task<PatientChartResult<PatientMedicationHistoryDto>> ReconcileMedicationHistoryAsync(
        Guid hospitalId, Guid patientId, Guid entryId, PatientMedicationReconcileInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty || entryId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<PatientMedicationHistoryDto>.Failure("Medication history entry not found.", 404);

        var recStatus = MedicationReconciliationStatuses.Normalize(input?.ReconciliationStatus);
        if (input is null || recStatus is null || string.IsNullOrWhiteSpace(input.ReconciliationNote))
            return PatientChartResult<PatientMedicationHistoryDto>.Failure("Valid reconciliation status and note are required.", 400);

        var entity = await db.PatientMedicationHistory.FirstOrDefaultAsync(
            x => x.Id == entryId && x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken);
        if (entity is null) return PatientChartResult<PatientMedicationHistoryDto>.Failure("Medication history entry not found.", 404);

        var now = DateTimeOffset.UtcNow;
        entity.ReconciliationStatus = recStatus;
        entity.ReconciliationNote = input.ReconciliationNote.Trim();
        entity.StoppedOn = input.StoppedOn ?? entity.StoppedOn;
        entity.ReconciledAtUtc = now;
        entity.ReconciledByIssuer = actor.Issuer.Trim();
        entity.ReconciledBySubject = actor.Subject.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<PatientMedicationHistoryDto>.Success(MapMedHistory(entity));
    }

    private static PatientAllergyDto MapAllergy(PatientAllergy x) => new(
        x.Id, x.HospitalId, x.PatientId, x.Allergen, x.Category, x.Reaction, x.Severity, x.Criticality,
        x.VerificationStatus, x.ClinicalStatus, x.OnsetAtUtc, x.RecordedAtUtc, x.RecordedByIssuer,
        x.RecordedBySubject, x.VerifiedAtUtc, x.VerifiedByIssuer, x.VerifiedBySubject, x.ResolvedAtUtc,
        x.StatusTransitionReason);

    private static PatientProblemDto MapProblem(PatientProblem x) => new(
        x.Id, x.HospitalId, x.PatientId, x.SourceOpdEncounterId, x.SourceAdmissionId, x.ProblemDescription,
        x.ClinicalStatus, x.VerificationStatus, x.TerminologyGovernanceStatus, x.TerminologyGovernanceNote,
        x.OnsetDate, x.RecordedAtUtc, x.RecordedByIssuer, x.RecordedBySubject, x.VerifiedAtUtc,
        x.VerifiedByIssuer, x.VerifiedBySubject, x.ResolvedAtUtc, x.StatusTransitionReason);

    private static PatientMedicationHistoryDto MapMedHistory(PatientMedicationHistory x) => new(
        x.Id, x.HospitalId, x.PatientId, x.SourceOpdPrescriptionId, x.SourceKind, x.MedicationName,
        x.Dosage, x.Route, x.Frequency, x.Instructions, x.ReconciliationStatus, x.ReconciliationNote,
        x.StartedOn, x.StoppedOn, x.RecordedAtUtc, x.RecordedByIssuer, x.RecordedBySubject,
        x.ReconciledAtUtc, x.ReconciledByIssuer, x.ReconciledBySubject);

    public async Task<PatientChartResult<IReadOnlyList<StructuredDiagnosisDto>>> ListStructuredDiagnosesAsync(
        Guid hospitalId, Guid patientId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ClinicalChartPermissions.Read, hospitalId))
            return PatientChartResult<IReadOnlyList<StructuredDiagnosisDto>>.Failure("Patient chart not found.", 404);

        var items = await db.StructuredDiagnoses.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PatientId == patientId)
            .OrderByDescending(x => x.SignedAtUtc)
            .Select(x => MapDiagnosis(x))
            .ToListAsync(cancellationToken);
        return PatientChartResult<IReadOnlyList<StructuredDiagnosisDto>>.Success(items);
    }

    public async Task<PatientChartResult<StructuredDiagnosisDto>> CreateStructuredDiagnosisAsync(
        Guid hospitalId, Guid patientId, CreateStructuredDiagnosisInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("Patient chart not found.", 404);

        if (input.TerminologySystem is not ("ICD-10" or "SNOMED-CT"))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("TerminologySystem must be ICD-10 or SNOMED-CT per ADR-022.", 400);
        if (input.DiagnosisRole is not ("Primary" or "Secondary"))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("DiagnosisRole must be Primary or Secondary.", 400);
        if (input.ClinicalStatus is not ("Provisional" or "Confirmed" or "RuledOut"))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("ClinicalStatus must be Provisional, Confirmed, or RuledOut.", 400);
        if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.DisplayTerm))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("Code and DisplayTerm are required.", 400);

        var registered = await db.HospitalPatientRegistrations.AsNoTracking()
            .AnyAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId, cancellationToken);
        if (!registered)
            return PatientChartResult<StructuredDiagnosisDto>.Failure("Patient chart not found.", 404);

        var entity = new StructuredDiagnosis
        {
            HospitalId = hospitalId,
            PatientId = patientId,
            EncounterId = input.EncounterId,
            AdmissionId = input.AdmissionId,
            TerminologySystem = input.TerminologySystem,
            Code = input.Code.Trim(),
            DisplayTerm = input.DisplayTerm.Trim(),
            DiagnosisRole = input.DiagnosisRole,
            ClinicalStatus = input.ClinicalStatus,
            SignedByIssuer = actor.Issuer,
            SignedBySubject = actor.Subject,
            SignedAtUtc = DateTimeOffset.UtcNow
        };
        db.StructuredDiagnoses.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<StructuredDiagnosisDto>.Success(MapDiagnosis(entity));
    }

    public async Task<PatientChartResult<StructuredDiagnosisDto>> CorrectStructuredDiagnosisAsync(
        Guid hospitalId, Guid patientId, Guid diagnosisId, CorrectStructuredDiagnosisInput input, PatientChartActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ClinicalChartPermissions.Manage, hospitalId))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("Patient chart not found.", 404);
        if (string.IsNullOrWhiteSpace(input.CorrectionReason))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("CorrectionReason is required for append-only diagnosis correction.", 400);
        if (input.TerminologySystem is not ("ICD-10" or "SNOMED-CT"))
            return PatientChartResult<StructuredDiagnosisDto>.Failure("TerminologySystem must be ICD-10 or SNOMED-CT per ADR-022.", 400);

        var existing = await db.StructuredDiagnoses
            .SingleOrDefaultAsync(x => x.HospitalId == hospitalId && x.PatientId == patientId && x.Id == diagnosisId, cancellationToken);
        if (existing is null)
            return PatientChartResult<StructuredDiagnosisDto>.Failure("Structured diagnosis not found.", 404);
        if (existing.ClinicalStatus == "EnteredInError")
            return PatientChartResult<StructuredDiagnosisDto>.Failure("Superseded diagnosis cannot be corrected twice.", 409);

        existing.ClinicalStatus = "EnteredInError";
        var replacement = new StructuredDiagnosis
        {
            HospitalId = hospitalId,
            PatientId = patientId,
            EncounterId = existing.EncounterId,
            AdmissionId = existing.AdmissionId,
            TerminologySystem = input.TerminologySystem,
            Code = input.Code.Trim(),
            DisplayTerm = input.DisplayTerm.Trim(),
            DiagnosisRole = input.DiagnosisRole,
            ClinicalStatus = input.ClinicalStatus,
            AmendsDiagnosisId = existing.Id,
            CorrectionReason = input.CorrectionReason.Trim(),
            SignedByIssuer = actor.Issuer,
            SignedBySubject = actor.Subject,
            SignedAtUtc = DateTimeOffset.UtcNow
        };
        db.StructuredDiagnoses.Add(replacement);
        await db.SaveChangesAsync(cancellationToken);
        return PatientChartResult<StructuredDiagnosisDto>.Success(MapDiagnosis(replacement));
    }

    private static StructuredDiagnosisDto MapDiagnosis(StructuredDiagnosis x) => new(
        x.Id, x.HospitalId, x.PatientId, x.EncounterId, x.AdmissionId,
        x.TerminologySystem, x.Code, x.DisplayTerm, x.DiagnosisRole, x.ClinicalStatus,
        x.AmendsDiagnosisId, x.CorrectionReason, x.SignedByIssuer, x.SignedBySubject, x.SignedAtUtc);
}
