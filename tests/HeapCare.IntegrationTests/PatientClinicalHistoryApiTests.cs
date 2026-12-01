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
public sealed class PatientClinicalHistoryApiTests
{
    private readonly FacilityApiFactory _factory;

    public PatientClinicalHistoryApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task ClinicalUserCanReadBoundedPatientHistoryWithoutPatientIdentityOrNoteContent()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        const string registrarSubject = "clinical-history-registrar";
        const string clinicianSubject = "clinical-history-clinician";

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: clinicianSubject);
        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalId, departmentId, clinicianSubject);

        using var registrar = CreateClient(tenantId, registrarSubject);
        using var clinician = CreateClient(tenantId, clinicianSubject);

        var queueEntry = await CreateInProgressQueueEntryAsync(
            registrar, hospitalId, departmentId, patientId);
        var encounter = await CreateEncounterAsync(clinician, hospitalId, queueEntry.Id);

        var note = new OpdEncounterNoteInput(
            "CHART_NOTE_SECRET_CHIEF_COMPLAINT",
            "CHART_NOTE_SECRET_HISTORY",
            "CHART_NOTE_SECRET_EXAMINATION",
            "CHART_NOTE_SECRET_ASSESSMENT",
            "CHART_NOTE_SECRET_PLAN");
        var update = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/note",
            note);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var sign = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/sign",
            content: null);
        Assert.Equal(HttpStatusCode.OK, sign.StatusCode);

        var amendment = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/amendments",
            new OpdEncounterAmendmentInput(
                "CHART_AMENDMENT_SECRET_REASON",
                "CHART_AMENDMENT_SECRET_CONTENT"));
        Assert.Equal(HttpStatusCode.OK, amendment.StatusCode);

        var response = await clinician.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{patientId:D}/clinical-history?page=1&pageSize=500");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var page = await response.Content.ReadFromJsonAsync<OpdEncounterHistoryPage>();
        Assert.NotNull(page);
        Assert.Equal(1, page!.Page);
        Assert.Equal(100, page.PageSize);
        Assert.Equal(1, page.TotalCount);
        var item = Assert.Single(page.Items);
        Assert.Equal(encounter.Id, item.Id);
        Assert.Equal(departmentId, item.DepartmentId);
        Assert.Equal("Medicine", item.DepartmentName);
        Assert.Equal(OpdEncounterStatuses.Signed, item.Status);
        Assert.NotNull(item.SignedAtUtc);
        Assert.True(item.HasAmendments);

        // The chart timeline is intentionally summary-only. It contains no
        // patient demographics, patient identifier, encounter note or amendment text.
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ChartPrivateName", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(patientId.ToString("D"), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CHART_NOTE_SECRET", body, StringComparison.Ordinal);
        Assert.DoesNotContain("CHART_AMENDMENT_SECRET", body, StringComparison.Ordinal);

        // The tenant-scoped audit middleware records the read with metadata only.
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await db.AuditEvents.AsNoTracking()
            .Where(value =>
                value.Action == "ListPatientClinicalHistory" &&
                value.ResourceId == patientId)
            .OrderByDescending(value => value.OccurredAtUtc)
            .FirstOrDefaultAsync();
        Assert.NotNull(audit);
        Assert.Equal("Succeeded", audit!.Outcome);
        Assert.Equal("GET", audit.HttpMethod);
    }

    [Fact]
    public async Task ClinicalHistoryCannotCombineIdentityAndEncounterPermissionsFromSeparateAssignments()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentId, patientId) = await SeedPatientAsync(tenantId);
        const string registrarSubject = "clinical-history-split-registrar";
        const string clinicianSubject = "clinical-history-split-owner";
        const string splitSubject = "clinical-history-split-assignment-user";

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: clinicianSubject);

        using var registrar = CreateClient(tenantId, registrarSubject);
        using var clinician = CreateClient(tenantId, clinicianSubject);
        var queueEntry = await CreateInProgressQueueEntryAsync(
            registrar, hospitalId, departmentId, patientId);
        await CreateEncounterAsync(clinician, hospitalId, queueEntry.Id);

        await SeedSplitClinicalHistoryAssignmentsAsync(tenantId, hospitalId, splitSubject);
        using var splitUser = CreateClient(tenantId, splitSubject);

        // The legacy membership-level route gate intentionally grants both
        // coarse permissions. Resource authorization must still reject the
        // operation because no single active role assignment grants both.
        var response = await splitUser.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{patientId:D}/clinical-history");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DepartmentScopedClinicalHistoryReturnsOnlyTheAuthorizedDepartment()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, departmentA, patientId) = await SeedPatientAsync(tenantId);
        var departmentB = await AddDepartmentAsync(tenantId, hospitalId, "Cardiology", "CARD");
        const string registrarSubject = "clinical-history-department-registrar";
        const string ownerSubject = "clinical-history-department-owner";
        const string departmentClinicianSubject = "clinical-history-department-limited";

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: registrarSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: ownerSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, hospitalId, departmentA)],
            subject: departmentClinicianSubject);

        using var registrar = CreateClient(tenantId, registrarSubject);
        using var owner = CreateClient(tenantId, ownerSubject);
        using var departmentClinician = CreateClient(tenantId, departmentClinicianSubject);

        var queueA = await CreateInProgressQueueEntryAsync(registrar, hospitalId, departmentA, patientId);
        var queueB = await CreateInProgressQueueEntryAsync(registrar, hospitalId, departmentB, patientId);
        await CreateEncounterAsync(owner, hospitalId, queueA.Id);
        await CreateEncounterAsync(owner, hospitalId, queueB.Id);

        var scopedResponse = await departmentClinician.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{patientId:D}/clinical-history");
        Assert.Equal(HttpStatusCode.OK, scopedResponse.StatusCode);
        var page = await scopedResponse.Content.ReadFromJsonAsync<OpdEncounterHistoryPage>();
        Assert.NotNull(page);
        var visibleVisit = Assert.Single(page!.Items);
        Assert.Equal(departmentA, visibleVisit.DepartmentId);
        Assert.Equal("Medicine", visibleVisit.DepartmentName);

        var siblingDepartmentResponse = await departmentClinician.GetAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/patients/{patientId:D}/clinical-history?departmentId={departmentB:D}");
        Assert.Equal(HttpStatusCode.NotFound, siblingDepartmentResponse.StatusCode);
    }

    private async Task<(Guid HospitalId, Guid DepartmentId, Guid PatientId)> SeedPatientAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "Clinical history test tenant",
            Slug = $"clinical-history-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        await db.SaveChangesAsync();

        var hospital = new Hospital
        {
            Name = "Clinical History Hospital",
            Code = $"CH-{Guid.NewGuid():N}"[..10]
        };
        db.Hospitals.Add(hospital);
        await db.SaveChangesAsync();

        var department = new Department
        {
            HospitalId = hospital.Id,
            Name = "Medicine",
            Code = "MED"
        };
        var patient = new Patient
        {
            GivenName = "ChartPrivateName",
            FamilyName = "NotForTimeline"
        };
        db.Departments.Add(department);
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

    private async Task<Guid> AddDepartmentAsync(Guid tenantId, Guid hospitalId, string name, string code)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var department = new Department { HospitalId = hospitalId, Name = name, Code = code };
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        return department.Id;
    }

    private async Task SeedSplitClinicalHistoryAssignmentsAsync(
        Guid tenantId,
        Guid hospitalId,
        string subject)
    {
        await _factory.SeedSystemRolesAsync(tenantId);

        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var identity = await UserIdentityResolver.ResolveAsync(
            db,
            TestJwtTokenFactory.Issuer,
            subject,
            CancellationToken.None);

        var membership = new TenantMembership
        {
            TenantId = tenantId,
            UserIdentityId = identity.Id,
            Issuer = TestJwtTokenFactory.Issuer,
            Subject = subject,
            // Coarse authorization deliberately succeeds; the operation must
            // reject the split persisted assignments below.
            Role = TenantRoles.ClinicalUser,
            IsActive = true
        };
        membership.Scopes.Add(new TenantMembershipScope
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalId
        });

        var identityOnlyRole = new TenantRole
        {
            TenantId = tenantId,
            Code = "ClinicalHistoryIdentityOnly",
            Name = "Clinical history identity only",
            Description = "Test role granting only patient identity read.",
            IsSystem = false,
            IsActive = true,
            PermissionsRevision = 1
        };
        var encounterOnlyRole = new TenantRole
        {
            TenantId = tenantId,
            Code = "ClinicalHistoryEncounterOnly",
            Name = "Clinical history encounter only",
            Description = "Test role granting only encounter read.",
            IsSystem = false,
            IsActive = true,
            PermissionsRevision = 1
        };
        db.TenantRoles.AddRange(identityOnlyRole, encounterOnlyRole);
        db.TenantRolePermissions.AddRange(
            new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = identityOnlyRole.Id,
                PermissionCode = PatientPermissions.IdentityRead
            },
            new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = encounterOnlyRole.Id,
                PermissionCode = OpdEncounterPermissions.Read
            });

        var identityAssignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = identityOnlyRole.Id,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Clinical history permission-composition regression"
        };
        identityAssignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = identityAssignment.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalId
        });

        var encounterAssignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = encounterOnlyRole.Id,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Clinical history permission-composition regression"
        };
        encounterAssignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = encounterAssignment.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalId
        });

        db.TenantMemberships.Add(membership);
        db.MembershipRoleAssignments.AddRange(identityAssignment, encounterAssignment);
        await db.SaveChangesAsync();
    }

    private static async Task<QueueEntryDto> CreateInProgressQueueEntryAsync(
        HttpClient registrar,
        Guid hospitalId,
        Guid departmentId,
        Guid patientId)
    {
        var walkIn = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        var entry = await walkIn.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(entry);

        var call = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{entry!.Id:D}/call",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, call.StatusCode);
        var start = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{entry.Id:D}/start",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        return entry;
    }

    private static async Task<OpdEncounterDto> CreateEncounterAsync(
        HttpClient clinician,
        Guid hospitalId,
        Guid queueEntryId)
    {
        var response = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntryId:D}/encounter",
            content: null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var encounter = await response.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(encounter);
        return encounter!;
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
