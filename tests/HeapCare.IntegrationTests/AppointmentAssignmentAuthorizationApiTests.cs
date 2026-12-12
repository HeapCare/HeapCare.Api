using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Appointments;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class AppointmentAssignmentAuthorizationApiTests
{
    private readonly FacilityApiFactory _factory;

    public AppointmentAssignmentAuthorizationApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task AppointmentAndQueueOperations_CannotBorrowHospitalScopeFromAnotherAssignment()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalA, departmentA, providerA, patientA,
             hospitalB, departmentB, providerB, patientB) =
            await SeedTwoHospitalSchedulingDataAsync(tenantId);

        const string seedSubject = "appointment-assignment-seed";
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: seedSubject);
        using var seedClient = CreateClient(tenantId, seedSubject);

        var date = GetFutureAppointmentDate();
        var sessionA = await CreateSessionAsync(seedClient, hospitalA, departmentA, providerA, date);
        var sessionB = await CreateSessionAsync(seedClient, hospitalB, departmentB, providerB, date);

        var slotsA = await GetSlotsAsync(seedClient, hospitalA, sessionA.Id);
        var slotsB = await GetSlotsAsync(seedClient, hospitalB, sessionB.Id);
        Assert.Equal(2, slotsA.Count);
        Assert.Equal(2, slotsB.Count);

        var appointmentA = await BookAsync(seedClient, hospitalA, sessionA.Id, patientA, slotsA[0].StartsAtUtc);
        var appointmentB = await BookAsync(seedClient, hospitalB, sessionB.Id, patientB, slotsB[0].StartsAtUtc);
        var queueA = await CreateWalkInAsync(seedClient, hospitalA, departmentA, patientA);
        var queueB = await CreateWalkInAsync(seedClient, hospitalB, departmentB, patientB);

        await SeedSplitAssignmentsAsync(tenantId, hospitalA, hospitalB);
        using var client = CreateClient(tenantId);

        // Positive Hospital A controls: the HospitalAdmin assignment owns both
        // the required permission and the Hospital A scope.
        var visibleAvailability = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/availability-sessions?date={date:yyyy-MM-dd}&departmentId={departmentA:D}");
        Assert.Equal(HttpStatusCode.OK, visibleAvailability.StatusCode);

        var visibleSlots = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/availability-sessions/{sessionA.Id:D}/slots");
        Assert.Equal(HttpStatusCode.OK, visibleSlots.StatusCode);

        var visibleAppointments = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/appointments?departmentId={departmentA:D}&date={date:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, visibleAppointments.StatusCode);

        var visibleAppointment = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/appointments/{appointmentA.Id:D}");
        Assert.Equal(HttpStatusCode.OK, visibleAppointment.StatusCode);

        var visibleQueue = await client.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/queue?departmentId={departmentA:D}&date={queueA.QueueDateLocal:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, visibleQueue.StatusCode);

        var publishAtA = await CreateSessionAsync(
            client, hospitalA, departmentA, providerA, date.AddDays(1));
        Assert.Equal(hospitalA, publishAtA.HospitalId);

        var bookAtA = await BookAsync(client, hospitalA, sessionA.Id, patientA, slotsA[1].StartsAtUtc);
        Assert.Equal(hospitalA, bookAtA.HospitalId);

        var cancelAtA = await client.PostAsync(
            $"/api/v1/hospitals/{hospitalA:D}/appointments/{appointmentA.Id:D}/cancel", content: null);
        Assert.Equal(HttpStatusCode.OK, cancelAtA.StatusCode);

        var walkInAtA = await CreateWalkInAsync(client, hospitalA, departmentA, patientA);
        Assert.Equal(hospitalA, walkInAtA.HospitalId);

        var transitionAtA = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/queue/{queueA.Id:D}/call",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, transitionAtA.StatusCode);

        // The legacy membership is HospitalAdmin with both Hospital scopes, so
        // route-level legacy permission claims pass. The assignment-aware service
        // boundary must still deny every operation at Hospital B: the only B
        // assignment is FacilityViewer and grants none of these permissions.
        var deniedOperations = new[]
        {
            await client.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/availability-sessions",
                new AvailabilitySessionCreateInput(
                    departmentB, providerB, date.AddDays(1),
                    new TimeOnly(9, 0), new TimeOnly(10, 0), 30, "Asia/Kolkata")),
            await client.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/availability-sessions?date={date:yyyy-MM-dd}&departmentId={departmentB:D}"),
            await client.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/availability-sessions/{sessionB.Id:D}/slots"),
            await client.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/appointments",
                new AppointmentBookInput(sessionB.Id, patientB, slotsB[1].StartsAtUtc, "Forbidden booking")),
            await client.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/appointments?departmentId={departmentB:D}&date={date:yyyy-MM-dd}"),
            await client.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/appointments/{appointmentB.Id:D}"),
            await client.PostAsync(
                $"/api/v1/hospitals/{hospitalB:D}/appointments/{appointmentB.Id:D}/cancel", content: null),
            await client.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/appointments/{appointmentB.Id:D}/reschedule",
                new AppointmentBookInput(sessionB.Id, patientB, slotsB[1].StartsAtUtc, "Forbidden reschedule")),
            await client.PostAsync(
                $"/api/v1/hospitals/{hospitalB:D}/appointments/{appointmentB.Id:D}/check-in", content: null),
            await client.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/queue/walk-ins",
                new WalkInCreateInput(departmentB, patientB, "Asia/Kolkata")),
            await client.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/queue?departmentId={departmentB:D}&date={queueB.QueueDateLocal:yyyy-MM-dd}"),
            await client.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/queue/{queueB.Id:D}/call",
                new QueueActionInput(null))
        };

        Assert.All(deniedOperations, response =>
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
    }

    private async Task<(
        Guid HospitalA, Guid DepartmentA, Guid ProviderA, Guid PatientA,
        Guid HospitalB, Guid DepartmentB, Guid ProviderB, Guid PatientB)>
        SeedTwoHospitalSchedulingDataAsync(Guid tenantId)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Appointment assignment test tenant",
                Slug = $"appointment-assignment-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            await db.SaveChangesAsync();
        }

        await _factory.SeedSystemRolesAsync(tenantId);

        using var facilityScope = _factory.Services.CreateScope();
        facilityScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var facilityDb = facilityScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var hospitalA = new Hospital
        {
            Name = "Appointment Assignment Hospital A",
            Code = $"A-{Guid.NewGuid():N}"[..10]
        };
        var hospitalB = new Hospital
        {
            Name = "Appointment Assignment Hospital B",
            Code = $"B-{Guid.NewGuid():N}"[..10]
        };
        facilityDb.Hospitals.AddRange(hospitalA, hospitalB);
        await facilityDb.SaveChangesAsync();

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
        facilityDb.Departments.AddRange(departmentA, departmentB);
        await facilityDb.SaveChangesAsync();

        var providerA = new StaffProfile
        {
            StaffCode = "PROVIDER-A",
            GivenName = "Asha",
            FamilyName = "Patil",
            ProviderDesignation = "Consultant"
        };
        var providerB = new StaffProfile
        {
            StaffCode = "PROVIDER-B",
            GivenName = "Ravi",
            FamilyName = "Deshmukh",
            ProviderDesignation = "Consultant"
        };
        facilityDb.StaffProfiles.AddRange(providerA, providerB);
        facilityDb.StaffAssignments.AddRange(
            new StaffAssignment
            {
                StaffProfileId = providerA.Id,
                HospitalId = hospitalA.Id,
                DepartmentId = departmentA.Id,
                EffectiveFrom = new DateOnly(2026, 1, 1)
            },
            new StaffAssignment
            {
                StaffProfileId = providerB.Id,
                HospitalId = hospitalB.Id,
                DepartmentId = departmentB.Id,
                EffectiveFrom = new DateOnly(2026, 1, 1)
            });

        var patientA = new Patient { GivenName = "Mira", FamilyName = "Joshi" };
        var patientB = new Patient { GivenName = "Neel", FamilyName = "Kadam" };
        facilityDb.Patients.AddRange(patientA, patientB);
        facilityDb.HospitalPatientRegistrations.AddRange(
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
        await facilityDb.SaveChangesAsync();

        return (
            hospitalA.Id, departmentA.Id, providerA.Id, patientA.Id,
            hospitalB.Id, departmentB.Id, providerB.Id, patientB.Id);
    }

    private async Task SeedSplitAssignmentsAsync(Guid tenantId, Guid hospitalA, Guid hospitalB)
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
            Role = TenantRoles.HospitalAdmin,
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

        var hospitalAdmin = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = roleIds[TenantRoles.HospitalAdmin],
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Hospital A appointment authorization regression"
        };
        hospitalAdmin.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = hospitalAdmin.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalA
        });

        var facilityViewer = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = roleIds[TenantRoles.FacilityViewer],
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Hospital B appointment authorization regression"
        };
        facilityViewer.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = facilityViewer.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalB
        });

        db.TenantMemberships.Add(membership);
        db.MembershipRoleAssignments.AddRange(hospitalAdmin, facilityViewer);
        await db.SaveChangesAsync();
    }

    private static DateOnly GetFutureAppointmentDate()
    {
        // Appointment booking rejects slots at or before now. Keep this fixture
        // independent of the calendar date and the time at which CI executes.
        var appointmentZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        var futureLocalDateTime = TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow.AddDays(30),
            appointmentZone);

        return DateOnly.FromDateTime(futureLocalDateTime.DateTime);
    }

    private static async Task<AvailabilitySessionDto> CreateSessionAsync(
        HttpClient client,
        Guid hospitalId,
        Guid departmentId,
        Guid providerId,
        DateOnly date)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/availability-sessions",
            new AvailabilitySessionCreateInput(
                departmentId, providerId, date,
                new TimeOnly(9, 0), new TimeOnly(10, 0), 30, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<AvailabilitySessionDto>();
        Assert.NotNull(session);
        return session!;
    }

    private static async Task<List<AppointmentSlotDto>> GetSlotsAsync(
        HttpClient client,
        Guid hospitalId,
        Guid sessionId)
    {
        var slots = await client.GetFromJsonAsync<List<AppointmentSlotDto>>(
            $"/api/v1/hospitals/{hospitalId:D}/availability-sessions/{sessionId:D}/slots");
        Assert.NotNull(slots);
        return slots!;
    }

    private static async Task<AppointmentDto> BookAsync(
        HttpClient client,
        Guid hospitalId,
        Guid sessionId,
        Guid patientId,
        DateTimeOffset start)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/appointments",
            new AppointmentBookInput(sessionId, patientId, start, "Assignment test"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var appointment = await response.Content.ReadFromJsonAsync<AppointmentDto>();
        Assert.NotNull(appointment);
        return appointment!;
    }

    private static async Task<QueueEntryDto> CreateWalkInAsync(
        HttpClient client,
        Guid hospitalId,
        Guid departmentId,
        Guid patientId)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/queue/walk-ins",
            new WalkInCreateInput(departmentId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var queueEntry = await response.Content.ReadFromJsonAsync<QueueEntryDto>();
        Assert.NotNull(queueEntry);
        return queueEntry!;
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
