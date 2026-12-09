using HeapCare.Api;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Facilities;

namespace HeapCare.Api.Endpoints;

public static class FacilitySiteEndpoints
{
    public static IEndpointRouteBuilder MapFacilitySiteEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/facility-sites")
            .WithTags("Facility Sites")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/", async (
                IFacilitySiteService service,
                int page = 1,
                int pageSize = 50,
                CancellationToken cancellationToken = default) =>
                FacilityHttp.From(await service.ListSites(
                    new PageRequest(page, pageSize), cancellationToken)))
            .WithName("ListFacilitySites")
            .RequireAuthorization(AuthorizationPolicies.FacilityRead);

        group.MapGet("/{id:guid}", async (
                Guid id,
                IFacilitySiteService service,
                CancellationToken cancellationToken) =>
                FacilityHttp.From(await service.GetSite(id, cancellationToken)))
            .WithName("GetFacilitySite")
            .RequireAuthorization(AuthorizationPolicies.FacilityRead);

        group.MapPost("/", async (
                FacilitySiteInput request,
                IFacilitySiteService service,
                HttpContext context,
                CancellationToken cancellationToken) =>
            {
                var result = await service.CreateSite(request, cancellationToken);
                if (result.IsSuccess && result.Value is not null)
                    context.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;

                return FacilityHttp.Created(
                    result,
                    "/api/v1/facility-sites",
                    site => site.Id);
            })
            .WithName("CreateFacilitySite")
            .RequireAuthorization(AuthorizationPolicies.FacilityWrite);

        group.MapPut("/{id:guid}", async (
                Guid id,
                FacilitySiteInput request,
                IFacilitySiteService service,
                CancellationToken cancellationToken) =>
                FacilityHttp.From(await service.UpdateSite(id, request, cancellationToken)))
            .WithName("UpdateFacilitySite")
            .RequireAuthorization(AuthorizationPolicies.FacilityWrite);

        group.MapPost("/{id:guid}/care-facilities", async (
                Guid id,
                FacilitySiteCareFacilityLinkInput request,
                IFacilitySiteService service,
                HttpContext context,
                CancellationToken cancellationToken) =>
            {
                var result = await service.LinkCareFacility(id, request, cancellationToken);
                if (result.IsSuccess && result.Value is not null)
                    context.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;

                return FacilityHttp.Created(
                    result,
                    $"/api/v1/facility-sites/{id:D}/care-facilities",
                    association => association.CareFacilityId);
            })
            .WithName("LinkCareFacilityToSite")
            .RequireAuthorization(AuthorizationPolicies.FacilityWrite);

        // Intentionally no DELETE or primary-site reassignment route. Deactivation
        // and additional non-primary associations preserve the approved compatibility boundary.
        return endpoints;
    }
}
