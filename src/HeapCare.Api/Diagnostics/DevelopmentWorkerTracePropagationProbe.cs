using System.Diagnostics;
using HeapCare.Observability.Worker;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HeapCare.Api.Diagnostics;

/// <summary>
/// One-shot, synthetic-only worker used to verify W3C propagation from the
/// actual HeapCare API host. This is not a business job or durable queue.
/// </summary>
public sealed class DevelopmentWorkerTracePropagationProbe(
    ILogger<DevelopmentWorkerTracePropagationProbe> logger) : BackgroundService
{
    public const string ActivitySourceName = "HeapCare.Api.DevelopmentWorkerTraceProbe";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (stoppingToken.IsCancellationRequested)
            return Task.CompletedTask;

        using var producer = ActivitySource.StartActivity(
            "heapcare.worker-probe.publish",
            ActivityKind.Producer);

        if (producer is null)
        {
            logger.LogDebug("Development worker trace probe skipped because no ActivityListener is registered.");
            return Task.CompletedTask;
        }

        producer.SetTag("messaging.system", "in-memory-development-probe");
        producer.SetTag("messaging.destination.name", "development-worker-trace-probe");
        producer.SetTag("messaging.operation.type", "publish");

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        W3CTraceContextPropagator.Inject(Activity.Current, headers);

        var carrier = headers.Select(static header =>
            new KeyValuePair<string, string?>(header.Key, header.Value));

        using var consumer = W3CTraceContextPropagator.StartConsumerActivity(
            ActivitySource,
            "heapcare.worker-probe.process",
            carrier);

        consumer?.SetTag("messaging.system", "in-memory-development-probe");
        consumer?.SetTag("messaging.destination.name", "development-worker-trace-probe");
        consumer?.SetTag("messaging.operation.type", "process");

        logger.LogInformation("Development-only worker trace propagation probe completed.");
        return Task.CompletedTask;
    }
}
