using System.Globalization;
using HeapCare.Api.Middleware;
using HeapCare.Api.Security;
using HeapCare.Application.Identity;
using HeapCare.Application.Tenancy;

namespace HeapCare.Api;

public static class TenantInvitationEndpoints
{
    public static IEndpointRouteBuilder MapTenantInvitationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var platformGroup = endpoints
            .MapGroup("/api/v1/platform/tenants/{tenantId:guid}/initial-administrator-invitations")
            .WithTags("Platform tenant invitations")
            .WithMetadata(PlatformOperatorEndpointMetadata.Instance)
            .RequireAuthorization(AuthorizationPolicies.PlatformOperator);

        platformGroup.MapPost("/", async (
                Guid tenantId,
                HttpContext context,
                TenantInitialAdministratorInvitationCreateRequest request,
                ITenantInvitationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.CreateInitialAdministratorInvitationAsync(
                    tenantId,
                    new TenantInitialAdministratorInvitationCreateInput(
                        request.InvitedEmail,
                        request.ExpiresAtUtc,
                        request.Reason,
                        request.IdempotencyKey,
                        request.InitialRoleCode),
                    context.User.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value,
                    context.User.FindFirst("sub")?.Value,
                    cancellationToken);

                if (!result.IsSuccess || result.Value is null)
                    return TenantInvitationHttp.From(result);

                context.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
                return result.StatusCode == StatusCodes.Status201Created
                    ? Results.Created(
                        $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator-invitations/{result.Value.Id:D}",
                        result.Value)
                    : Results.Ok(result.Value);
            })
            .WithName("CreateInitialTenantAdministratorInvitation");

        var tenantGroup = endpoints
            .MapGroup("/api/v1/tenant/invitations")
            .WithTags("Tenant invitations")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization()
            .RequireAuthorization(AuthorizationPolicies.TenantMembershipManage);

        tenantGroup.MapGet("/", async (
                ITenantInvitationService service,
                int page = 1,
                int pageSize = 50,
                CancellationToken cancellationToken = default) =>
            {
                var result = await service.ListAsync(
                    new TenantMembershipPageRequest(page, pageSize),
                    cancellationToken);
                return TenantInvitationHttp.From(result);
            })
            .WithName("ListTenantInvitations");

        tenantGroup.MapPost("/", async (
                HttpContext context,
                TenantInvitationCreateRequest request,
                ITenantInvitationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.CreateAsync(
                    new TenantInvitationCreateInput(
                        request.InvitedEmail,
                        request.RoleAssignments?.Select(value =>
                            new TenantInvitationRequestedRoleInput(
                                value.RoleCode,
                                value.Scopes?.Select(scope => new TenantMembershipScopeInput(
                                    scope.ScopeType, scope.HospitalId, scope.DepartmentId)).ToArray(),
                                value.EffectiveFromUtc,
                                value.EffectiveUntilUtc)).ToArray(),
                        request.ExpiresAtUtc,
                        request.Reason,
                        request.IdempotencyKey),
                    cancellationToken);

                if (!result.IsSuccess || result.Value is null)
                    return TenantInvitationHttp.From(result);

                context.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.Id;
                return result.StatusCode == StatusCodes.Status201Created
                    ? Results.Created($"/api/v1/tenant/invitations/{result.Value.Id:D}", result.Value)
                    : Results.Ok(result.Value);
            })
            .WithName("CreateTenantInvitation");

        tenantGroup.MapPost("/{invitationId:guid}/resend", async (
                Guid invitationId,
                HttpContext context,
                TenantInvitationLifecycleRequest request,
                ITenantInvitationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ResendAsync(
                    invitationId, request.Reason, cancellationToken);
                context.Items[AuditEventMiddleware.ResourceIdItemKey] = invitationId;
                return TenantInvitationHttp.From(result);
            })
            .WithName("ResendTenantInvitation");

