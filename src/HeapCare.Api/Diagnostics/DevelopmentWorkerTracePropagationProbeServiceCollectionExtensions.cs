using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace HeapCare.Api.Diagnostics;

public static class DevelopmentWorkerTracePropagationProbeServiceCollectionExtensions
{
    public static IServiceCollection AddDevelopmentWorkerTracePropagationProbe(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        if (!configuration.GetValue<bool>("Diagnostics:EnableWorkerTraceProbe"))
            return services;

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Diagnostics:EnableWorkerTraceProbe is permitted only in the Development environment.");
        }

        services.AddHostedService<DevelopmentWorkerTracePropagationProbe>();
        return services;
    }
}
