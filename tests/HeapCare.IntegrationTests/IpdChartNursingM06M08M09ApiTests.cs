using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Clinical;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Nursing;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class IpdChartNursingM06M08M09ApiTests
{
    private readonly FacilityApiFactory _factory;

    public IpdChartNursingM06M08M09ApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task M06BedLifecycleDischargeCleaningAndBlockedOverrideWorkEndToEnd()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalAId, deptId, wardId, roomId, bedId, patientId) = await SeedIpdFacilityAsync(tenantId);
        var (hospitalBId, _, _, _, _, _) = await SeedIpdFacilityAsync(tenantId, createTenant: false);

        const string ipdOpsSub = "m06-ipd-operator";
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: ipdOpsSub);

        await SeedRolePermissionsAsync(tenantId, hospitalAId, "m06-full-role", "IPD Bed Lifecycle Operator",
            [
                InpatientPermissions.BedBoardRead,
                InpatientPermissions.BedReserve,
                InpatientPermissions.BedHousekeeping,
                InpatientPermissions.BedBlockManage,
                InpatientPermissions.BedBlockedOverride
            ],
            ipdOpsSub, isSystem: false);

        using var client = CreateClient(tenantId, ipdOpsSub);

        // 1. Reserve -> Release -> Block -> Unblock -> OutOfService -> ReturnToService
        var resResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inpatient/beds/{bedId:D}/reserve",
            new InpatientBedReservationInput(patientId, null, 30, "Scheduled surgery hold"));
        Assert.Equal(HttpStatusCode.OK, resResp.StatusCode);
        var reserved = (await resResp.Content.ReadFromJsonAsync<InpatientBedLifecycleStatusDto>())!;
        Assert.Equal(BedOperationalStatuses.Reserved, reserved.OperationalStatus);

        var relResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inpatient/beds/{bedId:D}/release-reservation",
            new InpatientBedReasonInput("Patient rescheduled"));
        Assert.Equal(HttpStatusCode.OK, relResp.StatusCode);

        var blkResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inpatient/beds/{bedId:D}/block",
            new InpatientBedReasonInput("Isolation sanitization"));
        Assert.Equal(HttpStatusCode.OK, blkResp.StatusCode);

        // Admit patient via IInpatientService (InpatientPermissions remain baseline-locked per #200);
        // blocked bed without OverrideBlocked is rejected, with OverrideBlocked succeeds
        InpatientAdmissionDto admission;
        using (var ipdScope = _factory.Services.CreateScope())
        {
            ipdScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var ipdMembershipId = Guid.NewGuid();
            var ipdActor = new InpatientActor(TestJwtTokenFactory.Issuer, ipdOpsSub);
            var hospitalScopes = new[] { new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId) };
            ipdScope.ServiceProvider.GetRequiredService<IOrganizationScopeContext>()
                .SetMembership(ipdMembershipId, TenantRoles.HospitalAdmin, hospitalScopes);
            ipdScope.ServiceProvider.GetRequiredService<ITenantRoleAssignmentContext>()
                .SetAssignments(tenantId, ipdMembershipId,
                [
                    new TenantRoleAssignmentAuthorization(
                        tenantId, ipdMembershipId, Guid.NewGuid(), Guid.NewGuid(),
                        "m06-ipd-gated-fixture", "Active", DateTimeOffset.UtcNow.AddMinutes(-1), null,
                        hospitalScopes,
                        [
                            InpatientPermissions.Read, InpatientPermissions.Admit, InpatientPermissions.BedAssign,
                            InpatientPermissions.BedTransfer, InpatientPermissions.CancelAdmission, InpatientPermissions.Discharge,
                            InpatientPermissions.BedBlockedOverride
                        ])
                ]);
            var ipdSvc = ipdScope.ServiceProvider.GetRequiredService<IInpatientService>();
            var admRes = await ipdSvc.CreateAdmissionAsync(hospitalAId, new InpatientAdmissionInput(patientId), ipdActor, CancellationToken.None);
            Assert.True(admRes.IsSuccess, admRes.Error);
            admission = admRes.Value!;

            var assignBlocked = await ipdSvc.AssignBedAsync(
                hospitalAId, admission.Id, new InpatientBedLocation(deptId, wardId, roomId, bedId), ipdActor, CancellationToken.None);
            Assert.False(assignBlocked.IsSuccess);
            Assert.Equal(409, assignBlocked.StatusCode);

            var assignOverride = await ipdSvc.AssignBedAsync(
                hospitalAId, admission.Id,
                new InpatientBedLocation(deptId, wardId, roomId, bedId) { OverrideBlocked = true, OverrideReason = "Emergency trauma surge override" },
                ipdActor, CancellationToken.None);
            Assert.True(assignOverride.IsSuccess, assignOverride.Error);

            var disRes = await ipdSvc.DischargeAdmissionAsync(
                hospitalAId, admission.Id,
                new InpatientAdmissionDischargeInput(InpatientDischargeDispositions.Home, "Clinically stable for home discharge."),
                ipdActor, CancellationToken.None);
            Assert.True(disRes.IsSuccess, disRes.Error);
            Assert.Equal(InpatientAdmissionStatuses.Discharged, disRes.Value!.Status);
        }

        var occ = await client.GetFromJsonAsync<WardOccupancySummaryResponse>(
            $"/api/v1/hospitals/{hospitalAId:D}/inpatient/beds/occupancy");
        Assert.Equal(1, Assert.Single(occ!.Wards).CleaningCount);

        var cleanResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inpatient/beds/{bedId:D}/complete-cleaning",
            new InpatientBedReasonInput("Terminal cleaning complete"));
        Assert.Equal(HttpStatusCode.OK, cleanResp.StatusCode);
        var cleaned = (await cleanResp.Content.ReadFromJsonAsync<InpatientBedLifecycleStatusDto>())!;
        Assert.Equal(BedOperationalStatuses.Available, cleaned.OperationalStatus);

        // Cross-hospital isolation
        var crossHosp = await client.GetAsync($"/api/v1/hospitals/{hospitalBId:D}/inpatient/beds/occupancy");
        Assert.Equal(HttpStatusCode.NotFound, crossHosp.StatusCode);
    }

    [Fact]
    public async Task M08LongitudinalChartAndM09NursingAndMarEnforceClinicalAndIdentitySafeguards()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalId, deptId, wardId, roomId, bedId, patientId) = await SeedIpdFacilityAsync(tenantId);

        const string nurseClinSub = "m08-m09-operator";
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)],
            subject: nurseClinSub);

        await SeedRolePermissionsAsync(tenantId, hospitalId, "m08-ipd-gated-role", "IPD Gated Fixture",
            [
                InpatientPermissions.Read,
                InpatientPermissions.Admit,
                InpatientPermissions.BedAssign
            ],
            nurseClinSub, isSystem: true);

        await SeedRolePermissionsAsync(tenantId, hospitalId, "m08-m09-role", "Chart & Nursing Operator",
            [
                ClinicalChartPermissions.Read,
                ClinicalChartPermissions.Manage,
                NursingPermissions.CareRead,
                NursingPermissions.CareManage,
                NursingPermissions.MarManage
            ],
            nurseClinSub, isSystem: false);

        using var client = CreateClient(tenantId, nurseClinSub);

        // M08 Allergies, Problems (ADR-022), Medication History & Longitudinal Chart
        var allergyResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/allergies",
            new PatientAllergyCreateInput("Penicillin", PatientAllergyCategories.Medication, "Urticaria", PatientAllergySeverities.Severe, PatientAllergyCriticalities.High, VerifyNow: true));
        Assert.Equal(HttpStatusCode.Created, allergyResp.StatusCode);

        var probResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/problems",
            new PatientProblemCreateInput("Community acquired pneumonia narrative", PatientProblemVerificationStatuses.Confirmed, TerminologyGovernanceStatuses.PendingTerminologyApproval, null));
        Assert.Equal(HttpStatusCode.Created, probResp.StatusCode);

        var medResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/medications",
            new PatientMedicationHistoryCreateInput(MedicationHistorySourceKinds.HomeMedication, "Metformin 500mg", "500mg", "Oral", "BID", "With meals", MedicationReconciliationStatuses.Verified, "Verified with patient family"));
        Assert.Equal(HttpStatusCode.Created, medResp.StatusCode);

        // Seed admitted patient for M09 Nursing & MAR
        Guid admissionId;
        using (var admScope = _factory.Services.CreateScope())
        {
            admScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var admDb = admScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var admEntity = new InpatientAdmission
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                PatientId = patientId,
                Status = InpatientAdmissionStatuses.Active,
                AdmittedAtUtc = DateTimeOffset.UtcNow,
                BedPlacements =
                [
                    new InpatientBedPlacement
                    {
                        TenantId = tenantId,
                        HospitalId = hospitalId,
                        DepartmentId = deptId,
                        WardId = wardId,
                        RoomId = roomId,
                        BedId = bedId,
                        StartedAtUtc = DateTimeOffset.UtcNow
                    }
                ]
            };
            admDb.InpatientAdmissions.Add(admEntity);
            await admDb.SaveChangesAsync();
            admissionId = admEntity.Id;
        }

        var assessResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/assessments",
            new NursingAssessmentCreateInput(NursingAssessmentTypes.Initial, NursingShiftNames.Morning, 2, NursingFallRiskLevels.Low, 3, NursingAcuityLevels.Moderate, NursingConsciousnessLevels.Alert, "Alert and oriented", false, null));
        Assert.Equal(HttpStatusCode.Created, assessResp.StatusCode);

        var planResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/care-plans",
            new NursingCarePlanCreateInput("Respiratory monitoring", "Maintain SpO2 >= 94%", "q4h vitals and incentive spirometry"));
        Assert.Equal(HttpStatusCode.Created, planResp.StatusCode);
        var plan = (await planResp.Content.ReadFromJsonAsync<NursingCarePlanDto>())!;

        var taskResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/tasks",
            new NursingTaskCreateInput(plan.Id, "Check SpO2", NursingTaskCategories.Vitals, NursingTaskPriorities.Urgent, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(2), null));
        Assert.Equal(HttpStatusCode.Created, taskResp.StatusCode);
        var task = (await taskResp.Content.ReadFromJsonAsync<NursingTaskDto>())!;

        var escResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/tasks/{task.Id:D}/transition",
            new NursingTaskTransitionInput(NursingTaskStatuses.Escalated, "SpO2 dipped to 90%"));
        Assert.Equal(HttpStatusCode.OK, escResp.StatusCode);

        var flowResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/flowsheets",
            new NursingFlowsheetCreateInput(DateTimeOffset.UtcNow, 37.8m, 120, 78, 92, 20, 94, 3, 500, 350, "Stable after oxygen", false, null));
        Assert.Equal(HttpStatusCode.Created, flowResp.StatusCode);

        var handResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/handovers",
            new NursingShiftHandoverCreateInput(NursingShiftNames.Morning, NursingShiftNames.Afternoon, "CAP patient", "Penicillin allergy", "SpO2 94%", "Monitor q2h"));
        Assert.Equal(HttpStatusCode.Created, handResp.StatusCode);
        var handover = (await handResp.Content.ReadFromJsonAsync<NursingShiftHandoverDto>())!;

        var ackResp = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/handovers/{handover.Id:D}/acknowledge",
            new NursingShiftHandoverAckInput("Received and verified"));
        Assert.Equal(HttpStatusCode.OK, ackResp.StatusCode);

        // MAR requires IdentityConfirmed == true
        var marNoId = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/mar",
            new NursingMarCreateInput(null, null, "ORD-MAR-1", "Azithromycin", "500mg", "IV", "08:00", DateTimeOffset.UtcNow, NursingMarStatuses.Given, false, false, IdentityConfirmed: false, null, null, null));
        Assert.Equal(HttpStatusCode.BadRequest, marNoId.StatusCode);

        var marOk = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/mar",
            new NursingMarCreateInput(null, null, "ORD-MAR-1", "Azithromycin", "500mg", "IV", "08:00", DateTimeOffset.UtcNow, NursingMarStatuses.Given, false, false, IdentityConfirmed: true, null, null, "Tolerated well"));
        Assert.Equal(HttpStatusCode.Created, marOk.StatusCode);

        // Duplicate scheduled MAR slot blocked
        var marDup = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/mar",
            new NursingMarCreateInput(null, null, "ORD-MAR-1", "Azithromycin", "500mg", "IV", "08:00", DateTimeOffset.UtcNow, NursingMarStatuses.Given, false, false, IdentityConfirmed: true, null, null, null));
        Assert.Equal(HttpStatusCode.Conflict, marDup.StatusCode);

        // Longitudinal Chart returns allergies, problems, med history, admissions, vitals & ADR-022 notice
        var chart = await client.GetFromJsonAsync<PatientLongitudinalChartDto>(
            $"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart");
        Assert.NotNull(chart);
        Assert.Contains("ADR-022", chart!.Adr022TerminologyGateNotice);
        Assert.Single(chart.Allergies);
        Assert.Single(chart.Problems);
        Assert.Single(chart.MedicationHistory);
        Assert.Single(chart.Admissions);
        Assert.Single(chart.Vitals);
    }

    private async Task<(Guid HospitalId, Guid DeptId, Guid WardId, Guid RoomId, Guid BedId, Guid PatientId)> SeedIpdFacilityAsync(
        Guid tenantId, bool createTenant = true)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        if (createTenant)
        {
            db.Tenants.Add(new Tenant { Id = tenantId, Name = "M06 Tenant", Slug = $"m06-{tenantId:N}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
        }
        var hospital = new Hospital { Name = $"IPD Test Hospital {Guid.NewGuid():N}"[..32], Code = $"IPD-{Guid.NewGuid():N}"[..16] };
        db.Hospitals.Add(hospital);
        await db.SaveChangesAsync();
        var dept = new Department { HospitalId = hospital.Id, Name = "General Ward Dept", Code = "GWD" };
        db.Departments.Add(dept);
        await db.SaveChangesAsync();
        var ward = new Ward { DepartmentId = dept.Id, Name = "Ward 1" };
        db.Wards.Add(ward);
        await db.SaveChangesAsync();
        var room = new Room { WardId = ward.Id, Name = "Room 101" };
        db.Rooms.Add(room);
        await db.SaveChangesAsync();
        var bed = new Bed { RoomId = room.Id, Number = "B-01", IsActive = true };
        db.Beds.Add(bed);
        var patient = new Patient { GivenName = "Synthetic", FamilyName = "Inpatient" };
        db.Patients.Add(patient);
        db.HospitalPatientRegistrations.Add(new HospitalPatientRegistration { PatientId = patient.Id, HospitalId = hospital.Id, RegisteredAtUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return (hospital.Id, dept.Id, ward.Id, room.Id, bed.Id, patient.Id);
    }

    private async Task SeedRolePermissionsAsync(
        Guid tenantId, Guid hospitalId, string roleCode, string roleName,
        IReadOnlyList<string> permissionCodes, string subject, bool isSystem = false)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = new TenantRole { TenantId = tenantId, Code = roleCode, Name = roleName, Description = "M06/M08/M09 role", IsSystem = isSystem, IsActive = true };
        db.TenantRoles.Add(role);
        foreach (var code in permissionCodes)
            db.TenantRolePermissions.Add(new TenantRolePermission { TenantId = tenantId, RoleId = role.Id, PermissionCode = code });
        var assignment = new MembershipRoleAssignment { TenantId = tenantId, MembershipId = membership.Id, RoleId = role.Id, Status = MembershipRoleAssignmentStatuses.Active, EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1), Reason = "Test" };
        assignment.Scopes.Add(new MembershipRoleAssignmentScope { TenantId = tenantId, RoleAssignmentId = assignment.Id, ScopeType = OrganizationScopeTypes.Hospital, HospitalId = hospitalId });
        db.MembershipRoleAssignments.Add(assignment);
        await db.SaveChangesAsync();
    }

    private HttpClient CreateClient(Guid tenantId, string subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
