using HeapCare.Application.DiagnosticsAcute;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.DiagnosticsAcute;

internal sealed class DiagnosticsAndAcuteService(
    HeapCareDbContext db,
    ITenantContext tenantContext,
    ITenantRoleAssignmentContext roleAssignmentContext) : IDiagnosticsAndAcuteService
{
    private Guid RequireTenantId() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private bool HasPerm(Guid hospitalId, string perm) =>
        roleAssignmentContext.Assignments.Any(a =>
            a.Permissions.Contains(perm, StringComparer.Ordinal) &&
            a.Scopes.Any(s => s.ScopeType == OrganizationScopeTypes.Tenant ||
                              (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId)));

    // --- M12 LIS ---
    public async Task<DiagOpResult<IReadOnlyList<LabOrderDto>>> ListLabOrdersAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.LisRead) && !HasPerm(hospitalId, DiagnosticsAcutePermissions.LisManage))
            return DiagOpResult<IReadOnlyList<LabOrderDto>>.Fail("LIS read permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.LabOrders.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new LabOrderDto(x.Id, x.HospitalId, x.PatientId, x.OrderNumber, x.TestCode, x.TestName, x.Priority, x.Status, x.SpecimenBarcode, x.ResultSummary, x.VerifiedBySubject, x.VerifiedAtUtc))
            .ToListAsync(ct);
        return DiagOpResult<IReadOnlyList<LabOrderDto>>.Ok(items);
    }

    public async Task<DiagOpResult<LabOrderDto>> CreateLabOrderAsync(Guid hospitalId, CreateLabOrderInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.LisManage))
            return DiagOpResult<LabOrderDto>.Fail("LIS manage permission required.", 403);
        if (string.IsNullOrWhiteSpace(input.TestCode) || string.IsNullOrWhiteSpace(input.TestName))
            return DiagOpResult<LabOrderDto>.Fail("TestCode and TestName are required.");
        var tenantId = RequireTenantId();
        var entity = new LabOrder
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            OrderNumber = $"LAB-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            TestCode = input.TestCode.Trim(),
            TestName = input.TestName.Trim(),
            Priority = string.IsNullOrWhiteSpace(input.Priority) ? "Routine" : input.Priority.Trim(),
            Status = "Ordered",
            OrderedBySubject = actor
        };
        db.LabOrders.Add(entity);
        await db.SaveChangesAsync(ct);
        return DiagOpResult<LabOrderDto>.Created(MapLab(entity));
    }

    public async Task<DiagOpResult<LabOrderDto>> CollectLabSpecimenAsync(Guid hospitalId, Guid orderId, CollectLabSpecimenInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.LisManage))
            return DiagOpResult<LabOrderDto>.Fail("LIS manage permission required.", 403);
        if (string.IsNullOrWhiteSpace(input.SpecimenBarcode))
            return DiagOpResult<LabOrderDto>.Fail("SpecimenBarcode is required.");
        var tenantId = RequireTenantId();
        var entity = await db.LabOrders.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == orderId, ct);
        if (entity is null) return DiagOpResult<LabOrderDto>.Fail("Lab order not found.", 404);
        if (entity.Status == "Verified") return DiagOpResult<LabOrderDto>.Fail("Verified lab order cannot be modified.", 409);
        if (entity.Status == "Collected") return DiagOpResult<LabOrderDto>.Fail("Lab specimen has already been collected.", 409);
        if (entity.Status != "Ordered") return DiagOpResult<LabOrderDto>.Fail($"Lab specimen cannot be collected when order status is '{entity.Status}'.", 409);
        entity.SpecimenBarcode = input.SpecimenBarcode.Trim();
        entity.Status = "Collected";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<LabOrderDto>.Ok(MapLab(entity));
    }

    public async Task<DiagOpResult<LabOrderDto>> VerifyLabResultAsync(Guid hospitalId, Guid orderId, VerifyLabResultInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.LisManage))
            return DiagOpResult<LabOrderDto>.Fail("LIS manage permission required.", 403);
        if (string.IsNullOrWhiteSpace(input.ResultSummary))
            return DiagOpResult<LabOrderDto>.Fail("ResultSummary is required.");
        var tenantId = RequireTenantId();
        var entity = await db.LabOrders.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == orderId, ct);
        if (entity is null) return DiagOpResult<LabOrderDto>.Fail("Lab order not found.", 404);
        if (entity.Status == "Verified") return DiagOpResult<LabOrderDto>.Fail("Verified lab report is immutable.", 409);
        if (entity.Status != "Collected" || string.IsNullOrWhiteSpace(entity.SpecimenBarcode))
            return DiagOpResult<LabOrderDto>.Fail($"Lab result cannot be verified before specimen collection (current status: '{entity.Status}').", 409);
        entity.ResultSummary = input.ResultSummary.Trim();
        entity.AbnormalFlag = string.IsNullOrWhiteSpace(input.AbnormalFlag) ? "Normal" : input.AbnormalFlag.Trim();
        entity.Status = "Verified";
        entity.VerifiedBySubject = actor;
        entity.VerifiedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return DiagOpResult<LabOrderDto>.Ok(MapLab(entity));
    }

    // --- M13 RIS / PACS ---
    public async Task<DiagOpResult<IReadOnlyList<ImagingOrderDto>>> ListImagingOrdersAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.RisRead) && !HasPerm(hospitalId, DiagnosticsAcutePermissions.RisManage))
            return DiagOpResult<IReadOnlyList<ImagingOrderDto>>.Fail("RIS read permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.ImagingOrders.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new ImagingOrderDto(x.Id, x.HospitalId, x.PatientId, x.OrderNumber, x.Modality, x.StudyDescription, x.Status, x.DicomStudyUid, x.ReportImpression, x.VerifiedAtUtc))
            .ToListAsync(ct);
        return DiagOpResult<IReadOnlyList<ImagingOrderDto>>.Ok(items);
    }

    public async Task<DiagOpResult<ImagingOrderDto>> CreateImagingOrderAsync(Guid hospitalId, CreateImagingOrderInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.RisManage))
            return DiagOpResult<ImagingOrderDto>.Fail("RIS manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new ImagingOrder
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            OrderNumber = $"RIS-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            Modality = input.Modality.Trim(),
            StudyDescription = input.StudyDescription.Trim(),
            Status = "Ordered",
            OrderedBySubject = actor
        };
        db.ImagingOrders.Add(entity);
        await db.SaveChangesAsync(ct);
        return DiagOpResult<ImagingOrderDto>.Created(MapImg(entity));
    }

    public async Task<DiagOpResult<ImagingOrderDto>> CompleteImagingAcquisitionAsync(Guid hospitalId, Guid orderId, CompleteImagingAcquisitionInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.RisManage))
            return DiagOpResult<ImagingOrderDto>.Fail("RIS manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.ImagingOrders.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == orderId, ct);
        if (entity is null) return DiagOpResult<ImagingOrderDto>.Fail("Imaging order not found.", 404);
        if (entity.Status == "Verified") return DiagOpResult<ImagingOrderDto>.Fail("Verified imaging order cannot be modified.", 409);
        if (entity.Status == "Acquired") return DiagOpResult<ImagingOrderDto>.Fail("Imaging study has already been acquired.", 409);
        if (entity.Status != "Ordered") return DiagOpResult<ImagingOrderDto>.Fail($"Imaging acquisition cannot complete when order status is '{entity.Status}'.", 409);
        if (string.IsNullOrWhiteSpace(input.DicomStudyUid)) return DiagOpResult<ImagingOrderDto>.Fail("DicomStudyUid is required.");
        entity.DicomStudyUid = input.DicomStudyUid.Trim();
        entity.Status = "Acquired";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<ImagingOrderDto>.Ok(MapImg(entity));
    }

    public async Task<DiagOpResult<ImagingOrderDto>> VerifyRadiologyReportAsync(Guid hospitalId, Guid orderId, VerifyRadiologyReportInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.RisManage))
            return DiagOpResult<ImagingOrderDto>.Fail("RIS manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.ImagingOrders.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == orderId, ct);
        if (entity is null) return DiagOpResult<ImagingOrderDto>.Fail("Imaging order not found.", 404);
        if (entity.Status == "Verified") return DiagOpResult<ImagingOrderDto>.Fail("Verified radiology report is immutable.", 409);
        if (entity.Status != "Acquired" || string.IsNullOrWhiteSpace(entity.DicomStudyUid))
            return DiagOpResult<ImagingOrderDto>.Fail($"Radiology report cannot be verified before image acquisition (current status: '{entity.Status}').", 409);
        if (string.IsNullOrWhiteSpace(input.ReportImpression)) return DiagOpResult<ImagingOrderDto>.Fail("ReportImpression is required.");
        entity.ReportImpression = input.ReportImpression.Trim();
        entity.Status = "Verified";
        entity.VerifiedBySubject = actor;
        entity.VerifiedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return DiagOpResult<ImagingOrderDto>.Ok(MapImg(entity));
    }

    // --- M15 Blood Bank ---
    public async Task<DiagOpResult<IReadOnlyList<BloodBankUnitDto>>> ListBloodUnitsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.BloodBankRead) && !HasPerm(hospitalId, DiagnosticsAcutePermissions.BloodBankManage))
            return DiagOpResult<IReadOnlyList<BloodBankUnitDto>>.Fail("Blood bank read permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.BloodBankUnits.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderBy(x => x.ExpiresAtUtc)
            .Select(x => new BloodBankUnitDto(x.Id, x.HospitalId, x.UnitNumber, x.ComponentType, x.AboGroup, x.RhFactor, x.Status, x.ExpiresAtUtc, x.CrossmatchedPatientId, x.IssuedPatientId, x.ReactionNotes))
            .ToListAsync(ct);
        return DiagOpResult<IReadOnlyList<BloodBankUnitDto>>.Ok(items);
    }

    public async Task<DiagOpResult<BloodBankUnitDto>> RegisterBloodUnitAsync(Guid hospitalId, RegisterBloodUnitInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.BloodBankManage))
            return DiagOpResult<BloodBankUnitDto>.Fail("Blood bank manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new BloodBankUnit
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            UnitNumber = input.UnitNumber.Trim(),
            ComponentType = input.ComponentType.Trim(),
            AboGroup = input.AboGroup.Trim(),
            RhFactor = input.RhFactor.Trim(),
            Status = "Available",
            ExpiresAtUtc = input.ExpiresAtUtc,
            RegisteredBySubject = actor
        };
        db.BloodBankUnits.Add(entity);
        await db.SaveChangesAsync(ct);
        return DiagOpResult<BloodBankUnitDto>.Created(MapBlood(entity));
    }

    public async Task<DiagOpResult<BloodBankUnitDto>> CrossmatchBloodUnitAsync(Guid hospitalId, Guid unitId, CrossmatchBloodUnitInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.BloodBankManage))
            return DiagOpResult<BloodBankUnitDto>.Fail("Blood bank manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.BloodBankUnits.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == unitId, ct);
        if (entity is null) return DiagOpResult<BloodBankUnitDto>.Fail("Blood unit not found.", 404);
        if (entity.Status != "Available")
            return DiagOpResult<BloodBankUnitDto>.Fail($"Only Available blood units can be crossmatched (current status: '{entity.Status}').", 409);
        if (entity.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            return DiagOpResult<BloodBankUnitDto>.Fail("Expired blood unit cannot be crossmatched.", 409);
        if (!string.Equals(input.CompatibilityResult, "Compatible", StringComparison.OrdinalIgnoreCase))
            return DiagOpResult<BloodBankUnitDto>.Fail("Incompatible crossmatch blocks unit reservation.", 409);
        entity.CrossmatchedPatientId = input.PatientId;
        entity.Status = "Crossmatched";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<BloodBankUnitDto>.Ok(MapBlood(entity));
    }

    public async Task<DiagOpResult<BloodBankUnitDto>> IssueBloodUnitAsync(Guid hospitalId, Guid unitId, IssueBloodUnitInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.BloodBankManage))
            return DiagOpResult<BloodBankUnitDto>.Fail("Blood bank manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.BloodBankUnits.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == unitId, ct);
        if (entity is null) return DiagOpResult<BloodBankUnitDto>.Fail("Blood unit not found.", 404);
        if (entity.Status != "Crossmatched" || entity.CrossmatchedPatientId != input.PatientId)
            return DiagOpResult<BloodBankUnitDto>.Fail("Blood unit must be crossmatched for this exact patient before issue.", 409);
        entity.IssuedPatientId = input.PatientId;
        entity.Status = "Issued";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<BloodBankUnitDto>.Ok(MapBlood(entity));
    }

    public async Task<DiagOpResult<BloodBankUnitDto>> RecordTransfusionReactionAsync(Guid hospitalId, Guid unitId, TransfusionReactionInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.BloodBankManage))
            return DiagOpResult<BloodBankUnitDto>.Fail("Blood bank manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.BloodBankUnits.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == unitId, ct);
        if (entity is null) return DiagOpResult<BloodBankUnitDto>.Fail("Blood unit not found.", 404);
        if (entity.Status is not ("Issued" or "ReactionFlagged"))
            return DiagOpResult<BloodBankUnitDto>.Fail($"Transfusion reaction can only be recorded for an Issued unit (current status: '{entity.Status}').", 409);
        if (string.IsNullOrWhiteSpace(input.ReactionNotes)) return DiagOpResult<BloodBankUnitDto>.Fail("ReactionNotes are required.");
        entity.ReactionNotes = input.ReactionNotes.Trim();
        entity.Status = "ReactionFlagged";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<BloodBankUnitDto>.Ok(MapBlood(entity));
    }

    // --- M07 Emergency & Trauma ---
    public async Task<DiagOpResult<IReadOnlyList<EmergencyVisitDto>>> ListEmergencyVisitsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.EmergencyRead) && !HasPerm(hospitalId, DiagnosticsAcutePermissions.EmergencyManage))
            return DiagOpResult<IReadOnlyList<EmergencyVisitDto>>.Fail("ED read permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.EmergencyVisits.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.ArrivedAtUtc)
            .Select(x => new EmergencyVisitDto(x.Id, x.HospitalId, x.PatientId, x.TriageAcuity, x.ChiefComplaint, x.AssignedBay, x.Status, x.Disposition, x.ArrivedAtUtc))
            .ToListAsync(ct);
        return DiagOpResult<IReadOnlyList<EmergencyVisitDto>>.Ok(items);
    }

    public async Task<DiagOpResult<EmergencyVisitDto>> CreateEmergencyVisitAsync(Guid hospitalId, CreateEmergencyVisitInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.EmergencyManage))
            return DiagOpResult<EmergencyVisitDto>.Fail("ED manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new EmergencyVisit
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            TriageAcuity = input.TriageAcuity.Trim(),
            ChiefComplaint = input.ChiefComplaint.Trim(),
            AssignedBay = input.AssignedBay?.Trim(),
            Status = "Active",
            ArrivedAtUtc = DateTimeOffset.UtcNow,
            TriagedBySubject = actor
        };
        db.EmergencyVisits.Add(entity);
        await db.SaveChangesAsync(ct);
        return DiagOpResult<EmergencyVisitDto>.Created(new EmergencyVisitDto(entity.Id, entity.HospitalId, entity.PatientId, entity.TriageAcuity, entity.ChiefComplaint, entity.AssignedBay, entity.Status, entity.Disposition, entity.ArrivedAtUtc));
    }

    public async Task<DiagOpResult<EmergencyVisitDto>> UpdateEmergencyDispositionAsync(Guid hospitalId, Guid visitId, UpdateEmergencyDispositionInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.EmergencyManage))
            return DiagOpResult<EmergencyVisitDto>.Fail("ED manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.EmergencyVisits.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == visitId, ct);
        if (entity is null) return DiagOpResult<EmergencyVisitDto>.Fail("Emergency visit not found.", 404);
        entity.Disposition = input.Disposition.Trim();
        if (!string.IsNullOrWhiteSpace(input.AssignedBay)) entity.AssignedBay = input.AssignedBay.Trim();
        entity.Status = "Disposed";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<EmergencyVisitDto>.Ok(new EmergencyVisitDto(entity.Id, entity.HospitalId, entity.PatientId, entity.TriageAcuity, entity.ChiefComplaint, entity.AssignedBay, entity.Status, entity.Disposition, entity.ArrivedAtUtc));
    }

    // --- M10 OT Management ---
    public async Task<DiagOpResult<IReadOnlyList<OtBookingDto>>> ListOtBookingsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.OtRead) && !HasPerm(hospitalId, DiagnosticsAcutePermissions.OtManage))
            return DiagOpResult<IReadOnlyList<OtBookingDto>>.Fail("OT read permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.OtBookings.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderBy(x => x.ScheduledStartUtc)
            .Select(x => new OtBookingDto(x.Id, x.HospitalId, x.PatientId, x.TheatreRoom, x.ProcedureName, x.Status, x.WhoChecklistCompleted, x.ScheduledStartUtc, x.IntraOpNotes))
            .ToListAsync(ct);
        return DiagOpResult<IReadOnlyList<OtBookingDto>>.Ok(items);
    }

    public async Task<DiagOpResult<OtBookingDto>> CreateOtBookingAsync(Guid hospitalId, CreateOtBookingInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.OtManage))
            return DiagOpResult<OtBookingDto>.Fail("OT manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new OtBooking
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            TheatreRoom = input.TheatreRoom.Trim(),
            ProcedureName = input.ProcedureName.Trim(),
            Status = "Scheduled",
            WhoChecklistCompleted = false,
            ScheduledStartUtc = input.ScheduledStartUtc,
            BookedBySubject = actor
        };
        db.OtBookings.Add(entity);
        await db.SaveChangesAsync(ct);
        return DiagOpResult<OtBookingDto>.Created(new OtBookingDto(entity.Id, entity.HospitalId, entity.PatientId, entity.TheatreRoom, entity.ProcedureName, entity.Status, entity.WhoChecklistCompleted, entity.ScheduledStartUtc, entity.IntraOpNotes));
    }

    public async Task<DiagOpResult<OtBookingDto>> CompleteOtChecklistAsync(Guid hospitalId, Guid bookingId, CompleteOtChecklistInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.OtManage))
            return DiagOpResult<OtBookingDto>.Fail("OT manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.OtBookings.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == bookingId, ct);
        if (entity is null) return DiagOpResult<OtBookingDto>.Fail("OT booking not found.", 404);
        entity.WhoChecklistCompleted = true;
        entity.ChecklistNotes = input.ChecklistNotes.Trim();
        entity.Status = "ChecklistVerified";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<OtBookingDto>.Ok(new OtBookingDto(entity.Id, entity.HospitalId, entity.PatientId, entity.TheatreRoom, entity.ProcedureName, entity.Status, entity.WhoChecklistCompleted, entity.ScheduledStartUtc, entity.IntraOpNotes));
    }

    public async Task<DiagOpResult<OtBookingDto>> CompleteOtSurgeryAsync(Guid hospitalId, Guid bookingId, CompleteOtSurgeryInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.OtManage))
            return DiagOpResult<OtBookingDto>.Fail("OT manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.OtBookings.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == bookingId, ct);
        if (entity is null) return DiagOpResult<OtBookingDto>.Fail("OT booking not found.", 404);
        if (!entity.WhoChecklistCompleted)
            return DiagOpResult<OtBookingDto>.Fail("WHO surgical safety checklist must be completed before surgery completion.", 409);
        entity.IntraOpNotes = input.IntraOpNotes.Trim();
        entity.Status = "Completed";
        await db.SaveChangesAsync(ct);
        return DiagOpResult<OtBookingDto>.Ok(new OtBookingDto(entity.Id, entity.HospitalId, entity.PatientId, entity.TheatreRoom, entity.ProcedureName, entity.Status, entity.WhoChecklistCompleted, entity.ScheduledStartUtc, entity.IntraOpNotes));
    }

    // --- M11 ICU / CCU / HDU ---
    public async Task<DiagOpResult<IReadOnlyList<IcuStayDto>>> ListIcuStaysAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.IcuRead) && !HasPerm(hospitalId, DiagnosticsAcutePermissions.IcuManage))
            return DiagOpResult<IReadOnlyList<IcuStayDto>>.Fail("ICU read permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.IcuStays.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.AdmittedAtUtc)
            .Select(x => new IcuStayDto(x.Id, x.HospitalId, x.PatientId, x.BedCode, x.UnitType, x.Status, x.VentilatorMode, x.Fio2Percent, x.ApacheOrSofaScore, x.AdmittedAtUtc))
            .ToListAsync(ct);
        return DiagOpResult<IReadOnlyList<IcuStayDto>>.Ok(items);
    }

    public async Task<DiagOpResult<IcuStayDto>> CreateIcuStayAsync(Guid hospitalId, CreateIcuStayInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.IcuManage))
            return DiagOpResult<IcuStayDto>.Fail("ICU manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new IcuStay
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            BedCode = input.BedCode.Trim(),
            UnitType = string.IsNullOrWhiteSpace(input.UnitType) ? "ICU" : input.UnitType.Trim(),
            Status = "Active",
            AdmittedAtUtc = DateTimeOffset.UtcNow,
            AdmittedBySubject = actor
        };
        db.IcuStays.Add(entity);
        await db.SaveChangesAsync(ct);
        return DiagOpResult<IcuStayDto>.Created(new IcuStayDto(entity.Id, entity.HospitalId, entity.PatientId, entity.BedCode, entity.UnitType, entity.Status, entity.VentilatorMode, entity.Fio2Percent, entity.ApacheOrSofaScore, entity.AdmittedAtUtc));
    }

    public async Task<DiagOpResult<IcuStayDto>> RecordIcuFlowsheetAsync(Guid hospitalId, Guid stayId, RecordIcuFlowsheetInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.IcuManage))
            return DiagOpResult<IcuStayDto>.Fail("ICU manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = await db.IcuStays.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.HospitalId == hospitalId && x.Id == stayId, ct);
        if (entity is null) return DiagOpResult<IcuStayDto>.Fail("ICU stay not found.", 404);
        entity.VentilatorMode = input.VentilatorMode?.Trim() ?? entity.VentilatorMode;
        entity.Fio2Percent = input.Fio2Percent ?? entity.Fio2Percent;
        entity.ApacheOrSofaScore = input.ApacheOrSofaScore ?? entity.ApacheOrSofaScore;
        entity.LatestNotes = input.Notes?.Trim() ?? entity.LatestNotes;
        await db.SaveChangesAsync(ct);
        return DiagOpResult<IcuStayDto>.Ok(new IcuStayDto(entity.Id, entity.HospitalId, entity.PatientId, entity.BedCode, entity.UnitType, entity.Status, entity.VentilatorMode, entity.Fio2Percent, entity.ApacheOrSofaScore, entity.AdmittedAtUtc));
    }

    // --- M16 Specialty & Allied Healthcare ---
    public async Task<DiagOpResult<IReadOnlyList<SpecialtySessionDto>>> ListSpecialtySessionsAsync(Guid hospitalId, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.SpecialtyRead) && !HasPerm(hospitalId, DiagnosticsAcutePermissions.SpecialtyManage))
            return DiagOpResult<IReadOnlyList<SpecialtySessionDto>>.Fail("Specialty read permission required.", 403);
        var tenantId = RequireTenantId();
        var items = await db.SpecialtySessions.AsNoTracking().Where(x => x.TenantId == tenantId && x.HospitalId == hospitalId)
            .OrderByDescending(x => x.PerformedAtUtc)
            .Select(x => new SpecialtySessionDto(x.Id, x.HospitalId, x.PatientId, x.SpecialtyType, x.SessionSummary, x.Status, x.PerformedAtUtc))
            .ToListAsync(ct);
        return DiagOpResult<IReadOnlyList<SpecialtySessionDto>>.Ok(items);
    }

    public async Task<DiagOpResult<SpecialtySessionDto>> CreateSpecialtySessionAsync(Guid hospitalId, CreateSpecialtySessionInput input, string actor, CancellationToken ct)
    {
        if (!HasPerm(hospitalId, DiagnosticsAcutePermissions.SpecialtyManage))
            return DiagOpResult<SpecialtySessionDto>.Fail("Specialty manage permission required.", 403);
        var tenantId = RequireTenantId();
        var entity = new SpecialtySession
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            PatientId = input.PatientId,
            SpecialtyType = input.SpecialtyType.Trim(),
            SessionSummary = input.SessionSummary.Trim(),
            Status = "Completed",
            PerformedAtUtc = DateTimeOffset.UtcNow,
            PerformedBySubject = actor
        };
        db.SpecialtySessions.Add(entity);
        await db.SaveChangesAsync(ct);
        return DiagOpResult<SpecialtySessionDto>.Created(new SpecialtySessionDto(entity.Id, entity.HospitalId, entity.PatientId, entity.SpecialtyType, entity.SessionSummary, entity.Status, entity.PerformedAtUtc));
    }

    private static LabOrderDto MapLab(LabOrder x) =>
        new(x.Id, x.HospitalId, x.PatientId, x.OrderNumber, x.TestCode, x.TestName, x.Priority, x.Status, x.SpecimenBarcode, x.ResultSummary, x.VerifiedBySubject, x.VerifiedAtUtc);

    private static ImagingOrderDto MapImg(ImagingOrder x) =>
        new(x.Id, x.HospitalId, x.PatientId, x.OrderNumber, x.Modality, x.StudyDescription, x.Status, x.DicomStudyUid, x.ReportImpression, x.VerifiedAtUtc);

    private static BloodBankUnitDto MapBlood(BloodBankUnit x) =>
        new(x.Id, x.HospitalId, x.UnitNumber, x.ComponentType, x.AboGroup, x.RhFactor, x.Status, x.ExpiresAtUtc, x.CrossmatchedPatientId, x.IssuedPatientId, x.ReactionNotes);
}
