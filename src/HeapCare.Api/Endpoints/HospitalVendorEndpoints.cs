using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;

namespace HeapCare.Api;

public static class HospitalVendorEndpoints
{
    public static IEndpointRouteBuilder MapHospitalVendorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/hospitals/{hospitalId:guid}/procurement/vendors")
            .WithTags("Procurement vendors")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/", async (
            Guid hospitalId,
            string? query,
            IHospitalVendorService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
                HospitalVendorHttp.From(await service.ListAsync(
                    hospitalId,
                    new HospitalVendorPageRequest(query, page, pageSize),
                    cancellationToken)))
            .WithName("ListHospitalVendors")
            .RequireAuthorization(AuthorizationPolicies.ProcurementVendorRead);

        group.MapPost("/", async (
            Guid hospitalId,
            HospitalVendorInput input,
            IHospitalVendorService service,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAsync(hospitalId, input, cancellationToken);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return HospitalVendorHttp.Created(
                result,
                $"/api/v1/hospitals/{hospitalId:D}/procurement/vendors",
                vendor => vendor.Id);
        })
            .WithName("CreateHospitalVendor")
            .RequireAuthorization(AuthorizationPolicies.ProcurementVendorManage);

        group.MapPut("/{vendorId:guid}", async (
            Guid hospitalId,
            Guid vendorId,
            HospitalVendorInput input,
            IHospitalVendorService service,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.UpdateAsync(hospitalId, vendorId, input, cancellationToken);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return HospitalVendorHttp.From(result);
        })
            .WithName("UpdateHospitalVendor")
            .RequireAuthorization(AuthorizationPolicies.ProcurementVendorManage);

        return endpoints;
    }
}

internal static class HospitalVendorHttp
{
    public static IResult From<T>(HospitalVendorResult<T> result)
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
        HospitalVendorResult<T> result,
        string collectionLocation,
        Func<T, Guid> resourceIdSelector)
    {
        if (!result.IsSuccess)
            return From(result);
        if (result.Value is null)
            return Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "The service returned no vendor after a successful create.");
        return Results.Created(
            $"{collectionLocation.TrimEnd('/')}/{resourceIdSelector(result.Value):D}",
            result.Value);
    }
}
