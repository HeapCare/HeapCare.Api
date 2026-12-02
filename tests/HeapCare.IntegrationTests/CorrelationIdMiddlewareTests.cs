using HeapCare.Api.Middleware;
using Microsoft.AspNetCore.Http;

namespace HeapCare.IntegrationTests;

public sealed class CorrelationIdMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_Stores_CorrelationId_Separately_Without_Replacing_TraceIdentifier()
    {
        const string correlationId = "client-correlation-123";
        const string requestTraceIdentifier = "server-request-456";
        string? observedCorrelationId = null;

        var context = new DefaultHttpContext();
        context.TraceIdentifier = requestTraceIdentifier;
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = correlationId;

        var middleware = new CorrelationIdMiddleware(nextContext =>
        {
            observedCorrelationId = RequestDiagnosticContext.GetCorrelationId(nextContext);
            Assert.Equal(requestTraceIdentifier, nextContext.TraceIdentifier);
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.Equal(correlationId, observedCorrelationId);
        Assert.Equal(correlationId, context.Items[CorrelationIdMiddleware.ContextItemKey]);
        Assert.Equal(correlationId, context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString());
        Assert.Equal(requestTraceIdentifier, context.TraceIdentifier);
    }

    [Fact]
    public async Task InvokeAsync_Replaces_Invalid_CorrelationId_Without_Changing_TraceIdentifier()
    {
        const string requestTraceIdentifier = "server-request-456";
        var context = new DefaultHttpContext();
        context.TraceIdentifier = requestTraceIdentifier;
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "invalid correlation id with spaces";

        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        var correlationId = Assert.IsType<string>(context.Items[CorrelationIdMiddleware.ContextItemKey]);
        Assert.Matches("^[a-f0-9]{32}$", correlationId);
        Assert.Equal(correlationId, context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString());
        Assert.Equal(requestTraceIdentifier, context.TraceIdentifier);
    }
}
