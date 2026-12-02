using System.Diagnostics;

namespace HeapCare.Api.Middleware;

/// <summary>
/// Builds safe request diagnostics without confusing the caller-supplied correlation
/// identifier with the W3C trace identifier owned by the active Activity.
/// </summary>
internal static class RequestDiagnosticContext
{
    public static Dictionary<string, object?> Create(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var values = new Dictionary<string, object?>
        {
            ["correlationId"] = context.TraceIdentifier
        };

        var activity = Activity.Current;
        if (activity is { IdFormat: ActivityIdFormat.W3C } && activity.TraceId != default)
        {
            values["traceId"] = activity.TraceId.ToHexString();
        }

        return values;
    }
}
