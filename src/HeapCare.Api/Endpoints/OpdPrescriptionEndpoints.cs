using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Clinical;

namespace HeapCare.Api;

public static class OpdPrescriptionEndpoints
{
    public static IEndpointRouteBuilder MapOpdPrescriptionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}")
            .WithTags("OPD prescriptions")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/medications/catalogue", async (
            Guid hospitalId,
            IOpdPrescriptionService service,
            CancellationToken ct,
            string? search = null,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListMedicationCatalogueAsync(hospitalId, search, page, pageSize, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Medication catalogue search failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("ListMedicationCatalogue")
        .RequireAuthorization(AuthorizationPolicies.MedicationCatalogueRead);

        group.MapPost("/medications/catalogue", async (
            Guid hospitalId,
            MedicationCatalogueCreateInput request,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.CreateMedicationCatalogueItemAsync(hospitalId, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/medications/catalogue/{result.Value!.Id:D}", result.Value)
                : Results.Problem(title: "Medication catalogue creation failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("CreateMedicationCatalogueItem")
        .RequireAuthorization(AuthorizationPolicies.MedicationCatalogueManage);

        group.MapPost("/medications/catalogue/{itemId:guid}/deactivate", async (
            Guid hospitalId,
            Guid itemId,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.DeactivateMedicationCatalogueItemAsync(hospitalId, itemId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Medication catalogue deactivation failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("DeactivateMedicationCatalogueItem")
        .RequireAuthorization(AuthorizationPolicies.MedicationCatalogueManage);

        group.MapPost("/opd/prescriptions", async (
            Guid hospitalId,
            OpdPrescriptionCreateInput request,
            ClaimsPrincipal user,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.CreateDraftAsync(hospitalId, request, GetActor(user), ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/opd/prescriptions/{result.Value!.Id:D}", result.Value)
                : Results.Problem(title: "OPD prescription draft creation failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("CreateOpdPrescriptionDraft")
        .RequireAuthorization(AuthorizationPolicies.PrescriptionManage);

        group.MapGet("/opd/prescriptions/{prescriptionId:guid}", async (
            Guid hospitalId,
            Guid prescriptionId,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.GetAsync(hospitalId, prescriptionId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "OPD prescription not found", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("GetOpdPrescription")
        .RequireAuthorization(AuthorizationPolicies.PrescriptionRead);

        group.MapGet("/opd/encounters/{encounterId:guid}/prescriptions", async (
            Guid hospitalId,
            Guid encounterId,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.ListForEncounterAsync(hospitalId, encounterId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "OPD prescriptions not found", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("ListOpdPrescriptionsForEncounter")
        .RequireAuthorization(AuthorizationPolicies.PrescriptionRead);

        group.MapPut("/opd/prescriptions/{prescriptionId:guid}", async (
            Guid hospitalId,
            Guid prescriptionId,
            OpdPrescriptionDraftUpdateInput request,
            ClaimsPrincipal user,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.UpdateDraftAsync(hospitalId, prescriptionId, request, GetActor(user), ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "OPD prescription draft update failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("UpdateOpdPrescriptionDraft")
        .RequireAuthorization(AuthorizationPolicies.PrescriptionManage);

        group.MapPost("/opd/prescriptions/{prescriptionId:guid}/sign", async (
            Guid hospitalId,
            Guid prescriptionId,
            ClaimsPrincipal user,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.SignAsync(hospitalId, prescriptionId, GetActor(user), ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "OPD prescription signing failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("SignOpdPrescription")
        .RequireAuthorization(AuthorizationPolicies.PrescriptionSign);

        group.MapPost("/opd/prescriptions/{prescriptionId:guid}/cancel", async (
            Guid hospitalId,
            Guid prescriptionId,
            OpdPrescriptionCancelInput request,
            ClaimsPrincipal user,
            IOpdPrescriptionService service,
            CancellationToken ct) =>
        {
            var result = await service.CancelAsync(hospitalId, prescriptionId, request, GetActor(user), ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "OPD prescription cancellation failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("CancelOpdPrescription")
        .RequireAuthorization(AuthorizationPolicies.PrescriptionCancel);

        group.MapPost("/opd/prescriptions/{prescriptionId:guid}/pharmacy-handoffs/{handoffId:guid}/acknowledge", async (
            Guid hospitalId,
            Guid prescriptionId,
            Guid handoffId,
            ClaimsPrincipal user,
            IOpdPrescriptionService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.AcknowledgePharmacyHandoffAsync(
                hospitalId, prescriptionId, handoffId, GetActor(user), ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = handoffId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Pharmacy hand-off acknowledgement failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("AcknowledgePharmacyHandoff")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxManage);

        group.MapPost("/opd/prescriptions/{prescriptionId:guid}/pharmacy-handoffs/{handoffId:guid}/reject", async (
            Guid hospitalId,
            Guid prescriptionId,
            Guid handoffId,
            OpdPrescriptionHandoffDecisionInput request,
            ClaimsPrincipal user,
            IOpdPrescriptionService service,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await service.RejectPharmacyHandoffAsync(
                hospitalId, prescriptionId, handoffId, request, GetActor(user), ct);
            if (result.IsSuccess && result.Value is not null)
                httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = handoffId;
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Pharmacy hand-off rejection failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("RejectPharmacyHandoff")
        .RequireAuthorization(AuthorizationPolicies.PharmacyInboxManage);

        group.MapGet("/opd/patients/{patientId:guid}/prescriptions", async (
            Guid hospitalId,
            Guid patientId,
            IOpdPrescriptionService service,
            CancellationToken ct,
            Guid? departmentId = null,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListPatientHistoryAsync(
                hospitalId,
                patientId,
                new OpdPrescriptionHistoryQuery(departmentId, page, pageSize),
                ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(
                    title: "Patient prescription history not found",
                    detail: result.Error,
                    statusCode: result.StatusCode);
        })
        .WithName("ListPatientPrescriptionHistory")
        .RequireAuthorization(
            AuthorizationPolicies.PrescriptionRead,
            AuthorizationPolicies.PatientIdentityRead);

        return endpoints;
    }

    private static OpdEncounterActor GetActor(ClaimsPrincipal user) =>
        new(
            user.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value ?? string.Empty,
            user.FindFirst("sub")?.Value ?? string.Empty);
}
