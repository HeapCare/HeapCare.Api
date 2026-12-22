using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Clinical;
using HeapCare.Application.Pharmacy;

namespace HeapCare.Api;

public static class PharmacyEndpoints
{
    public static IEndpointRouteBuilder MapPharmacyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/pharmacy")
            .WithTags("Pharmacy")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/handoffs", async (
            Guid hospitalId,
            IPharmacyService service,
            CancellationToken ct,
            string? status = null,
            string? eventType = null,
            string? search = null,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListHandoffsAsync(
                hospitalId,
                new PharmacyHandoffQuery(status, eventType, search, page, pageSize),
                ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy hand-offs lookup failed", result);
        })
        .WithName("ListPharmacyHandoffs")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxRead);

        group.MapGet("/inventory/lots", async (
            Guid hospitalId,
            IPharmacyService service,
            CancellationToken ct,
            Guid? medicationCatalogueItemId = null,
            string? status = null,
            string? search = null,
            bool includeDepleted = false,
            bool expiringSoonOnly = false,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListStockLotsAsync(
                hospitalId,
                new PharmacyStockLotQuery(
                    medicationCatalogueItemId, status, search, includeDepleted, expiringSoonOnly, page, pageSize),
                ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy inventory lookup failed", result);
        })
        .WithName("ListPharmacyStockLots")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInventoryRead);

        group.MapPost("/inventory/lots", async (
            Guid hospitalId,
            PharmacyStockLotCreateInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.ReceiveStockLotAsync(hospitalId, request, GetActor(user), ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/pharmacy/inventory/lots/{result.Value!.Id:D}", result.Value)
                : Problem("Pharmacy stock receipt failed", result);
        })
        .WithName("ReceivePharmacyStockLot")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInventoryManage);

        group.MapPost("/inventory/lots/{lotId:guid}/adjust", async (
            Guid hospitalId,
            Guid lotId,
            PharmacyStockLotAdjustInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.AdjustStockLotAsync(hospitalId, lotId, request, GetActor(user), ct);
            if (result.IsSuccess)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = lotId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy stock adjustment failed", result);
        })
        .WithName("AdjustPharmacyStockLot")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInventoryManage);

        group.MapPost("/inventory/lots/{lotId:guid}/quarantine", async (
            Guid hospitalId,
            Guid lotId,
            PharmacyStockLotQuarantineInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.QuarantineStockLotAsync(hospitalId, lotId, request, GetActor(user), ct);
            if (result.IsSuccess)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = lotId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy stock quarantine update failed", result);
        })
        .WithName("QuarantinePharmacyStockLot")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInventoryManage);

        group.MapPost("/inventory/lots/{lotId:guid}/wastage", async (
            Guid hospitalId,
            Guid lotId,
            PharmacyStockLotWastageInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.RecordLotWastageAsync(hospitalId, lotId, request, GetActor(user), ct);
            if (result.IsSuccess)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = lotId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy wastage recording failed", result);
        })
        .WithName("RecordPharmacyLotWastage")
        .RequireAuthorization(AuthorizationPolicies.PharmacyReturnManage);

        group.MapGet("/inventory/movements", async (
            Guid hospitalId,
            IPharmacyService service,
            CancellationToken ct,
            Guid? stockLotId = null,
            Guid? medicationCatalogueItemId = null,
            string? movementType = null,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListStockMovementsAsync(
                hospitalId,
                new PharmacyStockMovementQuery(stockLotId, medicationCatalogueItemId, movementType, page, pageSize),
                ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy stock movement lookup failed", result);
        })
        .WithName("ListPharmacyStockMovements")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInventoryRead);

        group.MapGet("/prescriptions/{prescriptionId:guid}/reservations", async (
            Guid hospitalId,
            Guid prescriptionId,
            IPharmacyService service,
            CancellationToken ct) =>
        {
            var result = await service.ListPrescriptionReservationsAsync(hospitalId, prescriptionId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy reservations lookup failed", result);
        })
        .WithName("ListPharmacyPrescriptionReservations")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxRead);

        group.MapPost("/prescriptions/{prescriptionId:guid}/reservations", async (
            Guid hospitalId,
            Guid prescriptionId,
            PharmacyStockReservationCreateInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.CreateReservationsAsync(hospitalId, prescriptionId, request, GetActor(user), ct);
            if (result.IsSuccess)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = prescriptionId;
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{prescriptionId:D}/reservations", result.Value)
                : Problem("Pharmacy stock reservation failed", result);
        })
        .WithName("CreatePharmacyStockReservation")
        .RequireAuthorization(AuthorizationPolicies.PharmacyDispenseManage);

        group.MapPost("/prescriptions/{prescriptionId:guid}/reservations/{reservationId:guid}/release", async (
            Guid hospitalId,
            Guid prescriptionId,
            Guid reservationId,
            PharmacyStockReservationReleaseInput? request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.ReleaseReservationAsync(
                hospitalId, prescriptionId, reservationId, request, GetActor(user), ct);
            if (result.IsSuccess)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = reservationId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy reservation release failed", result);
        })
        .WithName("ReleasePharmacyStockReservation")
        .RequireAuthorization(AuthorizationPolicies.PharmacyDispenseManage);

        group.MapGet("/prescriptions/{prescriptionId:guid}/interventions", async (
            Guid hospitalId,
            Guid prescriptionId,
            IPharmacyService service,
            CancellationToken ct) =>
        {
            var result = await service.ListInterventionsAsync(hospitalId, prescriptionId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy interventions lookup failed", result);
        })
        .WithName("ListPharmacyInterventions")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxRead);

        group.MapPost("/prescriptions/{prescriptionId:guid}/interventions", async (
            Guid hospitalId,
            Guid prescriptionId,
            PharmacyInterventionCreateInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.CreateInterventionAsync(hospitalId, prescriptionId, request, GetActor(user), ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/pharmacy/prescriptions/{prescriptionId:D}/interventions/{result.Value!.Id:D}", result.Value)
                : Problem("Pharmacy intervention recording failed", result);
        })
        .WithName("CreatePharmacyIntervention")
        .RequireAuthorization(AuthorizationPolicies.PharmacyDispenseManage);

        group.MapPost("/prescriptions/{prescriptionId:guid}/interventions/{interventionId:guid}/resolve", async (
            Guid hospitalId,
            Guid prescriptionId,
            Guid interventionId,
            PharmacyInterventionResolveInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.ResolveInterventionAsync(
                hospitalId, prescriptionId, interventionId, request, GetActor(user), ct);
            if (result.IsSuccess)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = interventionId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy intervention resolution failed", result);
        })
        .WithName("ResolvePharmacyIntervention")
        .RequireAuthorization(AuthorizationPolicies.PharmacyDispenseManage);

        group.MapGet("/prescriptions/{prescriptionId:guid}/dispenses", async (
            Guid hospitalId,
            Guid prescriptionId,
            IPharmacyService service,
            CancellationToken ct) =>
        {
            var result = await service.ListPrescriptionDispensesAsync(hospitalId, prescriptionId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy dispenses lookup failed", result);
        })
        .WithName("ListPharmacyPrescriptionDispenses")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxRead);

        group.MapPost("/prescriptions/{prescriptionId:guid}/dispenses", async (
            Guid hospitalId,
            Guid prescriptionId,
            PharmacyDispenseCreateInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.CreateDispenseAsync(hospitalId, prescriptionId, request, GetActor(user), ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            if (!result.IsSuccess)
                return Problem("Pharmacy dispense failed", result);
            return result.StatusCode == 201
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/pharmacy/dispenses/{result.Value!.Id:D}", result.Value)
                : Results.Ok(result.Value);
        })
        .WithName("CreatePharmacyDispense")
        .RequireAuthorization(AuthorizationPolicies.PharmacyDispenseManage);

        group.MapGet("/dispenses", async (
            Guid hospitalId,
            IPharmacyService service,
            CancellationToken ct,
            string? status = null,
            string? search = null,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListHospitalDispensesAsync(hospitalId, status, search, page, pageSize, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy dispenses lookup failed", result);
        })
        .WithName("ListPharmacyHospitalDispenses")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxRead);

        group.MapGet("/dispenses/{dispenseId:guid}", async (
            Guid hospitalId,
            Guid dispenseId,
            IPharmacyService service,
            CancellationToken ct) =>
        {
            var result = await service.GetDispenseAsync(hospitalId, dispenseId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy dispense not found", result);
        })
        .WithName("GetPharmacyDispense")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxRead);

        group.MapPost("/dispenses/{dispenseId:guid}/returns", async (
            Guid hospitalId,
            Guid dispenseId,
            PharmacyDispenseReturnCreateInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.CreateDispenseReturnAsync(hospitalId, dispenseId, request, GetActor(user), ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/pharmacy/dispenses/{dispenseId:D}/returns/{result.Value!.Id:D}", result.Value)
                : Problem("Pharmacy dispense return failed", result);
        })
        .WithName("CreatePharmacyDispenseReturn")
        .RequireAuthorization(AuthorizationPolicies.PharmacyReturnManage);

        group.MapGet("/recalls", async (
            Guid hospitalId,
            IPharmacyService service,
            CancellationToken ct,
            string? status = null,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListRecallsAsync(hospitalId, status, page, pageSize, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy batch recalls lookup failed", result);
        })
        .WithName("ListPharmacyBatchRecalls")
        .RequireAuthorization(AuthorizationPolicies.PharmacyRecallManage);

        group.MapPost("/recalls", async (
            Guid hospitalId,
            PharmacyBatchRecallCreateInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.InitiateRecallAsync(hospitalId, request, GetActor(user), ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/pharmacy/recalls/{result.Value!.Id:D}", result.Value)
                : Problem("Pharmacy batch recall initiation failed", result);
        })
        .WithName("InitiatePharmacyBatchRecall")
        .RequireAuthorization(AuthorizationPolicies.PharmacyRecallManage);

        group.MapGet("/recalls/{recallId:guid}/affected-dispenses", async (
            Guid hospitalId,
            Guid recallId,
            IPharmacyService service,
            CancellationToken ct) =>
        {
            var result = await service.GetRecallAffectedDispensesAsync(hospitalId, recallId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy recall traceability lookup failed", result);
        })
        .WithName("GetPharmacyRecallAffectedDispenses")
        .RequireAuthorization(AuthorizationPolicies.PharmacyRecallManage);

        group.MapPost("/recalls/{recallId:guid}/close", async (
            Guid hospitalId,
            Guid recallId,
            PharmacyBatchRecallCloseInput request,
            ClaimsPrincipal user,
            IPharmacyService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.CloseRecallAsync(hospitalId, recallId, request, GetActor(user), ct);
            if (result.IsSuccess)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = recallId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Problem("Pharmacy batch recall closure failed", result);
        })
        .WithName("ClosePharmacyBatchRecall")
        .RequireAuthorization(AuthorizationPolicies.PharmacyRecallManage);

        return endpoints;
    }

    private static IResult Problem<T>(string title, PharmacyResult<T> result) =>
        Results.Problem(title: title, detail: result.Error, statusCode: result.StatusCode);

    private static OpdEncounterActor GetActor(ClaimsPrincipal user) =>
        new(
            user.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value ?? string.Empty,
            user.FindFirst("sub")?.Value ?? string.Empty);
}
