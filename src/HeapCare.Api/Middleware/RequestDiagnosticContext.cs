using System.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace HeapCare.Api.Middleware;

/// <summary>
/// Builds safe diagnostics while keeping the caller correlation identifier
/// separate from ASP.NET Core's request identifier and the W3C trace identifier.
/// </summary>
public static class RequestDiagnosticContext
{
    public static string GetCorrelationId(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items.TryGetValue(CorrelationIdMiddleware.ContextItemKey, out var value) &&
            value is string correlationId &&
            !string.IsNullOrWhiteSpace(correlationId))
        {
            return correlationId;
        }

        var headerValues = context.Request.Headers[CorrelationIdMiddleware.HeaderName];
        return headerValues.Count == 1 && !string.IsNullOrWhiteSpace(headerValues[0])
            ? headerValues[0]!
            : context.TraceIdentifier;
    }

    public static Dictionary<string, object?> Create(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var values = new Dictionary<string, object?>
        {
            ["correlationId"] = GetCorrelationId(context)
        };

        var activity = Activity.Current;
        if (activity is { IdFormat: ActivityIdFormat.W3C } && activity.TraceId != default)
        {
            values["traceId"] = activity.TraceId.ToHexString();
        }

        return values;
    }

    /// <summary>
    /// Overrides the framework default traceId (which can fall back to TraceIdentifier)
    /// so ProblemDetails contains a W3C traceId only when an actual W3C Activity exists.
    /// </summary>
    public static void Customize(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var extensions = context.ProblemDetails.Extensions;
        var activity = Activity.Current;
        if (activity is { IdFormat: ActivityIdFormat.W3C } && activity.TraceId != default)
        {
            extensions["traceId"] = activity.TraceId.ToHexString();
        }
        else
        {
            extensions.Remove("traceId");
        }

        extensions["correlationId"] = GetCorrelationId(context.HttpContext);
    }
}
