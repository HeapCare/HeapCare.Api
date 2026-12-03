using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Appointments;
using HeapCare.Application.Clinical;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class InpatientAdmissionRequestApiTests(FacilityApiFactory factory)
{
    [Fact]
    public async Task VerifiedDoctorCanSubmitAndHospitalCoordinatorCanApproveIdempotently()
    {
        factory.ResetDatabase();
        var data = await SeedHospitalAsync();
        const string registrarSubject = "ipd-request-frontdesk";
        const string doctorSubject = "ipd-request-verified-doctor";
        const string sameDepartmentDoctorSubject = "ipd-request-same-department-doctor";
        const string coordinatorSubject = "ipd-request-admission-coordinator";

        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
            subject: registrarSubject);
        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, data.HospitalId, data.DepartmentId)],
            subject: doctorSubject);
        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.FacilityManager,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
            subject: coordinatorSubject);

        // A second doctor has the same department-scoped request permission.
        // This must not let them read a colleague's request by guessing its
        // encounter ID; requester visibility is actor-specific, not department-wide.
        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, data.HospitalId, data.DepartmentId)],
            subject: sameDepartmentDoctorSubject);

        await SeedScopedPermissionsAsync(
            data.TenantId, data.HospitalId, "ipd-request-doctor",
            [InpatientPermissions.AdmissionRequest], doctorSubject);
        await SeedScopedPermissionsAsync(
            data.TenantId, data.HospitalId, "ipd-request-same-department-doctor",
            [InpatientPermissions.AdmissionRequest],
            sameDepartmentDoctorSubject);
        await SeedScopedPermissionsAsync(
            data.TenantId, data.HospitalId, "ipd-admission-coordinator",
            [InpatientPermissions.AdmissionApprove],
            coordinatorSubject);
        await VerifiedClinicianTestData.SeedAsync(
            factory, data.TenantId, data.HospitalId, data.DepartmentId, doctorSubject,
            ClinicianCapabilityCodes.OpdEncounterSign,
            ClinicianCapabilityCodes.IpdAdmissionRequest);

        using var registrar = CreateClient(data.TenantId, registrarSubject);
        using var doctor = CreateClient(data.TenantId, doctorSubject);
        using var sameDepartmentDoctor = CreateClient(data.TenantId, sameDepartmentDoctorSubject);
        using var coordinator = CreateClient(data.TenantId, coordinatorSubject);

        var encounter = await CreateSignedEncounterAsync(
            data.HospitalId, data.DepartmentId, data.PatientId, registrar, doctor);

        var submit = await doctor.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests",
            new InpatientAdmissionRequestInput(
                encounter.Id,
                "Synthetic integration-test recommendation for inpatient assessment.",
                data.DepartmentId));
        Assert.Equal(HttpStatusCode.Created, submit.StatusCode);
        var request = await submit.Content.ReadFromJsonAsync<InpatientAdmissionRequestDto>();
        Assert.NotNull(request);
        Assert.Equal(InpatientAdmissionRequestStatuses.Pending, request!.Status);
        Assert.Equal(data.PatientId, request.PatientId);
        Assert.Equal(encounter.Id, request.EncounterId);
        Assert.Equal(data.DepartmentId, request.SourceDepartmentId);
        Assert.Equal(data.DepartmentId, request.RequestedDepartmentId);
        Assert.Equal(doctorSubject, request.RequestedBySubject);
        Assert.Null(request.AdmissionId);

        using (var verifyScope = factory.Services.CreateScope())
        {
            verifyScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(data.TenantId);
            var db = verifyScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            Assert.Empty(await db.InpatientAdmissions.AsNoTracking().ToListAsync());
            var submittedAudit = await db.InpatientAdmissionRequestAudits.AsNoTracking()
                .SingleAsync(value =>
                    value.AdmissionRequestId == request.Id &&
                    value.EventType == InpatientAdmissionRequestAuditEvents.Submitted);
            Assert.Equal(encounter.Id, submittedAudit.EncounterId);
            Assert.Equal(data.PatientId, submittedAudit.PatientId);
            Assert.Equal(doctorSubject, submittedAudit.ActorSubject);
            Assert.Equal(request.Reason, submittedAudit.Reason);
            Assert.False(string.IsNullOrWhiteSpace(submittedAudit.CorrelationId));
        }

        // A requester can see its own request; the admission coordinator can
        // read the hospital queue because it has the separate approval grant.
        var doctorList = await doctor.GetFromJsonAsync<InpatientAdmissionRequestPage>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests?status=Pending");
        Assert.NotNull(doctorList);
        Assert.Single(doctorList!.Items);
        Assert.Equal(request.Id, doctorList.Items[0].Id);

        // The doctor panel can retrieve one encounter's latest request without
        // paging through the hospital's other admission requests.
        var doctorEncounterList = await doctor.GetFromJsonAsync<InpatientAdmissionRequestPage>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests?encounterId={encounter.Id:D}");
        Assert.NotNull(doctorEncounterList);
        Assert.Single(doctorEncounterList!.Items);
        Assert.Equal(request.Id, doctorEncounterList.Items[0].Id);

        // A different verified requester in the same department has the
        // same API permission and department scope, but cannot discover the
        // first doctor's request by supplying its known encounter ID.
        var colleagueEncounterList = await sameDepartmentDoctor.GetFromJsonAsync<InpatientAdmissionRequestPage>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests?encounterId={encounter.Id:D}");
        Assert.NotNull(colleagueEncounterList);
        Assert.Empty(colleagueEncounterList!.Items);
        Assert.Equal(0, colleagueEncounterList.TotalCount);

        // The original requester retains direct detail access.
        var ownRequestDetail = await doctor.GetFromJsonAsync<InpatientAdmissionRequestDto>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}");
        Assert.NotNull(ownRequestDetail);
        Assert.Equal(request.Id, ownRequestDetail!.Id);
        Assert.Equal(doctorSubject, ownRequestDetail.RequestedBySubject);

        // The request ID itself must not be a direct-read shortcut either.
        // A same-department peer without the reviewer grant receives the
        // same not-found response as a nonexistent or out-of-scope request.
        var colleagueRequestDetail = await sameDepartmentDoctor.GetAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}");
        Assert.Equal(HttpStatusCode.NotFound, colleagueRequestDetail.StatusCode);

        // A valid but unrelated encounter filter returns no requests and does
        // not broaden the requester's existing own-request visibility.
        var unrelatedEncounterList = await doctor.GetFromJsonAsync<InpatientAdmissionRequestPage>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests?encounterId={Guid.NewGuid():D}");
        Assert.NotNull(unrelatedEncounterList);
        Assert.Empty(unrelatedEncounterList!.Items);
        Assert.Equal(0, unrelatedEncounterList.TotalCount);

        var emptyEncounterFilter = await doctor.GetAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests?encounterId={Guid.Empty:D}");
        Assert.Equal(HttpStatusCode.BadRequest, emptyEncounterFilter.StatusCode);

        var coordinatorList = await coordinator.GetFromJsonAsync<InpatientAdmissionRequestPage>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests?status=Pending");
        Assert.NotNull(coordinatorList);
        Assert.Single(coordinatorList!.Items);
        Assert.Equal(request.Id, coordinatorList.Items[0].Id);

        var coordinatorEncounterList = await coordinator.GetFromJsonAsync<InpatientAdmissionRequestPage>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests?encounterId={encounter.Id:D}");
        Assert.NotNull(coordinatorEncounterList);
        Assert.Single(coordinatorEncounterList!.Items);
        Assert.Equal(request.Id, coordinatorEncounterList.Items[0].Id);

        var approval = await coordinator.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}/approve",
            new InpatientAdmissionRequestDecisionInput("Approved by synthetic admission coordinator."));
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);
        var approved = await approval.Content.ReadFromJsonAsync<InpatientAdmissionRequestDto>();
        Assert.NotNull(approved);
        Assert.Equal(InpatientAdmissionRequestStatuses.Approved, approved!.Status);
        Assert.Equal(coordinatorSubject, approved.ApprovedBySubject);
        Assert.Equal("Approved by synthetic admission coordinator.", approved.ApprovalReason);
        Assert.NotNull(approved.ApprovedAtUtc);
        Assert.NotNull(approved.AdmissionId);

        // Repeating the approval returns the same linked IPD episode, not a
        // second admission or a duplicate decision event.
        var repeatedApproval = await coordinator.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}/approve",
            new InpatientAdmissionRequestDecisionInput("Repeated idempotency check."));
        Assert.Equal(HttpStatusCode.OK, repeatedApproval.StatusCode);
        var repeated = await repeatedApproval.Content.ReadFromJsonAsync<InpatientAdmissionRequestDto>();
        Assert.NotNull(repeated);
        Assert.Equal(approved.AdmissionId, repeated!.AdmissionId);

        using (var verifyScope = factory.Services.CreateScope())
        {
            verifyScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(data.TenantId);
            var db = verifyScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var admission = await db.InpatientAdmissions.AsNoTracking()
                .SingleAsync(value => value.SourceAdmissionRequestId == request.Id);
            Assert.Equal(data.HospitalId, admission.HospitalId);
            Assert.Equal(data.PatientId, admission.PatientId);
            Assert.Equal(InpatientAdmissionStatuses.Active, admission.Status);
            Assert.Null(admission.CancelledAtUtc);
            Assert.Null(admission.DischargedAtUtc);
            Assert.Empty(await db.InpatientBedPlacements.AsNoTracking()
                .Where(value => value.AdmissionId == admission.Id)
                .ToListAsync());
            Assert.Equal(1, await db.InpatientAdmissions.AsNoTracking()
                .CountAsync(value => value.SourceAdmissionRequestId == request.Id));
            Assert.Equal(1, await db.InpatientAdmissionRequestAudits.AsNoTracking()
                .CountAsync(value =>
                    value.AdmissionRequestId == request.Id &&
                    value.EventType == InpatientAdmissionRequestAuditEvents.AdmissionCreated));
        }

        var requestDetails = await coordinator.GetFromJsonAsync<InpatientAdmissionRequestDto>(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}");
        Assert.NotNull(requestDetails);
        Assert.Equal(approved.AdmissionId, requestDetails!.AdmissionId);
    }

    [Fact]
    public async Task HospitalCoordinatorCanRejectWithReasonWithoutCreatingAdmission()
    {
        factory.ResetDatabase();
        var data = await SeedHospitalAsync();
        const string registrarSubject = "ipd-rejection-frontdesk";
        const string doctorSubject = "ipd-rejection-verified-doctor";
        const string coordinatorSubject = "ipd-rejection-admission-coordinator";

        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
            subject: registrarSubject);
        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, data.HospitalId, data.DepartmentId)],
            subject: doctorSubject);
        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.FacilityManager,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
            subject: coordinatorSubject);

        await SeedScopedPermissionsAsync(
            data.TenantId, data.HospitalId, "ipd-rejection-requester",
            [InpatientPermissions.AdmissionRequest], doctorSubject);
        await SeedScopedPermissionsAsync(
            data.TenantId, data.HospitalId, "ipd-rejection-coordinator",
            [InpatientPermissions.AdmissionApprove], coordinatorSubject);
        await VerifiedClinicianTestData.SeedAsync(
            factory, data.TenantId, data.HospitalId, data.DepartmentId, doctorSubject,
            ClinicianCapabilityCodes.OpdEncounterSign,
            ClinicianCapabilityCodes.IpdAdmissionRequest);

        using var registrar = CreateClient(data.TenantId, registrarSubject);
        using var doctor = CreateClient(data.TenantId, doctorSubject);
        using var coordinator = CreateClient(data.TenantId, coordinatorSubject);
        var encounter = await CreateSignedEncounterAsync(
            data.HospitalId, data.DepartmentId, data.PatientId, registrar, doctor);

        var submit = await doctor.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests",
            new InpatientAdmissionRequestInput(encounter.Id, "Synthetic recommendation requiring coordinator review."));
        Assert.Equal(HttpStatusCode.Created, submit.StatusCode);
        var request = await submit.Content.ReadFromJsonAsync<InpatientAdmissionRequestDto>();
        Assert.NotNull(request);
        Assert.Equal(InpatientAdmissionRequestStatuses.Pending, request!.Status);
        Assert.Null(request.AdmissionId);

        const string rejectionReason = "Admission criteria were not met in this synthetic scenario.";
        var rejection = await coordinator.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}/reject",
            new InpatientAdmissionRequestDecisionInput(rejectionReason));
        Assert.Equal(HttpStatusCode.OK, rejection.StatusCode);
        var rejected = await rejection.Content.ReadFromJsonAsync<InpatientAdmissionRequestDto>();
        Assert.NotNull(rejected);
        Assert.Equal(request.Id, rejected!.Id);
        Assert.Equal(InpatientAdmissionRequestStatuses.Rejected, rejected.Status);
        Assert.Equal(coordinatorSubject, rejected.RejectedBySubject);
        Assert.Equal(rejectionReason, rejected.RejectionReason);
        Assert.NotNull(rejected.RejectedAtUtc);
        Assert.Null(rejected.AdmissionId);

        // Rejected requests are terminal; a second decision cannot create or revive an admission.
        var repeatedRejection = await coordinator.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}/reject",
            new InpatientAdmissionRequestDecisionInput("Repeated rejection must conflict."));
        Assert.Equal(HttpStatusCode.Conflict, repeatedRejection.StatusCode);

        using var verifyScope = factory.Services.CreateScope();
        verifyScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(data.TenantId);
        var db = verifyScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        Assert.Empty(await db.InpatientAdmissions.AsNoTracking().ToListAsync());
        var rejectedAudit = await db.InpatientAdmissionRequestAudits.AsNoTracking()
            .SingleAsync(value =>
                value.AdmissionRequestId == request.Id &&
                value.EventType == InpatientAdmissionRequestAuditEvents.Rejected);
        Assert.Equal(coordinatorSubject, rejectedAudit.ActorSubject);
        Assert.Equal(rejectionReason, rejectedAudit.Reason);
        Assert.Null(rejectedAudit.AdmissionId);
        Assert.False(string.IsNullOrWhiteSpace(rejectedAudit.CorrelationId));
    }

    [Fact]
    public async Task RequesterCannotApproveOwnRequestButCanCancelWhilePending()
    {
        factory.ResetDatabase();
        var data = await SeedHospitalAsync();
        const string registrarSubject = "ipd-self-approval-frontdesk";
        const string doctorSubject = "ipd-self-approval-doctor";

        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
            subject: registrarSubject);
        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.ClinicalUser,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Department, data.HospitalId, data.DepartmentId)],
            subject: doctorSubject);
        // Give the doctor both API permissions on purpose. The service must
        // still enforce the separation-of-duties rule against self-approval.
        await SeedScopedPermissionsAsync(
            data.TenantId, data.HospitalId, "ipd-self-approval-doctor",
            [InpatientPermissions.AdmissionRequest, InpatientPermissions.AdmissionApprove],
            doctorSubject);
        await VerifiedClinicianTestData.SeedAsync(
            factory, data.TenantId, data.HospitalId, data.DepartmentId, doctorSubject,
            ClinicianCapabilityCodes.OpdEncounterSign,
            ClinicianCapabilityCodes.IpdAdmissionRequest);

        using var registrar = CreateClient(data.TenantId, registrarSubject);
        using var doctor = CreateClient(data.TenantId, doctorSubject);
        var encounter = await CreateSignedEncounterAsync(
            data.HospitalId, data.DepartmentId, data.PatientId, registrar, doctor);
        var submit = await doctor.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests",
            new InpatientAdmissionRequestInput(encounter.Id, "Synthetic request for self-approval denial."));
        Assert.Equal(HttpStatusCode.Created, submit.StatusCode);
        var request = await submit.Content.ReadFromJsonAsync<InpatientAdmissionRequestDto>();
        Assert.NotNull(request);

        var selfApproval = await doctor.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request!.Id:D}/approve",
            new InpatientAdmissionRequestDecisionInput("Must not approve own request."));
        Assert.Equal(HttpStatusCode.Forbidden, selfApproval.StatusCode);

        var cancel = await doctor.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{request.Id:D}/cancel",
            new InpatientAdmissionRequestDecisionInput("Patient opted to continue outpatient care."));
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelled = await cancel.Content.ReadFromJsonAsync<InpatientAdmissionRequestDto>();
        Assert.NotNull(cancelled);
        Assert.Equal(InpatientAdmissionRequestStatuses.Cancelled, cancelled!.Status);
        Assert.Equal(doctorSubject, cancelled.CancelledBySubject);
        Assert.Equal("Patient opted to continue outpatient care.", cancelled.CancellationReason);
        Assert.Null(cancelled.AdmissionId);

        using var verifyScope = factory.Services.CreateScope();
        verifyScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(data.TenantId);
        var db = verifyScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        Assert.Empty(await db.InpatientAdmissions.AsNoTracking().ToListAsync());
        Assert.Equal(1, await db.InpatientAdmissionRequestAudits.AsNoTracking()
            .CountAsync(value =>
                value.AdmissionRequestId == request.Id &&
                value.EventType == InpatientAdmissionRequestAuditEvents.Cancelled));
    }

    [Fact]
    public async Task MissingClinicalCapabilityAndMismatchedEncounterSignerAreDenied()
    {
        factory.ResetDatabase();
        var data = await SeedHospitalAsync();
        const string registrarSubject = "ipd-capability-frontdesk";
        const string verifiedNoIpdSubject = "ipd-no-admission-capability";
        const string differentDoctorSubject = "ipd-different-signer";

        await factory.SeedTenantMembershipAsync(
            data.TenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
            subject: registrarSubject);
        foreach (var subject in new[] { verifiedNoIpdSubject, differentDoctorSubject })
        {
            await factory.SeedTenantMembershipAsync(
                data.TenantId, TenantRoles.ClinicalUser,
                scopes: [new OrganizationScope(OrganizationScopeTypes.Department, data.HospitalId, data.DepartmentId)],
                subject: subject);
            await SeedScopedPermissionsAsync(
                data.TenantId, data.HospitalId, $"ipd-request-{subject}",
                [InpatientPermissions.AdmissionRequest], subject);
        }

        await VerifiedClinicianTestData.SeedAsync(
            factory, data.TenantId, data.HospitalId, data.DepartmentId, verifiedNoIpdSubject,
            ClinicianCapabilityCodes.OpdEncounterSign);
        await VerifiedClinicianTestData.SeedAsync(
            factory, data.TenantId, data.HospitalId, data.DepartmentId, differentDoctorSubject,
            ClinicianCapabilityCodes.OpdEncounterSign,
            ClinicianCapabilityCodes.IpdAdmissionRequest);

        using var registrar = CreateClient(data.TenantId, registrarSubject);
        using var doctorWithoutPrivilege = CreateClient(data.TenantId, verifiedNoIpdSubject);
        using var differentDoctor = CreateClient(data.TenantId, differentDoctorSubject);

        var firstEncounter = await CreateSignedEncounterAsync(
            data.HospitalId, data.DepartmentId, data.PatientId, registrar, doctorWithoutPrivilege);
        var noPrivilegeResponse = await doctorWithoutPrivilege.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests",
            new InpatientAdmissionRequestInput(firstEncounter.Id, "No IPD request capability."));
        Assert.Equal(HttpStatusCode.Forbidden, noPrivilegeResponse.StatusCode);

        // The second verified clinician has the IPD capability but did not sign
        // this encounter. Generic permission + a different doctor's valid
        // privilege cannot be substituted for the signed encounter's actor.
        var signerEncounter = await CreateSignedEncounterAsync(
            data.HospitalId, data.DepartmentId, data.PatientId, registrar, differentDoctor);
        var mismatchedActor = await doctorWithoutPrivilege.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests",
            new InpatientAdmissionRequestInput(signerEncounter.Id, "Wrong OIDC signer."));
        Assert.Equal(HttpStatusCode.Forbidden, mismatchedActor.StatusCode);
    }

    [Theory]
    [InlineData(TenantRoles.HospitalAdmin)]
    [InlineData(TenantRoles.FacilityManager)]
    [InlineData(TenantRoles.FacilityViewer)]
    [InlineData(TenantRoles.PatientRegistrar)]
    [InlineData(TenantRoles.ClinicalUser)]
    public async Task ExistingSystemRolesReceiveNeitherAdmissionRequestNorApprovalPermission(string role)
    {
        factory.ResetDatabase();
        var data = await SeedHospitalAsync();
        var subject = $"ipd-no-default-grants-{role}";
        await factory.SeedTenantMembershipAsync(
            data.TenantId, role,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
            subject: subject);
        using var client = CreateClient(data.TenantId, subject);

        var request = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests",
            new InpatientAdmissionRequestInput(Guid.NewGuid(), "No default grant."));
        var approve = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{data.HospitalId:D}/ipd/admission-requests/{Guid.NewGuid():D}/approve",
            new InpatientAdmissionRequestDecisionInput("No default approval grant."));

        Assert.Equal(HttpStatusCode.Forbidden, request.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);
    }

    private async Task<(Guid TenantId, Guid HospitalId, Guid DepartmentId, Guid PatientId)> SeedHospitalAsync()
    {
        var tenantId = Guid.NewGuid();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "IPD request test tenant",
            Slug = $"ipd-request-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        await db.SaveChangesAsync();

        var hospital = new Hospital
        {
            Name = "IPD Request Test Hospital",
            Code = $"IPDR-{Guid.NewGuid():N}"[..12]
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
            GivenName = "Synthetic",
            FamilyName = "Admission Request"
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

        return (tenantId, hospital.Id, department.Id, patient.Id);
    }

    private async Task SeedScopedPermissionsAsync(
        Guid tenantId,
        Guid hospitalId,
        string roleCode,
        IReadOnlyList<string> permissionCodes,
        params string[] subjects)
    {
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var role = new TenantRole
        {
            TenantId = tenantId,
            Code = roleCode,
            Name = roleCode,
            Description = "Synthetic, hospital-scoped IPD authorization test role.",
            IsSystem = false,
            IsActive = true
        };
        db.TenantRoles.Add(role);
        foreach (var code in permissionCodes)
        {
            db.TenantRolePermissions.Add(new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = role.Id,
                PermissionCode = code
            });
        }

        foreach (var subject in subjects)
        {
            var membership = await db.TenantMemberships.SingleAsync(value =>
                value.TenantId == tenantId &&
                value.Issuer == TestJwtTokenFactory.Issuer &&
                value.Subject == subject);
            var assignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = role.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Synthetic IPD admission request integration-test grant"
            };
            assignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = assignment.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalId
            });
            db.MembershipRoleAssignments.Add(assignment);
        }

        await db.SaveChangesAsync();
    }

    private async Task<OpdEncounterDto> CreateSignedEncounterAsync(
        Guid hospitalId,
        Guid departmentId,
        Guid patientId,
        HttpClient registrar,
        HttpClient clinician)
    {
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
            new OpdEncounterNoteInput(
                "Synthetic admission test complaint",
                "Synthetic integration-test history",
                "Synthetic integration-test examination",
                "Synthetic assessment for authorization testing",
                "Synthetic plan for authorization testing"));
        Assert.Equal(HttpStatusCode.OK, note.StatusCode);

        var sign = await clinician.PostAsync(
            $"/api/v1/hospitals/{hospitalId:D}/opd/encounters/{encounter.Id:D}/sign", null);
        Assert.Equal(HttpStatusCode.OK, sign.StatusCode);
        return (await sign.Content.ReadFromJsonAsync<OpdEncounterDto>())!;
    }

    private HttpClient CreateClient(Guid tenantId, string subject)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtTokenFactory.CreateToken(subject: subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
