using HeapCare.Application.Clinical;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Clinical;

public sealed class OpdPrescriptionService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IOpdPrescriptionService
{
    private const int MaximumItems = 20;

    public async Task<OpdPrescriptionResult<MedicationCataloguePage>> ListMedicationCatalogueAsync(
        Guid hospitalId, string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !CanAccessHospital(PrescriptionPermissions.CatalogueRead, hospitalId))
            return OpdPrescriptionResult<MedicationCataloguePage>.Failure("Medication catalogue not found.", 404);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);
        var query = db.MedicationCatalogueItems.AsNoTracking()
            .Where(item => item.HospitalId == hospitalId && item.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(item =>
                item.Code.Contains(term) ||
                item.DisplayName.Contains(term) ||
                item.GenericName.Contains(term) ||
                (item.BrandName != null && item.BrandName.Contains(term)));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(item => item.DisplayName)
            .ThenBy(item => item.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return OpdPrescriptionResult<MedicationCataloguePage>.Success(new(
            items.Select(ToCatalogueDto).ToArray(), page, pageSize, total));
    }

    public async Task<OpdPrescriptionResult<MedicationCatalogueItemDto>> CreateMedicationCatalogueItemAsync(
        Guid hospitalId, MedicationCatalogueCreateInput input, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || !CanAccessHospital(PrescriptionPermissions.CatalogueManage, hospitalId))
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Failure("Medication catalogue not found.", 404);

        if (input is null)
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Failure("A medication catalogue definition is required.", 400);

        var code = Normalize(input.Code, 64);
        var displayName = Normalize(input.DisplayName, 200);
        var genericName = Normalize(input.GenericName, 200);
        var brandName = NormalizeOptional(input.BrandName, 200);
        var dosageForm = Normalize(input.DosageForm, 80);
        var strength = Normalize(input.Strength, 80);
        var defaultRoute = Normalize(input.DefaultRoute, 80);
        if (code is null || displayName is null || genericName is null ||
            dosageForm is null || strength is null || defaultRoute is null)
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Failure(
                "Code, display name, generic name, dosage form, strength and default route are required and must fit their limits.", 400);

        var tenantId = db.CurrentTenantId;
        if (tenantId is null || tenantId == Guid.Empty)
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Failure("A validated tenant context is required.", 403);

        var normalizedCode = code.ToUpperInvariant();
        var duplicate = await db.MedicationCatalogueItems.AnyAsync(item =>
            item.HospitalId == hospitalId && item.Code == normalizedCode, cancellationToken);
        if (duplicate)
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Failure(
                "A medication catalogue item with this code already exists in the hospital.", 409);

        var item = new MedicationCatalogueItem
        {
            HospitalId = hospitalId,
            Code = normalizedCode,
            DisplayName = displayName,
            GenericName = genericName,
            BrandName = brandName,
            DosageForm = dosageForm,
            Strength = strength,
            DefaultRoute = defaultRoute,
            IsActive = true
        };
        db.MedicationCatalogueItems.Add(item);
        AddAudit("CreateMedicationCatalogueItem", "MedicationCatalogueItem", item.Id, "Succeeded", 201);
        await db.SaveChangesAsync(cancellationToken);
        return OpdPrescriptionResult<MedicationCatalogueItemDto>.Success(ToCatalogueDto(item));
    }

    public async Task<OpdPrescriptionResult<MedicationCatalogueItemDto>> DeactivateMedicationCatalogueItemAsync(
        Guid hospitalId, Guid itemId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || itemId == Guid.Empty ||
            !CanAccessHospital(PrescriptionPermissions.CatalogueManage, hospitalId))
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Failure("Medication catalogue item not found.", 404);

        var item = await db.MedicationCatalogueItems.SingleOrDefaultAsync(
            value => value.Id == itemId && value.HospitalId == hospitalId, cancellationToken);
        if (item is null)
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Failure("Medication catalogue item not found.", 404);
        if (!item.IsActive)
            return OpdPrescriptionResult<MedicationCatalogueItemDto>.Success(ToCatalogueDto(item));

        item.IsActive = false;
        AddAudit("DeactivateMedicationCatalogueItem", "MedicationCatalogueItem", item.Id, "Succeeded", 200);
        await db.SaveChangesAsync(cancellationToken);
        return OpdPrescriptionResult<MedicationCatalogueItemDto>.Success(ToCatalogueDto(item));
    }

    public async Task<OpdPrescriptionResult<OpdPrescriptionDto>> CreateDraftAsync(
        Guid hospitalId, OpdPrescriptionCreateInput input, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || input is null || input.EncounterId == Guid.Empty ||
            !IsValidActor(actor) || input.Items is null || input.Items.Count is < 1 or > MaximumItems)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("A valid encounter, clinician identity and one to twenty prescription items are required.", 400);

        var encounter = await db.OpdEncounters.SingleOrDefaultAsync(
            value => value.Id == input.EncounterId && value.HospitalId == hospitalId, cancellationToken);
        if (encounter is null || !roleAssignmentContext.CanAccessDepartment(
                PrescriptionPermissions.Manage, hospitalId, encounter.DepartmentId))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Encounter not found.", 404);
        if (encounter.Status is not (OpdEncounterStatuses.InProgress or OpdEncounterStatuses.Signed))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("A prescription draft can only be created for an active or signed OPD encounter.", 409);

        Guid? reissueOf = null;
        if (input.ReissueOfPrescriptionId.HasValue)
        {
            var original = await db.OpdPrescriptions.SingleOrDefaultAsync(value =>
                value.Id == input.ReissueOfPrescriptionId.Value &&
                value.HospitalId == hospitalId &&
                value.EncounterId == encounter.Id &&
                value.PatientId == encounter.PatientId, cancellationToken);
            if (original is null || original.Status != PrescriptionStatuses.Cancelled)
                return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(
                    "A replacement prescription must reference a cancelled prescription for the same patient and encounter.", 409);
            reissueOf = original.Id;
        }

        var catalogueResult = await BuildItemsAsync(
            hospitalId, input.Items, cancellationToken);
        if (!catalogueResult.IsSuccess)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(catalogueResult.Error!, catalogueResult.StatusCode);

        var prescriberStaffProfileId = await TryResolveActiveStaffProfileAsync(actor, cancellationToken);
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var prescription = new OpdPrescription
        {
            Id = id,
            HospitalId = hospitalId,
            DepartmentId = encounter.DepartmentId,
            PatientId = encounter.PatientId,
            EncounterId = encounter.Id,
            PrescriptionNumber = $"RX-{now:yyyyMMdd}-{id.ToString("N")[..8].ToUpperInvariant()}",
            Status = PrescriptionStatuses.Draft,
            ReissueOfPrescriptionId = reissueOf,
            PrescriberIssuer = actor.Issuer.Trim(),
            PrescriberSubject = actor.Subject.Trim(),
            PrescriberStaffProfileId = prescriberStaffProfileId
        };
        db.OpdPrescriptions.Add(prescription);
        foreach (var item in catalogueResult.Value!)
        {
            item.PrescriptionId = id;
            item.HospitalId = hospitalId;
            db.OpdPrescriptionItems.Add(item);
        }

        AddAudit("CreateOpdPrescriptionDraft", "OpdPrescription", prescription.Id, "Succeeded", 201);
        await db.SaveChangesAsync(cancellationToken);
        return await GetForCurrentTenantAsync(hospitalId, prescription.Id, cancellationToken);
    }

    public async Task<OpdPrescriptionResult<OpdPrescriptionDto>> GetAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Prescription not found.", 404);
        var prescription = await db.OpdPrescriptions.AsNoTracking().SingleOrDefaultAsync(
            value => value.Id == prescriptionId && value.HospitalId == hospitalId, cancellationToken);
        if (prescription is null || !roleAssignmentContext.CanAccessDepartment(
                PrescriptionPermissions.Read, hospitalId, prescription.DepartmentId))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Prescription not found.", 404);
        return await GetForCurrentTenantAsync(hospitalId, prescriptionId, cancellationToken);
    }

    public async Task<OpdPrescriptionResult<IReadOnlyList<OpdPrescriptionDto>>> ListForEncounterAsync(
        Guid hospitalId, Guid encounterId, CancellationToken cancellationToken)
    {
        var encounter = await db.OpdEncounters.AsNoTracking().SingleOrDefaultAsync(
            value => value.Id == encounterId && value.HospitalId == hospitalId, cancellationToken);
        if (encounter is null || !roleAssignmentContext.CanAccessDepartment(
                PrescriptionPermissions.Read, hospitalId, encounter.DepartmentId))
            return OpdPrescriptionResult<IReadOnlyList<OpdPrescriptionDto>>.Failure("Encounter not found.", 404);

        var ids = await db.OpdPrescriptions.AsNoTracking()
            .Where(value => value.HospitalId == hospitalId && value.EncounterId == encounterId)
            .OrderByDescending(value => value.CreatedAtUtc)
            .Select(value => value.Id)
            .ToListAsync(cancellationToken);

        var results = new List<OpdPrescriptionDto>(ids.Count);
        foreach (var id in ids)
        {
            var item = await GetForCurrentTenantAsync(hospitalId, id, cancellationToken);
            if (item.IsSuccess && item.Value is not null) results.Add(item.Value);
        }
        return OpdPrescriptionResult<IReadOnlyList<OpdPrescriptionDto>>.Success(results);
    }

    public async Task<OpdPrescriptionResult<OpdPrescriptionHistoryPage>> ListPatientHistoryAsync(
        Guid hospitalId,
        Guid patientId,
        OpdPrescriptionHistoryQuery query,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty)
            return OpdPrescriptionResult<OpdPrescriptionHistoryPage>.Failure("Patient not found.", 404);

        // Both the identity and prescription read permissions must be owned by
        // the same active assignment. A route-policy pass is only a coarse gate.
        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(
            PatientPermissions.IdentityRead,
            PrescriptionPermissions.Read);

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
            return OpdPrescriptionResult<OpdPrescriptionHistoryPage>.Failure("Patient not found.", 404);

        if (query.DepartmentId is Guid requestedDepartmentId)
        {
            if (requestedDepartmentId == Guid.Empty ||
                (!hasHospitalWideAccess && !permittedDepartmentIds.Contains(requestedDepartmentId)))
            {
                return OpdPrescriptionResult<OpdPrescriptionHistoryPage>.Failure("Patient not found.", 404);
            }

            var departmentExists = await db.Departments.AsNoTracking().AnyAsync(
                department =>
                    department.Id == requestedDepartmentId &&
                    department.HospitalId == hospitalId,
                cancellationToken);
            if (!departmentExists)
                return OpdPrescriptionResult<OpdPrescriptionHistoryPage>.Failure("Patient not found.", 404);
        }

        var registrationExists = await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(
            registration =>
                registration.HospitalId == hospitalId &&
                registration.PatientId == patientId,
            cancellationToken);
        if (!registrationExists)
            return OpdPrescriptionResult<OpdPrescriptionHistoryPage>.Failure("Patient not found.", 404);

        if (!hasHospitalWideAccess)
        {
            // Department-scoped identity access is relationship-based. A
            // hospital registration alone must not disclose a patient to an
            // unrelated department, even when no prescriptions exist.
            var hasDepartmentQueueHistory = await db.QueueEntries.AsNoTracking().AnyAsync(
                queue =>
                    queue.HospitalId == hospitalId &&
                    queue.PatientId == patientId &&
                    (query.DepartmentId.HasValue
                        ? queue.DepartmentId == query.DepartmentId.Value
                        : permittedDepartmentIds.Contains(queue.DepartmentId)),
                cancellationToken);
            if (!hasDepartmentQueueHistory)
                return OpdPrescriptionResult<OpdPrescriptionHistoryPage>.Failure("Patient not found.", 404);
        }

        var filtered = db.OpdPrescriptions.AsNoTracking()
            .Where(prescription =>
                prescription.HospitalId == hospitalId &&
                prescription.PatientId == patientId &&
                (prescription.Status == PrescriptionStatuses.Signed ||
                 prescription.Status == PrescriptionStatuses.Cancelled) &&
                db.OpdEncounters.AsNoTracking().Any(encounter =>
                    encounter.Id == prescription.EncounterId &&
                    encounter.HospitalId == hospitalId &&
                    encounter.PatientId == patientId &&
                    encounter.DepartmentId == prescription.DepartmentId &&
                    (encounter.Status == OpdEncounterStatuses.Signed ||
                     encounter.Status == OpdEncounterStatuses.Closed)));

        if (query.DepartmentId is Guid departmentId)
        {
            filtered = filtered.Where(prescription => prescription.DepartmentId == departmentId);
        }
        else if (!hasHospitalWideAccess)
        {
            filtered = filtered.Where(prescription =>
                permittedDepartmentIds.Contains(prescription.DepartmentId));
        }

        var page = query.SafePage;
        var pageSize = query.SafePageSize;
        var totalCount = await filtered.CountAsync(cancellationToken);
        var prescriptions = await filtered
            .OrderByDescending(prescription => prescription.SignedAtUtc ?? prescription.CreatedAtUtc)
            .ThenByDescending(prescription => prescription.Id)
            .Skip(query.Skip)
            .Take(pageSize)
            .Select(prescription => new
            {
                prescription.Id,
                prescription.Status,
                prescription.SignedAtUtc,
                prescription.CancelledAtUtc,
                prescription.CancellationReason,
                prescription.ReissueOfPrescriptionId
            })
            .ToListAsync(cancellationToken);

        var prescriptionIds = prescriptions.Select(prescription => prescription.Id).ToArray();
        var lines = await db.OpdPrescriptionItems.AsNoTracking()
            .Where(item => prescriptionIds.Contains(item.PrescriptionId) && !item.IsVoided)
            .OrderBy(item => item.PrescriptionId)
            .ThenBy(item => item.SortOrder)
            .Select(item => new
            {
                item.PrescriptionId,
                Item = new OpdPrescriptionHistoryLineDto(
                    item.Id,
                    item.MedicationDisplayName,
                    item.GenericName,
                    item.BrandName,
                    item.DosageForm,
                    item.Strength,
                    item.Dose,
                    item.Route,
                    item.Frequency,
                    item.DurationDays,
                    item.Quantity,
                    item.Instructions)
            })
            .ToListAsync(cancellationToken);

        var linesByPrescription = lines
            .GroupBy(line => line.PrescriptionId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<OpdPrescriptionHistoryLineDto>)group
                    .Select(line => line.Item)
                    .ToArray());

        var items = prescriptions.Select(prescription => new OpdPrescriptionHistoryItemDto(
            prescription.Id,
            prescription.Status,
            prescription.SignedAtUtc,
            prescription.CancelledAtUtc,
            prescription.CancellationReason,
            prescription.ReissueOfPrescriptionId,
            linesByPrescription.TryGetValue(prescription.Id, out var prescriptionLines)
                ? prescriptionLines
                : Array.Empty<OpdPrescriptionHistoryLineDto>())).ToArray();

        return OpdPrescriptionResult<OpdPrescriptionHistoryPage>.Success(
            new OpdPrescriptionHistoryPage(items, page, pageSize, totalCount));
    }

    public async Task<OpdPrescriptionResult<OpdPrescriptionDto>> UpdateDraftAsync(
        Guid hospitalId, Guid prescriptionId, OpdPrescriptionDraftUpdateInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (prescriptionId == Guid.Empty || input is null || input.Items is null ||
            input.Items.Count is < 1 or > MaximumItems || !IsValidActor(actor))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("A valid draft and one to twenty prescription items are required.", 400);

        var prescription = await db.OpdPrescriptions.SingleOrDefaultAsync(
            value => value.Id == prescriptionId && value.HospitalId == hospitalId, cancellationToken);
        if (prescription is null || !roleAssignmentContext.CanAccessDepartment(
                PrescriptionPermissions.Manage, hospitalId, prescription.DepartmentId))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Prescription not found.", 404);
        if (prescription.Status != PrescriptionStatuses.Draft)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Signed or cancelled prescriptions are immutable. Cancel and reissue to correct a signed prescription.", 409);
        if (!SameActor(actor, prescription.PrescriberIssuer, prescription.PrescriberSubject))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Only the original prescriber may update this draft.", 403);

        var builtItems = await BuildItemsAsync(hospitalId, input.Items, cancellationToken);
        if (!builtItems.IsSuccess)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(builtItems.Error!, builtItems.StatusCode);

        var previousItems = await db.OpdPrescriptionItems
            .Where(item => item.PrescriptionId == prescription.Id && !item.IsVoided)
            .ToListAsync(cancellationToken);
        foreach (var item in previousItems) item.IsVoided = true;

        // Voided item rows remain as immutable draft-revision evidence, and the
        // (TenantId, PrescriptionId, SortOrder) index is intentionally unique
        // across both active and voided rows. Append this revision after the
        // highest historical sort order instead of reusing 0..N and colliding
        // with the rows just marked voided.
        var nextSortOrder = (await db.OpdPrescriptionItems
            .Where(item => item.PrescriptionId == prescription.Id)
            .Select(item => (int?)item.SortOrder)
            .MaxAsync(cancellationToken) ?? -1) + 1;
        foreach (var item in builtItems.Value!)
        {
            item.PrescriptionId = prescription.Id;
            item.HospitalId = hospitalId;
            item.SortOrder = nextSortOrder++;
            db.OpdPrescriptionItems.Add(item);
        }

        AddAudit("UpdateOpdPrescriptionDraft", "OpdPrescription", prescription.Id, "Succeeded", 200);
        await db.SaveChangesAsync(cancellationToken);
        return await GetForCurrentTenantAsync(hospitalId, prescription.Id, cancellationToken);
    }

    public async Task<OpdPrescriptionResult<OpdPrescriptionDto>> SignAsync(
        Guid hospitalId, Guid prescriptionId, OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor) || prescriptionId == Guid.Empty)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("A validated clinician identity is required.", 403);

        var prescription = await db.OpdPrescriptions.SingleOrDefaultAsync(
            value => value.Id == prescriptionId && value.HospitalId == hospitalId, cancellationToken);
        if (prescription is null || !roleAssignmentContext.CanAccessDepartment(
                PrescriptionPermissions.Sign, hospitalId, prescription.DepartmentId))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Prescription not found.", 404);
        if (prescription.Status != PrescriptionStatuses.Draft)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Only an unsigned prescription draft can be signed.", 409);
        if (!SameActor(actor, prescription.PrescriberIssuer, prescription.PrescriberSubject))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Only the original prescriber may sign this prescription.", 403);

        var encounter = await db.OpdEncounters.SingleOrDefaultAsync(
            value => value.Id == prescription.EncounterId && value.HospitalId == hospitalId, cancellationToken);
        if (encounter is null || encounter.Status is not (OpdEncounterStatuses.Signed or OpdEncounterStatuses.Closed))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("The OPD encounter must be signed before its prescription can be signed.", 409);

        var effectiveStaffProfileId = await ResolveEffectiveClinicianAsync(
            actor, hospitalId, prescription.DepartmentId, PrescriptionPrivilegeCodes.Sign, cancellationToken);
        if (!effectiveStaffProfileId.HasValue ||
            prescription.PrescriberStaffProfileId != effectiveStaffProfileId.Value)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(
                "An active verified clinician identity, in-date credential and prescription-signing privilege for this hospital and department are required.", 403);

        var activeItemCount = await db.OpdPrescriptionItems.CountAsync(
            item => item.PrescriptionId == prescription.Id && !item.IsVoided, cancellationToken);
        if (activeItemCount is < 1 or > MaximumItems)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("A prescription must contain one to twenty active items before signing.", 409);

        var now = DateTimeOffset.UtcNow;
        prescription.Status = PrescriptionStatuses.Signed;
        prescription.SignedAtUtc = now;
        prescription.SignedByIssuer = actor.Issuer.Trim();
        prescription.SignedBySubject = actor.Subject.Trim();

        AddAudit("SignOpdPrescription", "OpdPrescription", prescription.Id, "Succeeded", 200);
        AddHandoff(prescription, PrescriptionHandoffEvents.Signed);
        await db.SaveChangesAsync(cancellationToken);
        return await GetForCurrentTenantAsync(hospitalId, prescription.Id, cancellationToken);
    }

    public async Task<OpdPrescriptionResult<OpdPrescriptionDto>> CancelAsync(
        Guid hospitalId, Guid prescriptionId, OpdPrescriptionCancelInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor) || prescriptionId == Guid.Empty || input is null)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("A validated clinician identity and cancellation reason are required.", 400);

        var reason = Normalize(input.Reason, 250);
        if (reason is null)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("A cancellation reason of one to 250 characters is required.", 400);

        var prescription = await db.OpdPrescriptions.SingleOrDefaultAsync(
            value => value.Id == prescriptionId && value.HospitalId == hospitalId, cancellationToken);
        if (prescription is null || !roleAssignmentContext.CanAccessDepartment(
                PrescriptionPermissions.Cancel, hospitalId, prescription.DepartmentId))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Prescription not found.", 404);
        if (prescription.Status != PrescriptionStatuses.Signed)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Only a signed prescription can be cancelled.", 409);

        var staffProfileId = await ResolveEffectiveClinicianAsync(
            actor, hospitalId, prescription.DepartmentId, PrescriptionPrivilegeCodes.Cancel, cancellationToken);
        if (!staffProfileId.HasValue)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(
                "An active verified clinician identity and prescription-cancellation privilege for this hospital and department are required.", 403);

        var now = DateTimeOffset.UtcNow;
        prescription.Status = PrescriptionStatuses.Cancelled;
        prescription.CancelledAtUtc = now;
        prescription.CancelledByIssuer = actor.Issuer.Trim();
        prescription.CancelledBySubject = actor.Subject.Trim();
        prescription.CancellationReason = reason;

        AddAudit("CancelOpdPrescription", "OpdPrescription", prescription.Id, "Succeeded", 200);
        AddHandoff(prescription, PrescriptionHandoffEvents.Cancelled);
        await db.SaveChangesAsync(cancellationToken);
        return await GetForCurrentTenantAsync(hospitalId, prescription.Id, cancellationToken);
    }

    public Task<OpdPrescriptionResult<OpdPrescriptionDto>> AcknowledgePharmacyHandoffAsync(
        Guid hospitalId, Guid prescriptionId, Guid handoffId, OpdEncounterActor actor,
        CancellationToken cancellationToken) =>
        DecidePharmacyHandoffAsync(
            hospitalId, prescriptionId, handoffId, accepted: true, input: null, actor, cancellationToken);

    public Task<OpdPrescriptionResult<OpdPrescriptionDto>> RejectPharmacyHandoffAsync(
        Guid hospitalId, Guid prescriptionId, Guid handoffId, OpdPrescriptionHandoffDecisionInput input,
        OpdEncounterActor actor, CancellationToken cancellationToken) =>
        DecidePharmacyHandoffAsync(
            hospitalId, prescriptionId, handoffId, accepted: false, input, actor, cancellationToken);

    private async Task<OpdPrescriptionResult<OpdPrescriptionDto>> DecidePharmacyHandoffAsync(
        Guid hospitalId,
        Guid prescriptionId,
        Guid handoffId,
        bool accepted,
        OpdPrescriptionHandoffDecisionInput? input,
        OpdEncounterActor actor,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || prescriptionId == Guid.Empty || handoffId == Guid.Empty ||
            !IsValidActor(actor) || !roleAssignmentContext.CanManageHospital(
                PrescriptionPermissions.PharmacyInboxManage, hospitalId))
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Pharmacy hand-off not found.", 404);

        var rejectionReason = input is null ? null : Normalize(input.Reason, 500);
        if (!accepted && rejectionReason is null)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(
                "A rejection reason of one to 500 characters is required.", 400);

        var prescription = await db.OpdPrescriptions.SingleOrDefaultAsync(
            value => value.Id == prescriptionId && value.HospitalId == hospitalId,
            cancellationToken);
        if (prescription is null || prescription.Status != PrescriptionStatuses.Signed)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Pharmacy hand-off not found.", 404);

        if (SameActor(actor, prescription.PrescriberIssuer, prescription.PrescriberSubject) ||
            (prescription.SignedByIssuer is not null && prescription.SignedBySubject is not null &&
             SameActor(actor, prescription.SignedByIssuer, prescription.SignedBySubject)))
        {
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(
                "Separation of duties: the prescribing or signing clinician cannot acknowledge or reject their own prescription hand-off.",
                403);
        }

        var handoff = await db.PrescriptionPharmacyHandoffs.SingleOrDefaultAsync(value =>
            value.Id == handoffId &&
            value.HospitalId == hospitalId &&
            value.PrescriptionId == prescriptionId &&
            value.EventType == PrescriptionHandoffEvents.Signed,
            cancellationToken);
        if (handoff is null)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Pharmacy hand-off not found.", 404);

        var targetStatus = accepted
            ? PrescriptionHandoffStatuses.Acknowledged
            : PrescriptionHandoffStatuses.Rejected;
        if (handoff.Status == targetStatus)
            return await GetForCurrentTenantAsync(hospitalId, prescriptionId, cancellationToken);
        if (handoff.Status != PrescriptionHandoffStatuses.Pending)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(
                "The pharmacy hand-off has already been decided.", 409);

        var now = DateTimeOffset.UtcNow;
        handoff.Status = targetStatus;
        // The existing column is the terminal decision timestamp for both
        // acknowledged and rejected hand-offs; the status disambiguates it.
        handoff.AcknowledgedAtUtc = now;
        handoff.AcknowledgedByIssuer = actor.Issuer.Trim();
        handoff.AcknowledgedBySubject = actor.Subject.Trim();
        handoff.RejectionReason = accepted ? null : rejectionReason;

        AddAudit(
            accepted ? "AcknowledgePharmacyHandoff" : "RejectPharmacyHandoff",
            "PrescriptionPharmacyHandoff", handoff.Id, "Succeeded", 200);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure(
                "The pharmacy hand-off changed concurrently. Reload and retry.", 409);
        }

        return await GetForCurrentTenantAsync(hospitalId, prescriptionId, cancellationToken);
    }

    private async Task<OpdPrescriptionResult<List<OpdPrescriptionItem>>> BuildItemsAsync(
        Guid hospitalId, IReadOnlyList<OpdPrescriptionItemInput> inputs, CancellationToken cancellationToken)
    {
        if (inputs.Count is < 1 or > MaximumItems)
            return OpdPrescriptionResult<List<OpdPrescriptionItem>>.Failure("A prescription must contain one to twenty items.", 400);

        var ids = inputs.Select(item => item.MedicationCatalogueItemId).Distinct().ToArray();
        if (ids.Length != inputs.Count || ids.Any(id => id == Guid.Empty))
            return OpdPrescriptionResult<List<OpdPrescriptionItem>>.Failure("Each prescription line must reference one distinct medication catalogue item.", 400);

        var catalogue = await db.MedicationCatalogueItems
            .Where(item => item.HospitalId == hospitalId && item.IsActive && ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        if (catalogue.Count != ids.Length)
            return OpdPrescriptionResult<List<OpdPrescriptionItem>>.Failure("One or more medication catalogue items are inactive or unavailable to this hospital.", 400);

        var result = new List<OpdPrescriptionItem>(inputs.Count);
        for (var index = 0; index < inputs.Count; index++)
        {
            var input = inputs[index];
            var dose = Normalize(input.Dose, 120);
            var route = Normalize(input.Route, 80);
            var frequency = Normalize(input.Frequency, 120);
            var instructions = NormalizeOptional(input.Instructions, 1000);
            if (dose is null || route is null || frequency is null ||
                input.DurationDays is < 1 or > 365 || input.Quantity <= 0 || input.Quantity > 100000)
                return OpdPrescriptionResult<List<OpdPrescriptionItem>>.Failure(
                    "Dose, route and frequency are required; duration must be 1–365 days and quantity must be positive and within the supported limit.", 400);

            var item = catalogue[input.MedicationCatalogueItemId];
            result.Add(new OpdPrescriptionItem
            {
                MedicationCatalogueItemId = item.Id,
                MedicationCode = item.Code,
                MedicationDisplayName = item.DisplayName,
                GenericName = item.GenericName,
                BrandName = item.BrandName,
                DosageForm = item.DosageForm,
                Strength = item.Strength,
                Dose = dose,
                Route = route,
                Frequency = frequency,
                DurationDays = input.DurationDays,
                Quantity = input.Quantity,
                Instructions = instructions,
                SortOrder = index
            });
        }
        return OpdPrescriptionResult<List<OpdPrescriptionItem>>.Success(result);
    }

    private async Task<OpdPrescriptionResult<OpdPrescriptionDto>> GetForCurrentTenantAsync(
        Guid hospitalId, Guid prescriptionId, CancellationToken cancellationToken)
    {
        var prescription = await db.OpdPrescriptions.AsNoTracking().SingleOrDefaultAsync(
            value => value.Id == prescriptionId && value.HospitalId == hospitalId, cancellationToken);
        if (prescription is null)
            return OpdPrescriptionResult<OpdPrescriptionDto>.Failure("Prescription not found.", 404);

        var items = await db.OpdPrescriptionItems.AsNoTracking()
            .Where(item => item.PrescriptionId == prescriptionId && !item.IsVoided)
            .OrderBy(item => item.SortOrder)
            .ToListAsync(cancellationToken);
        var handoffs = await db.PrescriptionPharmacyHandoffs.AsNoTracking()
            .Where(item => item.PrescriptionId == prescriptionId)
            .OrderBy(item => item.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return OpdPrescriptionResult<OpdPrescriptionDto>.Success(new(
            prescription.Id,
            prescription.HospitalId,
            prescription.DepartmentId,
            prescription.PatientId,
            prescription.EncounterId,
            prescription.PrescriptionNumber,
            prescription.Status,
            prescription.ReissueOfPrescriptionId,
            prescription.PrescriberIssuer,
            prescription.PrescriberSubject,
            prescription.PrescriberStaffProfileId,
            prescription.CreatedAtUtc,
            prescription.SignedAtUtc,
            prescription.SignedByIssuer,
            prescription.SignedBySubject,
            prescription.CancelledAtUtc,
            prescription.CancelledByIssuer,
            prescription.CancelledBySubject,
            prescription.CancellationReason,
            items.Select(item => new OpdPrescriptionItemDto(
                item.Id,
                item.MedicationCatalogueItemId,
                item.MedicationCode,
                item.MedicationDisplayName,
                item.GenericName,
                item.BrandName,
                item.DosageForm,
                item.Strength,
                item.Dose,
                item.Route,
                item.Frequency,
                item.DurationDays,
                item.Quantity,
                item.Instructions,
                item.SortOrder)).ToArray(),
            handoffs.Select(item => new PrescriptionPharmacyHandoffDto(
                item.Id,
                item.EventType,
                item.Status,
                item.CreatedAtUtc,
                item.AcknowledgedAtUtc)).ToArray()));
    }

    private async Task<Guid?> TryResolveActiveStaffProfileAsync(
        OpdEncounterActor actor, CancellationToken cancellationToken)
    {
        var identityId = await db.UserIdentities.AsNoTracking()
            .Where(identity => identity.Issuer == actor.Issuer.Trim() && identity.Subject == actor.Subject.Trim())
            .Select(identity => (Guid?)identity.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!identityId.HasValue) return null;

        var links = await db.StaffIdentityLinks.AsNoTracking()
            .Where(link => link.UserIdentityId == identityId.Value &&
                link.Status == StaffIdentityLinkStatuses.Active &&
                link.ApprovedAtUtc != null && link.RevokedAtUtc == null)
            .Select(link => link.StaffProfileId)
            .Take(2)
            .ToArrayAsync(cancellationToken);
        return links.Length == 1 ? links[0] : null;
    }

    private async Task<Guid?> ResolveEffectiveClinicianAsync(
        OpdEncounterActor actor,
        Guid hospitalId,
        Guid departmentId,
        string capabilityCode,
        CancellationToken cancellationToken)
    {
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty || !IsValidActor(actor))
            return null;

        var issuer = actor.Issuer.Trim();
        var subject = actor.Subject.Trim();
        var identityId = await db.UserIdentities.AsNoTracking()
            .Where(identity => identity.Issuer == issuer && identity.Subject == subject)
            .Select(identity => (Guid?)identity.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!identityId.HasValue)
            return null;

        var activeMembership = await db.TenantMemberships.AsNoTracking().AnyAsync(membership =>
            membership.UserIdentityId == identityId.Value &&
            membership.Issuer == issuer &&
            membership.Subject == subject &&
            membership.IsActive,
            cancellationToken);
        if (!activeMembership)
            return null;

        var linkedStaffIds = await db.StaffIdentityLinks.AsNoTracking()
            .Where(link => link.UserIdentityId == identityId.Value &&
                link.Status == StaffIdentityLinkStatuses.Active &&
                link.ApprovedAtUtc != null &&
                link.ApprovedByIssuer != null &&
                link.ApprovedBySubject != null &&
                link.RevokedAtUtc == null)
            .Select(link => link.StaffProfileId)
            .Take(2)
            .ToArrayAsync(cancellationToken);
        if (linkedStaffIds.Length != 1)
            return null;

        var staffProfileId = linkedStaffIds[0];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var staffValid = await db.StaffProfiles.AsNoTracking().AnyAsync(staff =>
            staff.Id == staffProfileId && staff.IsActive, cancellationToken);
        if (!staffValid)
            return null;

        var assignmentValid = await db.StaffAssignments.AsNoTracking().AnyAsync(assignment =>
            assignment.StaffProfileId == staffProfileId &&
            assignment.HospitalId == hospitalId &&
            assignment.IsActive &&
            assignment.EffectiveFrom <= today &&
            (!assignment.EffectiveTo.HasValue || assignment.EffectiveTo >= today) &&
            (!assignment.DepartmentId.HasValue || assignment.DepartmentId == departmentId),
            cancellationToken);
        if (!assignmentValid)
            return null;

        var credentialValid = await db.ProfessionalCredentialEvidence.AsNoTracking().AnyAsync(evidence =>
            evidence.StaffProfileId == staffProfileId &&
            evidence.Status == CredentialEvidenceStatuses.Verified &&
            evidence.VerifiedAtUtc != null &&
            evidence.VerifiedByIssuer != null &&
            evidence.VerifiedBySubject != null &&
            (!evidence.ValidFrom.HasValue || evidence.ValidFrom <= today) &&
            (!evidence.ValidUntil.HasValue || evidence.ValidUntil >= today),
            cancellationToken);
        if (!credentialValid)
            return null;

        var privilegeValid = await db.ClinicalPrivileges.AsNoTracking().AnyAsync(privilege =>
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
        return privilegeValid ? staffProfileId : null;
    }

    private void AddHandoff(OpdPrescription prescription, string eventType)
    {
        var idempotencyKey = $"opd-prescription:{prescription.Id:D}:{eventType}";
        db.PrescriptionPharmacyHandoffs.Add(new PrescriptionPharmacyHandoff
        {
            HospitalId = prescription.HospitalId,
            DepartmentId = prescription.DepartmentId,
            PrescriptionId = prescription.Id,
            PatientId = prescription.PatientId,
            EncounterId = prescription.EncounterId,
            EventType = eventType,
            IdempotencyKey = idempotencyKey,
            Status = PrescriptionHandoffStatuses.Pending
        });
    }

    private void AddAudit(string action, string resourceType, Guid resourceId, string outcome, int statusCode)
    {
        var routeTemplate = action switch
        {
            "CreateMedicationCatalogueItem" => "/api/v1/hospitals/{hospitalId}/medications/catalogue",
            "DeactivateMedicationCatalogueItem" => "/api/v1/hospitals/{hospitalId}/medications/catalogue/{itemId}/deactivate",
            "CreateOpdPrescriptionDraft" => "/api/v1/hospitals/{hospitalId}/opd/prescriptions",
            "UpdateOpdPrescriptionDraft" => "/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}",
            "SignOpdPrescription" => "/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}/sign",
            "CancelOpdPrescription" => "/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}/cancel",
            "AcknowledgePharmacyHandoff" => "/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}/pharmacy-handoffs/{handoffId}/acknowledge",
            "RejectPharmacyHandoff" => "/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}/pharmacy-handoffs/{handoffId}/reject",
            _ => "/api/v1/hospitals/{hospitalId}"
        };

        db.AuditEvents.Add(new AuditEvent
        {
            Action = action,
            ResourceType = resourceType,
            ResourceId = resourceId,
            HttpMethod = "POST",
            RouteTemplate = routeTemplate,
            Outcome = outcome,
            StatusCode = statusCode,
            CorrelationId = Guid.NewGuid().ToString("N")
        });
    }

    private bool CanAccessHospital(string permission, Guid hospitalId) =>
        roleAssignmentContext.CanAccessHospital(permission, hospitalId);

    private static MedicationCatalogueItemDto ToCatalogueDto(MedicationCatalogueItem item) =>
        new(item.Id, item.HospitalId, item.Code, item.DisplayName, item.GenericName,
            item.BrandName, item.DosageForm, item.Strength, item.DefaultRoute, item.IsActive);

    private static bool SameActor(OpdEncounterActor actor, string issuer, string subject) =>
        string.Equals(actor.Issuer?.Trim(), issuer, StringComparison.Ordinal) &&
        string.Equals(actor.Subject?.Trim(), subject, StringComparison.Ordinal);

    private static bool IsValidActor(OpdEncounterActor actor) =>
        !string.IsNullOrWhiteSpace(actor.Issuer) &&
        !string.IsNullOrWhiteSpace(actor.Subject) &&
        actor.Issuer.Length <= 255 &&
        actor.Subject.Length <= 255;

    private static string? Normalize(string? value, int maxLength)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized) || normalized.Length > maxLength ? null : normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized.Length > maxLength ? null : normalized;
    }
}
