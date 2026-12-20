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
            IHospitalAssetService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
                HospitalAssetHttp.From(await service.ListAsync(
                    hospitalId,
                    new HospitalAssetPageRequest(query, page, pageSize),
                    cancellationToken)))
            .WithName("ListHospitalAssets")
            .RequireAuthorization(AuthorizationPolicies.AssetRead);

        group.MapGet("/service-due", async (
            Guid hospitalId,
            IHospitalAssetService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
                HospitalAssetHttp.From(await service.ListServiceDueAsync(
                    hospitalId,
                    new HospitalAssetPageRequest(null, page, pageSize),
                    cancellationToken)))
            .WithName("ListHospitalAssetServiceDue")
            .RequireAuthorization(AuthorizationPolicies.AssetServiceRead);

        group.MapGet("/{assetId:guid}", async (
            Guid hospitalId,
            Guid assetId,
            IHospitalAssetService service,
            CancellationToken cancellationToken) =>
                HospitalAssetHttp.From(await service.GetAsync(hospitalId, assetId, cancellationToken)))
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
            return HospitalAssetHttp.Created(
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
                HospitalAssetHttp.From(await service.UpdateAsync(
                    hospitalId, assetId, input, cancellationToken)))
            .WithName("UpdateHospitalAsset")
            .RequireAuthorization(AuthorizationPolicies.AssetManage);

        group.MapGet("/{assetId:guid}/service-records", async (
            Guid hospitalId,
            Guid assetId,
            IHospitalAssetService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
                HospitalAssetHttp.From(await service.ListServiceRecordsAsync(
                    hospitalId,
                    assetId,
                    new HospitalAssetPageRequest(null, page, pageSize),
                    cancellationToken)))
            .WithName("ListHospitalAssetServiceRecords")
            .RequireAuthorization(AuthorizationPolicies.AssetServiceRead);

        group.MapPost("/{assetId:guid}/service-records", async (
            Guid hospitalId,
            Guid assetId,
            HospitalAssetServiceRecordInput input,
            IHospitalAssetService service,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateServiceRecordAsync(
                hospitalId, assetId, input, cancellationToken);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return HospitalAssetHttp.Created(
                result,
                $"/api/v1/hospitals/{hospitalId:D}/assets/{assetId:D}/service-records",
                record => record.Id);
        })
            .WithName("CreateHospitalAssetServiceRecord")
            .RequireAuthorization(AuthorizationPolicies.AssetServiceRecord);

        return endpoints;
    }
}

internal static class HospitalAssetHttp
{
    public static IResult From<T>(HospitalAssetResult<T> result)
    {
        if (result.IsSuccess)
            return Results.Ok(result.Value);
        var title = result.StatusCode switch
        {
            StatusCodes.Status400BadRequest => "Validation failed",
            StatusCodes.Status404NotFound => "Resource not found",
            StatusCodes.Status409Conflict => "Resource conflict",
            _ => "The request could not be completed"
        };
        return Results.Problem(statusCode: result.StatusCode, title: title, detail: result.Error);
    }

    public static IResult Created<T>(
        HospitalAssetResult<T> result,
        string collectionLocation,
        Func<T, Guid> resourceIdSelector)
    {
        if (!result.IsSuccess)
            return From(result);
        if (result.Value is null)
            return Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "The service returned no resource after a successful create.");
        return Results.Created(
            $"{collectionLocation.TrimEnd('/')}/{resourceIdSelector(result.Value):D}",
            result.Value);
    }
}
