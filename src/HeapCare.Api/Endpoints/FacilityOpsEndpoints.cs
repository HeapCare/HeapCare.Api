using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Governance;

namespace HeapCare.Api;

public static class FacilityOpsEndpoints
{
    public static IEndpointRouteBuilder MapFacilityOpsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/facility-ops")
            .WithTags("Facility Operations (M21)")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/work-orders", async (Guid hospitalId, IFacilityOpsService svc, CancellationToken ct) =>
            ToResult(await svc.ListWorkOrdersAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.AssetRead);

        group.MapPost("/work-orders", async (Guid hospitalId, CreateAssetWorkOrderInput input, ClaimsPrincipal user, IFacilityOpsService svc, CancellationToken ct) =>
            ToResult(await svc.CreateWorkOrderAsync(hospitalId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.AssetWorkOrderManage);

        group.MapPost("/work-orders/{workOrderId:guid}/complete", async (Guid hospitalId, Guid workOrderId, CompleteAssetWorkOrderInput input, ClaimsPrincipal user, IFacilityOpsService svc, CancellationToken ct) =>
            ToResult(await svc.CompleteWorkOrderAsync(hospitalId, workOrderId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.AssetWorkOrderManage);

        group.MapGet("/calibrations", async (Guid hospitalId, Guid? assetId, IFacilityOpsService svc, CancellationToken ct) =>
            ToResult(await svc.ListCalibrationsAsync(hospitalId, assetId, ct)))
            .RequireAuthorization(AuthorizationPolicies.AssetRead);

        group.MapPost("/calibrations", async (Guid hospitalId, RecordAssetCalibrationInput input, ClaimsPrincipal user, IFacilityOpsService svc, CancellationToken ct) =>
            ToResult(await svc.RecordCalibrationAsync(hospitalId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.AssetCalibrationManage);

        group.MapGet("/inspections", async (Guid hospitalId, IFacilityOpsService svc, CancellationToken ct) =>
            ToResult(await svc.ListUtilityInspectionsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.FacilityRead);

        group.MapPost("/inspections", async (Guid hospitalId, RecordFacilityUtilityInspectionInput input, ClaimsPrincipal user, IFacilityOpsService svc, CancellationToken ct) =>
            ToResult(await svc.RecordUtilityInspectionAsync(hospitalId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.FacilityInspectionManage);

        return endpoints;
    }

    private static string Actor(ClaimsPrincipal user) =>
        user.FindFirstValue("sub") ?? user.Identity?.Name ?? "unknown";

    private static IResult ToResult<T>(GovernanceOpResult<T> res) =>
        res.IsSuccess
            ? (res.StatusCode == 201 ? Results.Created(string.Empty, res.Value) : Results.Ok(res.Value))
            : Results.Problem(title: "Facility operation failed", detail: res.Error, statusCode: res.StatusCode);
}
