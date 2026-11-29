using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Billing;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class BillingAssignmentAuthorizationApiTests
{
    private readonly FacilityApiFactory _factory;

    public BillingAssignmentAuthorizationApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task BillingOperations_CannotBorrowHospitalScopeFromAnotherRoleAssignment()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalA, departmentA, queueA, hospitalB, departmentB, queueB) =
            await SeedTwoHospitalVisitsAsync(tenantId);

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalB)],
            subject: "billing-assignment-seed-b");
        await SeedSplitBillingAssignmentsAsync(tenantId, hospitalA, hospitalB);

        using var adminB = CreateClient(tenantId, "billing-assignment-seed-b");
        using var user = CreateClient(tenantId);

        // Seed valid catalogue, invoice and payment records at Hospital B using
        // a separate administrator whose assignment is actually scoped there.
        var serviceBResponse = await adminB.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/billing/service-items",
            new BillingServiceItemInput("CONSULT-B", "Consultation B", "Consultation", 450m));
        Assert.Equal(HttpStatusCode.Created, serviceBResponse.StatusCode);
        var serviceB = await serviceBResponse.Content.ReadFromJsonAsync<BillingServiceItemDto>();
        Assert.NotNull(serviceB);

        var invoiceBResponse = await adminB.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/billing/invoices",
            new InvoiceCreateInput(queueB, [new InvoiceLineInput(serviceB!.Id, 1)]));
        Assert.Equal(HttpStatusCode.Created, invoiceBResponse.StatusCode);
        var invoiceB = await invoiceBResponse.Content.ReadFromJsonAsync<InvoiceDto>();
        Assert.NotNull(invoiceB);

        var paymentBResponse = await adminB.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalB:D}/billing/invoices/{invoiceB!.Id:D}/payments",
            new PaymentCreateInput(100m, PaymentMethods.Upi, "HOSPITAL-B-ONLY"));
        Assert.Equal(HttpStatusCode.Created, paymentBResponse.StatusCode);
        var paymentB = await paymentBResponse.Content.ReadFromJsonAsync<PaymentDto>();
        Assert.NotNull(paymentB);

        // Target user has a legacy HospitalAdmin membership across both
        // Hospitals; assignment-aware grants are HospitalAdmin at A and
        // FacilityViewer at B. All route-level legacy permission policies pass,
        // but every B resource operation must be denied in the billing service.
        var serviceAResponse = await user.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/billing/service-items",
            new BillingServiceItemInput("CONSULT-A", "Consultation A", "Consultation", 500m));
        Assert.Equal(HttpStatusCode.Created, serviceAResponse.StatusCode);
        var serviceA = await serviceAResponse.Content.ReadFromJsonAsync<BillingServiceItemDto>();
        Assert.NotNull(serviceA);

        var catalogueA = await user.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/billing/service-items");
        Assert.Equal(HttpStatusCode.OK, catalogueA.StatusCode);

        var invoiceAResponse = await user.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/billing/invoices",
            new InvoiceCreateInput(queueA, [new InvoiceLineInput(serviceA!.Id, 1)]));
        Assert.Equal(HttpStatusCode.Created, invoiceAResponse.StatusCode);
        var invoiceA = await invoiceAResponse.Content.ReadFromJsonAsync<InvoiceDto>();
        Assert.NotNull(invoiceA);

        var paymentAResponse = await user.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalA:D}/billing/invoices/{invoiceA!.Id:D}/payments",
            new PaymentCreateInput(125m, PaymentMethods.Cash, "HOSPITAL-A-ONLY"));
        Assert.Equal(HttpStatusCode.Created, paymentAResponse.StatusCode);
        var paymentA = await paymentAResponse.Content.ReadFromJsonAsync<PaymentDto>();
        Assert.NotNull(paymentA);

        var receiptA = await user.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/billing/payments/{paymentA!.Id:D}/receipt");
        Assert.Equal(HttpStatusCode.OK, receiptA.StatusCode);

        var businessDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var reportA = await user.GetAsync(
            $"/api/v1/hospitals/{hospitalA:D}/billing/reports/daily-collection?businessDate={businessDate:yyyy-MM-dd}&timeZoneId=UTC");
        Assert.Equal(HttpStatusCode.OK, reportA.StatusCode);

        var denied = new[]
        {
            await user.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/service-items",
                new BillingServiceItemInput("DENIED-B", "Denied B", "Consultation", 100m)),
            await user.PutAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/service-items/{serviceB.Id:D}",
                new BillingServiceItemInput("CONSULT-B-EDIT", "Unauthorized Change", "Consultation", 1m)),
            await user.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/service-items"),
            await user.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/invoices",
                new InvoiceCreateInput(queueB, [new InvoiceLineInput(serviceB.Id, 1)])),
            await user.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/invoices/{invoiceB.Id:D}"),
            await user.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/visits/{queueB:D}/invoice"),
            await user.PostAsJsonAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/invoices/{invoiceB.Id:D}/payments",
                new PaymentCreateInput(10m, PaymentMethods.Cash, "UNAUTHORIZED-B")),
            await user.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/invoices/{invoiceB.Id:D}/payments"),
            await user.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/payments/{paymentB!.Id:D}/receipt"),
            await user.GetAsync(
                $"/api/v1/hospitals/{hospitalB:D}/billing/reports/daily-collection?businessDate={businessDate:yyyy-MM-dd}&timeZoneId=UTC")
        };

        Assert.All(denied, response =>
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));

        // The denied B operations cannot mutate the existing catalogue or
        // invoice/payment data. The separately scoped Hospital B administrator
        // can still read the unchanged records.
        var unchangedInvoiceB = await adminB.GetFromJsonAsync<InvoiceDto>(
            $"/api/v1/hospitals/{hospitalB:D}/billing/invoices/{invoiceB.Id:D}");
        Assert.NotNull(unchangedInvoiceB);
        Assert.Equal(450m, unchangedInvoiceB!.Subtotal);
        Assert.Equal(100m, unchangedInvoiceB.AmountPaid);
        Assert.Equal(350m, unchangedInvoiceB.BalanceDue);

        var unchangedServiceB = await adminB.GetFromJsonAsync<List<BillingServiceItemDto>>(
            $"/api/v1/hospitals/{hospitalB:D}/billing/service-items");
        Assert.NotNull(unchangedServiceB);
        Assert.DoesNotContain(unchangedServiceB!, item => item.Code == "DENIED-B");
        Assert.Contains(unchangedServiceB!, item => item.Code == "CONSULT-B");

        using var auditScope = _factory.Services.CreateScope();
        auditScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var auditDb = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var deniedBillingAudits = await auditDb.AuditEvents.AsNoTracking()
            .Where(item =>
                item.TenantId == tenantId &&
                item.ActorSubject == TestJwtTokenFactory.Subject &&
                item.ResourceType == "Billing" &&
                item.Outcome == "Rejected")
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync();

        Assert.Equal(10, deniedBillingAudits.Count);
        Assert.All(deniedBillingAudits, audit =>
        {
            Assert.Equal(tenantId, audit.RequestedTenantId);
            Assert.Equal(TestJwtTokenFactory.Issuer, audit.ActorIssuer);
            Assert.Equal(TestJwtTokenFactory.Subject, audit.ActorSubject);
            Assert.Equal("Rejected", audit.Outcome);
            Assert.Equal((int)HttpStatusCode.NotFound, audit.StatusCode);
        });
    }

    private async Task<(Guid HospitalA, Guid DepartmentA, Guid QueueA,
        Guid HospitalB, Guid DepartmentB, Guid QueueB)> SeedTwoHospitalVisitsAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "Billing assignment test tenant",
            Slug = $"billing-assignment-{tenantId:N}",
            Status = TenantStatuses.Active
        });
        await db.SaveChangesAsync();
        await _factory.SeedSystemRolesAsync(tenantId);

        var hospitalA = new Hospital
        {
            Name = "Billing Assignment Hospital A",
            Code = $"A-{Guid.NewGuid():N}"[..10]
        };
        var hospitalB = new Hospital
        {
            Name = "Billing Assignment Hospital B",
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
        await db.SaveChangesAsync();

        db.HospitalPatientRegistrations.AddRange(
            new HospitalPatientRegistration
            {
                HospitalId = hospitalA.Id,
                PatientId = patientA.Id,
                RegisteredAtUtc = DateTimeOffset.UtcNow
            },
            new HospitalPatientRegistration
            {
                HospitalId = hospitalB.Id,
                PatientId = patientB.Id,
                RegisteredAtUtc = DateTimeOffset.UtcNow
            });

        var visitDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var queueA = new QueueEntry
        {
            HospitalId = hospitalA.Id,
            DepartmentId = departmentA.Id,
            PatientId = patientA.Id,
            QueueDateLocal = visitDate,
            TimeZoneId = "UTC",
            TokenNumber = 1,
            Status = "Completed",
            CheckedInAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = DateTimeOffset.UtcNow
        };
        var queueB = new QueueEntry
        {
            HospitalId = hospitalB.Id,
            DepartmentId = departmentB.Id,
            PatientId = patientB.Id,
            QueueDateLocal = visitDate,
            TimeZoneId = "UTC",
            TokenNumber = 1,
            Status = "Completed",
            CheckedInAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = DateTimeOffset.UtcNow
        };
        db.QueueEntries.AddRange(queueA, queueB);
        await db.SaveChangesAsync();

        return (hospitalA.Id, departmentA.Id, queueA.Id,
            hospitalB.Id, departmentB.Id, queueB.Id);
    }

    private async Task SeedSplitBillingAssignmentsAsync(Guid tenantId, Guid hospitalA, Guid hospitalB)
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
            Reason = "Hospital A billing authorization regression"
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
            Reason = "Hospital B billing authorization regression"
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

    private HttpClient CreateClient(Guid tenantId, string subject = TestJwtTokenFactory.Subject)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
