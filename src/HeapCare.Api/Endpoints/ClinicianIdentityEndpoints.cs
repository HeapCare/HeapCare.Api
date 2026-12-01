using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Clinical;

namespace HeapCare.Api;

public static class ClinicianIdentityEndpoints
{
    public static IEndpointRouteBuilder MapClinicianIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/staff/{staffId:guid}/clinical")
            .WithTags("Clinician identity and privileges")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/identity-links", async (
            Guid staffId,
            IClinicianIdentityService service,
            CancellationToken ct) =>
                Results.Ok(await service.ListLinksAsync(staffId, ct)))
            .WithName("ListClinicianIdentityLinks")
            .RequireAuthorization(AuthorizationPolicies.ClinicianIdentityRead);

        group.MapPost("/identity-links", async (
            Guid staffId,
            ClinicianIdentityLinkCreateInput request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.RequestLinkAsync(
                new ClinicianIdentityLinkRequest(staffId, request.UserIdentityId, request.ReasonCode), ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Clinician identity link request failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
            return Results.Created(
                $"/api/v1/staff/{staffId:D}/clinical/identity-links/{result.Value.Id:D}",
                result.Value);
        })
        .WithName("RequestClinicianIdentityLink")
        .RequireAuthorization(AuthorizationPolicies.ClinicianIdentityLinkRequest);

        group.MapPost("/identity-links/{linkId:guid}/approve", async (
            Guid staffId,
            Guid linkId,
            ClinicianIdentityLinkReview request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.ApproveLinkAsync(staffId, linkId, request, ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Clinician identity link approval failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = linkId;
            return Results.Ok(result.Value);
        })
        .WithName("ApproveClinicianIdentityLink")
        .RequireAuthorization(AuthorizationPolicies.ClinicianIdentityLinkApprove);

        group.MapPost("/identity-links/{linkId:guid}/reject", async (
            Guid staffId,
            Guid linkId,
            ClinicianIdentityLinkReview request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.RejectLinkAsync(staffId, linkId, request, ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Clinician identity link rejection failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = linkId;
            return Results.Ok(result.Value);
        })
        .WithName("RejectClinicianIdentityLink")
        .RequireAuthorization(AuthorizationPolicies.ClinicianIdentityLinkApprove);

        group.MapPost("/identity-links/{linkId:guid}/revoke", async (
            Guid staffId,
            Guid linkId,
            ClinicianIdentityLinkReview request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.RevokeLinkAsync(staffId, linkId, request, ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Clinician identity link revocation failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = linkId;
            return Results.Ok(result.Value);
        })
        .WithName("RevokeClinicianIdentityLink")
        .RequireAuthorization(AuthorizationPolicies.ClinicianIdentityLinkApprove);

        group.MapGet("/credentials", async (
            Guid staffId,
            IClinicianIdentityService service,
            CancellationToken ct) =>
                Results.Ok(await service.ListEvidenceAsync(staffId, ct)))
            .WithName("ListProfessionalCredentialEvidence")
            .RequireAuthorization(AuthorizationPolicies.ClinicianCredentialRead);

        group.MapPost("/credentials", async (
            Guid staffId,
            CredentialEvidenceCreateInput request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.RegisterEvidenceAsync(
                new CredentialEvidenceRegisterRequest(
                    staffId,
                    request.EvidenceReference,
                    request.EvidenceType,
                    request.IssuingAuthority,
                    request.ValidFrom,
                    request.ValidUntil),
                ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Professional credential evidence registration failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
            return Results.Created(
                $"/api/v1/staff/{staffId:D}/clinical/credentials/{result.Value.Id:D}",
                result.Value);
        })
        .WithName("RegisterProfessionalCredentialEvidence")
        .RequireAuthorization(AuthorizationPolicies.ClinicianCredentialManage);

        group.MapPost("/credentials/{evidenceId:guid}/review", async (
            Guid staffId,
            Guid evidenceId,
            CredentialEvidenceReviewInput request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.ReviewEvidenceAsync(
                staffId,
                evidenceId,
                request.Verified,
                new CredentialEvidenceReviewRequest(request.ReasonCode),
                ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Professional credential evidence review failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = evidenceId;
            return Results.Ok(result.Value);
        })
        .WithName("ReviewProfessionalCredentialEvidence")
        .RequireAuthorization(AuthorizationPolicies.ClinicianCredentialManage);

        group.MapPost("/credentials/{evidenceId:guid}/revoke", async (
            Guid staffId,
            Guid evidenceId,
            CredentialEvidenceRevokeInput request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.RevokeEvidenceAsync(
                staffId,
                evidenceId,
                new CredentialEvidenceReviewRequest(request.ReasonCode),
                ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Professional credential evidence revocation failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = evidenceId;
            return Results.Ok(result.Value);
        })
        .WithName("RevokeProfessionalCredentialEvidence")
        .RequireAuthorization(AuthorizationPolicies.ClinicianCredentialManage);

        group.MapGet("/privileges", async (
            Guid staffId,
            IClinicianIdentityService service,
            CancellationToken ct) =>
                Results.Ok(await service.ListPrivilegesAsync(staffId, ct)))
            .WithName("ListClinicalPrivileges")
            .RequireAuthorization(AuthorizationPolicies.ClinicianPrivilegeRead);

        group.MapPost("/privileges", async (
            Guid staffId,
            ClinicalPrivilegeCreateInput request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.RequestPrivilegeAsync(
                new ClinicalPrivilegeRequest(
                    staffId,
                    request.HospitalId,
                    request.DepartmentId,
                    request.CapabilityCode,
                    request.EffectiveFrom,
                    request.EffectiveUntil,
                    request.ReasonCode),
                ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Clinical privilege request failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value!.Id;
            return Results.Created(
                $"/api/v1/staff/{staffId:D}/clinical/privileges/{result.Value.Id:D}",
                result.Value);
        })
        .WithName("RequestClinicalPrivilege")
        .RequireAuthorization(AuthorizationPolicies.ClinicianPrivilegeManage);

        group.MapPost("/privileges/{privilegeId:guid}/review", async (
            Guid staffId,
            Guid privilegeId,
            ClinicalPrivilegeReviewInput request,
            HttpContext httpContext,
            IClinicianIdentityService service,
            CancellationToken ct) =>
        {
            var result = await service.ReviewPrivilegeAsync(
                staffId,
                privilegeId,
                request.Status,
                new ClinicalPrivilegeReviewRequest(request.ReasonCode),
                ct);
            if (!result.IsSuccess)
                return Results.Problem(
                    title: "Clinical privilege review failed",
                    detail: result.Error,
                    statusCode: result.StatusCode);

            httpContext.Items[AuditEventMiddleware.ResourceIdItemKey] = privilegeId;
            return Results.Ok(result.Value);
        })
        .WithName("ReviewClinicalPrivilege")
        .RequireAuthorization(AuthorizationPolicies.ClinicianPrivilegeManage);

        return endpoints;
    }
}
