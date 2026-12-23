using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Governance;
using Microsoft.AspNetCore.Mvc;

namespace HeapCare.Api.Endpoints;

public static class PreCommercialGovernanceEndpoints
{
    public static IEndpointRouteBuilder MapPreCommercialGovernanceEndpoints(this IEndpointRouteBuilder app)
    {
        var gov = app.MapGroup("/api/v1/governance")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization(AuthorizationPolicies.TenantMembershipManage);

        gov.MapGet("/approvals", async (IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.ListApprovalsAsync(ct)));

        gov.MapPut("/approvals", async (UpsertGovernanceApprovalInput input, ClaimsPrincipal user, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.UpsertApprovalAsync(input, Actor(user), ct)));

        gov.MapGet("/approvals/{approvalId}/audits", async (string approvalId, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.ListApprovalAuditsAsync(approvalId, ct)));

        gov.MapGet("/approvals/{approvalId}/validate", async (string approvalId, [FromQuery] string scope, [FromQuery] Guid? hospitalId, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.ValidateApprovalActiveAsync(approvalId, scope, hospitalId, ct)));

        gov.MapGet("/terminology-licenses", async (IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.ListTerminologyLicensesAsync(ct)));

        gov.MapPut("/terminology-licenses", async (UpsertTerminologyLicenseInput input, ClaimsPrincipal user, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.UpsertTerminologyLicenseAsync(input, Actor(user), ct)));

        gov.MapGet("/privacy-notices", async (IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.ListPrivacyNoticesAsync(ct)));

        gov.MapPut("/privacy-notices", async (UpsertPrivacyNoticeTemplateInput input, ClaimsPrincipal user, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.UpsertPrivacyNoticeAsync(input, Actor(user), ct)));

        gov.MapGet("/retention-rules", async (IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.ListRetentionRulesAsync(ct)));

        gov.MapPut("/retention-rules", async (UpsertRetentionPolicyRuleInput input, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.UpsertRetentionRuleAsync(input, ct)));

        gov.MapGet("/kms/metadata", (IKeyManagementService kms) =>
            Results.Ok(kms.GetActiveEnvelopeMetadata()));

        gov.MapGet("/kms/events", async (IKeyManagementService kms, CancellationToken ct) =>
            ToResult(await kms.ListKeyEventsAsync(ct)));

        gov.MapPost("/kms/events", async (RecordKeyCustodyEventInput input, ClaimsPrincipal user, IKeyManagementService kms, CancellationToken ct) =>
            ToResult(await kms.RecordKeyEventAsync(input, Actor(user), ct)));

        var hosp = app.MapGroup("/api/v1/hospitals/{hospitalId:guid}/governance")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization(AuthorizationPolicies.TenantMembershipManage);

        hosp.MapGet("/ipd-policy", async (Guid hospitalId, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.GetHospitalIpdPolicyAsync(hospitalId, ct)));

        hosp.MapPut("/ipd-policy", async (Guid hospitalId, UpsertHospitalIpdPolicyInput input, ClaimsPrincipal user, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.UpsertHospitalIpdPolicyAsync(hospitalId, input, Actor(user), ct)));

        hosp.MapGet("/retention/dry-run", async (Guid hospitalId, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.RunRetentionDryRunAsync(hospitalId, ct)));

        hosp.MapPost("/retention/disposals", async (Guid hospitalId, CreateRetentionDisposalInput input, ClaimsPrincipal user, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.RequestRetentionDisposalAsync(hospitalId, input, Actor(user), ct)));

        hosp.MapPost("/retention/disposals/{requestId:guid}/decide", async (Guid hospitalId, Guid requestId, DecideRetentionDisposalInput input, ClaimsPrincipal user, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.DecideRetentionDisposalAsync(hospitalId, requestId, input, Actor(user), ct)));

        hosp.MapGet("/tax-profile", async (Guid hospitalId, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.GetHospitalTaxProfileAsync(hospitalId, ct)));

        hosp.MapPut("/tax-profile", async (Guid hospitalId, UpsertHospitalTaxProfileInput input, ClaimsPrincipal user, IPreCommercialGovernanceService svc, CancellationToken ct) =>
            ToResult(await svc.UpsertHospitalTaxProfileAsync(hospitalId, input, Actor(user), ct)));

        return app;
    }

    private static string Actor(ClaimsPrincipal user) =>
        user.FindFirst("sub")?.Value ?? user.Identity?.Name ?? "unknown";

    private static IResult ToResult<T>(GovernanceOperationResult<T> r) =>
        r.StatusCode switch
        {
            200 => Results.Ok(r.Value),
            201 => Results.Created(string.Empty, r.Value),
            _ => Results.Problem(statusCode: r.StatusCode, title: r.ErrorCode, detail: r.ErrorMessage)
        };
}
