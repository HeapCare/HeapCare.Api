using HeapCare.Api.Security;
using HeapCare.Application.Appointments;

namespace HeapCare.Api;

public static class AppointmentEndpoints
{
    public static IEndpointRouteBuilder MapAppointmentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}")
            .WithTags("Appointments and scheduling")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapPost("/availability-sessions", async (
            Guid hospitalId,
            AvailabilitySessionCreateInput request,
            IAppointmentSchedulingService service,
            CancellationToken ct) =>
        {
            var result = await service.CreateAvailabilityAsync(hospitalId, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/availability-sessions/{result.Value!.Id:D}", result.Value)
                : Results.Problem(title: "Availability session creation failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("CreateProviderAvailabilitySession")
        .RequireAuthorization(AuthorizationPolicies.AvailabilityManage);

        group.MapGet("/availability-sessions", async (
            Guid hospitalId,
            DateOnly date,
            IAppointmentSchedulingService service,
            CancellationToken ct,
            Guid? departmentId = null,
            int page = 1,
            int pageSize = 25) =>
        {
            var result = await service.ListAvailabilityAsync(hospitalId, date, departmentId, page, pageSize, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Availability search failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("ListProviderAvailabilitySessions")
        .RequireAuthorization(AuthorizationPolicies.AvailabilityRead);

        group.MapGet("/availability-sessions/{sessionId:guid}/slots", async (
            Guid hospitalId,
            Guid sessionId,
            IAppointmentSchedulingService service,
            CancellationToken ct) =>
        {
            var result = await service.GetSlotsAsync(hospitalId, sessionId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Availability slots not found", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("GetProviderAvailabilitySlots")
        .RequireAuthorization(AuthorizationPolicies.AvailabilityRead);

        group.MapPost("/appointments", async (
            Guid hospitalId,
            AppointmentBookInput request,
            IAppointmentSchedulingService service,
            CancellationToken ct) =>
        {
            var result = await service.BookAsync(hospitalId, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/appointments/{result.Value!.Id:D}", result.Value)
                : Results.Problem(title: "Appointment booking failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("BookAppointment")
        .RequireAuthorization(AuthorizationPolicies.AppointmentManage);

        group.MapGet("/appointments", async (
            Guid hospitalId, Guid departmentId, IAppointmentSchedulingService service, CancellationToken ct,
            DateOnly? date = null, DateOnly? fromDate = null, DateOnly? toDate = null,
            Guid? providerStaffId = null, string? status = null, int page = 1, int pageSize = 25) =>
        {
            if (date.HasValue && (fromDate.HasValue || toDate.HasValue))
                return Results.Problem(title: "Appointment listing failed", detail: "Use either the legacy date filter or a fromDate/toDate range, not both.", statusCode: 400);
            if (date.HasValue)
            {
                fromDate = date;
                toDate = date;
            }
            else if (!fromDate.HasValue || !toDate.HasValue)
            {
                return Results.Problem(title: "Appointment listing failed", detail: "Supply date or both fromDate and toDate filters.", statusCode: 400);
            }

            var result = await service.ListAppointmentsAsync(
                hospitalId, departmentId, fromDate!.Value, toDate!.Value, status, providerStaffId, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Appointment listing failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("ListAppointments")
        .RequireAuthorization(AuthorizationPolicies.AppointmentRead);

        group.MapGet("/appointments/{appointmentId:guid}", async (
            Guid hospitalId,
            Guid appointmentId,
            IAppointmentSchedulingService service,
            CancellationToken ct) =>
        {
            var result = await service.GetAppointmentAsync(hospitalId, appointmentId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Appointment not found", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("GetAppointment")
        .RequireAuthorization(AuthorizationPolicies.AppointmentRead);

        group.MapPost("/appointments/{appointmentId:guid}/cancel", async (
            Guid hospitalId,
            Guid appointmentId,
            IAppointmentSchedulingService service,
            CancellationToken ct) =>
        {
            var result = await service.CancelAsync(hospitalId, appointmentId, ct);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(title: "Appointment cancellation failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("CancelAppointment")
        .RequireAuthorization(AuthorizationPolicies.AppointmentManage);

        group.MapPost("/appointments/{appointmentId:guid}/reschedule", async (
            Guid hospitalId, Guid appointmentId, AppointmentBookInput request,
            IAppointmentQueueService service, CancellationToken ct) =>
        {
            var result = await service.RescheduleAsync(hospitalId, appointmentId, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Appointment rescheduling failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("RescheduleAppointment")
        .RequireAuthorization(AuthorizationPolicies.AppointmentManage);

        group.MapPost("/appointments/{appointmentId:guid}/check-in", async (
            Guid hospitalId, Guid appointmentId, IAppointmentQueueService service, CancellationToken ct) =>
        {
            var result = await service.CheckInAsync(hospitalId, appointmentId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Appointment check-in failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("CheckInAppointment")
        .RequireAuthorization(AuthorizationPolicies.QueueManage);

        group.MapPost("/queue/walk-ins", async (
            Guid hospitalId, WalkInCreateInput request, IAppointmentQueueService service, CancellationToken ct) =>
        {
            var result = await service.CreateWalkInAsync(hospitalId, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/hospitals/{hospitalId:D}/queue/{result.Value!.Id:D}", result.Value)
                : Results.Problem(title: "Walk-in registration failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("RegisterQueueWalkIn")
        .RequireAuthorization(AuthorizationPolicies.QueueManage);

        group.MapGet("/queue", async (
            Guid hospitalId, Guid departmentId, DateOnly date, IAppointmentQueueService service,
            CancellationToken ct, int page = 1, int pageSize = 25) =>
        {
            var result = await service.ListQueueAsync(hospitalId, departmentId, date, page, pageSize, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Queue not found", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("ListDepartmentQueue")
        .RequireAuthorization(AuthorizationPolicies.QueueRead);

        group.MapPost("/queue/{queueEntryId:guid}/{action}", async (
            Guid hospitalId, Guid queueEntryId, string action, QueueActionInput request,
            IAppointmentQueueService service, CancellationToken ct) =>
        {
            var result = await service.TransitionAsync(hospitalId, queueEntryId, action, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) :
                Results.Problem(title: "Queue transition failed", detail: result.Error, statusCode: result.StatusCode);
        })
        .WithName("TransitionQueueEntry")
        .RequireAuthorization(AuthorizationPolicies.QueueManage);

        return endpoints;
    }
}
