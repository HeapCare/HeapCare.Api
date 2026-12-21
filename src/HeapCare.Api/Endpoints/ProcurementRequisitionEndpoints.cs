using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Procurement;

namespace HeapCare.Api;

public static class ProcurementRequisitionEndpoints
{
    public static IEndpointRouteBuilder MapProcurementRequisitionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/procurement/requisitions")
            .WithTags("Procurement requisitions")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/", async (Guid hospitalId, IProcurementRequisitionService service, CancellationToken ct,
            string? status = null, int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListAsync(hospitalId, status, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Problem(result);
        }).WithName("ListProcurementRequisitions")
          .RequireAuthorization(AuthorizationPolicies.ProcurementRequisitionRead);

        group.MapPost("/", async (Guid hospitalId, ProcurementRequisitionCreateInput request,
            IProcurementRequisitionService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(hospitalId, request, ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/procurement/requisitions/{result.Value!.Id:D}", result.Value)
                : Problem(result);
        }).WithName("CreateProcurementRequisition")
          .RequireAuthorization(AuthorizationPolicies.ProcurementRequisitionManage);

        group.MapPost("/{requisitionId:guid}/submit", async (Guid hospitalId, Guid requisitionId,
            IProcurementRequisitionService service, HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.SubmitAsync(hospitalId, requisitionId, ct);
            if (result.IsSuccess) httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = requisitionId;
            return result.IsSuccess ? Results.Ok(result.Value) : Problem(result);
        }).WithName("SubmitProcurementRequisition")
          .RequireAuthorization(AuthorizationPolicies.ProcurementRequisitionManage);

        group.MapPost("/{requisitionId:guid}/cancel", async (Guid hospitalId, Guid requisitionId,
            ProcurementRequisitionCancelInput request, IProcurementRequisitionService service,
            HttpContext httpContext, CancellationToken ct) =>
        {
            var result = await service.CancelAsync(hospitalId, requisitionId, request, ct);
            if (result.IsSuccess) httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = requisitionId;
            return result.IsSuccess ? Results.Ok(result.Value) : Problem(result);
        }).WithName("CancelProcurementRequisition")
          .RequireAuthorization(AuthorizationPolicies.ProcurementRequisitionManage);

        return endpoints;
    }

    private static IResult Problem<T>(ProcurementRequisitionResult<T> result) =>
        Results.Problem(title: "Procurement requisition request failed", detail: result.Error, statusCode: result.StatusCode);
}
