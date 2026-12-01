using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Appointments;
using HeapCare.Application.Clinical;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class OpdPrescriptionApiTests
{
    private readonly FacilityApiFactory _factory;

    public OpdPrescriptionApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task VerifiedClinicianCanCreateSignCancelAndReissuePrescriptionWithPharmacyHandoffs()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        const string adminSubject = "prescription-hospital-admin";
        const string registrarSubject = "prescription-registrar";
        const string clinicianSubject = "prescription-verified-clinician";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: adminSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: clinicianSubject);
        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalId, departmentId, clinicianSubject,
            ClinicianCapabilityCodes.OpdEncounterSign,
            PrescriptionPrivilegeCodes.Sign,
            PrescriptionPrivilegeCodes.Cancel);

        using var admin = CreateClient(tenantId, adminSubject);
        using var registrar = CreateClient(tenantId, registrarSubject);
        using var clinician = CreateClient(tenantId, clinicianSubject);

        var catalogueResponse = await admin.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/medications/catalogue",
            new MedicationCatalogueCreateInput(
                "TEST-MED-500",
                "Synthetic test medicine 500",
                "Synthetic test generic",
                null,
                "Tablet",
                "500 mg",
                "Oral"));
        Assert.Equal(HttpStatusCode.Created, catalogueResponse.StatusCode);
        var medication = await catalogueResponse.Content.ReadFromJsonAsync<MedicationCatalogueItemDto>();
        Assert.NotNull(medication);

        var encounter = await CreateSignedEncounterAsync(
            hospitalId, departmentId, patientId, registrar, clinician);

        var createResponse = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions",
            CreatePrescriptionInput(encounter.Id, medication!.Id));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var draft = await createResponse.Content.ReadFromJsonAsync<OpdPrescriptionDto>();
        Assert.NotNull(draft);
        Assert.Equal(PrescriptionStatuses.Draft, draft!.Status);
        Assert.Equal(patientId, draft.PatientId);
        Assert.Equal(encounter.Id, draft.EncounterId);
        Assert.Single(draft.Items);
        Assert.Empty(draft.PharmacyHandoffs);

        var signResponse = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}/sign",
            content: null);
        Assert.Equal(HttpStatusCode.OK, signResponse.StatusCode);
        var signed = await signResponse.Content.ReadFromJsonAsync<OpdPrescriptionDto>();
        Assert.NotNull(signed);
        Assert.Equal(PrescriptionStatuses.Signed, signed!.Status);
        Assert.Equal(clinicianSubject, signed.SignedBySubject);
        Assert.NotNull(signed.SignedAtUtc);
        Assert.Contains(signed.PharmacyHandoffs, handoff =>
            handoff.EventType == PrescriptionHandoffEvents.Signed &&
            handoff.Status == PrescriptionHandoffStatuses.Pending);

        var attemptedEdit = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}",
            CreateDraftUpdateInput(medication.Id));
        Assert.Equal(HttpStatusCode.Conflict, attemptedEdit.StatusCode);

        var cancelResponse = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}/cancel",
            new OpdPrescriptionCancelInput("Synthetic integration-test cancellation"));
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        var cancelled = await cancelResponse.Content.ReadFromJsonAsync<OpdPrescriptionDto>();
        Assert.NotNull(cancelled);
        Assert.Equal(PrescriptionStatuses.Cancelled, cancelled!.Status);
        Assert.Equal("Synthetic integration-test cancellation", cancelled.CancellationReason);
        Assert.NotNull(cancelled.CancelledAtUtc);
        Assert.Contains(cancelled.PharmacyHandoffs, handoff =>
            handoff.EventType == PrescriptionHandoffEvents.Cancelled &&
            handoff.Status == PrescriptionHandoffStatuses.Pending);

        var replacementResponse = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions",
            CreatePrescriptionInput(encounter.Id, medication.Id, cancelled.Id));
        Assert.Equal(HttpStatusCode.Created, replacementResponse.StatusCode);
        var replacement = await replacementResponse.Content.ReadFromJsonAsync<OpdPrescriptionDto>();
        Assert.NotNull(replacement);
        Assert.Equal(PrescriptionStatuses.Draft, replacement!.Status);
        Assert.Equal(cancelled.Id, replacement.ReissueOfPrescriptionId);

        var unauthorizedRead = await registrar.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}");
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedRead.StatusCode);
    }

    [Fact]
    public async Task UnverifiedClinicalUserCanCreateOnlyAnUnsignedPrescriptionDraft()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        const string adminSubject = "prescription-negative-admin";
        const string registrarSubject = "prescription-negative-registrar";
        const string verifiedSubject = "prescription-verified-author";
        const string unverifiedSubject = "prescription-unverified-author";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: adminSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: verifiedSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: unverifiedSubject);
        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalId, departmentId, verifiedSubject,
            ClinicianCapabilityCodes.OpdEncounterSign,
            PrescriptionPrivilegeCodes.Sign);

        using var admin = CreateClient(tenantId, adminSubject);
        using var registrar = CreateClient(tenantId, registrarSubject);
        using var verifiedClinician = CreateClient(tenantId, verifiedSubject);
        using var unverifiedClinician = CreateClient(tenantId, unverifiedSubject);

        var catalogueResponse = await admin.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/medications/catalogue",
            new MedicationCatalogueCreateInput(
                "TEST-MED-UNVERIFIED",
                "Synthetic test medicine",
                "Synthetic test generic",
                null,
                "Tablet",
                "Test strength",
                "Oral"));
        Assert.Equal(HttpStatusCode.Created, catalogueResponse.StatusCode);
        var medication = await catalogueResponse.Content.ReadFromJsonAsync<MedicationCatalogueItemDto>();
        Assert.NotNull(medication);

        var encounter = await CreateSignedEncounterAsync(
            hospitalId, departmentId, patientId, registrar, verifiedClinician);

        // Generic ClinicalUser membership permits a draft, but it is not clinical signing authority.
        var draftResponse = await unverifiedClinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions",
            CreatePrescriptionInput(encounter.Id, medication!.Id));
        Assert.Equal(HttpStatusCode.Created, draftResponse.StatusCode);
        var draft = await draftResponse.Content.ReadFromJsonAsync<OpdPrescriptionDto>();
        Assert.NotNull(draft);
        Assert.Equal(PrescriptionStatuses.Draft, draft!.Status);
        Assert.Null(draft.PrescriberStaffProfileId);

        var signResponse = await unverifiedClinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}/sign",
            content: null);
        Assert.Equal(HttpStatusCode.Forbidden, signResponse.StatusCode);

        var unchanged = await unverifiedClinician.GetFromJsonAsync<OpdPrescriptionDto>(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}");
        Assert.NotNull(unchanged);
        Assert.Equal(PrescriptionStatuses.Draft, unchanged!.Status);
        Assert.Null(unchanged.SignedAtUtc);
        Assert.Null(unchanged.SignedBySubject);
        Assert.Empty(unchanged.PharmacyHandoffs);
    }

    private async Task<OpdEncounterDto> CreateSignedEncounterAsync(
        Guid hospitalId,
        Guid departmentId,
        Guid patientId,
        HttpClient registrar,
        HttpClient clinician)
    {
        var walkInResponse = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkInResponse.StatusCode);
        var queueEntry = await walkInResponse.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(queueEntry);

        var callResponse = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry!.Id:D}/call",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, callResponse.StatusCode);
        var startResponse = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry.Id:D}/start",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);

        var createEncounterResponse = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntry.Id:D}/encounter",
            content: null);
        Assert.Equal(HttpStatusCode.Created, createEncounterResponse.StatusCode);
        var encounter = await createEncounterResponse.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(encounter);

        var noteResponse = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter!.Id:D}/note",
            new OpdEncounterNoteInput(
                "Synthetic integration-test consultation",
                "Synthetic test history",
                "Synthetic test examination",
                "Synthetic test assessment",
                "Synthetic test plan"));
        Assert.Equal(HttpStatusCode.OK, noteResponse.StatusCode);

        var signResponse = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/sign",
            content: null);
        Assert.Equal(HttpStatusCode.OK, signResponse.StatusCode);
        var signed = await signResponse.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(signed);
        Assert.Equal(OpdEncounterStatuses.Signed, signed!.Status);
        return signed;
    }

    private async Task<(Guid HospitalId, Guid DepartmentId, Guid PatientId)> SeedPatientAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "Prescription test tenant",
            Slug = $"prescription-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        await db.SaveChangesAsync();

        var hospital = new Hospital
        {
            Name = "Prescription Test Hospital",
            Code = Guid.NewGuid().ToString("N")[..8]
        };
        db.Hospitals.Add(hospital);
        await db.SaveChangesAsync();

        var department = new Department
        {
            HospitalId = hospital.Id,
            Name = "Medicine",
            Code = "MED"
        };
        db.Departments.Add(department);

        var patient = new Patient { GivenName = "Synthetic", FamilyName = "Prescription Test" };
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

    private static OpdPrescriptionCreateInput CreatePrescriptionInput(
        Guid encounterId,
        Guid medicationCatalogueItemId,
        Guid? reissueOfPrescriptionId = null) =>
        new(
            encounterId,
            reissueOfPrescriptionId,
            [
                new OpdPrescriptionItemInput(
                    medicationCatalogueItemId,
                    "Synthetic test dose",
                    "Oral",
                    "Synthetic test frequency",
                    3,
                    3m,
                    "Synthetic integration-test instructions")
            ]);

    private static OpdPrescriptionDraftUpdateInput CreateDraftUpdateInput(Guid medicationCatalogueItemId) =>
        new(
            [
                new OpdPrescriptionItemInput(
                    medicationCatalogueItemId,
                    "Replacement synthetic test dose",
                    "Oral",
                    "Synthetic test frequency",
                    3,
                    3m,
                    "Synthetic test update")
            ]);

    private static HttpClient CreateClient(Guid tenantId, string subject)
    {
        var client = new HttpClient
        {
            BaseAddress = new Uri("http://localhost")
        };
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
