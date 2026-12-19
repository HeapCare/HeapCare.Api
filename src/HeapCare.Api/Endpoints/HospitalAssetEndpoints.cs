using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Assets;
using HeapCare.Application.Tenancy;

namespace HeapCare.Api;

public static class HospitalAssetEndpoints
{
    public static IEndpointRouteBuilder MapHospitalAssetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/hospitals/{hospitalId:guid}/assets")
            .WithTags("Hospital assets")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/", async (
            Guid hospitalId,
            string? query,
            int page,
            int pageSize,
            IHospitalAssetService service,
            CancellationToken cancellationToken) =>
                FacilityHttp.From(await service.ListAsync(
                    hospitalId,
                    new HospitalAssetPageRequest(query, page, pageSize),
                    cancellationToken)))
            .WithName("ListHospitalAssets")
            .RequireAuthorization(AuthorizationPolicies.AssetRead);

        group.MapGet("/{assetId:guid}", async (
            Guid hospitalId,
            Guid assetId,
            IHospitalAssetService service,
            CancellationToken cancellationToken) =>
                FacilityHttp.From(await service.GetAsync(hospitalId, assetId, cancellationToken)))
            .WithName("GetHospitalAsset")
            .RequireAuthorization(AuthorizationPolicies.AssetRead);

        group.MapPost("/", async (
            Guid hospitalId,
            HospitalAssetInput input,
            IHospitalAssetService service,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAsync(hospitalId, input, cancellationToken);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return FacilityHttp.Created(
                result,
                $"/api/v1/hospitals/{hospitalId:D}/assets",
                asset => asset.Id);
        })
            .WithName("CreateHospitalAsset")
            .RequireAuthorization(AuthorizationPolicies.AssetManage);

        group.MapPut("/{assetId:guid}", async (
            Guid hospitalId,
            Guid assetId,
            HospitalAssetInput input,
            IHospitalAssetService service,
            CancellationToken cancellationToken) =>
                FacilityHttp.From(await service.UpdateAsync(
                    hospitalId, assetId, input, cancellationToken)))
            .WithName("UpdateHospitalAsset")
            .RequireAuthorization(AuthorizationPolicies.AssetManage);

        return endpoints;
    }
}
