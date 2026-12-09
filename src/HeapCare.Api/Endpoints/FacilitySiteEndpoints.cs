using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Facilities;

namespace HeapCare.Api;

public static class FacilitySiteEndpoints
{
    public static IEndpointRouteBuilder MapFacilitySiteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/facility-sites")
            .WithTags("Facility sites")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/", async (
                IFacilitySiteAdministrationService service,
                int page = 1,
                int pageSize = 50,
                CancellationToken cancellationToken = default) =>
                FacilityHttp.From(await service.ListAsync(
                    new(page, pageSize),
                    cancellationToken)))
            .WithName("ListFacilitySites")
            .RequireAuthorization(AuthorizationPolicies.FacilityRead);

        group.MapGet("/{siteId:guid}", async (
                Guid siteId,
                IFacilitySiteAdministrationService service,
                CancellationToken cancellationToken) =>
                FacilityHttp.From(await service.GetAsync(siteId, cancellationToken)))
            .WithName("GetFacilitySite")
            .RequireAuthorization(AuthorizationPolicies.FacilityRead);

        group.MapPost("/", async (
                HttpContext context,
                FacilitySiteRequest request,
                IFacilitySiteAdministrationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.CreateAsync(
                    new(
                        request.Name,
                        request.Code,
                        request.SiteKind,
                        request.ParentSiteId,
                        request.TimeZoneId,
                        request.IsActive),
                    cancellationToken);

                if (result.IsSuccess && result.Value is not null)
                    context.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;

                return FacilityHttp.Created(
                    result,
                    "/api/v1/facility-sites",
                    site => site.Id);
            })
            .WithName("CreateFacilitySite")
            .RequireAuthorization(AuthorizationPolicies.FacilityWrite);

        group.MapPut("/{siteId:guid}", async (
                Guid siteId,
                HttpContext context,
                FacilitySiteRequest request,
                IFacilitySiteAdministrationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.UpdateAsync(
                    siteId,
                    new(
                        request.Name,
                        request.Code,
                        request.SiteKind,
                        request.ParentSiteId,
                        request.TimeZoneId,
                        request.IsActive),
                    cancellationToken);

                if (result.IsSuccess)
                    context.Items[AuditEventMiddleware.ResourceIdItemKey] = siteId;

                return FacilityHttp.From(result);
            })
            .WithName("UpdateFacilitySite")
            .RequireAuthorization(AuthorizationPolicies.FacilityWrite);

        group.MapPut("/{siteId:guid}/care-facilities/{careFacilityId:guid}", async (
                Guid siteId,
                Guid careFacilityId,
                HttpContext context,
                FacilitySiteCareFacilityRequest request,
                IFacilitySiteAdministrationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.LinkCareFacilityAsync(
                    siteId,
                    careFacilityId,
                    new(request.IsPrimary),
                    cancellationToken);

                if (result.IsSuccess)
                    context.Items[AuditEventMiddleware.ResourceIdItemKey] = siteId;

                return FacilityHttp.From(result);
            })
            .WithName("LinkFacilitySiteCareFacility")
            .RequireAuthorization(AuthorizationPolicies.FacilityWrite);

        // There is intentionally no DELETE endpoint. Sites and their associations
        // are retained until a separately approved lifecycle/migration policy exists.
        return endpoints;
    }
}

public sealed record FacilitySiteRequest(
    string? Name,
    string? Code,
    string? SiteKind,
    Guid? ParentSiteId,
    string? TimeZoneId,
    bool IsActive = true);

public sealed record FacilitySiteCareFacilityRequest(bool IsPrimary = false);
