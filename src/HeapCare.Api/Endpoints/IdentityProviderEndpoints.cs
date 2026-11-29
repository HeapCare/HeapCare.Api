using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Identity;

namespace HeapCare.Api;

public static class IdentityProviderEndpoints
{
    public static IEndpointRouteBuilder MapIdentityProviderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/platform/identity-provider")
            .WithTags("Platform identity provider")
            .WithMetadata(PlatformOperatorEndpointMetadata.Instance)
            .RequireAuthorization(AuthorizationPolicies.PlatformOperator);

        group.MapGet("/capabilities", (IIdentityProviderAdministration provider) =>
                Results.Ok(provider.GetCapabilities()))
            .WithName("GetIdentityProviderCapabilities");

        group.MapPost("/identities/status", async (
                IdentityProviderIdentityRequest request,
                IIdentityProviderAdministration provider,
                CancellationToken cancellationToken) =>
                From(await provider.GetIdentityStatusAsync(
                    new ExternalIdentityReference(request.Issuer ?? string.Empty, request.Subject ?? string.Empty),
                    cancellationToken)))
            .WithName("GetExternalIdentityStatus");

        group.MapPost("/identities/enable", async (
                IdentityProviderIdentityRequest request,
                IIdentityProviderAdministration provider,
                CancellationToken cancellationToken) =>
                From(await provider.SetIdentityEnabledAsync(
                    new ExternalIdentityReference(request.Issuer ?? string.Empty, request.Subject ?? string.Empty),
                    enabled: true,
                    cancellationToken)))
            .WithName("EnableExternalIdentity");

        group.MapPost("/identities/disable", async (
                IdentityProviderIdentityRequest request,
                IIdentityProviderAdministration provider,
                CancellationToken cancellationToken) =>
                From(await provider.SetIdentityEnabledAsync(
                    new ExternalIdentityReference(request.Issuer ?? string.Empty, request.Subject ?? string.Empty),
                    enabled: false,
                    cancellationToken)))
            .WithName("DisableExternalIdentity");

        group.MapPost("/identities/revoke-sessions", async (
                IdentityProviderIdentityRequest request,
                IIdentityProviderAdministration provider,
                CancellationToken cancellationToken) =>
                From(await provider.RevokeSessionsAsync(
                    new ExternalIdentityReference(request.Issuer ?? string.Empty, request.Subject ?? string.Empty),
                    cancellationToken)))
            .WithName("RevokeExternalIdentitySessions");

        group.MapPost("/identities/password-recovery", async (
                IdentityProviderIdentityRequest request,
                IIdentityProviderAdministration provider,
                CancellationToken cancellationToken) =>
                From(await provider.InitiatePasswordRecoveryAsync(
                    new ExternalIdentityReference(request.Issuer ?? string.Empty, request.Subject ?? string.Empty),
                    cancellationToken)))
            .WithName("InitiateExternalIdentityPasswordRecovery");

        return endpoints;
    }

    private static IResult From<T>(IdentityProviderOperationResult<T> result)
    {
        var statusCode = result.Outcome switch
        {
            IdentityProviderOperationOutcomes.Succeeded or
            IdentityProviderOperationOutcomes.AlreadyInDesiredState => StatusCodes.Status200OK,
            IdentityProviderOperationOutcomes.NotFound => StatusCodes.Status404NotFound,
            IdentityProviderOperationOutcomes.Unsupported => StatusCodes.Status501NotImplemented,
            IdentityProviderOperationOutcomes.Pending => StatusCodes.Status202Accepted,
            _ => result.ErrorCode switch
            {
                "identity_reference_invalid" => StatusCodes.Status400BadRequest,
                "provider_admin_authentication_failed" => StatusCodes.Status502BadGateway,
                "provider_unavailable" or "provider_timeout" => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status502BadGateway
            }
        };

        return Results.Json(result, statusCode: statusCode);
    }
}

public sealed record IdentityProviderIdentityRequest(string? Issuer, string? Subject);
