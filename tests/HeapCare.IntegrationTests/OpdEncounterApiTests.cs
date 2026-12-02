using System.Net;
using System.Text.Json;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Appointments;
using HeapCare.Application.Clinical;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class OpdEncounterApiTests
{
    private readonly FacilityApiFactory _factory;

    public OpdEncounterApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task VerifiedClinicianCanCreateDocumentSignAndAmendEncounterWithoutChangingSignedNote()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        const string registrarSubject = "opd-frontdesk-user";
        const string clinicianSubject = "opd-clinical-user";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: clinicianSubject);
        await SeedVerifiedClinicianAsync(tenantId, hospitalId, departmentId, clinicianSubject);

        using var registrar = CreateClient(tenantId, registrarSubject);
        using var clinician = CreateClient(tenantId, clinicianSubject);

        var walkIn = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        var queueEntry = await walkIn.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(queueEntry);

        var call = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry!.Id:D}/call",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, call.StatusCode);
        var start = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry.Id:D}/start",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);

        var create = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntry.Id:D}/encounter", null);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var encounter = await create.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(encounter);
        Assert.Equal(OpdEncounterStatuses.InProgress, encounter!.Status);
        Assert.Equal(patientId, encounter.PatientId);
        Assert.Equal(queueEntry.Id, encounter.QueueEntryId);
        Assert.Equal(clinicianSubject, encounter.CreatedBySubject);

        var duplicate = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntry.Id:D}/encounter", null);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var noteInput = new OpdEncounterNoteInput(
            "Headache for two days",
            "Intermittent headache, no additional history recorded.",
            "Patient alert; examination documented by clinician.",
            "Headache; further clinical assessment required.",
            "Follow-up as clinically appropriate.");
        var update = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/note", noteInput);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var sign = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/sign", null);
        Assert.Equal(HttpStatusCode.OK, sign.StatusCode);
        var signed = await sign.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(signed);
        Assert.Equal(OpdEncounterStatuses.Signed, signed!.Status);
        Assert.Equal(clinicianSubject, signed.SignedBySubject);
        Assert.NotNull(signed.SignedAtUtc);

        var overwrite = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/note",
            noteInput with { Assessment = "Changed after signature" });
        Assert.Equal(HttpStatusCode.Conflict, overwrite.StatusCode);

        var close = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/close", null);
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var amendment = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/amendments",
            new OpdEncounterAmendmentInput("Correction", "Additional clarification recorded after signature."));
        Assert.Equal(HttpStatusCode.OK, amendment.StatusCode);
        var amended = await amendment.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(amended);
        Assert.Equal(OpdEncounterStatuses.Closed, amended!.Status);
        Assert.Equal("Headache; further clinical assessment required.", amended.Assessment);
        Assert.Single(amended.Amendments);
        Assert.Equal(clinicianSubject, amended.Amendments[0].AuthorSubject);

        var forbidden = await registrar.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task ClinicalUserWithoutVerifiedClinicalPrivilegeCannotSignEncounter()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        const string registrarSubject = "opd-unverified-registrar";
        const string clinicianSubject = "opd-unverified-clinician";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: clinicianSubject);

        using var registrar = CreateClient(tenantId, registrarSubject);
        using var clinician = CreateClient(tenantId, clinicianSubject);

        var walkIn = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        var queueEntry = await walkIn.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(queueEntry);

        Assert.Equal(HttpStatusCode.OK, (await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry!.Id:D}/call",
            new QueueActionInput(null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry.Id:D}/start",
            new QueueActionInput(null))).StatusCode);

        var create = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntry.Id:D}/encounter", null);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var encounter = await create.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(encounter);

        var note = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter!.Id:D}/note",
            new OpdEncounterNoteInput("Headache", null, null, "Requires assessment", null));
        Assert.Equal(HttpStatusCode.OK, note.StatusCode);

        var sign = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/sign", null);
        Assert.Equal(HttpStatusCode.Forbidden, sign.StatusCode);

        var unchanged = await clinician.GetFromJsonAsync<OpdEncounterDto>(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}");
        Assert.NotNull(unchanged);
        Assert.Equal(OpdEncounterStatuses.InProgress, unchanged!.Status);
        Assert.Null(unchanged.SignedAtUtc);
        Assert.Null(unchanged.SignedBySubject);
    }

    [Fact]
    public async Task EncounterCreationRequiresQueueEntryToBeInProgress()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: "opd-registrar");
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: "opd-clinician");
        using var registrar = CreateClient(tenantId, "opd-registrar");
        using var clinician = CreateClient(tenantId, "opd-clinician");

        var walkIn = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        var queueEntry = await walkIn.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(queueEntry);

        var response = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntry!.Id:D}/encounter", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task HistoricalNoteReadRequiresCombinedIdentityAndEncounterScopeAndReturnsMinimalData()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        const string registrarSubject = "opd-history-registrar";
        const string clinicianSubject = "opd-history-clinician";
        const string otherDepartmentSubject = "opd-history-other-department";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: clinicianSubject);
        await SeedVerifiedClinicianAsync(tenantId, hospitalId, departmentId, clinicianSubject);

        Guid otherDepartmentId;
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var department = new Department
            {
                HospitalId = hospitalId,
                Name = "Cardiology",
                Code = $"CARD-{Guid.NewGuid():N}"[..12]
            };
            db.Departments.Add(department);
            await db.SaveChangesAsync();
            otherDepartmentId = department.Id;
        }

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, otherDepartmentId)],
            subject: otherDepartmentSubject);

        using var registrar = CreateClient(tenantId, registrarSubject);
        using var clinician = CreateClient(tenantId, clinicianSubject);
        using var otherDepartmentClinician = CreateClient(tenantId, otherDepartmentSubject);

        var walkIn = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        var queueEntry = await walkIn.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(queueEntry);
        Assert.Equal(HttpStatusCode.OK, (await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry!.Id:D}/call",
            new QueueActionInput(null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{queueEntry.Id:D}/start",
            new QueueActionInput(null))).StatusCode);

        var create = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntry.Id:D}/encounter", null);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var encounter = await create.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(encounter);

        var historicalRoute = $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{patientId:D}/clinical-history/{encounter!.Id:D}";
        var inProgressRead = await clinician.GetAsync(historicalRoute);
        Assert.Equal(HttpStatusCode.NotFound, inProgressRead.StatusCode);

        var noteInput = new OpdEncounterNoteInput(
            "Synthetic historical headache",
            "Synthetic prior history",
            "Synthetic prior examination",
            "Synthetic prior assessment",
            "Synthetic follow-up plan");
        Assert.Equal(HttpStatusCode.OK, (await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/note",
            noteInput)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/sign", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/close", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/amendments",
            new OpdEncounterAmendmentInput("Synthetic correction", "Synthetic append-only amendment"))).StatusCode);

        var historyNoteResponse = await clinician.GetAsync(historicalRoute);
        Assert.Equal(HttpStatusCode.OK, historyNoteResponse.StatusCode);
        var payload = await historyNoteResponse.Content.ReadAsStringAsync();
        var historyNote = JsonSerializer.Deserialize<OpdEncounterHistoryNoteDto>(
            payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(historyNote);
        Assert.Contains("Synthetic historical headache", payload);
        Assert.Equal(encounter.Id, historyNote!.Id);
        Assert.Equal(hospitalId, historyNote.HospitalId);
        Assert.Equal(departmentId, historyNote.DepartmentId);
        Assert.Equal(OpdEncounterStatuses.Closed, historyNote.Status);
        Assert.Equal("Synthetic historical headache", historyNote.ChiefComplaint);
        Assert.Equal("Synthetic prior assessment", historyNote.Assessment);
        Assert.Single(historyNote.Amendments);
        Assert.Equal("Synthetic append-only amendment", historyNote.Amendments[0].Content);

        Assert.DoesNotContain("\"patientId\"", payload);
        Assert.DoesNotContain("\"queueEntryId\"", payload);
        Assert.DoesNotContain("\"createdBySubject\"", payload);
        Assert.DoesNotContain("\"signedBySubject\"", payload);
        Assert.DoesNotContain("\"authorSubject\"", payload);
        Assert.DoesNotContain("\"createdByIssuer\"", payload);

        // PatientRegistrar has patient.identity.read but not encounter.read.
        // The combined endpoint must require both route permissions.
        var identityOnly = await registrar.GetAsync(historicalRoute);
        Assert.Equal(HttpStatusCode.Forbidden, identityOnly.StatusCode);

        // ClinicalUser has both permissions, but only for its assigned department.
        // The route gate passes while the service returns a non-disclosing 404.
        var outOfDepartment = await otherDepartmentClinician.GetAsync(historicalRoute);
        Assert.Equal(HttpStatusCode.NotFound, outOfDepartment.StatusCode);

        var wrongPatient = await clinician.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{Guid.NewGuid():D}/clinical-history/{encounter.Id:D}");
        Assert.Equal(HttpStatusCode.NotFound, wrongPatient.StatusCode);
    }

    private async Task<(Guid HospitalId, Guid DepartmentId, Guid PatientId)> SeedPatientAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "OPD test tenant",
            Slug = $"opd-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        await db.SaveChangesAsync();

        var hospital = new Hospital { Name = "OPD Test Hospital", Code = Guid.NewGuid().ToString("N")[..8] };
        db.Hospitals.Add(hospital);
        await db.SaveChangesAsync();
        var department = new Department { HospitalId = hospital.Id, Name = "Medicine", Code = "MED" };
        db.Departments.Add(department);

        var patient = new Patient { GivenName = "Ravi", FamilyName = "Deshmukh" };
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

    private async Task SeedVerifiedClinicianAsync(
        Guid tenantId,
        Guid hospitalId,
        Guid departmentId,
        string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(x =>
            x.TenantId == tenantId &&
            x.Subject == subject &&
            x.Issuer == TestJwtTokenFactory.Issuer &&
            x.IsActive);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTimeOffset.UtcNow;
        var reviewerIssuer = TestJwtTokenFactory.Issuer;
        const string identityRequester = "clinical-link-requester";
        const string reviewerSubject = "medical-director-reviewer";
        const string credentialRequester = "credential-evidence-registrar";
        const string privilegeRequester = "clinical-privilege-requester";

        var staff = new StaffProfile
        {
            StaffCode = $"DOC-{Guid.NewGuid():N}"[..16],
            GivenName = "Synthetic",
            FamilyName = "Doctor",
            ProviderDesignation = "Consultant",
            IsActive = true
        };
        db.StaffProfiles.Add(staff);
        db.StaffAssignments.Add(new StaffAssignment
        {
            StaffProfileId = staff.Id,
            HospitalId = hospitalId,
            DepartmentId = departmentId,
            EffectiveFrom = today.AddDays(-30),
            IsActive = true
        });

        // Seed the already-reviewed identity, credential and clinical privilege
        // state that a real hospital medical administration workflow must create.
        db.StaffIdentityLinks.Add(new StaffIdentityLink
        {
            StaffProfileId = staff.Id,
            UserIdentityId = membership.UserIdentityId,
            Status = StaffIdentityLinkStatuses.Active,
            RequestedAtUtc = now,
            RequestedByIssuer = reviewerIssuer,
            RequestedBySubject = identityRequester,
            ApprovedAtUtc = now,
            ApprovedByIssuer = reviewerIssuer,
            ApprovedBySubject = reviewerSubject,
            ReasonCode = "integration-test-approved-link"
        });

        db.ProfessionalCredentialEvidence.Add(new ProfessionalCredentialEvidence
        {
            StaffProfileId = staff.Id,
            EvidenceReference = $"test-evidence-{Guid.NewGuid():N}",
            EvidenceType = "ProfessionalRegistration",
            IssuingAuthority = "ApprovedTestAuthority",
            Status = CredentialEvidenceStatuses.Verified,
            ValidFrom = today.AddDays(-30),
            ValidUntil = today.AddDays(365),
            RegisteredAtUtc = now,
            RegisteredByIssuer = reviewerIssuer,
            RegisteredBySubject = credentialRequester,
            ReviewedAtUtc = now,
            ReviewedByIssuer = reviewerIssuer,
            ReviewedBySubject = reviewerSubject,
            VerifiedAtUtc = now,
            VerifiedByIssuer = reviewerIssuer,
            VerifiedBySubject = reviewerSubject,
            ReviewReasonCode = "integration-test-verified"
        });

        foreach (var capability in new[]
                 {
                     ClinicianCapabilityCodes.OpdEncounterSign,
                     ClinicianCapabilityCodes.OpdEncounterAmend
                 })
        {
            db.ClinicalPrivileges.Add(new ClinicalPrivilege
            {
                StaffProfileId = staff.Id,
                HospitalId = hospitalId,
                DepartmentId = departmentId,
                CapabilityCode = capability,
                Status = ClinicalPrivilegeStatuses.Active,
                EffectiveFrom = today.AddDays(-1),
                EffectiveUntil = today.AddDays(365),
                GrantedByIssuer = reviewerIssuer,
                GrantedBySubject = privilegeRequester,
                ApprovedAtUtc = now,
                ApprovedByIssuer = reviewerIssuer,
                ApprovedBySubject = reviewerSubject,
                ReasonCode = "integration-test-approved-privilege"
            });
        }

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
