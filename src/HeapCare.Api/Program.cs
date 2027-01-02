using System.Net;
using HeapCare.Api;
using HeapCare.Api.Diagnostics;
using HeapCare.Api.Endpoints;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application;
using HeapCare.Infrastructure;
using HeapCare.Infrastructure.Persistence;
using HeapCare.Infrastructure.Identity;
using HeapCare.Observability.Extensions;
using HeapCare.Observability.AspNetCore.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Host.UseHeapCareObservability();
builder.Services.AddObservability(builder.Configuration);
builder.Services.AddOpenTelemetry().WithTracing(tracing =>
    tracing.AddNpgsql().AddSource(DevelopmentWorkerTracePropagationProbe.ActivitySourceName));
builder.Services.AddObservabilityHealthChecks();
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = RequestDiagnosticContext.Customize;
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddApplication();
DatabaseConnectionSecurity.Validate(builder.Configuration, builder.Environment);

var keycloakAdmin = builder.Configuration.GetSection(KeycloakAdminOptions.SectionName);
if (keycloakAdmin.GetValue<bool>(nameof(KeycloakAdminOptions.Enabled)))
{
    var adminBaseUrl = keycloakAdmin[nameof(KeycloakAdminOptions.BaseUrl)];
    if (!Uri.TryCreate(adminBaseUrl, UriKind.Absolute, out var adminUri))
        throw new InvalidOperationException("IdentityProvider:Keycloak:BaseUrl must be an absolute URL when provider administration is enabled.");
    if (!builder.Environment.IsDevelopment() && adminUri.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("Keycloak administration must use HTTPS outside Development.");
    if (string.IsNullOrWhiteSpace(keycloakAdmin[nameof(KeycloakAdminOptions.AdminUsername)]) ||
        string.IsNullOrWhiteSpace(keycloakAdmin[nameof(KeycloakAdminOptions.AdminPassword)]))
        throw new InvalidOperationException("Keycloak administration credentials must be configured through protected environment settings.");
}

var invitationOptions = builder.Configuration.GetSection(TenantInvitationOptions.SectionName);
if (invitationOptions.GetValue<bool>(nameof(TenantInvitationOptions.ExposeLocalInvitationSecret)) &&
    !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("IdentityProvider:ExposeLocalInvitationSecret is permitted only in Development.");

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddDevelopmentWorkerTracePropagationProbe(builder.Configuration, builder.Environment);
builder.Services.AddHeapCareSecurity(builder.Configuration, builder.Environment);
builder.Services.AddHeapCareRateLimiting(builder.Configuration);
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    // Do not opt the entire parent domain into HSTS until every subdomain
    // and the preload commitment have been reviewed for the selected host.
    options.IncludeSubDomains = false;
    options.Preload = false;
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.RequireHeaderSymmetry = true;

    // Do not trust arbitrary X-Forwarded-* headers. Operators must explicitly
    // list the IP addresses of their ingress/load-balancer proxies.
    var trustedProxies = builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
    foreach (var proxy in trustedProxies)
    {
        if (!IPAddress.TryParse(proxy, out var address))
        {
            throw new InvalidOperationException(
                $"ReverseProxy:KnownProxies contains an invalid IP address: '{proxy}'.");
        }

        options.KnownProxies.Add(address);
    }
});

var allowedOrigins = CorsOriginConfiguration.GetAllowedOrigins(builder.Configuration, builder.Environment);
var dataProtectionKeysDir = builder.Configuration["DataProtection:KeysDirectory"];
var dpBuilder = builder.Services.AddDataProtection().SetApplicationName("HeapCare.Api");
if (!string.IsNullOrWhiteSpace(dataProtectionKeysDir))
{
    Directory.CreateDirectory(dataProtectionKeysDir);
    dpBuilder.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysDir));
}
var metricsAllowedNetworks = MetricsEndpointNetworkConfiguration.GetAllowedNetworks(builder.Configuration, builder.Environment);
if (allowedOrigins.Length > 0)
{
    builder.Services.AddCors(options =>
        options.AddPolicy("HeapCareWeb", policy =>
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));
}

