using System.Security.Claims;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.DiagnosticsAcute;

namespace HeapCare.Api;

public static class DiagnosticsAcuteEndpoints
{
    public static IEndpointRouteBuilder MapDiagnosticsAcuteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var g = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}")
            .WithTags("Diagnostics & Acute Care (M07/M10/M11/M12/M13/M15/M16)")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        // M12 LIS
        g.MapGet("/lis/orders", async (Guid hospitalId, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.ListLabOrdersAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.LisRead);
        g.MapPost("/lis/orders", async (Guid hospitalId, CreateLabOrderInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CreateLabOrderAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.LisManage);
        g.MapPost("/lis/orders/{orderId:guid}/collect", async (Guid hospitalId, Guid orderId, CollectLabSpecimenInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CollectLabSpecimenAsync(hospitalId, orderId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.LisManage);
        g.MapPost("/lis/orders/{orderId:guid}/verify", async (Guid hospitalId, Guid orderId, VerifyLabResultInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.VerifyLabResultAsync(hospitalId, orderId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.LisManage);

        // M13 RIS / PACS
        g.MapGet("/ris/orders", async (Guid hospitalId, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.ListImagingOrdersAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.RisRead);
        g.MapPost("/ris/orders", async (Guid hospitalId, CreateImagingOrderInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CreateImagingOrderAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.RisManage);
        g.MapPost("/ris/orders/{orderId:guid}/acquire", async (Guid hospitalId, Guid orderId, CompleteImagingAcquisitionInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CompleteImagingAcquisitionAsync(hospitalId, orderId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.RisManage);
        g.MapPost("/ris/orders/{orderId:guid}/verify", async (Guid hospitalId, Guid orderId, VerifyRadiologyReportInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.VerifyRadiologyReportAsync(hospitalId, orderId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.RisManage);

        // M15 Blood Bank
        g.MapGet("/blood-bank/units", async (Guid hospitalId, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.ListBloodUnitsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.BloodBankRead);
        g.MapPost("/blood-bank/units", async (Guid hospitalId, RegisterBloodUnitInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.RegisterBloodUnitAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.BloodBankManage);
        g.MapPost("/blood-bank/units/{unitId:guid}/crossmatch", async (Guid hospitalId, Guid unitId, CrossmatchBloodUnitInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CrossmatchBloodUnitAsync(hospitalId, unitId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.BloodBankManage);
        g.MapPost("/blood-bank/units/{unitId:guid}/issue", async (Guid hospitalId, Guid unitId, IssueBloodUnitInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.IssueBloodUnitAsync(hospitalId, unitId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.BloodBankManage);
        g.MapPost("/blood-bank/units/{unitId:guid}/reaction", async (Guid hospitalId, Guid unitId, TransfusionReactionInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.RecordTransfusionReactionAsync(hospitalId, unitId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.BloodBankManage);

        // M07 Emergency & Trauma
        g.MapGet("/emergency/visits", async (Guid hospitalId, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.ListEmergencyVisitsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.EmergencyRead);
        g.MapPost("/emergency/visits", async (Guid hospitalId, CreateEmergencyVisitInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CreateEmergencyVisitAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.EmergencyManage);
        g.MapPost("/emergency/visits/{visitId:guid}/disposition", async (Guid hospitalId, Guid visitId, UpdateEmergencyDispositionInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.UpdateEmergencyDispositionAsync(hospitalId, visitId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.EmergencyManage);

        // M10 OT Management
        g.MapGet("/ot/bookings", async (Guid hospitalId, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.ListOtBookingsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.OtRead);
        g.MapPost("/ot/bookings", async (Guid hospitalId, CreateOtBookingInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CreateOtBookingAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.OtManage);
        g.MapPost("/ot/bookings/{bookingId:guid}/checklist", async (Guid hospitalId, Guid bookingId, CompleteOtChecklistInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CompleteOtChecklistAsync(hospitalId, bookingId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.OtManage);
        g.MapPost("/ot/bookings/{bookingId:guid}/complete", async (Guid hospitalId, Guid bookingId, CompleteOtSurgeryInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CompleteOtSurgeryAsync(hospitalId, bookingId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.OtManage);

        // M11 ICU / CCU / HDU
        g.MapGet("/icu/stays", async (Guid hospitalId, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.ListIcuStaysAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.IcuRead);
        g.MapPost("/icu/stays", async (Guid hospitalId, CreateIcuStayInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CreateIcuStayAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.IcuManage);
        g.MapPost("/icu/stays/{stayId:guid}/flowsheet", async (Guid hospitalId, Guid stayId, RecordIcuFlowsheetInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.RecordIcuFlowsheetAsync(hospitalId, stayId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.IcuManage);

        // M16 Specialty & Allied Healthcare
        g.MapGet("/specialty/sessions", async (Guid hospitalId, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.ListSpecialtySessionsAsync(hospitalId, ct)))
            .RequireAuthorization(AuthorizationPolicies.SpecialtyRead);
        g.MapPost("/specialty/sessions", async (Guid hospitalId, CreateSpecialtySessionInput input, ClaimsPrincipal u, IDiagnosticsAndAcuteService s, CancellationToken ct) => ToResult(await s.CreateSpecialtySessionAsync(hospitalId, input, Actor(u), ct)))
            .RequireAuthorization(AuthorizationPolicies.SpecialtyManage);

        return endpoints;
    }

    private static string Actor(ClaimsPrincipal u) => u.FindFirstValue("sub") ?? u.Identity?.Name ?? "unknown";

    private static IResult ToResult<T>(DiagOpResult<T> res) =>
        res.IsSuccess
            ? (res.StatusCode == 201 ? Results.Created(string.Empty, res.Value) : Results.Ok(res.Value))
            : Results.Problem(title: "Diagnostics/Acute operation failed", detail: res.Error, statusCode: res.StatusCode);
}
