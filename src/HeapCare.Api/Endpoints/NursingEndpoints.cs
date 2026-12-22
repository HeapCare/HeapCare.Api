using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Nursing;

namespace HeapCare.Api;

public static class NursingEndpoints
{
    public static IEndpointRouteBuilder MapNursingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/nursing")
            .WithTags("Nursing and MAR")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/census", async (Guid hospitalId, INursingService service, CancellationToken ct, Guid? wardId = null) =>
        {
            var res = await service.ListAdmissionsCensusAsync(hospitalId, wardId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListNursingCensus")
          .RequireAuthorization(AuthorizationPolicies.NursingCareRead);

        group.MapGet("/admissions/{admissionId:guid}/workspace", async (Guid hospitalId, Guid admissionId, INursingService service, CancellationToken ct) =>
        {
            var res = await service.GetAdmissionWorkspaceAsync(hospitalId, admissionId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("GetNursingAdmissionWorkspace")
          .RequireAuthorization(AuthorizationPolicies.NursingCareRead);

        group.MapGet("/admissions/{admissionId:guid}/assessments", async (Guid hospitalId, Guid admissionId, INursingService service, CancellationToken ct) =>
        {
            var res = await service.ListAssessmentsAsync(hospitalId, admissionId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListNursingAssessments")
          .RequireAuthorization(AuthorizationPolicies.NursingCareRead);

        group.MapPost("/admissions/{admissionId:guid}/assessments", async (Guid hospitalId, Guid admissionId, NursingAssessmentCreateInput request,
            ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateAssessmentAsync(hospitalId, admissionId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/assessments/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreateNursingAssessment")
          .RequireAuthorization(AuthorizationPolicies.NursingCareManage);

        group.MapPost("/admissions/{admissionId:guid}/care-plans", async (Guid hospitalId, Guid admissionId, NursingCarePlanCreateInput request,
            ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateCarePlanAsync(hospitalId, admissionId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/care-plans/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreateNursingCarePlan")
          .RequireAuthorization(AuthorizationPolicies.NursingCareManage);

        group.MapPost("/admissions/{admissionId:guid}/tasks", async (Guid hospitalId, Guid admissionId, NursingTaskCreateInput request,
            ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateTaskAsync(hospitalId, admissionId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/tasks/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreateNursingTask")
          .RequireAuthorization(AuthorizationPolicies.NursingCareManage);

        group.MapPost("/admissions/{admissionId:guid}/tasks/{taskId:guid}/transition", async (Guid hospitalId, Guid admissionId, Guid taskId,
            NursingTaskTransitionInput request, ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.TransitionTaskAsync(hospitalId, admissionId, taskId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = taskId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("TransitionNursingTask")
          .RequireAuthorization(AuthorizationPolicies.NursingCareManage);

        group.MapGet("/admissions/{admissionId:guid}/flowsheets", async (Guid hospitalId, Guid admissionId, INursingService service, CancellationToken ct) =>
        {
            var res = await service.ListFlowsheetsAsync(hospitalId, admissionId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListNursingFlowsheets")
          .RequireAuthorization(AuthorizationPolicies.NursingCareRead);

        group.MapPost("/admissions/{admissionId:guid}/flowsheets", async (Guid hospitalId, Guid admissionId, NursingFlowsheetCreateInput request,
            ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateFlowsheetAsync(hospitalId, admissionId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/flowsheets/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreateNursingFlowsheet")
          .RequireAuthorization(AuthorizationPolicies.NursingCareManage);

        group.MapGet("/admissions/{admissionId:guid}/handovers", async (Guid hospitalId, Guid admissionId, INursingService service, CancellationToken ct) =>
        {
            var res = await service.ListHandoversAsync(hospitalId, admissionId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListNursingShiftHandovers")
          .RequireAuthorization(AuthorizationPolicies.NursingCareRead);

        group.MapPost("/admissions/{admissionId:guid}/handovers", async (Guid hospitalId, Guid admissionId, NursingShiftHandoverCreateInput request,
            ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateHandoverAsync(hospitalId, admissionId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/handovers/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreateNursingShiftHandover")
          .RequireAuthorization(AuthorizationPolicies.NursingCareManage);

        group.MapPost("/admissions/{admissionId:guid}/handovers/{handoverId:guid}/acknowledge", async (Guid hospitalId, Guid admissionId, Guid handoverId,
            NursingShiftHandoverAckInput? request, ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.AcknowledgeHandoverAsync(hospitalId, admissionId, handoverId, request ?? new NursingShiftHandoverAckInput(null), GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = handoverId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("AcknowledgeNursingShiftHandover")
          .RequireAuthorization(AuthorizationPolicies.NursingCareManage);

        group.MapGet("/admissions/{admissionId:guid}/mar", async (Guid hospitalId, Guid admissionId, INursingService service, CancellationToken ct) =>
        {
            var res = await service.ListMarEntriesAsync(hospitalId, admissionId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListNursingMarEntries")
          .RequireAuthorization(AuthorizationPolicies.NursingCareRead);

        group.MapPost("/admissions/{admissionId:guid}/mar", async (Guid hospitalId, Guid admissionId, NursingMarCreateInput request,
            ClaimsPrincipal user, INursingService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.RecordMarEntryAsync(hospitalId, admissionId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/nursing/admissions/{admissionId:D}/mar/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("RecordNursingMarEntry")
          .RequireAuthorization(AuthorizationPolicies.NursingMarManage);

        return endpoints;
    }

    private static IResult Problem<T>(NursingOperationResult<T> res) =>
        Results.Problem(title: "Nursing operation failed", detail: res.Error, statusCode: res.StatusCode);

    private static NursingActor GetActor(ClaimsPrincipal user) => new(
        user.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value ?? string.Empty,
        user.FindFirst("sub")?.Value ?? string.Empty);
}
