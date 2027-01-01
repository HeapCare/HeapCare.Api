using HeapCare.Api.Security;
using HeapCare.Infrastructure.Notifications;
using HeapCare.Infrastructure.Payments;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Api;

public static class OperationsRoadmapEndpoints
{
    public static IEndpointRouteBuilder MapOperationsRoadmapEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hospitals/{hospitalId:guid}")
            .WithTags("Operations Roadmap")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/analytics/summary", async (
            Guid hospitalId,
            HeapCareDbContext db,
            CancellationToken ct,
            DateOnly? date = null) =>
        {
            var targetDate = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var startUtc = new DateTimeOffset(targetDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var endUtc = startUtc.AddDays(1);

            var queueCounts = await db.QueueEntries.AsNoTracking()
                .Where(q => q.HospitalId == hospitalId && q.QueueDateLocal == targetDate)
                .GroupBy(q => q.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(ct);

            var waiting = queueCounts.Where(x => x.Status == QueueEntryStatuses.Waiting).Sum(x => x.Count);
            var inProgress = queueCounts
                .Where(x => x.Status == QueueEntryStatuses.InProgress || x.Status == QueueEntryStatuses.Called)
                .Sum(x => x.Count);
            var completed = queueCounts.Where(x => x.Status == QueueEntryStatuses.Completed).Sum(x => x.Count);
            var totalPatientsToday = queueCounts.Sum(x => x.Count);

            var revenueCollected = await db.BillingPayments.AsNoTracking()
                .Where(p => p.HospitalId == hospitalId && p.PaidAtUtc >= startUtc && p.PaidAtUtc < endUtc)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

            var invoicedToday = await db.BillingInvoices.AsNoTracking()
                .Where(i => i.HospitalId == hospitalId && i.IssuedAtUtc >= startUtc && i.IssuedAtUtc < endUtc)
                .SumAsync(i => (decimal?)i.NetTotal, ct) ?? 0m;

            var revenuePending = Math.Max(0m, invoicedToday - revenueCollected);

            var waitSamples = await db.QueueEntries.AsNoTracking()
                .Where(q => q.HospitalId == hospitalId && q.QueueDateLocal == targetDate && q.CheckedInAtUtc != null && (q.StartedAtUtc != null || q.CalledAtUtc != null))
                .Select(q => new { q.CheckedInAtUtc, End = q.StartedAtUtc ?? q.CalledAtUtc })
                .ToListAsync(ct);

            var avgWaitMinutes = waitSamples.Count == 0
                ? 0
                : (int)Math.Round(waitSamples.Average(s => Math.Max(0, (s.End!.Value - s.CheckedInAtUtc!.Value).TotalMinutes)));

            var lowStockItems = await db.PharmacyStockLots.AsNoTracking()
                .Where(l => l.HospitalId == hospitalId && (l.QuantityOnHand - l.ReservedQuantity) <= 10)
                .CountAsync(ct);

            return Results.Ok(new HospitalAnalyticsSummaryDto(
                hospitalId,
                targetDate,
                totalPatientsToday,
                waiting,
                inProgress,
                completed,
                revenueCollected,
                revenuePending,
                AvgWaitMinutes: avgWaitMinutes,
                lowStockItems));
        })
        .WithName("GetHospitalAnalyticsSummary")
        .RequireAuthorization(AuthorizationPolicies.BillingReportRead);

        group.MapPost("/payments/razorpay/orders", async (
            Guid hospitalId,
            RazorpayOrderRequest request,
            IRazorpayOrderClient razorpay,
            CancellationToken ct) =>
        {
            if (request.AmountInr <= 0)
            {
                return Results.Problem(
                    title: "Invalid payment amount",
                    detail: "AmountInr must be greater than zero.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var result = await razorpay.CreateOrderAsync(request, ct);
            if (!result.Succeeded)
            {
                var status = string.Equals(result.Status, "NotConfigured", StringComparison.OrdinalIgnoreCase)
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status502BadGateway;
                return Results.Problem(
                    title: "Razorpay order unavailable",
                    detail: result.Status,
                    statusCode: status);
            }

            return Results.Ok(result);
        })
        .WithName("CreateRazorpayOrder")
        .RequireAuthorization(AuthorizationPolicies.BillingPaymentManage);

        group.MapPost("/notifications/whatsapp/send", async (
            Guid hospitalId,
            WhatsAppMessage message,
            IWhatsAppNotificationSender sender,
            CancellationToken ct) =>
        {
            var result = await sender.SendAsync(message, ct);
            if (!result.Succeeded)
            {
                var status = string.Equals(result.DeliveryStatus, "NotConfigured", StringComparison.OrdinalIgnoreCase)
                    ? StatusCodes.Status503ServiceUnavailable
                    : string.Equals(result.DeliveryStatus, "ValidationFailed", StringComparison.OrdinalIgnoreCase)
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status502BadGateway;
                return Results.Problem(
                    title: "WhatsApp notification failed",
                    detail: result.ErrorCode ?? result.DeliveryStatus,
                    statusCode: status);
            }

            return Results.Ok(result);
        })
        .WithName("SendWhatsAppNotification")
        .RequireAuthorization(AuthorizationPolicies.TenantMembershipManage);

        group.MapGet("/appointments/no-show-risk", async (
            Guid hospitalId,
            HeapCareDbContext db,
            CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var upcoming = await db.Appointments.AsNoTracking()
                .Where(a => a.HospitalId == hospitalId && a.SlotStartsAtUtc >= now && a.Status == "Booked")
                .OrderBy(a => a.SlotStartsAtUtc)
                .Take(50)
                .ToListAsync(ct);

            var patientIds = upcoming.Select(a => a.PatientId).Distinct().ToList();
            var priorNoShows = await db.Appointments.AsNoTracking()
                .Where(a => a.HospitalId == hospitalId && patientIds.Contains(a.PatientId) && a.Status == "NoShow")
                .GroupBy(a => a.PatientId)
                .Select(g => new { PatientId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PatientId, x => x.Count, ct);

            var items = upcoming.Select(a =>
            {
                var noShows = priorNoShows.GetValueOrDefault(a.PatientId, 0);
                var leadDays = Math.Max(0, (int)(a.SlotStartsAtUtc - now).TotalDays);
                var score = 10 + Math.Min(50, noShows * 20) + (leadDays >= 14 ? 20 : leadDays >= 7 ? 10 : 0);
                score = Math.Min(100, score);
                var level = score >= 60 ? "High" : score >= 35 ? "Medium" : "Low";
                return new AppointmentNoShowRiskDto(a.Id, a.DepartmentId, a.SlotStartsAtUtc, noShows, leadDays, score, level);
            }).ToList();

            return Results.Ok(items);
        })
        .WithName("GetAppointmentNoShowRisk")
        .RequireAuthorization(AuthorizationPolicies.AppointmentRead);

        return endpoints;
    }
}

public sealed record HospitalAnalyticsSummaryDto(
    Guid HospitalId,
    DateOnly Date,
    int TotalPatientsToday,
    int WaitingCount,
    int InProgressCount,
    int CompletedCount,
    decimal RevenueCollected,
    decimal RevenuePending,
    int AvgWaitMinutes,
    int LowStockItems);

public sealed record AppointmentNoShowRiskDto(
    Guid AppointmentId,
    Guid DepartmentId,
    DateTimeOffset SlotStartsAtUtc,
    int PriorNoShows,
    int LeadTimeDays,
    int RiskScore,
    string RiskLevel);
