using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class ProcurementCompleteApiTests
{
    private readonly FacilityApiFactory _factory;

    public ProcurementCompleteApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task FullProcurementAndInventoryLifecycleEnforcesMakerCheckerNegativeStockAndReconciliation()
    {
        var tenantId = Guid.NewGuid();
        var hospitalAId = Guid.NewGuid();
        var hospitalBId = Guid.NewGuid();
        var deptId = Guid.NewGuid();

        const string makerSub = "proc-maker";
        const string checkerSub = "proc-checker";

        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Procurement M20 Tenant",
                Slug = $"proc-m20-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            db.Hospitals.AddRange(
                new Hospital { Id = hospitalAId, TenantId = tenantId, Name = "M20 Hospital A", Code = "M20-A" },
                new Hospital { Id = hospitalBId, TenantId = tenantId, Name = "M20 Hospital B", Code = "M20-B" });
            db.Departments.Add(new Department
            {
                Id = deptId,
                TenantId = tenantId,
                HospitalId = hospitalAId,
                Name = "ICU Store",
                Code = "ICU"
            });
            await db.SaveChangesAsync();
        }

        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: makerSub);
        await _factory.SeedTenantMembershipAsync(
            tenantId, TenantRoles.FacilityViewer,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalAId)],
            subject: checkerSub);

        await SeedRolePermissionsAsync(tenantId, hospitalAId, "proc-maker-role", "Maker",
            [
                ProcurementVendorPermissions.Read,
                ProcurementVendorPermissions.Manage,
                ProcurementRequisitionPermissions.Read,
                ProcurementRequisitionPermissions.Manage,
                ProcurementRequisitionPermissions.Approve,
                ProcurementQuotationPermissions.Read,
                ProcurementQuotationPermissions.Manage,
                PurchaseOrderPermissions.Read,
                PurchaseOrderPermissions.Manage,
                PurchaseOrderPermissions.Approve,
                GoodsReceiptPermissions.Read,
                GoodsReceiptPermissions.Manage,
                InventoryPermissions.Read,
                InventoryPermissions.Manage
            ],
            makerSub);

        await SeedRolePermissionsAsync(tenantId, hospitalAId, "proc-checker-role", "Checker",
            [
                ProcurementRequisitionPermissions.Read,
                ProcurementRequisitionPermissions.Approve,
                PurchaseOrderPermissions.Read,
                PurchaseOrderPermissions.Approve
            ],
            checkerSub);

        using var maker = CreateClient(makerSub, tenantId);
        using var checker = CreateClient(checkerSub, tenantId);

        // 1. Create Vendors
        var v1Resp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/vendors",
            new HospitalVendorInput("VND-01", "Alpha Med Supplies", "Consumables", true));
        Assert.Equal(HttpStatusCode.Created, v1Resp.StatusCode);
        var vendor1 = (await v1Resp.Content.ReadFromJsonAsync<HospitalVendorDto>())!;

        var v2Resp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/vendors",
            new HospitalVendorInput("VND-02", "Beta Surgicals", "Consumables", true));
        Assert.Equal(HttpStatusCode.Created, v2Resp.StatusCode);
        var vendor2 = (await v2Resp.Content.ReadFromJsonAsync<HospitalVendorDto>())!;

        // 2. Requisition Draft -> Submit -> Self-Approval Blocked -> Checker Approves
        var reqResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/requisitions",
            new ProcurementRequisitionCreateInput(
                "Sterile Gloves Stock",
                "Emergency replenishment",
                [new ProcurementRequisitionLineInput("Sterile Surgical Gloves M", 10m, "Box", "GLOVE-M")]));
        Assert.Equal(HttpStatusCode.Created, reqResp.StatusCode);
        var req = (await reqResp.Content.ReadFromJsonAsync<ProcurementRequisitionDto>())!;

        var subReqResp = await maker.PostAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/requisitions/{req.Id:D}/submit", null);
        Assert.Equal(HttpStatusCode.OK, subReqResp.StatusCode);

        var selfApproveReq = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/requisitions/{req.Id:D}/approve",
            new ProcurementRequisitionDecisionInput("Self approve attempt"));
        Assert.Equal(HttpStatusCode.Forbidden, selfApproveReq.StatusCode);

        var approveReqResp = await checker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/requisitions/{req.Id:D}/approve",
            new ProcurementRequisitionDecisionInput("Approved by procurement committee"));
        Assert.Equal(HttpStatusCode.OK, approveReqResp.StatusCode);

        // 3. Quotations & Comparison -> Select Winner
        var validUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));
        var reqLineId = Assert.Single(req.Lines).Id;
        var q1Resp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/quotations",
            new ProcurementQuotationCreateInput(
                req.Id, vendor1.Id, "Q-A1", validUntil, 5, "Higher cost, slower",
                [new ProcurementQuotationLineInput(reqLineId, "GLOVE-M", "Sterile Surgical Gloves M", 10m, "Box", 130m, 12m)]));
        Assert.Equal(HttpStatusCode.Created, q1Resp.StatusCode);

        var q2Resp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/quotations",
            new ProcurementQuotationCreateInput(
                req.Id, vendor2.Id, "Q-B2", validUntil, 2, "Lowest total and fastest",
                [new ProcurementQuotationLineInput(reqLineId, "GLOVE-M", "Sterile Surgical Gloves M", 10m, "Box", 110m, 12m)]));
        Assert.Equal(HttpStatusCode.Created, q2Resp.StatusCode);
        var q2 = (await q2Resp.Content.ReadFromJsonAsync<ProcurementQuotationDto>())!;

        var cmpResp = await maker.GetFromJsonAsync<ProcurementQuotationComparisonDto>(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/requisitions/{req.Id:D}/quotations/compare");
        Assert.NotNull(cmpResp);
        Assert.Equal(q2.Id, cmpResp!.LowestTotalQuotationId);
        Assert.Equal(q2.Id, cmpResp.FastestDeliveryQuotationId);

        var selResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/quotations/{q2.Id:D}/select",
            new ProcurementQuotationSelectInput("Best rate and lead time"));
        Assert.Equal(HttpStatusCode.OK, selResp.StatusCode);

        // 4. Purchase Order -> Submit -> Maker-Checker Self-Approval Blocked -> Checker Approves
        var poResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/purchase-orders",
            new PurchaseOrderCreateInput(vendor2.Id, req.Id, q2.Id, validUntil, "Standard PO", null));
        Assert.Equal(HttpStatusCode.Created, poResp.StatusCode);
        var po = (await poResp.Content.ReadFromJsonAsync<PurchaseOrderDto>())!;
        var poLine = Assert.Single(po.Lines);

        var subPoResp = await maker.PostAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/purchase-orders/{po.Id:D}/submit", null);
        Assert.Equal(HttpStatusCode.OK, subPoResp.StatusCode);

        var selfPoApprove = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/purchase-orders/{po.Id:D}/approve",
            new PurchaseOrderDecisionInput("Self approve"));
        Assert.Equal(HttpStatusCode.Forbidden, selfPoApprove.StatusCode);

        var checkerPoApprove = await checker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/purchase-orders/{po.Id:D}/approve",
            new PurchaseOrderDecisionInput("Approved PO"));
        Assert.Equal(HttpStatusCode.OK, checkerPoApprove.StatusCode);

        // 5. Goods Receipt (8 received: 6 accepted, 2 rejected) -> Idempotency & Over-receipt Blocked
        var expiry = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(365));
        var grnIdem = $"grn-{Guid.NewGuid():N}";
        var grnResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/goods-receipts",
            new GoodsReceiptCreateInput(
                po.Id, "CENTRAL", null, "INV-2026-88", GoodsReceiptInspectionStatuses.PartialAccept, "2 boxes torn",
                grnIdem,
                [new GoodsReceiptLineInput(poLine.Id, 8m, 6m, 2m, "Torn outer seal", "B-GLV-1", null, expiry)]));
        Assert.Equal(HttpStatusCode.Created, grnResp.StatusCode);
        var grn = (await grnResp.Content.ReadFromJsonAsync<GoodsReceiptDto>())!;
        Assert.Equal("INV-2026-88", grn.SupplierInvoiceOrChallanNumber);

        var overGrnResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/procurement/goods-receipts",
            new GoodsReceiptCreateInput(
                po.Id, "CENTRAL", null, "INV-2026-89", GoodsReceiptInspectionStatuses.Passed, null, null,
                [new GoodsReceiptLineInput(poLine.Id, 5m, 5m, 0m, null, "B-GLV-2", null, expiry)]));
        Assert.Equal(HttpStatusCode.Conflict, overGrnResp.StatusCode);

        // 6. Store Inventory Lots -> Transfer -> Negative Stock Prevented -> Adjustment -> Vendor Return -> Write-off -> Valuation
        var lotsPage = await maker.GetFromJsonAsync<ProcurementPage<InventoryStockLotDto>>(
            $"/api/v1/hospitals/{hospitalAId:D}/inventory/lots?storeCode=CENTRAL");
        var centralLot = Assert.Single(lotsPage!.Items);
        Assert.Equal(6m, centralLot.QuantityOnHand);

        var negTransferResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inventory/transfers",
            new InventoryTransferInput(centralLot.Id, "ICU-SUB", deptId, 7m, "Too much"));
        var negTransferBody = await negTransferResp.Content.ReadAsStringAsync();
        Assert.True(negTransferResp.StatusCode == HttpStatusCode.Conflict, $"Expected 409, got {(int)negTransferResp.StatusCode}: {negTransferBody}");

        var transferResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inventory/transfers",
            new InventoryTransferInput(centralLot.Id, "ICU-SUB", deptId, 2m, "Stock ICU cabinet"));
        Assert.Equal(HttpStatusCode.Created, transferResp.StatusCode);
        var transfer = (await transferResp.Content.ReadFromJsonAsync<InventoryTransferResultDto>())!;
        Assert.Equal(4m, transfer.SourceLot.QuantityOnHand);
        Assert.Equal(2m, transfer.TargetLot.QuantityOnHand);

        var adjustResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inventory/adjustments",
            new InventoryAdjustmentInput(centralLot.Id, null, null, null, null, null, null, null, null, null, 1m, "Cycle count +1 found"));
        Assert.Equal(HttpStatusCode.Created, adjustResp.StatusCode);

        var vendorRetResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inventory/vendor-returns",
            new InventoryVendorReturnInput(centralLot.Id, vendor2.Id, 1m, "Returned surplus box"));
        Assert.Equal(HttpStatusCode.Created, vendorRetResp.StatusCode);

        var writeOffResp = await maker.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/inventory/write-offs",
            new InventoryWriteOffInput(transfer.TargetLot.Id, 1m, InventoryWriteOffTypes.Damage, "Damaged in ICU"));
        Assert.Equal(HttpStatusCode.Created, writeOffResp.StatusCode);

        var valSummary = await maker.GetFromJsonAsync<InventoryValuationSummaryDto>(
            $"/api/v1/hospitals/{hospitalAId:D}/inventory/valuation");
        Assert.NotNull(valSummary);
        Assert.True(valSummary!.IsReconciled);
        Assert.Equal(5m, valSummary.TotalQuantityOnHand); // 6 received - 2 transfer + 2 transfer + 1 adj - 1 vendorRet - 1 writeOff = 5

        // Cross-hospital 404 isolation
        var crossHosp = await maker.GetAsync($"/api/v1/hospitals/{hospitalBId:D}/inventory/lots");
        Assert.Equal(HttpStatusCode.NotFound, crossHosp.StatusCode);
    }

    private async Task SeedRolePermissionsAsync(
        Guid tenantId, Guid hospitalId, string roleCode, string roleName,
        IReadOnlyList<string> permissionCodes, string subject)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var membership = await db.TenantMemberships.SingleAsync(m =>
            m.TenantId == tenantId && m.Subject == subject && m.Issuer == TestJwtTokenFactory.Issuer);
        var role = new TenantRole
        {
            TenantId = tenantId,
            Code = roleCode,
            Name = roleName,
            Description = "Synthetic M20 test role",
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
        var assignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membership.Id,
            RoleId = role.Id,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
            Reason = "Synthetic M20 fixture"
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

    private HttpClient CreateClient(string subject, Guid tenantId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TestJwtTokenFactory.CreateToken(subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }
}
