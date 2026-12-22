using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Inpatient;

namespace HeapCare.Api;

public static class InpatientBedLifecycleEndpoints
{
    public static IEndpointRouteBuilder MapInpatientBedLifecycleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/inpatient/beds")
            .WithTags("Inpatient bed lifecycle")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/occupancy", async (Guid hospitalId, IInpatientBedLifecycleService service, CancellationToken ct) =>
        {
            var res = await service.GetWardOccupancySummaryAsync(hospitalId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("GetInpatientWardOccupancy")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedBoardRead);

        group.MapGet("/operational", async (Guid hospitalId, IInpatientBedLifecycleService service, CancellationToken ct,
            Guid? wardId = null, string? operationalStatus = null, int page = 1, int pageSize = 25) =>
        {
            var res = await service.ListOperationalBedsAsync(hospitalId, wardId, operationalStatus, new InpatientBedBoardPageRequest(page, pageSize), ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListInpatientOperationalBeds")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedBoardRead);

        group.MapPost("/{bedId:guid}/reserve", async (Guid hospitalId, Guid bedId, InpatientBedReservationInput request,
            ClaimsPrincipal user, IInpatientBedLifecycleService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.ReserveBedAsync(hospitalId, bedId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = bedId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ReserveInpatientBed")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedReserve);

        group.MapPost("/{bedId:guid}/release-reservation", async (Guid hospitalId, Guid bedId, InpatientBedReasonInput request,
            ClaimsPrincipal user, IInpatientBedLifecycleService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.ReleaseReservationAsync(hospitalId, bedId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = bedId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ReleaseInpatientBedReservation")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedReserve);

        group.MapPost("/{bedId:guid}/complete-cleaning", async (Guid hospitalId, Guid bedId, InpatientBedReasonInput request,
            ClaimsPrincipal user, IInpatientBedLifecycleService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CompleteCleaningAsync(hospitalId, bedId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = bedId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("CompleteInpatientBedCleaning")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedHousekeeping);

        group.MapPost("/{bedId:guid}/block", async (Guid hospitalId, Guid bedId, InpatientBedReasonInput request,
            ClaimsPrincipal user, IInpatientBedLifecycleService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.BlockBedAsync(hospitalId, bedId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = bedId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("BlockInpatientBed")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedBlockManage);

        group.MapPost("/{bedId:guid}/unblock", async (Guid hospitalId, Guid bedId, InpatientBedReasonInput request,
            ClaimsPrincipal user, IInpatientBedLifecycleService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.UnblockBedAsync(hospitalId, bedId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = bedId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("UnblockInpatientBed")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedBlockManage);

        group.MapPost("/{bedId:guid}/out-of-service", async (Guid hospitalId, Guid bedId, InpatientBedReasonInput request,
            ClaimsPrincipal user, IInpatientBedLifecycleService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.MarkOutOfServiceAsync(hospitalId, bedId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = bedId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("MarkInpatientBedOutOfService")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedBlockManage);

        group.MapPost("/{bedId:guid}/return-to-service", async (Guid hospitalId, Guid bedId, InpatientBedReasonInput request,
            ClaimsPrincipal user, IInpatientBedLifecycleService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.ReturnToServiceAsync(hospitalId, bedId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = bedId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ReturnInpatientBedToService")
          .RequireAuthorization(AuthorizationPolicies.InpatientBedBlockManage);

        return endpoints;
    }

    private static IResult Problem<T>(InpatientOperationResult<T> res) =>
        Results.Problem(title: "Inpatient bed lifecycle request failed", detail: res.Error, statusCode: res.StatusCode);

    private static InpatientActor GetActor(ClaimsPrincipal user) => new(
        user.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value ?? string.Empty,
        user.FindFirst("sub")?.Value ?? string.Empty);
}
