using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Appointments;
using HeapCare.Application.Billing;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class BillingRevenueCycleM17ApiTests
{
    private readonly FacilityApiFactory _factory;

    public BillingRevenueCycleM17ApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task ChargesDepositsPaymentsRefundMakerCheckerAndReconciliationWorkEndToEnd()
    {
        var tenantId = Guid.NewGuid();
        var (hospitalAId, deptId, patientId) = await SeedHospitalAsync(tenantId, "M17 Billing Hosp A", "M17A");
        var (hospitalBId, _, _) = await SeedHospitalAsync(tenantId, "M17 Billing Hosp B", "M17B", createTenant: false);

        const string registrarSub = "m17-registrar";
        const string cashierSub = "m17-cashier";
        const string reviewerSub = "m17-reviewer";

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.PatientRegistrar,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: registrarSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: cashierSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: reviewerSub);

        await SeedScopedRoleAsync(tenantId, hospitalAId, "m17-cashier-role", "M17 Cashier",
            [
                BillingPermissions.CatalogueManage,
                BillingPermissions.InvoiceRead,
                BillingPermissions.InvoiceManage,
                BillingPermissions.ChargeManage,
                BillingPermissions.DepositRead,
                BillingPermissions.DepositManage,
                BillingPermissions.PaymentManage,
                BillingPermissions.RefundRead,
                BillingPermissions.RefundRequest,
                BillingPermissions.RefundApprove,
                BillingPermissions.ReconciliationRead,
                BillingPermissions.ReconciliationManage,
                BillingPermissions.ReportRead,
                BillingPermissions.PatientIdentityRead
            ],
            cashierSub);

        await SeedScopedRoleAsync(tenantId, hospitalAId, "m17-reviewer-role", "M17 Finance Reviewer",
            [
                BillingPermissions.InvoiceRead,
                BillingPermissions.RefundRead,
                BillingPermissions.RefundApprove,
                BillingPermissions.ReconciliationRead,
                BillingPermissions.ReconciliationManage
            ],
            reviewerSub);

        using var registrar = CreateClient(tenantId, registrarSub);
        using var cashier = CreateClient(tenantId, cashierSub);
        using var reviewer = CreateClient(tenantId, reviewerSub);

        // Create service item
        var svcResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/service-items",
            new BillingServiceItemInput("PROC-101", "Dressing & Procedure", "Procedure", 500m, true, deptId, BillingServiceTypes.Procedure));
        Assert.Equal(HttpStatusCode.Created, svcResp.StatusCode);
        var svcItem = (await svcResp.Content.ReadFromJsonAsync<BillingServiceItemDto>())!;

        // Walk-in queue entry
        var walkInResp = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/queue/walk-ins",
            new WalkInCreateInput(deptId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkInResp.StatusCode);
        var queueEntry = (await walkInResp.Content.ReadFromJsonAsync<QueueEntryDto>())!;

        var callResp = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/queue/{queueEntry.Id:D}/call",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, callResp.StatusCode);
        var startResp = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/queue/{queueEntry.Id:D}/start",
            new QueueActionInput(null));
        Assert.Equal(HttpStatusCode.OK, startResp.StatusCode);

        // 1. Capture charge & post to invoice (and prevent duplicate posting)
        var chargeResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/charges",
            new PatientBillingChargeCreateInput(
                deptId, patientId, BillingChannels.Opd, queueEntry.Id, null,
                BillingChargeCategories.Procedure, svcItem.Id, 2, DiscountAmount: 100m, EstimatedTaxRatePercent: 5m,
                DescriptionOverride: "Sterile dressing x2", SourceReference: "ORD-1", IdempotencyKey: $"chg-{Guid.NewGuid():N}"));
        Assert.Equal(HttpStatusCode.Created, chargeResp.StatusCode);
        var charge = (await chargeResp.Content.ReadFromJsonAsync<PatientBillingChargeDto>())!;
        Assert.Equal(900m, charge.GrossAmount - charge.DiscountAmount); // 1000 - 100 = 900

        var postResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/charges/post-to-invoice",
            new PostChargesToInvoiceInput([charge.Id], CreateSupplementalIfVisitInvoiceExists: false));
        Assert.Equal(HttpStatusCode.Created, postResp.StatusCode);
        var inv1 = (await postResp.Content.ReadFromJsonAsync<InvoiceSummaryDto>())!;
        Assert.Equal(945m, inv1.NetTotal); // 900 + 5% = 945

        // Duplicate posting of already-posted charge must fail cleanly
        var dupPostResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/charges/post-to-invoice",
            new PostChargesToInvoiceInput([charge.Id], CreateSupplementalIfVisitInvoiceExists: true));
        Assert.Equal(HttpStatusCode.Conflict, dupPostResp.StatusCode);

        // 2. Second visit invoice + Advance Deposit collect/allocate + negative-balance guard
        var walkIn2Resp = await registrar.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/queue/walk-ins",
            new WalkInCreateInput(deptId, patientId, "Asia/Kolkata"));
        Assert.Equal(HttpStatusCode.Created, walkIn2Resp.StatusCode);
        var queue2 = (await walkIn2Resp.Content.ReadFromJsonAsync<QueueEntryDto>())!;
        await registrar.PostAsJsonAsync($"/api/v1/hospitals/{hospitalAId:D}/queue/{queue2.Id:D}/call", new QueueActionInput(null));
        await registrar.PostAsJsonAsync($"/api/v1/hospitals/{hospitalAId:D}/queue/{queue2.Id:D}/start", new QueueActionInput(null));

        var inv2Resp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/invoices",
            new InvoiceCreateInput(queue2.Id, [new InvoiceLineInput(svcItem.Id, 1)]));
        Assert.Equal(HttpStatusCode.Created, inv2Resp.StatusCode);
        var inv2 = (await inv2Resp.Content.ReadFromJsonAsync<InvoiceDto>())!;

        var depCollect = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/patients/{patientId:D}/deposit/collect",
            new DepositCollectInput(600m, PaymentMethods.Cash, "ADV-CASH-1", "Admission advance"));
        Assert.Equal(HttpStatusCode.Created, depCollect.StatusCode);

        var depOverAlloc = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/patients/{patientId:D}/deposit/allocate",
            new DepositAllocateInput(inv1.Id, 700m, "Too much"));
        Assert.Equal(HttpStatusCode.Conflict, depOverAlloc.StatusCode);

        var depAlloc = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/patients/{patientId:D}/deposit/allocate",
            new DepositAllocateInput(inv1.Id, 500m, "Apply advance to invoice 1"));
        Assert.Equal(HttpStatusCode.Created, depAlloc.StatusCode);
        var depositAfter = await cashier.GetFromJsonAsync<PatientAdvanceDepositDto>(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/patients/{patientId:D}/deposit");
        Assert.NotNull(depositAfter);
        Assert.Equal(100m, depositAfter!.CurrentBalance);

        // 3. Multi-invoice payment allocation paying remainder of inv1 (445) + inv2 (500)
        var batchResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/payments/allocate",
            new MultiInvoicePaymentCreateInput(
                patientId, 945m, PaymentMethods.Upi, "UPI-BATCH-001",
                [
                    new PaymentAllocationLineInput(inv1.Id, 445m),
                    new PaymentAllocationLineInput(inv2.Id, 500m)
                ],
                IdempotencyKey: $"batch-{Guid.NewGuid():N}"));
        Assert.Equal(HttpStatusCode.Created, batchResp.StatusCode);
        var batch = (await batchResp.Content.ReadFromJsonAsync<PaymentBatchDto>())!;
        Assert.Equal(2, batch.Allocations.Count);
        Assert.True(batch.IsNonStatutoryReceipt);

        // 4. Refund Request -> Maker-Checker self-approval blocked -> Reviewer approves -> Settle
        var reqRefResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/invoices/{inv2.Id:D}/refund-requests",
            new RefundRequestCreateInput(RefundDocumentTypes.CreditNote, 200m, null, "Duplicate procedure billed"));
        Assert.Equal(HttpStatusCode.Created, reqRefResp.StatusCode);
        var refReq = (await reqRefResp.Content.ReadFromJsonAsync<BillingRefundRequestDto>())!;

        var selfApproveRef = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/refund-requests/{refReq.Id:D}/review",
            new RefundRequestReviewInput(true, "Self approve"));
        Assert.Equal(HttpStatusCode.Forbidden, selfApproveRef.StatusCode);

        var reviewerApproveRef = await reviewer.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/refund-requests/{refReq.Id:D}/review",
            new RefundRequestReviewInput(true, "Verified by finance"));
        Assert.Equal(HttpStatusCode.OK, reviewerApproveRef.StatusCode);

        var settleRef = await reviewer.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/refund-requests/{refReq.Id:D}/settle",
            new RefundRequestSettleInput("REF-UPI-999"));
        Assert.Equal(HttpStatusCode.OK, settleRef.StatusCode);
        var settledRef = (await settleRef.Content.ReadFromJsonAsync<BillingRefundRequestDto>())!;
        Assert.Equal(RefundRequestStatuses.Settled, settledRef.Status);
        Assert.NotNull(settledRef.CreditNoteNumber);

        // 5. Shift Reconciliation open -> submit -> maker-checker review & close
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var recOpenResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/reconciliations",
            new ReconciliationBatchOpenInput(today, "Asia/Kolkata", "Morning", DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(1), deptId));
        Assert.Equal(HttpStatusCode.Created, recOpenResp.StatusCode);
        var rec = (await recOpenResp.Content.ReadFromJsonAsync<BillingReconciliationBatchDto>())!;

        var recSubmitResp = await cashier.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/reconciliations/{rec.Id:D}/submit",
            new ReconciliationBatchSubmitInput(rec.ExpectedCash, rec.ExpectedUpi, rec.ExpectedCard, rec.ExpectedBankTransfer, "Balanced"));
        Assert.Equal(HttpStatusCode.OK, recSubmitResp.StatusCode);

        var recReviewResp = await reviewer.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/billing/reconciliations/{rec.Id:D}/review",
            new ReconciliationBatchReviewInput(true, "Shift closed clean"));
        Assert.Equal(HttpStatusCode.OK, recReviewResp.StatusCode);
        var closedRec = (await recReviewResp.Content.ReadFromJsonAsync<BillingReconciliationBatchDto>())!;
        Assert.Equal(ReconciliationStatuses.Closed, closedRec.Status);

        // Cross-hospital 404 isolation
        var crossHosp = await cashier.GetAsync($"/api/v1/hospitals/{hospitalBId:D}/billing/invoices");
        Assert.Equal(HttpStatusCode.NotFound, crossHosp.StatusCode);
    }

    private async Task<(Guid HospitalId, Guid DepartmentId, Guid PatientId)> SeedHospitalAsync(
        Guid tenantId, string name, string code, bool createTenant = true)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        if (createTenant)
        {
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "M17 Billing Tenant",
                Slug = $"m17-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            await db.SaveChangesAsync();
        }
        var hospital = new Hospital { Name = name, Code = $"{code}-{Guid.NewGuid():N}"[..16] };
        db.Hospitals.Add(hospital);
        await db.SaveChangesAsync();
        var dept = new Department { HospitalId = hospital.Id, Name = "General OPD", Code = "OPD" };
        db.Departments.Add(dept);
        var patient = new Patient { GivenName = "Synthetic", FamilyName = "Billing Patient" };
        db.Patients.Add(patient);
        db.HospitalPatientRegistrations.Add(new HospitalPatientRegistration
        {
            PatientId = patient.Id,
            HospitalId = hospital.Id,
            RegisteredAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return (hospital.Id, dept.Id, patient.Id);
    }

    private async Task SeedScopedRoleAsync(
        Guid tenantId, Guid hospitalId, string roleCode, string roleName,
        IReadOnlyList<string> permissionCodes, string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var membership = await db.TenantMemberships.SingleAsync(
            m => m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = new TenantRole
        {
            TenantId = tenantId,
            Code = roleCode,
            Name = roleName,
            Description = "Synthetic M17 billing role",
            IsSystem = false,
            IsActive = true
        };
        db.TenantRoles.Add(role);
        foreach (var code in permissionCodes)
            db.TenantRolePermissions.Add(new TenantRolePermission { TenantId = tenantId, RoleId = role.Id, PermissionCode = code });
        var assignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = role.Id,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Synthetic M17 fixture"
        };
        assignment.Scopes.Add(new MembershipRoleAssignmentScope
        {
            TenantId = tenantId,
            RoleAssignmentId = assignment.Id,
            ScopeType = OrganizationScopeTypes.Hospital,
            HospitalId = hospitalId
        });
        db.MembershipRoleAssignments.Add(assignment);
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
