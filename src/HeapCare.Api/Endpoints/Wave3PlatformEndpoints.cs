using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Wave3;

namespace HeapCare.Api;

public static class Wave3PlatformEndpoints
{
    public static IEndpointRouteBuilder MapWave3PlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var hosp = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}")
            .WithTags("Wave 3 Finance, Quality, Safety & Analytics")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        hosp.MapGet("/insurance/claims", async (Guid hospitalId, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ListClaimsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.InsuranceManage);
        hosp.MapPost("/insurance/claims", async (Guid hospitalId, CreateInsuranceClaimInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.CreateClaimAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.InsuranceManage);
        hosp.MapPost("/insurance/claims/{claimId:guid}/decide", async (Guid hospitalId, Guid claimId, DecideInsuranceClaimInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.DecideClaimAsync(hospitalId, claimId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.InsuranceManage);

        hosp.MapGet("/accounting/journals", async (Guid hospitalId, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ListJournalEntriesAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.AccountingManage);
        hosp.MapPost("/accounting/journals", async (Guid hospitalId, PostGlJournalInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.PostJournalEntryAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.AccountingManage);

        hosp.MapGet("/quality/indicators", async (Guid hospitalId, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ListQualityIndicatorsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.QualityManage);
        hosp.MapPost("/quality/indicators", async (Guid hospitalId, RecordQualityIndicatorInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.RecordQualityIndicatorAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.QualityManage);

        hosp.MapGet("/safety/events", async (Guid hospitalId, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ListSafetyEventsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.SafetyManage);
        hosp.MapPost("/safety/events", async (Guid hospitalId, ReportSafetyEventInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ReportSafetyEventAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.SafetyManage);

        hosp.MapGet("/legal/records", async (Guid hospitalId, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ListMedicoLegalRecordsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.LegalManage);
        hosp.MapPost("/legal/records", async (Guid hospitalId, CreateMedicoLegalRecordInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.CreateMedicoLegalRecordAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.LegalManage);

        hosp.MapGet("/analytics/kpis", async (Guid hospitalId, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.GetHospitalKpiSummaryAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.AnalyticsRead);

        var tenant = endpoints.MapGroup("/api/v1/platform-ops")
            .WithTags("Wave 3 Workflow, Templates & Subscriptions")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        tenant.MapGet("/sla-rules", async (IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ListSlaRulesAsync(ct)))
            .RequireAuthorization(AuthorizationPolicies.WorkflowManage);
        tenant.MapPost("/sla-rules", async (CreateWorkflowSlaRuleInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.CreateSlaRuleAsync(input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.WorkflowManage);

        tenant.MapGet("/templates", async (IWave3PlatformService s, CancellationToken ct) => ToResult(await s.ListTemplatesAsync(ct)))
            .RequireAuthorization(AuthorizationPolicies.DocumentManage);
        tenant.MapPost("/templates", async (CreateDocumentTemplateInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.CreateTemplateAsync(input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.DocumentManage);

        tenant.MapGet("/subscription", async (IWave3PlatformService s, CancellationToken ct) => ToResult(await s.GetSubscriptionAsync(ct)))
            .RequireAuthorization(AuthorizationPolicies.SubscriptionManage);
        tenant.MapPut("/subscription", async (UpsertTenantSubscriptionInput input, ClaimsPrincipal u, IWave3PlatformService s, CancellationToken ct) => ToResult(await s.UpsertSubscriptionAsync(input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.SubscriptionManage);

        return endpoints;
    }

    private static string Actor(ClaimsPrincipal u) => u.FindFirstValue("sub") ?? u.Identity?.Name ?? "unknown";

    private static IResult ToResult<T>(Wave3Result<T> res) =>
        res.IsSuccess
            ? (res.StatusCode == 201 ? Results.Created(string.Empty, res.Value) : Results.Ok(res.Value))
            : Results.Problem(title: "Wave 3 operation failed", detail: res.Error, statusCode: res.StatusCode);
}
