using System.Collections.Concurrent;
using System.Diagnostics;
using HeapCare.Api.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HeapCare.UnitTests.Diagnostics;

public sealed class DevelopmentWorkerTracePropagationProbeTests
{
    [Fact]
    public void Registration_IsDisabledByDefault()
    {
        var services = new ServiceCollection();
        services.AddDevelopmentWorkerTracePropagationProbe(
            new ConfigurationBuilder().Build(),
            new TestHostEnvironment(Environments.Development));

        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
    }

    [Fact]
    public void Registration_IsOptInAndDevelopmentOnly()
    {
        var services = new ServiceCollection();
        services.AddDevelopmentWorkerTracePropagationProbe(
            CreateConfiguration(enabled: true),
            new TestHostEnvironment(Environments.Development));

        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
    }

    [Fact]
    public void Registration_RejectsNonDevelopmentEnvironment()
    {
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() =>
            services.AddDevelopmentWorkerTracePropagationProbe(
                CreateConfiguration(enabled: true),
                new TestHostEnvironment(Environments.Production)));
    }

    [Fact]
    public async Task Worker_PropagatesProducerTraceContextToConsumerActivity()
    {
        var activities = new ConcurrentDictionary<string, ActivitySnapshot>(StringComparer.Ordinal);

        using var listener = new ActivityListener
        {
            ShouldListenTo = source => string.Equals(
                source.Name,
                DevelopmentWorkerTracePropagationProbe.ActivitySourceName,
                StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                activities[activity.OperationName] = new ActivitySnapshot(
                    activity.TraceId,
                    activity.SpanId,
                    activity.ParentSpanId,
                    activity.Kind,
                    activity.Parent is null,
                    activity.Tags.Select(tag => new KeyValuePair<string, string?>(tag.Key, tag.Value)).ToArray(),
                    activity.Baggage.Select(item => item.Key).ToArray());
            }
        };
        ActivitySource.AddActivityListener(listener);

        using var loggerFactory = LoggerFactory.Create(_ => { });
        var worker = new DevelopmentWorkerTracePropagationProbe(
            loggerFactory.CreateLogger<DevelopmentWorkerTracePropagationProbe>());

        await worker.StartAsync(CancellationToken.None);
        if (worker.ExecuteTask is not null)
            await worker.ExecuteTask;
        await worker.StopAsync(CancellationToken.None);

        Assert.True(activities.TryGetValue("heapcare.worker-probe.publish", out var producer));
        Assert.True(activities.TryGetValue("heapcare.worker-probe.process", out var consumer));
        Assert.Equal(ActivityKind.Producer, producer!.Kind);
        Assert.Equal(ActivityKind.Consumer, consumer!.Kind);
        Assert.Equal(producer.TraceId, consumer.TraceId);
        Assert.Equal(producer.SpanId, consumer.ParentSpanId);
        Assert.True(consumer.HasRemoteParent);

        Assert.Empty(producer.BaggageKeys);
        Assert.Empty(consumer.BaggageKeys);
        Assert.DoesNotContain(consumer.Tags, tag =>
            (tag.Key + tag.Value).Contains("patient", StringComparison.OrdinalIgnoreCase));
    }

    private static IConfiguration CreateConfiguration(bool enabled) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Diagnostics:EnableWorkerTraceProbe"] = enabled.ToString()
            })
            .Build();

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "HeapCare.UnitTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed record ActivitySnapshot(
        ActivityTraceId TraceId,
        ActivitySpanId SpanId,
        ActivitySpanId ParentSpanId,
        ActivityKind Kind,
        bool HasRemoteParent,
        IReadOnlyList<KeyValuePair<string, string?>> Tags,
        IReadOnlyList<string> BaggageKeys);
}