var app = builder.Build();

if (app.Environment.IsDevelopment() &&
    builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
    await database.Database.MigrateAsync();
}

try
{
    await using var backfillScope = app.Services.CreateAsyncScope();
    var backfillDb = backfillScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
    if (backfillDb.Database.IsRelational())
    {
        var added = await HeapCare.Infrastructure.Memberships.TenantRoleBootstrapper
            .BackfillSoloDoctorPermissionsAsync(backfillDb);
        if (added > 0)
        {
            app.Logger.LogInformation(
                "Backfilled {Count} canonical SoloDoctor role permissions for existing tenants.",
                added);
        }
    }
}
catch (Exception ex)
{
    app.Logger.LogWarning(
        ex,
        "Skipping SoloDoctor role permission backfill during startup.");
}

// Forwarded headers must be applied before HSTS, authentication, rate limiting,
// and any code that consumes the remote IP or request scheme.
app.UseForwardedHeaders();
if (metricsAllowedNetworks.Length > 0)
{
    app.UseMiddleware<MetricsEndpointAccessMiddleware>(metricsAllowedNetworks);
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseRouting();
if (allowedOrigins.Length > 0) app.UseCors("HeapCareWeb");
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<AuditEventMiddleware>();
app.UseMiddleware<TenantContextMiddleware>();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.MapPrometheusScrapingEndpoint();
app.MapGet("/", () => Results.Ok(new { service = "HeapCare.Api", status = "ready" }));

if (app.Environment.IsDevelopment())
{
    // Synthetic-only probe for verifying request trace/log correlation in the
    // local stack. It deliberately accepts no payload or identifiers from callers.
    app.MapGet("/__diagnostics/trace-log", (ILogger<Program> logger) =>
    {
        logger.LogInformation("HeapCare synthetic trace/log correlation probe completed");
        return Results.NoContent();
    });
}
app.MapHealthEndpoints();
app.MapPlatformEndpoints();
app.MapAuditEndpoints();
app.MapPlatformBootstrapEndpoints(app.Environment);
app.MapPlatformTenantEndpoints();
app.MapIdentityProviderEndpoints();
app.MapTenantInvitationEndpoints();
app.MapTenantMembershipEndpoints();
app.MapTenantRoleEndpoints();
app.MapUserContextEndpoints();
app.MapHospitalEndpoints();
app.MapHospitalAssetEndpoints();
app.MapFacilityOpsEndpoints();
app.MapGovernanceAndSecurityEndpoints();
app.MapDiagnosticsAcuteEndpoints();
app.MapWave3PlatformEndpoints();
app.MapPreCommercialGovernanceEndpoints();
app.MapWave4EcosystemEndpoints();
app.MapHospitalVendorEndpoints();
app.MapProcurementRequisitionEndpoints();
app.MapProcurementCompleteEndpoints();
app.MapFacilitySiteEndpoints();
app.MapDepartmentEndpoints();
app.MapWardEndpoints();
app.MapRoomEndpoints();
app.MapBedEndpoints();
app.MapInpatientBedLifecycleEndpoints();
app.MapPatientChartEndpoints();
app.MapNursingEndpoints();
app.MapPatientEndpoints();
app.MapStaffEndpoints();
app.MapClinicianIdentityEndpoints();
app.MapPatientIdentifierEndpoints();
app.MapAppointmentEndpoints();
app.MapOpdEncounterEndpoints();
app.MapOpdPrescriptionEndpoints();
app.MapPharmacyEndpoints();
app.MapBillingEndpoints();
app.MapOperationsRoadmapEndpoints();
app.MapPasswordResetEndpoints();
app.MapInpatientEndpoints();
app.Run();

public partial class Program;
