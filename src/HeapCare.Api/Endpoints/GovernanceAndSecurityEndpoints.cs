using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Governance;

namespace HeapCare.Api;

public static class GovernanceAndSecurityEndpoints
{
    public static IEndpointRouteBuilder MapGovernanceAndSecurityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var gov = endpoints.MapGroup("/api/v1/governance")
            .WithTags("Governance, Security & Privacy")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        gov.MapGet("/entitlements", async (IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.ListEntitlementsAsync(ct)))
            .RequireAuthorization(AuthorizationPolicies.PlatformEntitlementRead);

        gov.MapPut("/entitlements", async (UpsertTenantEntitlementInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.UpsertEntitlementAsync(input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.PlatformEntitlementManage);

        gov.MapGet("/break-glass", async (IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.ListBreakGlassSessionsAsync(ct)))
            .RequireAuthorization(AuthorizationPolicies.SecurityBreakGlassManage);

        gov.MapPost("/break-glass", async (BreakGlassRequestInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.StartBreakGlassAsync(input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.SecurityBreakGlassManage);

        gov.MapPost("/break-glass/{sessionId:guid}/revoke", async (Guid sessionId, BreakGlassRevokeInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.RevokeBreakGlassAsync(sessionId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.SecurityBreakGlassManage);

        gov.MapGet("/access-reviews", async (IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.ListAccessReviewCampaignsAsync(ct)))
            .RequireAuthorization(AuthorizationPolicies.SecurityAccessReviewManage);

        gov.MapPost("/access-reviews", async (CreateAccessReviewCampaignInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.CreateAccessReviewCampaignAsync(input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.SecurityAccessReviewManage);

        gov.MapPost("/access-reviews/{campaignId:guid}/items/{itemId:guid}/decide", async (Guid campaignId, Guid itemId, DecideAccessReviewItemInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.DecideAccessReviewItemAsync(campaignId, itemId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.SecurityAccessReviewManage);

        gov.MapGet("/hospitals/{hospitalId:guid}/consents", async (Guid hospitalId, Guid? patientId, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.ListConsentsAsync(hospitalId, patientId, ct)))
            .RequireAuthorization(AuthorizationPolicies.PrivacyConsentManage);

        gov.MapPost("/hospitals/{hospitalId:guid}/consents", async (Guid hospitalId, RecordPrivacyConsentInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.RecordConsentAsync(hospitalId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.PrivacyConsentManage);

        gov.MapGet("/data-subject-requests", async (IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.ListDataSubjectRequestsAsync(ct)))
            .RequireAuthorization(AuthorizationPolicies.PrivacyDsrManage);

        gov.MapPost("/data-subject-requests", async (CreateDataSubjectRequestInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.CreateDataSubjectRequestAsync(input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.PrivacyDsrManage);

        gov.MapPost("/data-subject-requests/{requestId:guid}/decide", async (Guid requestId, DecideDataSubjectRequestInput input, ClaimsPrincipal user, IGovernanceAndSecurityService svc, CancellationToken ct) =>
            ToResult(await svc.DecideDataSubjectRequestAsync(requestId, input, Actor(user), ct)))
            .RequireAuthorization(AuthorizationPolicies.PrivacyDsrManage);

        return endpoints;
    }

    private static string Actor(ClaimsPrincipal user) =>
        user.FindFirstValue("sub") ?? user.Identity?.Name ?? "unknown";

    private static IResult ToResult<T>(GovernanceOpResult<T> res) =>
        res.IsSuccess
            ? (res.StatusCode == 201 ? Results.Created(string.Empty, res.Value) : Results.Ok(res.Value))
            : Results.Problem(title: "Governance operation failed", detail: res.Error, statusCode: res.StatusCode);
}
