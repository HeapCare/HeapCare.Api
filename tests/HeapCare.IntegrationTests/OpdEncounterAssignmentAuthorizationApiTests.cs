using System.Net;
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
public sealed class OpdEncounterAssignmentAuthorizationApiTests
{
    private readonly FacilityApiFactory _factory;

    public OpdEncounterAssignmentAuthorizationApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task ClinicalEncounterOperations_CannotBorrowPermissionScopeAcrossRoleAssignments()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalA, departmentA, patientA, hospitalB, departmentB, patientB) =
            await SeedTwoHospitalClinicalDataAsync(tenantId);

        const string frontDeskSubject = "opd-assignment-frontdesk";
        const string hospitalBClinicianSubject = "opd-assignment-clinician-b";
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: frontDeskSubject);
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalB)],
            subject: hospitalBClinicianSubject);
        await SeedSplitClinicalAssignmentsAsync(tenantId, hospitalA, hospitalB);
        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalA, departmentA, TestJwtTokenFactory.Subject);
        await VerifiedClinicianTestData.SeedAsync(
            _factory, tenantId, hospitalB, departmentB, hospitalBClinicianSubject);

        using var frontDesk = CreateClient(tenantId, frontDeskSubject);
        using var clinicianB = CreateClient(tenantId, hospitalBClinicianSubject);
        using var clinician = CreateClient(tenantId);

        var queueA = await CreateInProgressQueueEntryAsync(frontDesk, hospitalA, departmentA, patientA);
        var queueB = await CreateInProgressQueueEntryAsync(frontDesk, hospitalB, departmentB, patientB);

        // Create a valid signed encounter at Hospital B so the restricted user
        // attempts every OPD operation against an existing clinical record.
        var encounterB = await CreateEncounterAsync(clinicianB, hospitalB, queueB.Id);
        var noteB = new OpdEncounterNoteInput(
            "Hospital B controlled clinical note",
            "Hospital B private history",
            "Hospital B private examination",
            "Hospital B private assessment",
            "Hospital B private plan");
        var updateB = await clinicianB.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}/note",
            noteB);
        Assert.Equal(HttpStatusCode.OK, updateB.StatusCode);
        var signB = await clinicianB.PostAsync(
            $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}/sign",
            content: null);
        Assert.Equal(HttpStatusCode.OK, signB.StatusCode);

        // The legacy membership role is ClinicalUser and deliberately has both
        // Hospital scopes, so coarse legacy route permission claims pass at A
        // and B. New assignments split all clinical permissions: ClinicalUser
        // at A and FacilityViewer at B. Service checks must deny Hospital B.
        var encounterA = await CreateEncounterAsync(clinician, hospitalA, queueA.Id);
        Assert.Equal(TestJwtTokenFactory.Subject, encounterA.CreatedBySubject);

        var byQueueA = await clinician.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/opd/queue/{queueA.Id:D}/encounter");
        Assert.Equal(HttpStatusCode.OK, byQueueA.StatusCode);
        var readA = await clinician.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/opd/encounters/{encounterA.Id:D}");
        Assert.Equal(HttpStatusCode.OK, readA.StatusCode);

        var noteA = new OpdEncounterNoteInput(
            "Hospital A headache review",
            "Intermittent headache documented by clinician.",
            "Alert and oriented.",
            "Headache under assessment.",
            "Review after clinical follow-up.");
        var updateA = await clinician.PutAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/opd/encounters/{encounterA.Id:D}/note",
            noteA);
        Assert.Equal(HttpStatusCode.OK, updateA.StatusCode);

        var signA = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalA:D}/opd/encounters/{encounterA.Id:D}/sign",
            content: null);
        Assert.Equal(HttpStatusCode.OK, signA.StatusCode);
        var signedA = await signA.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(signedA);
        Assert.Equal(OpdEncounterStatuses.Signed, signedA!.Status);
        Assert.Equal(TestJwtTokenFactory.Subject, signedA.SignedBySubject);

        // The mutation response uses encounter.sign rather than silently
        // requiring encounter.read as an additional privilege.
        var amendmentA = await clinician.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/opd/encounters/{encounterA.Id:D}/amendments",
            new OpdEncounterAmendmentInput(
                "Supplemental clarification",
                "Follow-up clarification added as an append-only amendment."));
        Assert.Equal(HttpStatusCode.OK, amendmentA.StatusCode);
        var amendedA = await amendmentA.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(amendedA);
        Assert.Equal(OpdEncounterStatuses.Signed, amendedA!.Status);
        Assert.Equal("Headache under assessment.", amendedA.Assessment);
        Assert.Single(amendedA.Amendments);
        Assert.Equal(TestJwtTokenFactory.Subject, amendedA.Amendments[0].AuthorSubject);

        var closeA = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalA:D}/opd/encounters/{encounterA.Id:D}/close",
            content: null);
        Assert.Equal(HttpStatusCode.OK, closeA.StatusCode);
        var closedA = await closeA.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(closedA);
        Assert.Equal(OpdEncounterStatuses.Closed, closedA!.Status);

        // Cross-Hospital attempts cover each distinct operation permission.
        var denied = new[]
        {
            await clinician.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}"),
            await clinician.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/queue/{queueB.Id:D}/encounter"),
            await clinician.PostAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/queue/{queueB.Id:D}/encounter",
                content: null),
            await clinician.PutAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}/note",
                noteB with { Assessment = "Unauthorized Hospital A edit" }),
            await clinician.PostAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}/sign",
                content: null),
            await clinician.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}/amendments",
                new OpdEncounterAmendmentInput("Unauthorized reason", "Unauthorized amendment")),
            await clinician.PostAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}/close",
                content: null),
            await clinician.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}/cancel",
                new OpdEncounterCancelInput("Unauthorized cancellation"))
        };

        Assert.All(denied, response =>
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));

        // Denied requests cannot alter the signed Hospital B note or create
        // unauthorized amendments, even though the legacy membership is broad.
        var unchangedB = await clinicianB.GetFromJsonAsync<OpdEncounterDto>(
            $"/api/v1/hospitals/{hospitalB:D}/opd/encounters/{encounterB.Id:D}");
        Assert.NotNull(unchangedB);
        Assert.Equal(OpdEncounterStatuses.Signed, unchangedB!.Status);
        Assert.Equal(noteB.ChiefComplaint, unchangedB.ChiefComplaint);
        Assert.Equal(noteB.Assessment, unchangedB.Assessment);
        Assert.Empty(unchangedB.Amendments);
        Assert.Equal(hospitalA, encounterA.HospitalId);
    }

    private async Task<(Guid HospitalA, Guid DepartmentA, Guid PatientA,
        Guid HospitalB, Guid DepartmentB, Guid PatientB)> SeedTwoHospitalClinicalDataAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "OPD assignment test tenant",
            Slug = $"opd-assignment-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        await db.SaveChangesAsync();
        await _factory.SeedSystemRolesAsync(tenantId);

        var hospitalA = new Hospital
        {
            Name = "OPD Assignment Hospital A",
            Code = $"A-{Guid.NewGuid():N}"[..10]
        };
        var hospitalB = new Hospital
        {
            Name = "OPD Assignment Hospital B",
            Code = $"B-{Guid.NewGuid():N}"[..10]
        };
        db.Hospitals.AddRange(hospitalA, hospitalB);
        await db.SaveChangesAsync();

        var departmentA = new Department
        {
            HospitalId = hospitalA.Id,
            Name = "Medicine A",
            Code = "MED-A"
        };
        var departmentB = new Department
        {
            HospitalId = hospitalB.Id,
            Name = "Medicine B",
            Code = "MED-B"
        };
        db.Departments.AddRange(departmentA, departmentB);

        var patientA = new Patient { GivenName = "Asha", FamilyName = "Patil" };
        var patientB = new Patient { GivenName = "Ravi", FamilyName = "Deshmukh" };
        db.Patients.AddRange(patientA, patientB);
        db.HospitalPatientRegistrations.AddRange(
            new HospitalPatientRegistration
            {
                PatientId = patientA.Id,
                HospitalId = hospitalA.Id,
                RegisteredAtUtc = DateTimeOffset.UtcNow
            },
            new HospitalPatientRegistration
            {
                PatientId = patientB.Id,
                HospitalId = hospitalB.Id,
                RegisteredAtUtc = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();

        return (hospitalA.Id, departmentA.Id, patientA.Id,
            hospitalB.Id, departmentB.Id, patientB.Id);
    }

    private async Task SeedSplitClinicalAssignmentsAsync(Guid tenantId, Guid hospitalA, Guid hospitalB)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var identity = await UserIdentityResolver.ResolveAsync(
            db,
            TestJwtTokenFactory.Issuer,
            TestJwtTokenFactory.Subject,
            CancellationToken.None);

        var membership = new TenantMembership
        {
            TenantId = tenantId,
            UserIdentityId = identity.Id,
            Issuer = TestJwtTokenFactory.Issuer,
            Subject = TestJwtTokenFactory.Subject,
            Role = TenantRoles.ClinicalUser,
            IsActive = true
        };
        membership.Scopes.Add(new TenantMembershipScope
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalA
        });
        membership.Scopes.Add(new TenantMembershipScope
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalB
        });

        var roleIds = await db.TenantRoles
            .Where(role => role.TenantId == tenantId)
            .ToDictionaryAsync(role => role.Code, role => role.Id);

        var clinicalAssignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = roleIds[TenantRoles.ClinicalUser],
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Hospital A OPD authorization regression"
        };
        clinicalAssignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = clinicalAssignment.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalA
        });

        var facilityViewerAssignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = roleIds[TenantRoles.FacilityViewer],
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Hospital B OPD authorization regression"
        };
        facilityViewerAssignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = facilityViewerAssignment.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalB
        });

        db.TenantMemberships.Add(membership);
        db.MembershipRoleAssignments.AddRange(clinicalAssignment, facilityViewerAssignment);
        await db.SaveChangesAsync();
    }

    private static async Task<QueueEntryDto> CreateInProgressQueueEntryAsync(
        HttpClient frontDesk,
        Guid hospitalId,
        Guid departmentId,
        Guid patientId)
    {
        var walkIn = await frontDesk.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        var entry = await walkIn.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(entry);

        var call = await frontDesk.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/{entry!.Id:D}/call",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, call.StatusCode);
        var start = await frontDesk.PostAsJsonAsync(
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
        var create = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/queue/{queueEntryId:D}/encounter",
            content: null);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var encounter = await create.Content.ReadFromJsonAsync<OpdEncounterDto>();
        Assert.NotNull(encounter);
        return encounter!;
    }

    private HttpClient CreateClient(Guid tenantId, string subject = TestJwtTokenFactory.Subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
