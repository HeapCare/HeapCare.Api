using HeapCare.Api.Security;
using HeapCare.Application.Clinical;
using HeapCare.Application.Identity;
using HeapCare.Application.Tenancy;

namespace HeapCare.Api;

public static class UserContextEndpoints
{
    public static IEndpointRouteBuilder MapUserContextEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/me")
            .WithTags("User context")
            .WithMetadata(UserScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        group.MapGet("/tenant-contexts", async (
                HttpContext context,
                ITenantMembershipReader membershipReader,
                int page = 1,
                int pageSize = TenantMembershipPageRequest.DefaultPageSize,
                CancellationToken cancellationToken = default) =>
            {
                var issuer = context.User
                    .FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value;
                var subject = context.User.FindFirst("sub")?.Value;

                if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(subject))
                {
                    return Results.Problem(
                        title: "Identity is not provisioned",
                        detail: "The authenticated identity does not contain the validated issuer and subject required to resolve tenant memberships.",
                        statusCode: StatusCodes.Status403Forbidden);
                }

                var result = await membershipReader.ListActiveTenantContextsAsync(
                    issuer,
                    subject,
                    new TenantMembershipPageRequest(page, pageSize),
                    cancellationToken);

                var items = result.Items.Select(item => new CurrentUserTenantContextDto(
                    item.TenantId,
                    item.TenantName,
                    item.TenantSlug,
                    item.Role,
                    item.Scopes,
                    item.Permissions ?? Array.Empty<string>(),
                    item.RoleAssignments ?? Array.Empty<TenantRoleAssignmentAuthorization>())).ToArray();

                return Results.Ok(new TenantMembershipPage<CurrentUserTenantContextDto>(
                    items, result.Page, result.PageSize, result.TotalCount));
            })
            .WithName("ListCurrentUserTenantContexts");

        group.MapPost("/password", async (
                HttpContext context,
                ChangeOwnPasswordRequest request,
                IIdentityProviderAdministration provider,
                CancellationToken cancellationToken) =>
            {
                var issuer = context.User
                    .FindFirst(AuthorizationPolicies.ValidatedIssuerClaim)?.Value;
                var subject = context.User.FindFirst("sub")?.Value;

                if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(subject))
                {
                    return Results.Problem(
                        title: "Identity is not provisioned",
                        detail: "The authenticated identity does not contain a validated issuer and subject.",
                        statusCode: StatusCodes.Status403Forbidden);
                }

                if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
                    string.IsNullOrWhiteSpace(request.NewPassword) ||
                    string.IsNullOrWhiteSpace(request.ConfirmPassword))
                {
                    return Results.Problem(
                        title: "Invalid password change request",
                        detail: "Current password, new password, and confirmation password are required.",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                if (!string.Equals(request.NewPassword, request.ConfirmPassword, StringComparison.Ordinal))
                {
                    return Results.Problem(
                        title: "Invalid password change request",
                        detail: "New password and confirmation password do not match.",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                if (string.Equals(request.NewPassword, request.CurrentPassword, StringComparison.Ordinal))
                {
                    return Results.Problem(
                        title: "Invalid password change request",
                        detail: "New password must be different from the current password.",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                var result = await provider.ChangeOwnPasswordAsync(
                    new ExternalIdentityReference(issuer, subject),
                    request.NewPassword,
                    cancellationToken);

                if (result.IsSuccess)
                    return Results.Ok(result.Value);

                var status = result.ErrorCode switch
                {
                    "password_policy_not_met" or "identity_reference_invalid" => StatusCodes.Status400BadRequest,
                    "identity_not_found" => StatusCodes.Status404NotFound,
                    "keycloak_admin_not_configured" => StatusCodes.Status501NotImplemented,
                    "provider_unavailable" or "provider_timeout" => StatusCodes.Status503ServiceUnavailable,
                    _ => StatusCodes.Status502BadGateway
                };
                var detail = result.ErrorCode == "password_policy_not_met"
                    ? "Password must be 12–128 characters and include uppercase, lowercase, digit, and special characters."
                    : $"Password update failed ({result.ErrorCode ?? "provider_error"}).";
                return Results.Problem(title: "Password update failed", detail: detail, statusCode: status);
            })
            .WithName("ChangeCurrentUserPassword");

        // This tenant-scoped route is intentionally separate from the
        // user-scoped multi-tenant context endpoint above. TenantContextMiddleware
        // verifies active membership and applies the current tenant filter.
        var tenantGroup = endpoints
            .MapGroup("/api/v1/me")
            .WithTags("User context")
            .WithMetadata(TenantScopedEndpointMetadata.Instance)
            .RequireAuthorization();

        tenantGroup.MapGet("/staff-context", async (
                IClinicianIdentityService clinicianIdentityService,
                CancellationToken cancellationToken) =>
            {
                var result = await clinicianIdentityService.GetCurrentStaffContextAsync(cancellationToken);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : Results.Problem(
                        title: "Current staff context unavailable",
                        detail: result.Error,
                        statusCode: result.StatusCode);
            })
            .WithName("GetCurrentStaffContext");

        return endpoints;
    }
}

public sealed record ChangeOwnPasswordRequest(
    string? CurrentPassword,
    string? NewPassword,
    string? ConfirmPassword);

public sealed record CurrentUserTenantContextDto(
    Guid TenantId,
    string TenantName,
    string TenantSlug,
    string Role,
    IReadOnlyList<OrganizationScope> Scopes,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<TenantRoleAssignmentAuthorization> RoleAssignments);
