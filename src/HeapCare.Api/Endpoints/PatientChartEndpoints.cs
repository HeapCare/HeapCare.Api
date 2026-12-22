using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Clinical;

namespace HeapCare.Api;

public static class PatientChartEndpoints
{
    public static IEndpointRouteBuilder MapPatientChartEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}/clinical/patients/{patientId:guid}/chart")
            .WithTags("Patient chart")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/", async (Guid hospitalId, Guid patientId, IPatientChartService service, CancellationToken ct, string? category = null) =>
        {
            var res = await service.GetLongitudinalChartAsync(hospitalId, patientId, category, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("GetPatientLongitudinalChart")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartRead);

        group.MapGet("/allergies", async (Guid hospitalId, Guid patientId, IPatientChartService service, CancellationToken ct) =>
        {
            var res = await service.ListAllergiesAsync(hospitalId, patientId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListPatientAllergies")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartRead);

        group.MapPost("/allergies", async (Guid hospitalId, Guid patientId, PatientAllergyCreateInput request,
            ClaimsPrincipal user, IPatientChartService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateAllergyAsync(hospitalId, patientId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/allergies/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreatePatientAllergy")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        group.MapPost("/allergies/{allergyId:guid}/status", async (Guid hospitalId, Guid patientId, Guid allergyId,
            PatientAllergyStatusInput request, ClaimsPrincipal user, IPatientChartService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.UpdateAllergyStatusAsync(hospitalId, patientId, allergyId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = allergyId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("UpdatePatientAllergyStatus")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        group.MapGet("/problems", async (Guid hospitalId, Guid patientId, IPatientChartService service, CancellationToken ct) =>
        {
            var res = await service.ListProblemsAsync(hospitalId, patientId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListPatientProblems")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartRead);

        group.MapPost("/problems", async (Guid hospitalId, Guid patientId, PatientProblemCreateInput request,
            ClaimsPrincipal user, IPatientChartService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateProblemAsync(hospitalId, patientId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/problems/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreatePatientProblem")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        group.MapPost("/problems/{problemId:guid}/status", async (Guid hospitalId, Guid patientId, Guid problemId,
            PatientProblemStatusInput request, ClaimsPrincipal user, IPatientChartService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.UpdateProblemStatusAsync(hospitalId, patientId, problemId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = problemId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("UpdatePatientProblemStatus")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        group.MapGet("/medications", async (Guid hospitalId, Guid patientId, IPatientChartService service, CancellationToken ct) =>
        {
            var res = await service.ListMedicationHistoryAsync(hospitalId, patientId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListPatientMedicationHistory")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartRead);

        group.MapPost("/medications", async (Guid hospitalId, Guid patientId, PatientMedicationHistoryCreateInput request,
            ClaimsPrincipal user, IPatientChartService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.CreateMedicationHistoryAsync(hospitalId, patientId, request, GetActor(user), ct);
            if (res.IsSuccess && res.Value is not null) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value.Id;
            return res.IsSuccess ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/clinical/patients/{patientId:D}/chart/medications/{res.Value!.Id:D}", res.Value) : Problem(res);
        }).WithName("CreatePatientMedicationHistory")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        group.MapPost("/medications/{entryId:guid}/reconcile", async (Guid hospitalId, Guid patientId, Guid entryId,
            PatientMedicationReconcileInput request, ClaimsPrincipal user, IPatientChartService service, HttpContext ctx, CancellationToken ct) =>
        {
            var res = await service.ReconcileMedicationHistoryAsync(hospitalId, patientId, entryId, request, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = entryId;
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ReconcilePatientMedicationHistory")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        group.MapGet("/diagnoses", async (Guid hospitalId, Guid patientId, IPatientChartService svc, CancellationToken ct) =>
        {
            var res = await svc.ListStructuredDiagnosesAsync(hospitalId, patientId, ct);
            return res.IsSuccess ? Results.Ok(res.Value) : Problem(res);
        }).WithName("ListStructuredDiagnoses")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartRead);

        group.MapPost("/diagnoses", async (Guid hospitalId, Guid patientId, CreateStructuredDiagnosisInput input, ClaimsPrincipal user, HttpContext ctx, IPatientChartService svc, CancellationToken ct) =>
        {
            var res = await svc.CreateStructuredDiagnosisAsync(hospitalId, patientId, input, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value!.Id;
            return res.IsSuccess ? Results.Created(string.Empty, res.Value) : Problem(res);
        }).WithName("CreateStructuredDiagnosis")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        group.MapPost("/diagnoses/{diagnosisId:guid}/correct", async (Guid hospitalId, Guid patientId, Guid diagnosisId, CorrectStructuredDiagnosisInput input, ClaimsPrincipal user, HttpContext ctx, IPatientChartService svc, CancellationToken ct) =>
        {
            var res = await svc.CorrectStructuredDiagnosisAsync(hospitalId, patientId, diagnosisId, input, GetActor(user), ct);
            if (res.IsSuccess) ctx.Items[AuditEventMiddleware.ResourceIdItemKey] = res.Value!.Id;
            return res.IsSuccess ? Results.Created(string.Empty, res.Value) : Problem(res);
        }).WithName("CorrectStructuredDiagnosis")
          .RequireAuthorization(AuthorizationPolicies.ClinicalChartManage);

        return endpoints;
    }

    private static IResult Problem<T>(PatientChartResult<T> res) =>
        Results.Problem(title: "Patient chart request failed", detail: res.Error, statusCode: res.StatusCode);

    private static PatientChartActor GetActor(ClaimsPrincipal user) => new(
        user.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value ?? string.Empty,
        user.FindFirst("sub")?.Value ?? string.Empty);
}
