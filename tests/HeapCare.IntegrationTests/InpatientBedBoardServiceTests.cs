using System.Text.Json;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class InpatientBedBoardServiceTests(FacilityApiFactory factory)
{
    [Fact]
    public async Task ListAsync_UsesSameAssignmentForReadPermissionAndDepartmentScope_AndOmitsPatientIdentifiers()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        var data = await SeedAsync(tenantId);

        using var scope = CreateScope(
            tenantId,
            [
                Assignment(
                    tenantId,
                    data.MembershipId,
                    [new OrganizationScope(OrganizationScopeTypes.Department, data.HospitalId, data.DepartmentIds[0])],
                    [InpatientPermissions.Read]),
                Assignment(
                    tenantId,
                    data.MembershipId,
                    [new OrganizationScope(OrganizationScopeTypes.Department, data.HospitalId, data.DepartmentIds[1])],
                    [TenantPermissions.FacilityRead])
            ]);

        var service = scope.ServiceProvider.GetRequiredService<IInpatientBedBoardService>();
        var result = await service.ListAsync(
            data.HospitalId,
            new InpatientBedBoardPageRequest(1, 100),
            CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(3, result.Value!.TotalCount);
        Assert.Equal(3, result.Value.Items.Count);
        Assert.All(result.Value.Items, item => Assert.Equal(data.DepartmentIds[0], item.DepartmentId));

        var occupied = Assert.Single(result.Value.Items.Where(item => item.BedId == data.BedIds[0]));
        Assert.True(occupied.IsActive);
        Assert.True(occupied.IsOccupied);

        var unoccupied = Assert.Single(result.Value.Items.Where(item => item.BedId == data.BedIds[1]));
        Assert.True(unoccupied.IsActive);
        Assert.False(unoccupied.IsOccupied);

        var inactiveOccupied = Assert.Single(result.Value.Items.Where(item => item.BedId == data.BedIds[2]));
        Assert.False(inactiveOccupied.IsActive);
        Assert.True(inactiveOccupied.IsOccupied);

        var serialized = JsonSerializer.Serialize(result.Value);
        Assert.DoesNotContain(data.PatientIds[0].ToString("D"), serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(data.PatientIds[1].ToString("D"), serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(data.AdmissionIds[0].ToString("D"), serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(data.AdmissionIds[1].ToString("D"), serialized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ListAsync_HospitalScopedInpatientRead_SeesAllHospitalDepartments()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        var data = await SeedAsync(tenantId);
        using var scope = CreateScope(
            tenantId,
            [
                Assignment(
                    tenantId,
                    data.MembershipId,
                    [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
                    [InpatientPermissions.Read])
            ]);

        var service = scope.ServiceProvider.GetRequiredService<IInpatientBedBoardService>();
        var result = await service.ListAsync(
            data.HospitalId,
            new InpatientBedBoardPageRequest(1, 100),
            CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(4, result.Value!.TotalCount);
        Assert.Contains(result.Value.Items, item => item.DepartmentId == data.DepartmentIds[0]);
        Assert.Contains(result.Value.Items, item => item.DepartmentId == data.DepartmentIds[1]);
    }

    [Fact]
    public async Task ListAsync_UninitializedOrMismatchedRoleContext_FailsClosed()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        var data = await SeedAsync(tenantId);

        using (var uninitializedScope = factory.Services.CreateScope())
        {
            uninitializedScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var service = uninitializedScope.ServiceProvider.GetRequiredService<IInpatientBedBoardService>();
            var result = await service.ListAsync(
                data.HospitalId,
                new InpatientBedBoardPageRequest(),
                CancellationToken.None);
            Assert.Equal(404, result.StatusCode);
        }

        var otherTenantId = Guid.NewGuid();
        using var mismatchedScope = CreateScope(
            otherTenantId,
            [
                Assignment(
                    otherTenantId,
                    data.MembershipId,
                    [new OrganizationScope(OrganizationScopeTypes.Hospital, data.HospitalId)],
                    [InpatientPermissions.Read])
            ],
            databaseTenantId: tenantId);

        var mismatchedService = mismatchedScope.ServiceProvider.GetRequiredService<IInpatientBedBoardService>();
        var mismatched = await mismatchedService.ListAsync(
            data.HospitalId,
            new InpatientBedBoardPageRequest(),
            CancellationToken.None);
        Assert.Equal(404, mismatched.StatusCode);
    }

    private IServiceScope CreateScope(
        Guid roleTenantId,
        IReadOnlyList<TenantRoleAssignmentAuthorization> assignments,
        Guid? databaseTenantId = null)
    {
        var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>()
            .SetTenant(databaseTenantId ?? roleTenantId);
        scope.ServiceProvider.GetRequiredService<ITenantRoleAssignmentContext>()
            .SetAssignments(roleTenantId, assignments[0].MembershipId, assignments);
        return scope;
    }

    private static TenantRoleAssignmentAuthorization Assignment(
        Guid tenantId,
        Guid membershipId,
        IReadOnlyList<OrganizationScope> scopes,
        IReadOnlyList<string> permissions) =>
        new(
            tenantId,
            membershipId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SyntheticBedBoardRole",
            "Active",
            DateTimeOffset.UtcNow.AddMinutes(-1),
            null,
            scopes,
            permissions);

    private async Task<BedBoardTestData> SeedAsync(Guid tenantId)
    {
        var membershipId = Guid.NewGuid();
        var hospital = new Hospital
        {
            TenantId = tenantId,
            Name = "Synthetic IPD bed board hospital",
            Code = $"BED-{Guid.NewGuid():N}"[..12]
        };
        var departments = new[]
        {
            new Department { TenantId = tenantId, HospitalId = hospital.Id, Name = "Medicine", Code = "MED" },
            new Department { TenantId = tenantId, HospitalId = hospital.Id, Name = "Cardiology", Code = "CARD" }
        };

        var wards = new[]
        {
            new Ward { TenantId = tenantId, DepartmentId = departments[0].Id, Name = "Ward A" },
            new Ward { TenantId = tenantId, DepartmentId = departments[1].Id, Name = "Ward B" }
        };
        var rooms = new[]
        {
            new Room { TenantId = tenantId, WardId = wards[0].Id, Name = "Room A" },
            new Room { TenantId = tenantId, WardId = wards[1].Id, Name = "Room B" }
        };
        var beds = new[]
        {
            new Bed { TenantId = tenantId, RoomId = rooms[0].Id, Number = "A-01", IsActive = true },
            new Bed { TenantId = tenantId, RoomId = rooms[0].Id, Number = "A-02", IsActive = true },
            new Bed { TenantId = tenantId, RoomId = rooms[0].Id, Number = "A-03", IsActive = false },
            new Bed { TenantId = tenantId, RoomId = rooms[1].Id, Number = "B-01", IsActive = true }
        };
        var patientIds = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var patients = patientIds.Select((id,index) => new Patient
        {
            Id = id,
            TenantId = tenantId,
            GivenName = $"Synthetic{index + 1}",
            FamilyName = "BedBoard"
        }).ToArray();
        var admissions = patientIds.Select((patientId,index) => new InpatientAdmission
        {
            TenantId = tenantId,
            HospitalId = hospital.Id,
            PatientId = patientId,
            Status = InpatientAdmissionStatuses.Active,
            AdmittedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-index - 1)
        }).ToArray();
        var registrations = patientIds.Select(patientId => new HospitalPatientRegistration
        {
            TenantId = tenantId,
            HospitalId = hospital.Id,
            PatientId = patientId,
            RegisteredAtUtc = DateTimeOffset.UtcNow.AddDays(-1)
        }).ToArray();
        var placements = new[]
        {
            new InpatientBedPlacement
            {
                TenantId = tenantId,
                HospitalId = hospital.Id,
                AdmissionId = admissions[0].Id,
                DepartmentId = departments[0].Id,
                WardId = wards[0].Id,
                RoomId = rooms[0].Id,
                BedId = beds[0].Id,
                StartedAtUtc = DateTimeOffset.UtcNow.AddHours(-2)
            },
            new InpatientBedPlacement
            {
                TenantId = tenantId,
                HospitalId = hospital.Id,
                AdmissionId = admissions[1].Id,
                DepartmentId = departments[0].Id,
                WardId = wards[0].Id,
                RoomId = rooms[0].Id,
                BedId = beds[2].Id,
                StartedAtUtc = DateTimeOffset.UtcNow.AddHours(-1)
            }
        };

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "Synthetic bed board tenant",
            Slug = $"bed-board-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        db.Hospitals.Add(hospital);
        db.Departments.AddRange(departments);
        db.Wards.AddRange(wards);
        db.Rooms.AddRange(rooms);
        db.Beds.AddRange(beds);
        db.Patients.AddRange(patients);
        db.HospitalPatientRegistrations.AddRange(registrations);
        db.InpatientAdmissions.AddRange(admissions);
        db.InpatientBedPlacements.AddRange(placements);
        await db.SaveChangesAsync();

        return new BedBoardTestData(
            hospital.Id,
            departments.Select(item => item.Id).ToArray(),
            beds.Select(item => item.Id).ToArray(),
            patientIds,
            admissions.Select(item => item.Id).ToArray(),
            membershipId);
    }

    private sealed record BedBoardTestData(
        Guid HospitalId,
        IReadOnlyList<Guid> DepartmentIds,
        IReadOnlyList<Guid> BedIds,
        IReadOnlyList<Guid> PatientIds,
        IReadOnlyList<Guid> AdmissionIds,
        Guid MembershipId);
}
