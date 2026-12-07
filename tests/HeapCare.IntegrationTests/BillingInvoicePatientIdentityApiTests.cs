using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Billing;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class BillingInvoicePatientIdentityApiTests
{
    private readonly FacilityApiFactory _factory;

    public BillingInvoicePatientIdentityApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task InvoicePatientIdentity_ReturnsNameAndSelectedHospitalMrnOnly_WhenOneAssignmentHasBothPermissions()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)]);
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId, TestJwtTokenFactory.Subject, fixture.HospitalA);

        using var client = CreateClient(fixture.TenantId);
        var response = await client.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var identity = await response.Content.ReadFromJsonAsync<BillingInvoicePatientIdentityDto>();
        Assert.NotNull(identity);
        Assert.Equal("Asha Meera Patil", identity!.PatientName);
        Assert.Equal("HOSP-A-000123", identity.MedicalRecordNumber);
        Assert.DoesNotContain("HOSP-B-000987", body, StringComparison.Ordinal);
        Assert.DoesNotContain("dateOfBirth", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1990-01-02", body, StringComparison.Ordinal);
        Assert.DoesNotContain("phone", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("address", body, StringComparison.OrdinalIgnoreCase);

        using var auditScope = _factory.Services.CreateScope();
        auditScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(fixture.TenantId);
        var db = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await db.AuditEvents.AsNoTracking()
            .SingleAsync(value =>
                value.Action == "GetBillingInvoicePatientIdentity" &&
                value.ResourceId == fixture.InvoiceA);
        Assert.Equal("Succeeded", audit.Outcome);
        Assert.Equal((int)HttpStatusCode.OK, audit.StatusCode);
        Assert.Equal(fixture.InvoiceA, audit.ResourceId);
        Assert.Equal(fixture.TenantId, audit.TenantId);
        Assert.Equal(TestJwtTokenFactory.Subject, audit.ActorSubject);
        Assert.Equal("Billing", audit.ResourceType);
        Assert.Equal("GET", audit.HttpMethod);
    }

    [Fact]
    public async Task InvoicePatientIdentity_DeniesWhenInvoiceAndIdentityPermissionsAreSplitAcrossAssignments()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)],
            subject: "billing-split-identity-user");
        await SeedSplitIdentityPermissionsAsync(fixture.TenantId, "billing-split-identity-user", fixture.HospitalA);

        using var client = CreateClient(fixture.TenantId, "billing-split-identity-user");
        var response = await client.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Asha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HOSP-A-000123", body, StringComparison.Ordinal);

        using var auditScope = _factory.Services.CreateScope();
        auditScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(fixture.TenantId);
        var db = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await db.AuditEvents.AsNoTracking()
            .SingleAsync(value =>
                value.Action == "GetBillingInvoicePatientIdentity" &&
                value.ActorSubject == "billing-split-identity-user");
        Assert.Equal("Rejected", audit.Outcome);
        Assert.Equal((int)HttpStatusCode.NotFound, audit.StatusCode);
    }

    [Fact]
    public async Task InvoicePatientIdentity_RequiresBothPermissionsIndependently()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)],
            subject: "billing-identity-invoice-only");
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)],
            subject: "billing-identity-identity-only");

        await SeedSinglePermissionAssignmentAsync(
            fixture.TenantId,
            "billing-identity-invoice-only",
            fixture.HospitalA,
            "billing-invoice-only",
            BillingPermissions.InvoiceRead);
        await SeedSinglePermissionAssignmentAsync(
            fixture.TenantId,
            "billing-identity-identity-only",
            fixture.HospitalA,
            "billing-identity-only",
            BillingPermissions.PatientIdentityRead);

        using var invoiceOnly = CreateClient(fixture.TenantId, "billing-identity-invoice-only");
        using var identityOnly = CreateClient(fixture.TenantId, "billing-identity-identity-only");

        var invoiceOnlyResponse = await invoiceOnly.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");
        var identityOnlyResponse = await identityOnly.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");

        Assert.Equal(HttpStatusCode.Forbidden, invoiceOnlyResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, identityOnlyResponse.StatusCode);
        Assert.DoesNotContain("Asha", await invoiceOnlyResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain("Asha", await identityOnlyResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvoicePatientIdentity_DeniesCrossTenantInvoiceAndDoesNotDisclosePatientIdentity()
    {
        var tenantA = await SeedInvoicesAsync();
        var tenantB = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            tenantA.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, tenantA.HospitalA)]);
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            tenantA.TenantId, TestJwtTokenFactory.Subject, tenantA.HospitalA);

        using var client = CreateClient(tenantA.TenantId);
        var response = await client.GetAsync(
            $"/api/v1/hospitals/{tenantB.HospitalA:D}/billing/invoices/{tenantB.InvoiceA:D}/patient-identity");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Asha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HOSP-A-000123", body, StringComparison.Ordinal);

        using var auditScope = _factory.Services.CreateScope();
        auditScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantA.TenantId);
        var db = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var audit = await db.AuditEvents.AsNoTracking()
            .SingleAsync(value =>
                value.Action == "GetBillingInvoicePatientIdentity" &&
                value.ResourceId == tenantB.InvoiceA);
        Assert.Equal(tenantA.TenantId, audit.TenantId);
        Assert.Equal(tenantA.TenantId, audit.RequestedTenantId);
        Assert.Equal("Rejected", audit.Outcome);
        Assert.Equal((int)HttpStatusCode.NotFound, audit.StatusCode);
    }

    [Fact]
    public async Task InvoicePatientIdentity_DeniesPeerDepartmentAndPeerHospitalScopes()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(
                OrganizationScopeTypes.Department, fixture.HospitalA, fixture.DepartmentA)],
            subject: "billing-identity-department-user");
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)],
            subject: "billing-identity-hospital-user");
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId, "billing-identity-department-user", fixture.HospitalA, fixture.DepartmentA);
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId, "billing-identity-hospital-user", fixture.HospitalA);

        using var departmentUser = CreateClient(fixture.TenantId, "billing-identity-department-user");
        using var hospitalUser = CreateClient(fixture.TenantId, "billing-identity-hospital-user");

        var peerDepartment = await departmentUser.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceDepartmentB:D}/patient-identity");
        var peerHospital = await hospitalUser.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalB:D}/billing/invoices/{fixture.InvoiceHospitalB:D}/patient-identity");

        Assert.Equal(HttpStatusCode.NotFound, peerDepartment.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, peerHospital.StatusCode);
        Assert.DoesNotContain("Asha", await peerDepartment.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain("Asha", await peerHospital.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvoicePatientIdentity_DeniesTenantWideScopeEvenWhenBothBillingPermissionsAreAssigned()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: "billing-identity-tenant-wide-user");
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId,
            "billing-identity-tenant-wide-user",
            fixture.HospitalA,
            tenantWideScope: true);

        using var client = CreateClient(fixture.TenantId, "billing-identity-tenant-wide-user");
        var response = await client.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Asha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HOSP-A-000123", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HospitalAdmin_CannotReadBillingPatientIdentityWithoutDedicatedPermission()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)]);

        using var client = CreateClient(fixture.TenantId);
        var response = await client.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Asha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HOSP-A-000123", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FacilityViewer_CannotReadBillingPatientIdentity()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)]);

        using var client = CreateClient(fixture.TenantId);
        var response = await client.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Asha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HOSP-A-000123", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PatientLedgerSearch_ReturnsOnlySelectedHospitalIdentityAndBoundedInvoiceRows()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)]);
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId, TestJwtTokenFactory.Subject, fixture.HospitalA);

        using var client = CreateClient(fixture.TenantId);
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("Asha", Page: 1, PageSize: 100));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var page = await response.Content.ReadFromJsonAsync<BillingPatientLedgerPage>();
        Assert.NotNull(page);
        Assert.Equal(25, page!.PageSize);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.All(page.Items, item =>
        {
            Assert.Equal("Asha Meera Patil", item.PatientName);
            Assert.Equal("HOSP-A-000123", item.MedicalRecordNumber);
            Assert.DoesNotContain("HOSP-B-000987", body, StringComparison.Ordinal);
            Assert.DoesNotContain("1990-01-02", body, StringComparison.Ordinal);
        });
        Assert.Contains(page.Items, item => item.InvoiceNumber == "INV-IDENTITY-A");
        Assert.Contains(page.Items, item => item.InvoiceNumber == "INV-IDENTITY-DEPT-B");
        Assert.DoesNotContain("PatientId", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PatientLedgerSearch_UsesExactHospitalLocalMrn()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)]);
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId, TestJwtTokenFactory.Subject, fixture.HospitalA);

        using var client = CreateClient(fixture.TenantId);
        var localMrn = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("HOSP-A-000123"));
        var siblingHospitalMrn = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("HOSP-B-000987"));

        Assert.Equal(HttpStatusCode.OK, localMrn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, siblingHospitalMrn.StatusCode);
        var localPage = await localMrn.Content.ReadFromJsonAsync<BillingPatientLedgerPage>();
        var siblingPage = await siblingHospitalMrn.Content.ReadFromJsonAsync<BillingPatientLedgerPage>();
        Assert.NotNull(localPage);
        Assert.NotNull(siblingPage);
        Assert.Equal(2, localPage!.TotalCount);
        Assert.Empty(siblingPage!.Items);
    }

    [Fact]
    public async Task PatientLedgerSearch_DeniesSplitPermissionsAcrossAssignments()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)],
            subject: "billing-ledger-split-user");
        await SeedSplitIdentityPermissionsAsync(
            fixture.TenantId, "billing-ledger-split-user", fixture.HospitalA);

        using var client = CreateClient(fixture.TenantId, "billing-ledger-split-user");
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("Asha"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Asha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HOSP-A-000123", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PatientLedgerSearch_RestrictsDepartmentScopedAssignmentAndHidesPeerDepartment()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)],
            subject: "billing-ledger-department-user");
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId, "billing-ledger-department-user", fixture.HospitalA, fixture.DepartmentA);

        using var client = CreateClient(fixture.TenantId, "billing-ledger-department-user");
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("Asha"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<BillingPatientLedgerPage>();
        Assert.NotNull(page);
        var entry = Assert.Single(page!.Items);
        Assert.Equal("INV-IDENTITY-A", entry.InvoiceNumber);
        Assert.Equal("HOSP-A-000123", entry.MedicalRecordNumber);

        var peerDepartment = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("Asha", DepartmentId: fixture.DepartmentB));
        Assert.Equal(HttpStatusCode.NotFound, peerDepartment.StatusCode);
    }

    [Fact]
    public async Task PatientLedgerAndInvoiceIdentity_DenyTenantWideScopeEvenWhenBothPermissionsAreAssigned()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: "billing-ledger-tenant-wide-user");
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId,
            "billing-ledger-tenant-wide-user",
            fixture.HospitalA,
            tenantWideScope: true);

        using var client = CreateClient(fixture.TenantId, "billing-ledger-tenant-wide-user");
        var identityResponse = await client.GetAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/invoices/{fixture.InvoiceA:D}/patient-identity");
        var ledgerResponse = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("Asha"));

        Assert.Equal(HttpStatusCode.NotFound, identityResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ledgerResponse.StatusCode);
        Assert.DoesNotContain("Asha", await identityResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var ledgerBody = await ledgerResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Asha", ledgerBody, StringComparison.Ordinal);
        Assert.DoesNotContain("HOSP-A-000123", ledgerBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PatientLedgerSearch_RejectsShortSearchTerms()
    {
        var fixture = await SeedInvoicesAsync();
        await _factory.SeedTenantMembershipAsync(
            fixture.TenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, fixture.HospitalA)]);
        await SeedBillingPatientIdentityPermissionAssignmentAsync(
            fixture.TenantId, TestJwtTokenFactory.Subject, fixture.HospitalA);

        using var client = CreateClient(fixture.TenantId);
        var response = await client.PostAsJsonAsync(
            $"/api/v1/hospitals/{fixture.HospitalA:D}/billing/patient-ledger/search",
            new BillingPatientLedgerSearchInput("As"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<InvoiceFixture> SeedInvoicesAsync()
    {
        var tenantId = Guid.NewGuid();
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "Billing patient identity tenant",
            Slug = $"billing-identity-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        await db.SaveChangesAsync();
        await _factory.SeedSystemRolesAsync(tenantId);

        var hospitalA = new Hospital
        {
            TenantId = tenantId,
            Name = "Billing Identity Hospital A",
            Code = $"BIA-{Guid.NewGuid():N}"[..10]
        };
        var hospitalB = new Hospital
        {
            TenantId = tenantId,
            Name = "Billing Identity Hospital B",
            Code = $"BIB-{Guid.NewGuid():N}"[..10]
        };
        db.Hospitals.AddRange(hospitalA, hospitalB);
        await db.SaveChangesAsync();

        var departmentA = new Department
        {
            TenantId = tenantId,
            HospitalId = hospitalA.Id,
            Name = "Medicine A",
            Code = "MED-A"
        };
        var departmentB = new Department
        {
            TenantId = tenantId,
            HospitalId = hospitalA.Id,
            Name = "Cardiology A",
            Code = "CARD-A"
        };
        var departmentHospitalB = new Department
        {
            TenantId = tenantId,
            HospitalId = hospitalB.Id,
            Name = "Medicine B",
            Code = "MED-B"
        };
        db.Departments.AddRange(departmentA, departmentB, departmentHospitalB);

        var patient = new Patient
        {
            TenantId = tenantId,
            GivenName = "Asha",
            MiddleName = "Meera",
            FamilyName = "Patil",
            DateOfBirth = new DateOnly(1990, 1, 2)
        };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();

        var registrations = new[]
        {
            new HospitalPatientRegistration
            {
                TenantId = tenantId,
                HospitalId = hospitalA.Id,
                PatientId = patient.Id,
                RegisteredAtUtc = DateTimeOffset.UtcNow
            },
            new HospitalPatientRegistration
            {
                TenantId = tenantId,
                HospitalId = hospitalB.Id,
                PatientId = patient.Id,
                RegisteredAtUtc = DateTimeOffset.UtcNow
            }
        };
        db.HospitalPatientRegistrations.AddRange(registrations);
        await db.SaveChangesAsync();

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var queueA = new QueueEntry
        {
            TenantId = tenantId,
            HospitalId = hospitalA.Id,
            DepartmentId = departmentA.Id,
            PatientId = patient.Id,
            QueueDateLocal = today,
            TimeZoneId = "UTC",
            TokenNumber = 1,
            Status = QueueEntryStatuses.Completed,
            CheckedInAtUtc = now.AddMinutes(-30),
            CompletedAtUtc = now.AddMinutes(-5)
        };
        var queueDepartmentB = new QueueEntry
        {
            TenantId = tenantId,
            HospitalId = hospitalA.Id,
            DepartmentId = departmentB.Id,
            PatientId = patient.Id,
            QueueDateLocal = today,
            TimeZoneId = "UTC",
            TokenNumber = 1,
            Status = QueueEntryStatuses.Completed,
            CheckedInAtUtc = now.AddMinutes(-25),
            CompletedAtUtc = now.AddMinutes(-4)
        };
        var queueHospitalB = new QueueEntry
        {
            TenantId = tenantId,
            HospitalId = hospitalB.Id,
            DepartmentId = departmentHospitalB.Id,
            PatientId = patient.Id,
            QueueDateLocal = today,
            TimeZoneId = "UTC",
            TokenNumber = 1,
            Status = QueueEntryStatuses.Completed,
            CheckedInAtUtc = now.AddMinutes(-20),
            CompletedAtUtc = now.AddMinutes(-3)
        };
        db.QueueEntries.AddRange(queueA, queueDepartmentB, queueHospitalB);
        await db.SaveChangesAsync();

        var invoiceA = CreateInvoice(tenantId, hospitalA.Id, departmentA.Id, queueA.Id, patient.Id, "INV-IDENTITY-A");
        var invoiceDepartmentB = CreateInvoice(tenantId, hospitalA.Id, departmentB.Id, queueDepartmentB.Id, patient.Id, "INV-IDENTITY-DEPT-B");
        var invoiceHospitalB = CreateInvoice(tenantId, hospitalB.Id, departmentHospitalB.Id, queueHospitalB.Id, patient.Id, "INV-IDENTITY-HOSP-B");
        db.BillingInvoices.AddRange(invoiceA, invoiceDepartmentB, invoiceHospitalB);

        db.PatientIdentifiers.AddRange(
            new PatientIdentifier
            {
                TenantId = tenantId,
                HospitalId = hospitalA.Id,
                PatientId = patient.Id,
                TypeCode = PatientIdentifierTypes.MedicalRecordNumber,
                Value = "HOSP-A-000123",
                NormalizedValue = "HOSP-A-000123",
                AssignedAtUtc = now
            },
            new PatientIdentifier
            {
                TenantId = tenantId,
                HospitalId = hospitalB.Id,
                PatientId = patient.Id,
                TypeCode = PatientIdentifierTypes.MedicalRecordNumber,
                Value = "HOSP-B-000987",
                NormalizedValue = "HOSP-B-000987",
                AssignedAtUtc = now
            });
        await db.SaveChangesAsync();

        return new InvoiceFixture(
            tenantId,
            hospitalA.Id,
            departmentA.Id,
            departmentB.Id,
            hospitalB.Id,
            invoiceA.Id,
            invoiceDepartmentB.Id,
            invoiceHospitalB.Id);
    }

    private static BillingInvoice CreateInvoice(
        Guid tenantId,
        Guid hospitalId,
        Guid departmentId,
        Guid queueEntryId,
        Guid patientId,
        string invoiceNumber) =>
        new()
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            DepartmentId = departmentId,
            QueueEntryId = queueEntryId,
            PatientId = patientId,
            InvoiceNumber = invoiceNumber,
            IssuedAtUtc = DateTimeOffset.UtcNow,
            Status = InvoiceStatuses.Issued,
            Subtotal = 100m
        };

    private async Task SeedBillingPatientIdentityPermissionAssignmentAsync(
        Guid tenantId,
        string subject,
        Guid hospitalId,
        Guid? departmentId = null,
        bool tenantWideScope = false)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships
            .SingleAsync(value => value.TenantId == tenantId &&
                                  value.Issuer == TestJwtTokenFactory.Issuer &&
                                  value.Subject == subject);

        var role = new TenantRole
        {
            TenantId = tenantId,
            Code = $"bill-id-read-{Guid.NewGuid():N}",
            Name = "Billing Patient Identity Reader",
            Description = "Synthetic test role with invoice read and billing patient identity read.",
            IsSystem = false,
            IsActive = true
        };
        db.TenantRoles.Add(role);
        db.TenantRolePermissions.AddRange(
            new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = role.Id,
                PermissionCode = BillingPermissions.InvoiceRead
            },
            new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = role.Id,
                PermissionCode = BillingPermissions.PatientIdentityRead
            });

        var assignment = CreateAssignment(
            tenantId, membership.Id, role.Id, hospitalId,
            "Synthetic same-assignment billing identity permission.");
        if (tenantWideScope)
        {
            var assignmentScope = assignment.Scopes.Single();
            assignmentScope.ScopeType = OrganizationScopeTypes.Tenant;
            assignmentScope.HospitalId = null;
            assignmentScope.DepartmentId = null;
        }
        else if (departmentId is Guid scopedDepartmentId)
        {
            var assignmentScope = assignment.Scopes.Single();
            assignmentScope.ScopeType = OrganizationScopeTypes.Department;
            assignmentScope.DepartmentId = scopedDepartmentId;
        }

        db.MembershipRoleAssignments.Add(assignment);
        await db.SaveChangesAsync();
    }

    private async Task SeedSplitIdentityPermissionsAsync(
        Guid tenantId,
        string subject,
        Guid hospitalId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships
            .SingleAsync(value => value.TenantId == tenantId &&
                                  value.Issuer == TestJwtTokenFactory.Issuer &&
                                  value.Subject == subject);

        // Keep the seeded FacilityViewer assignment intact. It has neither
        // invoice-read nor patient-identity-read; the two custom grants below
        // are deliberately split across separate active assignments.

        var invoiceRole = new TenantRole
        {
            TenantId = tenantId,
            Code = "billing-invoice-reader-only",
            Name = "Billing Invoice Reader Only",
            Description = "Synthetic test role with invoice read only.",
            IsSystem = false,
            IsActive = true
        };
        var identityRole = new TenantRole
        {
            TenantId = tenantId,
            Code = "billing-patient-identity-reader-only",
            Name = "Patient Identity Reader Only",
            Description = "Synthetic test role with patient identity read only.",
            IsSystem = false,
            IsActive = true
        };
        db.TenantRoles.AddRange(invoiceRole, identityRole);
        db.TenantRolePermissions.AddRange(
            new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = invoiceRole.Id,
                PermissionCode = BillingPermissions.InvoiceRead
            },
            new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = identityRole.Id,
                PermissionCode = BillingPermissions.PatientIdentityRead
            });

        var invoiceAssignment = CreateAssignment(tenantId, membership.Id, invoiceRole.Id, hospitalId,
            "Invoice-read-only assignment for split permission regression.");
        var identityAssignment = CreateAssignment(tenantId, membership.Id, identityRole.Id, hospitalId,
            "Patient-identity-only assignment for split permission regression.");
        db.MembershipRoleAssignments.AddRange(invoiceAssignment, identityAssignment);
        await db.SaveChangesAsync();
    }

    private async Task SeedSinglePermissionAssignmentAsync(
        Guid tenantId,
        string subject,
        Guid hospitalId,
        string roleCode,
        string permissionCode)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships
            .SingleAsync(value =>
                value.TenantId == tenantId &&
                value.Issuer == TestJwtTokenFactory.Issuer &&
                value.Subject == subject);

        var role = new TenantRole
        {
            TenantId = tenantId,
            Code = roleCode,
            Name = roleCode,
            Description = "Synthetic test role for one permission.",
            IsSystem = false,
            IsActive = true
        };
        db.TenantRoles.Add(role);
        db.TenantRolePermissions.Add(new TenantRolePermission
        {
            TenantId = tenantId,
            RoleId = role.Id,
            PermissionCode = permissionCode
        });
        db.MembershipRoleAssignments.Add(CreateAssignment(
            tenantId,
            membership.Id,
            role.Id,
            hospitalId,
            "Single permission regression test assignment."));
        await db.SaveChangesAsync();
    }

    private static MembershipRoleAssignment CreateAssignment(
        Guid tenantId,
        Guid membershipId,
        Guid roleId,
        Guid hospitalId,
        string reason)
    {
        var assignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membershipId,
            RoleId = roleId,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = reason
        };
        assignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = assignment.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalId
        });
        return assignment;
    }

    private HttpClient CreateClient(Guid tenantId, string subject = TestJwtTokenFactory.Subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject: subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }

    private sealed record InvoiceFixture(
        Guid TenantId,
        Guid HospitalA,
        Guid DepartmentA,
        Guid DepartmentB,
        Guid HospitalB,
        Guid InvoiceA,
        Guid InvoiceDepartmentB,
        Guid InvoiceHospitalB);
}
