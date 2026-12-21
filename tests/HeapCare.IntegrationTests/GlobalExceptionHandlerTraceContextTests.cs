using System.Diagnostics;
using System.Text.Json;
using HeapCare.Api.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HeapCare.IntegrationTests;

public sealed class GlobalExceptionHandlerTraceContextTests
{
    [Fact]
    public async Task ProblemDetails_Uses_The_W3C_TraceId_And_Separate_CorrelationId()
    {
        var previousActivity = Activity.Current;
        var activity = new Activity("http.server").SetIdFormat(ActivityIdFormat.W3C);
        activity.Start();

        try
        {
            using var services = new ServiceCollection()
                .AddLogging()
                .AddProblemDetails(options =>
                    options.CustomizeProblemDetails = RequestDiagnosticContext.Customize)
                .BuildServiceProvider();

            var context = CreateContext(services, "correlation-123");
            using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace));
            var handler = new GlobalExceptionHandler(
                loggerFactory.CreateLogger<GlobalExceptionHandler>(),
                new TestHostEnvironment("Production"));

            var handled = await handler.TryHandleAsync(
                context,
                new InvalidOperationException("sensitive failure detail"),
                CancellationToken.None);

            Assert.True(handled);
            var response = await ReadProblemDetailsAsync(context.Response.Body);
            Assert.Equal(activity.TraceId.ToHexString(), response.GetProperty("traceId").GetString());
            Assert.Equal("correlation-123", response.GetProperty("correlationId").GetString());
            Assert.NotEqual(
                response.GetProperty("traceId").GetString(),
                response.GetProperty("correlationId").GetString());
            Assert.False(response.TryGetProperty("detail", out var detail) &&
                         detail.GetString() == "sensitive failure detail");
        }
        finally
        {
            activity.Stop();
            Activity.Current = previousActivity;
        }
    }

    [Fact]
    public async Task ProblemDetails_Does_Not_Mislabel_CorrelationId_When_No_W3C_Activity_Exists()
    {
        var previousActivity = Activity.Current;
        Activity.Current = null;

        try
        {
            using var services = new ServiceCollection()
                .AddLogging()
                .AddProblemDetails(options =>
                    options.CustomizeProblemDetails = RequestDiagnosticContext.Customize)
                .BuildServiceProvider();

            var context = CreateContext(services, "correlation-without-trace");
            using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace));
            var handler = new GlobalExceptionHandler(
                loggerFactory.CreateLogger<GlobalExceptionHandler>(),
                new TestHostEnvironment("Production"));

            var handled = await handler.TryHandleAsync(
                context,
                new InvalidOperationException("synthetic failure"),
                CancellationToken.None);

            Assert.True(handled);
            var response = await ReadProblemDetailsAsync(context.Response.Body);
            Assert.False(response.TryGetProperty("traceId", out _));
            Assert.Equal("correlation-without-trace", response.GetProperty("correlationId").GetString());
            Assert.NotEqual("server-request-id", response.GetProperty("correlationId").GetString());
        }
        finally
        {
            Activity.Current = previousActivity;
        }
    }

    [Fact]
    public async Task TestingProblemDetails_Expose_ExceptionType_Without_ExceptionMessage()
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails(options =>
                options.CustomizeProblemDetails = RequestDiagnosticContext.Customize)
            .BuildServiceProvider();

        var context = CreateContext(services, "correlation-testing");
        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace));
        var handler = new GlobalExceptionHandler(
            loggerFactory.CreateLogger<GlobalExceptionHandler>(),
            new TestHostEnvironment("Testing"));

        const string sensitiveMessage = "patient=mrn-12345 provider-token=secret-value";
        var handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException(sensitiveMessage),
            CancellationToken.None);

        Assert.True(handled);
        var response = await ReadProblemDetailsAsync(context.Response.Body);
        Assert.Equal(nameof(InvalidOperationException), response.GetProperty("diagnostic").GetString());
        Assert.DoesNotContain(sensitiveMessage, response.GetRawText(), StringComparison.Ordinal);
    }

    private static DefaultHttpContext CreateContext(IServiceProvider services, string correlationId)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = services
        };
        context.TraceIdentifier = "server-request-id";
        context.Items[CorrelationIdMiddleware.ContextItemKey] = correlationId;
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<JsonElement> ReadProblemDetailsAsync(Stream stream)
    {
        stream.Position = 0;
        using var document = await JsonDocument.ParseAsync(stream);
        return document.RootElement.Clone();
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "HeapCare.Api.Tests";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
