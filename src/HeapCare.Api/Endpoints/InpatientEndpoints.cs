using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Inpatient;

namespace HeapCare.Api;

public static class InpatientEndpoints
{
    public static IEndpointRouteBuilder MapInpatientEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/ipd")
            .WithTags("IPD admissions")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapPost("/admissions", async (
            Guid hospitalId,
            InpatientAdmissionInput request,
            ClaimsPrincipal user,
            HttpContext httpContext,
            IInpatientService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAdmissionAsync(
                hospitalId, request, GetActor(user), cancellationToken);
            if (!result.IsSuccess)
            {
                return Results.Problem(
                    title: "IPD admission creation failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);
            }

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
            return Results.Created(
                $"/api/v1/hospitals/{hospitalId:D}/ipd/admissions/{result.Value.Id:D}",
                result.Value);
        })
        .WithName("CreateInpatientAdmission")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmit);

        group.MapGet("/admissions", async (
            Guid hospitalId,
            IInpatientService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25,
            string? status = null) =>
        {
            var result = await service.ListAsync(
                hospitalId,
                new InpatientAdmissionPageRequest(page, pageSize, status),
                cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD admission list could not be retrieved",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("ListInpatientAdmissions")
        .RequireAuthorization(AuthorizationPolicies.InpatientRead);

        group.MapGet("/beds", async (
            Guid hospitalId,
            IInpatientBedBoardService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 100) =>
        {
            var result = await service.ListAsync(
                hospitalId,
                new InpatientBedBoardPageRequest(page, pageSize),
                cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD bed occupancy could not be retrieved",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("ListInpatientBedBoard")
        .RequireAuthorization(AuthorizationPolicies.InpatientRead);

        group.MapGet("/admissions/{admissionId:guid}", async (
            Guid hospitalId,
            Guid admissionId,
            IInpatientService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.GetAsync(hospitalId, admissionId, cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD admission not found",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("GetInpatientAdmission")
        .RequireAuthorization(AuthorizationPolicies.InpatientRead);

        group.MapPost("/admissions/{admissionId:guid}/bed-placement", async (
            Guid hospitalId,
            Guid admissionId,
            InpatientBedLocation request,
            ClaimsPrincipal user,
            IInpatientService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.AssignBedAsync(
                hospitalId, admissionId, request, GetActor(user), cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD bed assignment failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("AssignInpatientBed")
        .RequireAuthorization(AuthorizationPolicies.InpatientBedAssign);

        group.MapPost("/admissions/{admissionId:guid}/bed-transfer", async (
            Guid hospitalId,
            Guid admissionId,
            InpatientBedTransferInput request,
            ClaimsPrincipal user,
            IInpatientService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.TransferBedAsync(
                hospitalId, admissionId, request, GetActor(user), cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD bed transfer failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("TransferInpatientBed")
        .RequireAuthorization(AuthorizationPolicies.InpatientBedTransfer);

        group.MapPost("/admissions/{admissionId:guid}/cancel", async (
            Guid hospitalId,
            Guid admissionId,
            InpatientAdmissionCancelInput request,
            ClaimsPrincipal user,
            IInpatientService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CancelAdmissionAsync(
                hospitalId, admissionId, request, GetActor(user), cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "IPD admission cancellation failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("CancelInpatientAdmission")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmissionCancel);

        group.MapPost("/admissions/{admissionId:guid}/discharge", async (
            Guid hospitalId,
            Guid admissionId,
            InpatientAdmissionDischargeInput request,
            ClaimsPrincipal user,
            IInpatientService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.DischargeAdmissionAsync(
                hospitalId, admissionId, request, GetActor(user), cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "IPD admission discharge failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("DischargeInpatientAdmission")
        .RequireAuthorization(AuthorizationPolicies.InpatientDischarge);

        group.MapPost("/admission-requests", async (
            Guid hospitalId,
            InpatientAdmissionRequestInput request,
            ClaimsPrincipal user,
            HttpContext httpContext,
            IInpatientAdmissionRequestService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAsync(
                hospitalId, request, GetActor(user), cancellationToken);
            if (!result.IsSuccess)
            {
                return Results.Problem(
                    title: "IPD admission request could not be submitted",
                    detail: result.Error,
                    statusCode: result.StatusCode);
            }

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
            return Results.Created(
                $"/api/v1/hospitals/{hospitalId:D}/ipd/admission-requests/{result.Value.Id:D}",
                result.Value);
        })
        .WithName("CreateInpatientAdmissionRequest")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmissionRequest);

        group.MapGet("/admission-requests", async (
            Guid hospitalId,
            ClaimsPrincipal user,
            IInpatientAdmissionRequestService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25,
            string? status = null,
            Guid? encounterId = null) =>
        {
            var result = await service.ListAsync(
                hospitalId,
                new InpatientAdmissionRequestPageRequest(page, pageSize, status, encounterId),
                GetActor(user),
                cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD admission requests could not be retrieved",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("ListInpatientAdmissionRequests")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmissionRequestRead);

        group.MapGet("/admission-requests/{requestId:guid}", async (
            Guid hospitalId,
            Guid requestId,
            ClaimsPrincipal user,
            IInpatientAdmissionRequestService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.GetAsync(
                hospitalId, requestId, GetActor(user), cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD admission request not found",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("GetInpatientAdmissionRequest")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmissionRequestRead);

        group.MapPost("/admission-requests/{requestId:guid}/approve", async (
            Guid hospitalId,
            Guid requestId,
            InpatientAdmissionRequestDecisionInput request,
            ClaimsPrincipal user,
            HttpContext httpContext,
            IInpatientAdmissionRequestService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ApproveAsync(
                hospitalId, requestId, request, GetActor(user), cancellationToken);
            if (!result.IsSuccess)
            {
                return Results.Problem(
                    title: "IPD admission request approval failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);
            }

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.AdmissionId ?? result.Value.Id;
            return Results.Ok(result.Value);
        })
        .WithName("ApproveInpatientAdmissionRequest")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmissionApprove);

        group.MapPost("/admission-requests/{requestId:guid}/reject", async (
            Guid hospitalId,
            Guid requestId,
            InpatientAdmissionRequestDecisionInput request,
            ClaimsPrincipal user,
            IInpatientAdmissionRequestService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.RejectAsync(
                hospitalId, requestId, request, GetActor(user), cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD admission request rejection failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("RejectInpatientAdmissionRequest")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmissionApprove);

        group.MapPost("/admission-requests/{requestId:guid}/cancel", async (
            Guid hospitalId,
            Guid requestId,
            InpatientAdmissionRequestDecisionInput request,
            ClaimsPrincipal user,
            IInpatientAdmissionRequestService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CancelAsync(
                hospitalId, requestId, request, GetActor(user), cancellationToken);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "IPD admission request cancellation failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("CancelInpatientAdmissionRequest")
        .RequireAuthorization(AuthorizationPolicies.InpatientAdmissionRequest);

        return endpoints;
    }

    private static InpatientActor GetActor(ClaimsPrincipal user) =>
        new(
            user.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value ?? string.Empty,
            user.FindFirst("sub")?.Value ?? string.Empty);
}
