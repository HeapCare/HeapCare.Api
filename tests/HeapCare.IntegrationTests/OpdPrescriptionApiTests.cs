using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Appointments;
using HeapCare.Application.Clinical;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
        await SeedScopedPermissionsAsync(
            tenantId,
            hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId),
            "test-catalogue-manager",
            "Test Medication Catalogue Manager",
            [PrescriptionPermissions.CatalogueRead, PrescriptionPermissions.CatalogueManage],
            adminSubject);
        await SeedScopedPermissionsAsync(
            tenantId,
            hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentId),
            "test-opd-prescriber",
            "Test OPD Prescriber",
            [
                PrescriptionPermissions.CatalogueRead,
                PrescriptionPermissions.Read,
                PrescriptionPermissions.Manage,
                PatientPermissions.IdentityRead,
                PrescriptionPermissions.Sign,
                PrescriptionPermissions.Cancel
            ],
            clinicianSubject);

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

        // The prescriber assignment is Department-scoped. It may read the
        // parent Hospital catalogue only because the same assignment grants
        // medication.catalogue.read and the Department is within this Hospital.
        var departmentScopedCatalogueRead = await clinician.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/medications/catalogue?search=TEST-MED-500");
        Assert.Equal(HttpStatusCode.OK, departmentScopedCatalogueRead.StatusCode);
        var visibleCatalogue = await departmentScopedCatalogueRead.Content.ReadFromJsonAsync<MedicationCataloguePage>();
        Assert.NotNull(visibleCatalogue);
        Assert.Contains(visibleCatalogue!.Items, item => item.Id == medication!.Id);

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

        var updateResponse = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}",
            CreateDraftUpdateInput(medication.Id));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updatedDraft = await updateResponse.Content.ReadFromJsonAsync<OpdPrescriptionDto>();
        Assert.NotNull(updatedDraft);
        Assert.Equal(PrescriptionStatuses.Draft, updatedDraft!.Status);
        var activeUpdatedItem = Assert.Single(updatedDraft.Items);
        Assert.Equal("Replacement synthetic test dose", activeUpdatedItem.Dose);
        Assert.Equal("Synthetic test update", activeUpdatedItem.Instructions);
        Assert.True(activeUpdatedItem.SortOrder > draft.Items[0].SortOrder);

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

        var replacementSignResponse = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{replacement.Id:D}/sign",
            content: null);
        Assert.Equal(HttpStatusCode.OK, replacementSignResponse.StatusCode);

        var draftOnlyResponse = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions",
            CreatePrescriptionInput(encounter.Id, medication.Id));
        Assert.Equal(HttpStatusCode.Created, draftOnlyResponse.StatusCode);

        var historyResponse = await clinician.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{patientId:D}/prescriptions?departmentId={departmentId:D}&page=1&pageSize=500");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<OpdPrescriptionHistoryPage>();
        Assert.NotNull(history);
        Assert.Equal(2, history!.TotalCount);
        Assert.Equal(100, history.PageSize);
        Assert.Contains(history.Items, item => item.Id == cancelled.Id && item.Status == PrescriptionStatuses.Cancelled);
        Assert.Contains(history.Items, item => item.Id == replacement.Id && item.Status == PrescriptionStatuses.Signed);
        Assert.DoesNotContain(history.Items, item => item.Status == PrescriptionStatuses.Draft);
        Assert.All(history.Items, item => Assert.Single(item.Items));

        // The Patient Chart contract contains medication snapshots but does not
        // return patient, encounter, hospital or prescriber identity keys.
        var historyBody = await historyResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(patientId.ToString("D"), historyBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(clinicianSubject, historyBody, StringComparison.Ordinal);
        Assert.DoesNotContain(TestJwtTokenFactory.Issuer, historyBody, StringComparison.Ordinal);

        using var auditScope = _factory.Services.CreateScope();
        auditScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var auditDb = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var historyAudit = await auditDb.AuditEvents.AsNoTracking()
            .Where(value =>
                value.Action == "ListPatientPrescriptionHistory" &&
                value.ResourceId == patientId)
            .OrderByDescending(value => value.OccurredAtUtc)
            .FirstOrDefaultAsync();
        Assert.NotNull(historyAudit);
        Assert.Equal("Succeeded", historyAudit!.Outcome);
        Assert.Equal("GET", historyAudit.HttpMethod);

        var unauthorizedRead = await registrar.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{draft.Id:D}");
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedRead.StatusCode);
    }

    [Fact]
    public async Task PatientPrescriptionHistoryCannotBorrowReadPermissionsAcrossRoleAssignments()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentA, patientId) = await SeedPatientAsync(tenantId);
        var departmentB = Guid.NewGuid();
        const string splitSubject = "prescription-history-split-assignment-user";

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: splitSubject);

        await AddDepartmentWithIdAsync(tenantId, hospitalId, departmentB);

        await SeedScopedPermissionsAsync(
            tenantId,
            hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentB),
            "prescription-history-combined-other-department",
            "Prescription history combined permission in another department",
            [PatientPermissions.IdentityRead, PrescriptionPermissions.Read],
            splitSubject);
        await SeedScopedPermissionsAsync(
            tenantId,
            hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentA),
            "prescription-history-identity-only",
            "Prescription history identity only",
            [PatientPermissions.IdentityRead],
            splitSubject);
        await SeedScopedPermissionsAsync(
            tenantId,
            hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentA),
            "prescription-history-read-only",
            "Prescription history prescription read only",
            [PrescriptionPermissions.Read],
            splitSubject);

        using var splitUser = CreateClient(tenantId, splitSubject);
        var response = await splitUser.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{patientId:D}/prescriptions?departmentId={departmentA:D}");

        // Coarse endpoint permission checks see the grants, but no single
        // active assignment grants both permissions in Department A.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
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
        await SeedScopedPermissionsAsync(
            tenantId,
            hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId),
            "test-catalogue-manager",
            "Test Medication Catalogue Manager",
            [PrescriptionPermissions.CatalogueRead, PrescriptionPermissions.CatalogueManage],
            adminSubject);
        await SeedScopedPermissionsAsync(
            tenantId,
            hospitalId,
            new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentId),
            "test-opd-prescriber",
            "Test OPD Prescriber",
            [
                PrescriptionPermissions.CatalogueRead,
                PrescriptionPermissions.Read,
                PrescriptionPermissions.Manage,
                PrescriptionPermissions.Sign,
                PrescriptionPermissions.Cancel
            ],
            verifiedSubject,
            unverifiedSubject);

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

    private async Task SeedScopedPermissionsAsync(
        Guid tenantId,
        Guid hospitalId,
        OrganizationScope assignmentScope,
        string roleCode,
        string roleName,
        IReadOnlyList<string> permissionCodes,
        params string[] subjects)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var role = await db.TenantRoles.SingleOrDefaultAsync(value =>
            value.TenantId == tenantId && value.Code == roleCode);
        if (role is null)
        {
            role = new TenantRole
            {
                TenantId = tenantId,
                Code = roleCode,
                Name = roleName,
                Description = "Synthetic hospital-scoped integration-test permission fixture.",
                IsSystem = false,
                IsActive = true,
                PermissionsRevision = 0
            };
            db.TenantRoles.Add(role);
            foreach (var permissionCode in permissionCodes)
            {
                db.TenantRolePermissions.Add(new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = permissionCode
                });
            }
        }
        else
        {
            var existingPermissions = await db.TenantRolePermissions
                .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
                .Select(value => value.PermissionCode)
                .ToArrayAsync();
            if (!existingPermissions.ToHashSet(StringComparer.Ordinal).SetEquals(permissionCodes))
                throw new InvalidOperationException($"Synthetic role '{roleCode}' has an unexpected permission set.");
        }

        foreach (var subject in subjects)
        {
            var membership = await db.TenantMemberships.SingleOrDefaultAsync(value =>
                value.TenantId == tenantId &&
                value.Issuer == TestJwtTokenFactory.Issuer &&
                value.Subject == subject);
            if (membership is null)
                throw new InvalidOperationException($"Synthetic membership for '{subject}' must exist before permission assignment.");

            var alreadyAssigned = await db.MembershipRoleAssignments.AnyAsync(value =>
                value.TenantId == tenantId &&
                value.MembershipId == membership.Id &&
                value.RoleId == role.Id &&
                value.Status == MembershipRoleAssignmentStatuses.Active);
            if (alreadyAssigned)
                continue;

            var assignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = role.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Synthetic integration-test permission fixture"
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
        }

        await db.SaveChangesAsync();
    }

    private async Task AddDepartmentWithIdAsync(Guid tenantId, Guid hospitalId, Guid departmentId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        db.Departments.Add(new Department
        {
            Id = departmentId,
            HospitalId = hospitalId,
            Name = "Cardiology",
            Code = "CARD"
        });
        await db.SaveChangesAsync();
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

    private HttpClient CreateClient(Guid tenantId, string subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
