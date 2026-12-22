using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Procurement;

namespace HeapCare.Api;

public static class ProcurementCompleteEndpoints
{
    public static IEndpointRouteBuilder MapProcurementCompleteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}")
            .WithTags("Procurement and inventory")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        // Quotations & Comparison
        group.MapGet("/procurement/quotations", async (Guid hospitalId, IProcurementQuotationService service,
            CancellationToken ct, Guid? requisitionId = null, Guid? vendorId = null, int page = 1, int pageSize = 25) =>
        {
            var res = await service.ListAsync(hospitalId, requisitionId, vendorId, page, pageSize, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListProcurementQuotations")
          .RequireAuthorization(AuthorizationPolicies.ProcurementQuotationRead);

        group.MapPost("/procurement/quotations", async (Guid hospitalId, ProcurementQuotationCreateInput request,
            ClaimsPrincipal user, IProcurementQuotationService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateAsync(hospitalId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/procurement/quotations/{res.Value!.Id:D}", res.Value)
                : Problem(res);
        }).WithName("CreateProcurementQuotation")
          .RequireAuthorization(AuthorizationPolicies.ProcurementQuotationManage);

        group.MapGet("/procurement/requisitions/{requisitionId:guid}/quotations/compare", async (
            Guid hospitalId, Guid requisitionId, IProcurementQuotationService service, CancellationToken ct) =>
        {
            var res = await service.CompareForRequisitionAsync(hospitalId, requisitionId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("CompareProcurementQuotations")
          .RequireAuthorization(AuthorizationPolicies.ProcurementQuotationRead);

        group.MapPost("/procurement/quotations/{quotationId:guid}/select", async (Guid hospitalId, Guid quotationId,
            ProcurementQuotationSelectInput request, ClaimsPrincipal user, IProcurementQuotationService service,
            HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.SelectWinnerAsync(hospitalId, quotationId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = quotationId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("SelectProcurementQuotationWinner")
          .RequireAuthorization(AuthorizationPolicies.ProcurementQuotationManage);

        // Purchase Orders
        group.MapGet("/procurement/purchase-orders", async (Guid hospitalId, IPurchaseOrderService service,
            CancellationToken ct, string? status = null, Guid? vendorId = null, int page = 1, int pageSize = 25) =>
        {
            var res = await service.ListAsync(hospitalId, status, vendorId, page, pageSize, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListPurchaseOrders")
          .RequireAuthorization(AuthorizationPolicies.PurchaseOrderRead);

        group.MapPost("/procurement/purchase-orders", async (Guid hospitalId, PurchaseOrderCreateInput request,
            ClaimsPrincipal user, IPurchaseOrderService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateAsync(hospitalId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/procurement/purchase-orders/{res.Value!.Id:D}", res.Value)
                : Problem(res);
        }).WithName("CreatePurchaseOrder")
          .RequireAuthorization(AuthorizationPolicies.PurchaseOrderManage);

        group.MapPost("/procurement/purchase-orders/{purchaseOrderId:guid}/submit", async (Guid hospitalId, Guid purchaseOrderId,
            ClaimsPrincipal user, IPurchaseOrderService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.SubmitAsync(hospitalId, purchaseOrderId, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = purchaseOrderId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("SubmitPurchaseOrder")
          .RequireAuthorization(AuthorizationPolicies.PurchaseOrderManage);

        group.MapPost("/procurement/purchase-orders/{purchaseOrderId:guid}/approve", async (Guid hospitalId, Guid purchaseOrderId,
            PurchaseOrderDecisionInput? request, ClaimsPrincipal user, IPurchaseOrderService service,
            HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.ApproveAsync(hospitalId, purchaseOrderId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = purchaseOrderId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ApprovePurchaseOrder")
          .RequireAuthorization(AuthorizationPolicies.PurchaseOrderApprove);

        group.MapPost("/procurement/purchase-orders/{purchaseOrderId:guid}/reject", async (Guid hospitalId, Guid purchaseOrderId,
            PurchaseOrderDecisionInput? request, ClaimsPrincipal user, IPurchaseOrderService service,
            HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.RejectAsync(hospitalId, purchaseOrderId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = purchaseOrderId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("RejectPurchaseOrder")
          .RequireAuthorization(AuthorizationPolicies.PurchaseOrderApprove);

        group.MapPost("/procurement/purchase-orders/{purchaseOrderId:guid}/cancel", async (Guid hospitalId, Guid purchaseOrderId,
            PurchaseOrderCancelInput request, ClaimsPrincipal user, IPurchaseOrderService service,
            HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CancelAsync(hospitalId, purchaseOrderId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = purchaseOrderId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("CancelPurchaseOrder")
          .RequireAuthorization(AuthorizationPolicies.PurchaseOrderManage);

        // Goods Receipts
        group.MapGet("/procurement/goods-receipts", async (Guid hospitalId, IGoodsReceiptService service,
            CancellationToken ct, Guid? purchaseOrderId = null, int page = 1, int pageSize = 25) =>
        {
            var res = await service.ListAsync(hospitalId, purchaseOrderId, page, pageSize, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListGoodsReceipts")
          .RequireAuthorization(AuthorizationPolicies.GoodsReceiptRead);

        group.MapPost("/procurement/goods-receipts", async (Guid hospitalId, GoodsReceiptCreateInput request,
            ClaimsPrincipal user, IGoodsReceiptService service, HttpContext ctx, CancellationToken ct) =>
        {
            var idemHeader = ctx.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var res = await service.CreateAsync(hospitalId, request, idemHeader, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            if (!res.IsSuccess) return Problem(res);
            return res.StatusCode == 201
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/procurement/goods-receipts/{res.Value!.Id:D}", res.Value)
                : Results.Ok(res.Value);
        }).WithName("CreateGoodsReceipt")
          .RequireAuthorization(AuthorizationPolicies.GoodsReceiptManage);

        // Store Inventory, Transfers, Adjustments, Vendor Returns, Write-offs & Valuation
        group.MapGet("/inventory/lots", async (Guid hospitalId, IStoreInventoryService service, CancellationToken ct,
            string? storeCode = null, Guid? departmentId = null, string? itemCode = null,
            bool includeZero = false, DateOnly? expiringBefore = null, int page = 1, int pageSize = 25) =>
        {
            var res = await service.ListLotsAsync(hospitalId, storeCode, departmentId, itemCode, includeZero, expiringBefore, page, pageSize, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListInventoryStockLots")
          .RequireAuthorization(AuthorizationPolicies.InventoryStockRead);

        group.MapGet("/inventory/movements", async (Guid hospitalId, IStoreInventoryService service, CancellationToken ct,
            string? storeCode = null, Guid? departmentId = null, string? itemCode = null,
            string? movementType = null, Guid? stockLotId = null, int page = 1, int pageSize = 25) =>
        {
            var res = await service.ListMovementsAsync(hospitalId, storeCode, departmentId, itemCode, movementType, stockLotId, page, pageSize, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListStoreStockMovements")
          .RequireAuthorization(AuthorizationPolicies.InventoryStockRead);

        group.MapPost("/inventory/transfers", async (Guid hospitalId, InventoryTransferInput request,
            ClaimsPrincipal user, IStoreInventoryService service, HttpContext ctx, CancellationToken ct) =>
        {
            var idemHeader = ctx.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var res = await service.TransferAsync(hospitalId, request, idemHeader, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.TransferReferenceId;
            if (!res.IsSuccess) return Problem(res);
            return res.StatusCode == 201
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/inventory/transfers/{res.Value!.TransferReferenceId:D}", res.Value)
                : Results.Ok(res.Value);
        }).WithName("TransferStoreInventory")
          .RequireAuthorization(AuthorizationPolicies.InventoryStockManage);

        group.MapPost("/inventory/adjustments", async (Guid hospitalId, InventoryAdjustmentInput request,
            ClaimsPrincipal user, IStoreInventoryService service, HttpContext ctx, CancellationToken ct) =>
        {
            var idemHeader = ctx.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var res = await service.AdjustAsync(hospitalId, request, idemHeader, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            if (!res.IsSuccess) return Problem(res);
            return res.StatusCode == 201 ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/inventory/movements/{res.Value!.Id:D}", res.Value) : Results.Ok(res.Value);
        }).WithName("AdjustStoreInventory")
          .RequireAuthorization(AuthorizationPolicies.InventoryStockManage);

        group.MapPost("/inventory/vendor-returns", async (Guid hospitalId, InventoryVendorReturnInput request,
            ClaimsPrincipal user, IStoreInventoryService service, HttpContext ctx, CancellationToken ct) =>
        {
            var idemHeader = ctx.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var res = await service.ReturnToVendorAsync(hospitalId, request, idemHeader, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            if (!res.IsSuccess) return Problem(res);
            return res.StatusCode == 201 ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/inventory/movements/{res.Value!.Id:D}", res.Value) : Results.Ok(res.Value);
        }).WithName("ReturnInventoryToVendor")
          .RequireAuthorization(AuthorizationPolicies.InventoryStockManage);

        group.MapPost("/inventory/write-offs", async (Guid hospitalId, InventoryWriteOffInput request,
            ClaimsPrincipal user, IStoreInventoryService service, HttpContext ctx, CancellationToken ct) =>
        {
            var idemHeader = ctx.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var res = await service.WriteOffAsync(hospitalId, request, idemHeader, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            if (!res.IsSuccess) return Problem(res);
            return res.StatusCode == 201 ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/inventory/movements/{res.Value!.Id:D}", res.Value) : Results.Ok(res.Value);
        }).WithName("WriteOffInventoryStock")
          .RequireAuthorization(AuthorizationPolicies.InventoryStockManage);

        group.MapGet("/inventory/valuation", async (Guid hospitalId, IStoreInventoryService service, CancellationToken ct,
            string? storeCode = null, Guid? departmentId = null, string? itemCode = null) =>
        {
            var res = await service.GetValuationSummaryAsync(hospitalId, storeCode, departmentId, itemCode, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("GetInventoryValuationSummary")
          .RequireAuthorization(AuthorizationPolicies.InventoryStockRead);

        group.MapGet("/procurement/audit", async (Guid hospitalId, IProcurementAuditService service, CancellationToken ct,
            string? entityType = null, Guid? entityId = null, int page = 1, int pageSize = 25) =>
        {
            var res = await service.ListAsync(hospitalId, entityType, entityId, page, pageSize, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListProcurementWorkflowAudits")
          .RequireAuthorization(AuthorizationPolicies.ProcurementAuditRead);

        return endpoints;
    }

    private static IResult Problem<T>(ProcurementResult<T> result) =>
        Results.Problem(title: "Procurement & inventory request failed", detail: result.Error, statusCode: result.StatusCode);

    private static ProcurementActor GetActor(ClaimsPrincipal user) => new(
        user.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value ?? string.Empty,
        user.FindFirst("sub")?.Value ?? string.Empty);
}
