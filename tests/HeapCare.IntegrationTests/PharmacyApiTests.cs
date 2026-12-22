using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Appointments;
using HeapCare.Application.Clinical;
using HeapCare.Application.Patients;
using HeapCare.Application.Pharmacy;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class PharmacyApiTests
{
    private readonly FacilityApiFactory _factory;

    public PharmacyApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task PharmacyHandoffsEndpointRequiresReadPermissionAndEnforcesHospitalScope()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalAId, departmentAId, patientId) = await SeedHospitalAsync(tenantId, "Hospital A", "HOSA");
        var (hospitalBId, _, _) = await SeedHospitalAsync(tenantId, "Hospital B", "HOSB", createTenant: false);

        const string adminSub = "pharm-scope-admin";
        const string registrarSub = "pharm-scope-registrar";
        const string clinicianSub = "pharm-scope-clinician";
        const string readerSub = "pharm-scope-reader";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: adminSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: registrarSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: clinicianSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: readerSub);

        await SeedScopedPermissionsAsync(
            tenantId, hospitalAId,
            new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId),
            "pharm-cat-mgr", "Medication Catalogue Manager",
            [PrescriptionPermissions.CatalogueRead, PrescriptionPermissions.CatalogueManage],
            adminSub);
        await SeedScopedPermissionsAsync(
            tenantId, hospitalAId,
            new OrganizationScope(OrganizationScopeTypes.Department, hospitalAId, departmentAId),
            "pharm-opd-prescriber", "OPD Prescriber",
            [
                PrescriptionPermissions.CatalogueRead,
                PrescriptionPermissions.Read,
                PrescriptionPermissions.Manage,
                PatientPermissions.IdentityRead,
                PrescriptionPermissions.Sign
            ],
            clinicianSub);
        await SeedScopedPermissionsAsync(
            tenantId, hospitalAId,
            new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId),
            "pharm-inbox-reader", "Pharmacy Inbox Reader",
            [PrescriptionPermissions.PharmacyInboxRead],
            readerSub);

        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalAId, departmentAId, clinicianSub,
            ClinicianCapabilityCodes.OpdEncounterSign,
            PrescriptionPrivilegeCodes.Sign);

        using var admin = CreateClient(tenantId, adminSub);
        using var registrar = CreateClient(tenantId, registrarSub);
        using var clinician = CreateClient(tenantId, clinicianSub);
        using var reader = CreateClient(tenantId, readerSub);

        var med = await CreateMedicationAsync(admin, hospitalAId, "PHARM-SCOPE-500", "Amoxicillin");
        var signed = await CreateSignedPrescriptionAsync(
            hospitalAId, departmentAId, patientId, med.Id, 10m, registrar, clinician);

        var clinicianRead = await clinician.GetAsync($"/api/v1/hospitals/{hospitalAId:D}/pharmacy/handoffs");
        Assert.Equal(HttpStatusCode.Forbidden, clinicianRead.StatusCode);

        var readerOk = await reader.GetAsync($"/api/v1/hospitals/{hospitalAId:D}/pharmacy/handoffs");
        Assert.Equal(HttpStatusCode.OK, readerOk.StatusCode);
        var page = await readerOk.Content.ReadFromJsonAsync<PharmacyHandoffPage>();
        Assert.NotNull(page);
        Assert.Contains(page!.Items, item => item.PrescriptionId == signed.Id && item.FulfillmentStatus == PharmacyFulfillmentStatuses.Pending);

        var crossHospital = await reader.GetAsync($"/api/v1/hospitals/{hospitalBId:D}/pharmacy/handoffs");
        Assert.Equal(HttpStatusCode.NotFound, crossHospital.StatusCode);
    }

    [Fact]
    public async Task FefoStockAllocationAndPartialDispensingTrackBalancesAndRejectOverDispenseAndExpiredLots()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedHospitalAsync(tenantId, "FEFO Hospital", "FEFO");
        const string adminSub = "pharm-fefo-admin";
        const string registrarSub = "pharm-fefo-reg";
        const string clinicianSub = "pharm-fefo-clin";
        const string pharmacistSub = "pharm-fefo-pharm";

        await SeedClinicalAndPharmacyRolesAsync(tenantId, hospitalId, departmentId, adminSub, registrarSub, clinicianSub, pharmacistSub);
        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalId, departmentId, clinicianSub,
            ClinicianCapabilityCodes.OpdEncounterSign,
            PrescriptionPrivilegeCodes.Sign);

        using var admin = CreateClient(tenantId, adminSub);
        using var registrar = CreateClient(tenantId, registrarSub);
        using var clinician = CreateClient(tenantId, clinicianSub);
        using var pharmacist = CreateClient(tenantId, pharmacistSub);

        var med = await CreateMedicationAsync(admin, hospitalId, "FEFO-MED-100", "Paracetamol 500");
        var signed = await CreateSignedPrescriptionAsync(
            hospitalId, departmentId, patientId, med.Id, 10m, registrar, clinician);

        var signedHandoff = Assert.Single(signed.PharmacyHandoffs, h => h.EventType == PrescriptionHandoffEvents.Signed);
        var ackResp = await pharmacist.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{signed.Id:D}/pharmacy-handoffs/{signedHandoff.Id:D}/acknowledge",
            content: null);
        Assert.Equal(HttpStatusCode.OK, ackResp.StatusCode);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var expiredLotResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/inventory/lots",
            new PharmacyStockLotCreateInput(med.Id, "BATCH-EXP", today.AddDays(-5), 50m, 2.00m, "SUP-1", "GRN-001"));
        Assert.Equal(HttpStatusCode.BadRequest, expiredLotResp.StatusCode);

        // Also seed an already-expired lot directly in DB to verify FEFO ignores existing expired stock.
        using (var seedScope = _factory.Services.CreateScope())
        {
            seedScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var seedDb = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            seedDb.PharmacyStockLots.Add(new PharmacyStockLot
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                MedicationCatalogueItemId = med.Id,
                MedicationCode = med.Code,
                MedicationDisplayName = med.DisplayName,
                GenericName = med.GenericName,
                DosageForm = med.DosageForm,
                Strength = med.Strength,
                BatchNumber = "BATCH-EXP-DB",
                ExpiryDate = today.AddDays(-2),
                QuantityOnHand = 50m,
                ReservedQuantity = 0m,
                UnitCost = 2.00m,
                Status = PharmacyStockLotStatuses.Active,
                ReceivedAtUtc = DateTimeOffset.UtcNow.AddDays(-30),
                ReceivedByIssuer = TestJwtTokenFactory.Issuer,
                ReceivedBySubject = pharmacistSub
            });
            await seedDb.SaveChangesAsync();
        }

        var laterLotResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/inventory/lots",
            new PharmacyStockLotCreateInput(med.Id, "BATCH-LATER", today.AddDays(180), 8m, 2.50m, "SUP-1", "GRN-002"));
        Assert.Equal(HttpStatusCode.Created, laterLotResp.StatusCode);
        var laterLot = (await laterLotResp.Content.ReadFromJsonAsync<PharmacyStockLotDto>())!;

        var soonerLotResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/inventory/lots",
            new PharmacyStockLotCreateInput(med.Id, "BATCH-SOON", today.AddDays(30), 6m, 2.25m, "SUP-1", "GRN-003"));
        Assert.Equal(HttpStatusCode.Created, soonerLotResp.StatusCode);
        var soonerLot = (await soonerLotResp.Content.ReadFromJsonAsync<PharmacyStockLotDto>())!;

        var rxItem = Assert.Single(signed.Items);

        var idemKey = $"disp-{Guid.NewGuid():N}";
        var partialResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/dispenses",
            new PharmacyDispenseCreateInput(
                [new PharmacyDispenseLineInput(rxItem.Id, 4m)],
                IdempotencyKey: idemKey,
                Notes: "Partial dispense 1"));
        Assert.Equal(HttpStatusCode.Created, partialResp.StatusCode);
        var partialDispense = (await partialResp.Content.ReadFromJsonAsync<PharmacyDispenseDto>())!;
        Assert.True(partialDispense.IsPartial);
        var partialAlloc = Assert.Single(Assert.Single(partialDispense.Items).Allocations);
        Assert.Equal(soonerLot.Id, partialAlloc.StockLotId);
        Assert.Equal(4m, partialAlloc.QuantityAllocated);

        var replayResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/dispenses",
            new PharmacyDispenseCreateInput(
                [new PharmacyDispenseLineInput(rxItem.Id, 4m)],
                IdempotencyKey: idemKey,
                Notes: "Partial dispense 1"));
        Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);
        var replayDispense = (await replayResp.Content.ReadFromJsonAsync<PharmacyDispenseDto>())!;
        Assert.Equal(partialDispense.Id, replayDispense.Id);

        var overResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/dispenses",
            new PharmacyDispenseCreateInput([new PharmacyDispenseLineInput(rxItem.Id, 7m)]));
        Assert.Equal(HttpStatusCode.Conflict, overResp.StatusCode);

        var finalResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/dispenses",
            new PharmacyDispenseCreateInput([new PharmacyDispenseLineInput(rxItem.Id, 6m)]));
        Assert.Equal(HttpStatusCode.Created, finalResp.StatusCode);
        var finalDispense = (await finalResp.Content.ReadFromJsonAsync<PharmacyDispenseDto>())!;
        Assert.False(finalDispense.IsPartial);
        var finalItem = Assert.Single(finalDispense.Items);
        Assert.Equal(2, finalItem.Allocations.Count);
        Assert.Contains(finalItem.Allocations, a => a.StockLotId == soonerLot.Id && a.QuantityAllocated == 2m);
        Assert.Contains(finalItem.Allocations, a => a.StockLotId == laterLot.Id && a.QuantityAllocated == 4m);

        var handoffAfter = await pharmacist.GetFromJsonAsync<PharmacyHandoffPage>(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/handoffs");
        var rxSummary = Assert.Single(handoffAfter!.Items, i => i.PrescriptionId == signed.Id);
        Assert.Equal(PharmacyFulfillmentStatuses.Dispensed, rxSummary.FulfillmentStatus);
        Assert.Equal(10m, rxSummary.Items[0].DispensedQuantity);
        Assert.Equal(0m, rxSummary.Items[0].RemainingQuantity);
    }

    [Fact]
    public async Task PharmacistInterventionsSubstitutionsReturnsAndBatchRecallWorkEndToEnd()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedHospitalAsync(tenantId, "Recall Hospital", "RCAL");
        const string adminSub = "pharm-rcal-admin";
        const string registrarSub = "pharm-rcal-reg";
        const string clinicianSub = "pharm-rcal-clin";
        const string pharmacistSub = "pharm-rcal-pharm";

        await SeedClinicalAndPharmacyRolesAsync(tenantId, hospitalId, departmentId, adminSub, registrarSub, clinicianSub, pharmacistSub);
        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalId, departmentId, clinicianSub,
            ClinicianCapabilityCodes.OpdEncounterSign,
            PrescriptionPrivilegeCodes.Sign);

        using var admin = CreateClient(tenantId, adminSub);
        using var registrar = CreateClient(tenantId, registrarSub);
        using var clinician = CreateClient(tenantId, clinicianSub);
        using var pharmacist = CreateClient(tenantId, pharmacistSub);

        var primaryMed = await CreateMedicationAsync(admin, hospitalId, "PRIM-500", "Brand Primary 500");
        var altMed = await CreateMedicationAsync(admin, hospitalId, "ALT-500", "Approved Generic Alt 500");

        var signed = await CreateSignedPrescriptionAsync(
            hospitalId, departmentId, patientId, primaryMed.Id, 6m, registrar, clinician);

        var signedHandoff = Assert.Single(signed.PharmacyHandoffs, h => h.EventType == PrescriptionHandoffEvents.Signed);
        var ackResp = await pharmacist.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{signed.Id:D}/pharmacy-handoffs/{signedHandoff.Id:D}/acknowledge",
            content: null);
        Assert.Equal(HttpStatusCode.OK, ackResp.StatusCode);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var altLotResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/inventory/lots",
            new PharmacyStockLotCreateInput(altMed.Id, "BATCH-RC-1", today.AddDays(90), 20m, 5.00m));
        Assert.Equal(HttpStatusCode.Created, altLotResp.StatusCode);

        var rxItem = Assert.Single(signed.Items);

        var intResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/interventions",
            new PharmacyInterventionCreateInput(
                rxItem.Id,
                PharmacyInterventionReasonCodes.StockOutSubstitution,
                PharmacyInterventionSeverities.Moderate,
                "Primary brand out of stock; clinician approved generic equivalent.",
                ClarificationRequested: true));
        Assert.Equal(HttpStatusCode.Created, intResp.StatusCode);
        var intervention = (await intResp.Content.ReadFromJsonAsync<PharmacyInterventionDto>())!;

        var resolveResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/interventions/{intervention.Id:D}/resolve",
            new PharmacyInterventionResolveInput(PharmacyInterventionStatuses.Resolved, "Clinician confirmed generic substitution."));
        Assert.Equal(HttpStatusCode.OK, resolveResp.StatusCode);

        var badSubResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/dispenses",
            new PharmacyDispenseCreateInput([new PharmacyDispenseLineInput(rxItem.Id, 6m, SubstituteMedicationCatalogueItemId: altMed.Id)]));
        Assert.Equal(HttpStatusCode.BadRequest, badSubResp.StatusCode);

        var goodSubResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{signed.Id:D}/dispenses",
            new PharmacyDispenseCreateInput(
                [
                    new PharmacyDispenseLineInput(
                        rxItem.Id,
                        6m,
                        SubstituteMedicationCatalogueItemId: altMed.Id,
                        SubstitutionReason: "Stock-out generic equivalence approved",
                        SubstitutionApprovedBy: "Dr. Synthetic Approver",
                        InterventionId: intervention.Id)
                ]));
        Assert.Equal(HttpStatusCode.Created, goodSubResp.StatusCode);
        var dispense = (await goodSubResp.Content.ReadFromJsonAsync<PharmacyDispenseDto>())!;
        var dispenseItem = Assert.Single(dispense.Items);
        Assert.True(dispenseItem.IsSubstitution);
        Assert.Equal(altMed.Id, dispenseItem.DispensedMedicationCatalogueItemId);
        var alloc = Assert.Single(dispenseItem.Allocations);

        var restockResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/dispenses/{dispense.Id:D}/returns",
            new PharmacyDispenseReturnCreateInput(
                PharmacyReturnModes.PatientReturn,
                "Dose step-down by clinician (sealed return)",
                [new PharmacyDispenseReturnItemInput(alloc.Id, 1m, PharmacyReturnDispositions.ReturnRestock, "Unopened blister")]));
        Assert.Equal(HttpStatusCode.Created, restockResp.StatusCode);

        var wastageResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/dispenses/{dispense.Id:D}/returns",
            new PharmacyDispenseReturnCreateInput(
                PharmacyReturnModes.PatientReturn,
                "Opened strip write-off",
                [new PharmacyDispenseReturnItemInput(alloc.Id, 1m, PharmacyReturnDispositions.ReturnWastage, "Opened strip")]));
        Assert.Equal(HttpStatusCode.Created, wastageResp.StatusCode);

        var recallResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/recalls",
            new PharmacyBatchRecallCreateInput(altMed.Id, "BATCH-RC-1", "Manufacturer stability alert", "CDSCO-2026-TEST"));
        Assert.Equal(HttpStatusCode.Created, recallResp.StatusCode);
        var recall = (await recallResp.Content.ReadFromJsonAsync<PharmacyBatchRecallDto>())!;
        Assert.Equal(PharmacyRecallStatuses.Active, recall.Status);
        Assert.Equal(1, recall.LotsQuarantinedCount);
        Assert.Equal(15m, recall.UnitsQuarantined);

        var affected = await pharmacist.GetFromJsonAsync<IReadOnlyList<PharmacyRecallAffectedDispenseDto>>(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/recalls/{recall.Id:D}/affected-dispenses");
        var affectedRow = Assert.Single(affected!);
        Assert.Equal(dispense.Id, affectedRow.DispenseId);
        Assert.Equal(4m, affectedRow.NetQuantityWithPatient);

        var closeResp = await pharmacist.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/pharmacy/recalls/{recall.Id:D}/close",
            new PharmacyBatchRecallCloseInput("All affected units quarantined and patients contacted."));
        Assert.Equal(HttpStatusCode.OK, closeResp.StatusCode);
        var closedRecall = (await closeResp.Content.ReadFromJsonAsync<PharmacyBatchRecallDto>())!;
        Assert.Equal(PharmacyRecallStatuses.Closed, closedRecall.Status);
    }

    private async Task SeedClinicalAndPharmacyRolesAsync(
        Guid tenantId, Guid hospitalId, Guid departmentId,
        string adminSub, string registrarSub, string clinicianSub, string pharmacistSub)
    {
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: adminSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: clinicianSub);

        await SeedScopedPermissionsAsync(
            tenantId, hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId),
            "pharm-cat-mgr", "Medication Catalogue Manager",
            [PrescriptionPermissions.CatalogueRead, PrescriptionPermissions.CatalogueManage],
            adminSub);

        await SeedScopedPermissionsAsync(
            tenantId, hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentId),
            "pharm-opd-prescriber", "OPD Prescriber",
            [
                PrescriptionPermissions.CatalogueRead,
                PrescriptionPermissions.Read,
                PrescriptionPermissions.Manage,
                PatientPermissions.IdentityRead,
                PrescriptionPermissions.Sign
            ],
            clinicianSub);

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: pharmacistSub);
        await SeedScopedPermissionsAsync(
            tenantId, hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId),
            "pharm-full-role", "Pharmacist Full Operator",
            [
                PrescriptionPermissions.CatalogueRead,
                PrescriptionPermissions.PharmacyInboxRead,
                PrescriptionPermissions.PharmacyInboxManage,
                PharmacyPermissions.DispenseManage,
                PharmacyPermissions.InventoryRead,
                PharmacyPermissions.InventoryManage,
                PharmacyPermissions.ReturnManage,
                PharmacyPermissions.RecallManage
            ],
            pharmacistSub);
    }

    private async Task<MedicationCatalogueItemDto> CreateMedicationAsync(
        HttpClient admin, Guid hospitalId, string code, string name)
    {
        var resp = await admin.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/medications/catalogue",
            new MedicationCatalogueCreateInput(code, name, $"{name} Generic", null, "Tablet", "500 mg", "Oral"));
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<MedicationCatalogueItemDto>())!;
    }

    private async Task<OpdPrescriptionDto> CreateSignedPrescriptionAsync(
        Guid hospitalId, Guid departmentId, Guid patientId, Guid medicationCatalogueItemId, decimal quantity,
        HttpClient registrar, HttpClient clinician)
    {
        var walkInResp = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkInResp.StatusCode);
        var queue = (await walkInResp.Content.ReadFromJsonAsync<QueueEntryDto>())!;

        var callResp = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queue.Id:D}/call",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, callResp.StatusCode);

        var startResp = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queue.Id:D}/start",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, startResp.StatusCode);

        var encResp = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queue.Id:D}/encounter",
            content: null);
        Assert.Equal(HttpStatusCode.Created, encResp.StatusCode);
        var enc = (await encResp.Content.ReadFromJsonAsync<OpdEncounterDto>())!;

        var noteResp = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{enc.Id:D}/note",
            new OpdEncounterNoteInput("Synthetic pharmacy test", "History", "Exam", "Assessment", "Plan"));
        Assert.Equal(HttpStatusCode.OK, noteResp.StatusCode);

        var signEncResp = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{enc.Id:D}/sign", null);
        Assert.Equal(HttpStatusCode.OK, signEncResp.StatusCode);

        var rxResp = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions",
            new OpdPrescriptionCreateInput(
                enc.Id,
                null,
                [new OpdPrescriptionItemInput(medicationCatalogueItemId, "1 tab", "Oral", "BID", 5, quantity, "After meals")]));
        Assert.Equal(HttpStatusCode.Created, rxResp.StatusCode);
        var draft = (await rxResp.Content.ReadFromJsonAsync<OpdPrescriptionDto>())!;

        var signRxResp = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}/sign", null);
        Assert.Equal(HttpStatusCode.OK, signRxResp.StatusCode);
        return (await signRxResp.Content.ReadFromJsonAsync<OpdPrescriptionDto>())!;
    }

    private async Task<(Guid HospitalId, Guid DepartmentId, Guid PatientId)> SeedHospitalAsync(
        Guid tenantId, string hospitalName, string hospitalCode, bool createTenant = true)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        if (createTenant)
        {
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Pharmacy test tenant",
                Slug = $"pharmacy-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            await db.SaveChangesAsync();
        }

        var hospital = new Hospital { Name = hospitalName, Code = $"{hospitalCode}-{Guid.NewGuid():N}"[..16] };
        db.Hospitals.Add(hospital);
        await db.SaveChangesAsync();

        var department = new Department { HospitalId = hospital.Id, Name = "General Medicine", Code = "MED" };
        db.Departments.Add(department);

        var patient = new Patient { GivenName = "Synthetic", FamilyName = "Pharmacy Patient" };
        db.Patients.Add(patient);
        db.HospitalPatientRegistrations.Add(new HospitalPatientRegistration
        {
            PatientId = patient.Id,
            HospitalId = hospital.Id,
            RegisteredAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return (hospital.Id, department.Id, patient.Id);
    }

    private async Task SeedScopedPermissionsAsync(
        Guid tenantId, Guid hospitalId, OrganizationScope assignmentScope,
        string roleCode, string roleName, IReadOnlyList<string> permissionKeys, string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var membership = await db.TenantMemberships.SingleAsync(
            m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = await db.TenantRoles.SingleOrDefaultAsync(
            r => r.TenantId == tenantId && r.Code == roleCode);
        if (role is null)
        {
            role = new TenantRole
            {
                TenantId = tenantId,
                Code = roleCode,
                Name = roleName,
                Description = "Test scoped pharmacy role",
                IsSystem = false,
                IsActive = true,
                PermissionsRevision = 0
            };
            db.TenantRoles.Add(role);
            foreach (var key in permissionKeys)
            {
                db.TenantRolePermissions.Add(new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = key
                });
            }
            await db.SaveChangesAsync();
        }

        var assignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = role.Id,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Test scoped pharmacy role"
        };
        assignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = assignment.Id,
            ScopeType = assignmentScope.ScopeType,
            HospitalId = assignmentScope.HospitalId,
            DepartmentId = assignmentScope.DepartmentId
        });
        db.MembershipRoleAssignments.Add(assignment);
        await db.SaveChangesAsync();
    }

    private HttpClient CreateClient(Guid tenantId, string subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