        tenantGroup.MapPost("/{invitationId:guid}/revoke", async (
                Guid invitationId,
                HttpContext context,
                TenantInvitationLifecycleRequest request,
                ITenantInvitationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.RevokeAsync(
                    invitationId, request.Reason, cancellationToken);
                context.Items[AuditEventMiddleware.ResourceIdItemKey] = invitationId;
                return TenantInvitationHttp.From(result);
            })
            .WithName("RevokeTenantInvitation");

        tenantGroup.MapPost("/{invitationId:guid}/expire", async (
                Guid invitationId,
                HttpContext context,
                ITenantInvitationService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ExpireAsync(invitationId, cancellationToken);
                context.Items[AuditEventMiddleware.ResourceIdItemKey] = invitationId;
                return TenantInvitationHttp.From(result);
            })
            .WithName("ExpireTenantInvitation");

        var acceptanceGroup = endpoints
            .MapGroup("/api/v1/invitations")
            .WithTags("Invitation acceptance")
            .WithMetadata(UserScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        acceptanceGroup.MapPost("/accept", async (
                HttpContext context,
                TenantInvitationAcceptRequest request,
                ITenantInvitationService service,
                CancellationToken cancellationToken) =>
            {
                var emailClaims = context.User.FindAll("email").ToArray();
                var verifiedEmailClaims = context.User.FindAll("email_verified").ToArray();
                var emailVerified = verifiedEmailClaims.Length == 1 &&
                    bool.TryParse(verifiedEmailClaims[0].Value, out var verified) && verified;
                var verifiedEmail = emailClaims.Length == 1 ? emailClaims[0].Value : null;

                var result = await service.AcceptAsync(
                    new TenantInvitationAcceptInput(
                        request.Secret,
                        context.User.FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value,
                        context.User.FindFirst("sub")?.Value,
                        verifiedEmail,
                        emailVerified),
                    cancellationToken);

                if (!result.IsSuccess || result.Value is null)
                    return TenantInvitationHttp.From(result);

                context.Items[AuditEventMiddleware.ResourceIdItemKey] = result.Value.InvitationId;
                return Results.Json(result.Value, statusCode: result.StatusCode);
            })
            .WithName("AcceptTenantInvitation")
            .RequireRateLimiting("InvitationAcceptance");

        return endpoints;
    }
}

public sealed record TenantInvitationCreateRequest(
    string? InvitedEmail,
    IReadOnlyList<TenantInvitationRequestedRoleRequest>? RoleAssignments,
    DateTimeOffset? ExpiresAtUtc,
    string? Reason,
    string? IdempotencyKey);

public sealed record TenantInitialAdministratorInvitationCreateRequest(
    string? InvitedEmail,
    DateTimeOffset? ExpiresAtUtc,
    string? Reason,
    string? IdempotencyKey,
    string? InitialRoleCode = null);

public sealed record TenantInvitationRequestedRoleRequest(
    string? RoleCode,
    IReadOnlyList<TenantMembershipScopeRequest>? Scopes,
    DateTimeOffset? EffectiveFromUtc,
    DateTimeOffset? EffectiveUntilUtc);

public sealed record TenantInvitationLifecycleRequest(string? Reason);
public sealed record TenantInvitationAcceptRequest(string? Secret);

internal static class TenantInvitationHttp
{
    public static IResult From<T>(TenantInvitationResult<T> result)
    {
        if (result.IsSuccess && result.Value is not null)
            return Results.Json(result.Value, statusCode: result.StatusCode);

        return Results.Problem(
            type: "about:blank",
            title: result.StatusCode switch
            {
                StatusCodes.Status400BadRequest => "Invalid invitation request",
                StatusCodes.Status401Unauthorized => "Authentication required",
                StatusCodes.Status403Forbidden => "Access denied",
                StatusCodes.Status404NotFound => "Invitation not found",
                StatusCodes.Status409Conflict => "Invitation conflict",
                _ => "Invitation request failed"
            },
            detail: result.Error ?? "The invitation operation could not be completed.",
            statusCode: result.StatusCode,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = "tenant_invitation_operation_failed"
            });
    }
}
