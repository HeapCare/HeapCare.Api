using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Wave4;

namespace HeapCare.Api;

public static class Wave4EcosystemEndpoints
{
    public static IEndpointRouteBuilder MapWave4EcosystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var g = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}")
            .WithTags("Wave 4 Ecosystem, Interop & Gated Modules")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        g.MapPost("/patients/mpi-merges", async (Guid hospitalId, CreateMpiMergeRequestInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.CreateMpiMergeAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.MpiMergeManage);
        g.MapPost("/patients/mpi-merges/{mergeId:guid}/review", async (Guid hospitalId, Guid mergeId, ReviewMpiMergeRequestInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.ReviewMpiMergeAsync(hospitalId, mergeId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.MpiMergeManage);

        g.MapGet("/appointments/waitlist", async (Guid hospitalId, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.ListWaitlistAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.WaitlistManage);
        g.MapPost("/appointments/waitlist", async (Guid hospitalId, CreateWaitlistEntryInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.CreateWaitlistAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.WaitlistManage);

        g.MapPost("/crm/communications", async (Guid hospitalId, CreateCommunicationLogInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.LogCommunicationAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.CommunicationManage);
        g.MapPost("/telemedicine/sessions", async (Guid hospitalId, CreateTelemedicineSessionInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.CreateTelemedicineSessionAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.TelemedicineManage);
        g.MapPost("/interoperability/messages", async (Guid hospitalId, CreateInteropMessageInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.QueueInteropMessageAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.InteropManage);

        g.MapPost("/hr/roster", async (Guid hospitalId, CreateHrRosterEntryInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.CreateHrRosterAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.HrRosterManage);
        g.MapPost("/portal/link-requests", async (Guid hospitalId, CreatePortalLinkRequestInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.CreatePortalLinkAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.PortalManage);
        g.MapPost("/ai/suggestions", async (Guid hospitalId, CreateAiAssistSuggestionInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.CreateAiSuggestionAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.AiAssistManage);
        g.MapPost("/ai/suggestions/{suggestionId:guid}/review", async (Guid hospitalId, Guid suggestionId, ReviewAiAssistSuggestionInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.ReviewAiSuggestionAsync(hospitalId, suggestionId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.AiAssistManage);
        g.MapPost("/iot/readings", async (Guid hospitalId, RecordIotDeviceReadingInput input, ClaimsPrincipal u, IWave4EcosystemService s, CancellationToken ct) => ToResult(await s.RecordIotReadingAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.IotTelemetryManage);

        return endpoints;
    }

    private static string Actor(ClaimsPrincipal u) => u.FindFirstValue("sub") ?? u.Identity?.Name ?? "unknown";

    private static IResult ToResult<T>(Wave4Result<T> res) =>
        res.IsSuccess
            ? (res.StatusCode == 201 ? Results.Created(string.Empty, res.Value) : Results.Ok(res.Value))
            : Results.Problem(title: "Wave 4 operation failed", detail: res.Error, statusCode: res.StatusCode);
}
