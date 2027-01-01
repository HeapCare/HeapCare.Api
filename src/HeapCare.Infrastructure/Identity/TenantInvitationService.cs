using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HeapCare.Application.Identity;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Memberships;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace HeapCare.Infrastructure.Identity;

/// <summary>
/// Tenant invitations are local hand-off records until an approved delivery
/// adapter is configured. Their secret is high-entropy, single-use and stored
/// only as a SHA-256 hash. Acceptance binds the invitation to validated OIDC
/// issuer + subject, never to email.
/// </summary>
public sealed class TenantInvitationService(
    HeapCareDbContext db,
    ITenantContext tenantContext,
    ITenantRoleAssignmentContext roleAssignmentContext,
    IOptions<TenantInvitationOptions> options,
    IHostEnvironment environment,
    ITenantInvitationEmailSender? emailSender = null,
    IInvitedUserProvisioner? invitedUserProvisioner = null) : ITenantInvitationService
{
    private static readonly JsonSerializerOptions FingerprintJsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly TenantInvitationOptions _options = options.Value;

    public async Task<TenantInvitationResult<TenantMembershipPage<TenantInvitationDto>>> ListAsync(
        TenantMembershipPageRequest page,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantMembershipPage<TenantInvitationDto>>("Tenant context is required.", 400);
        if (!HasMembershipManagementPermission())
            return Failure<TenantMembershipPage<TenantInvitationDto>>("Access denied.", 403);

        var visibleScopes = roleAssignmentContext.GetAuthorizedScopes(TenantPermissions.MembershipManage);
        IQueryable<TenantInvitation> query = db.TenantInvitations.AsNoTracking();

        if (!visibleScopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
        {
            var hospitalIds = visibleScopes
                .Where(scope => scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId.HasValue)
                .Select(scope => scope.HospitalId!.Value)
                .Distinct()
                .ToArray();
            var departmentIds = visibleScopes
                .Where(scope => scope.ScopeType == OrganizationScopeTypes.Department && scope.DepartmentId.HasValue)
                .Select(scope => scope.DepartmentId!.Value)
                .Distinct()
                .ToArray();

            // An invitation is visible only when every requested role scope is
            // within the actor's membership-management scope. Keep the predicate
            // in SQL so a large invitation table is never loaded before paging.
            query = query.Where(invitation => invitation.RoleAssignments.All(assignment =>
                assignment.Scopes.Any() &&
                assignment.Scopes.All(scope =>
                    (scope.ScopeType == OrganizationScopeTypes.Hospital &&
                     scope.HospitalId.HasValue &&
                     hospitalIds.Contains(scope.HospitalId.Value)) ||
                    (scope.ScopeType == OrganizationScopeTypes.Department &&
                     scope.DepartmentId.HasValue &&
                     (hospitalIds.Contains(scope.HospitalId!.Value) ||
                      departmentIds.Contains(scope.DepartmentId.Value))))));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var invitations = await query
            .Include(value => value.RoleAssignments)
                .ThenInclude(value => value.Scopes)
            .OrderByDescending(value => value.CreatedAtUtc)
            .ThenBy(value => value.Id)
            .Skip(page.Skip)
            .Take(page.SafePageSize)
            .ToArrayAsync(cancellationToken);

        var roleIds = invitations
            .SelectMany(value => value.RoleAssignments)
            .Select(value => value.RoleId)
            .Distinct()
            .ToArray();
        var roleCodes = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && roleIds.Contains(value.Id))
            .ToDictionaryAsync(value => value.Id, value => value.Code, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var items = invitations.Select(invitation =>
            ToDto(invitation, roleCodes, localSecret: null, now)).ToArray();

        return TenantInvitationResult<TenantMembershipPage<TenantInvitationDto>>.Success(
            new TenantMembershipPage<TenantInvitationDto>(
                items, page.SafePage, page.SafePageSize, totalCount));
    }

    public async Task<TenantInvitationResult<TenantInvitationDto>> CreateAsync(
        TenantInvitationCreateInput input,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantInvitationDto>("Tenant context is required.", 400);
        if (!HasMembershipManagementPermission())
            return Failure<TenantInvitationDto>("Access denied.", 403);

        var actor = await GetActiveActorAsync(tenantId, cancellationToken);
        if (actor is null)
            return Failure<TenantInvitationDto>("The acting tenant membership is no longer active.", 403);

        if (!TryNormalizeEmail(input.InvitedEmail, out var invitedEmail))
            return Failure<TenantInvitationDto>("A valid invitation email address is required.", 400);
        if (!TryNormalizeReason(input.Reason, out var reason))
            return Failure<TenantInvitationDto>("A reason between 3 and 500 characters is required.", 400);
        var idempotencyKey = string.IsNullOrWhiteSpace(input.IdempotencyKey)
            ? null
            : input.IdempotencyKey.Trim();
        if (idempotencyKey is { Length: > 100 })
            return Failure<TenantInvitationDto>("The idempotency key must not exceed 100 characters.", 400);
        if (input.RoleAssignments is null || input.RoleAssignments.Count is < 1 or > 10)
            return Failure<TenantInvitationDto>("One to ten requested role assignments are required.", 400);

        var now = DateTimeOffset.UtcNow;
        var expiresAt = input.ExpiresAtUtc?.ToUniversalTime() ?? now.AddDays(_options.DefaultExpiryDays);
        if (expiresAt <= now.AddMinutes(1) ||
            expiresAt > now.AddDays(_options.MaximumExpiryDays))
        {
            return Failure<TenantInvitationDto>(
                $"Invitation expiry must be at least one minute in the future and no more than {_options.MaximumExpiryDays} days away.",
                400);
        }

        if (!await db.Tenants.AnyAsync(
                value => value.Id == tenantId && value.Status == TenantStatuses.Active,
                cancellationToken))
            return Failure<TenantInvitationDto>("The tenant is not active.", 409);

        var validated = new List<ValidatedInvitationRole>(input.RoleAssignments.Count);
        foreach (var requested in input.RoleAssignments)
        {
            var validation = await ValidateRequestedRoleAsync(
                tenantId, requested, reason, now, cancellationToken);
            if (validation.Error is not null)
                return Failure<TenantInvitationDto>(validation.Error, validation.StatusCode);
            validated.Add(validation.Value!);
        }

        if (validated.Select(value => value.Role.Id).Distinct().Count() != validated.Count)
            return Failure<TenantInvitationDto>(
                "The same role cannot be requested more than once in one invitation.", 400);

        // The idempotency fingerprint represents the caller's request, not
        // generated defaults. Default expiry/effective-start timestamps are
        // recalculated on retries, so including them would turn an identical
        // retry into a false conflict.
        var fingerprint = CreateRequestFingerprint(
            invitedEmail, input.ExpiresAtUtc?.ToUniversalTime(), reason, validated);
        if (idempotencyKey is not null)
        {
            var existing = await db.TenantInvitations
                .Include(value => value.RoleAssignments)
                    .ThenInclude(value => value.Scopes)
                .SingleOrDefaultAsync(
                    value => value.TenantId == tenantId &&
                             value.IdempotencyKey == idempotencyKey,
                    cancellationToken);
            if (existing is not null)
            {
                if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    return Failure<TenantInvitationDto>(
                        "The idempotency key has already been used for a different invitation request.", 409);

                var existingRoleCodes = validated.ToDictionary(
                    value => value.Role.Id, value => value.Role.Code);
                return TenantInvitationResult<TenantInvitationDto>.Success(
                    ToDto(existing, existingRoleCodes, localSecret: null, now));
            }
        }

        var secret = GenerateSecret();
        var invitation = new TenantInvitation
        {
            TenantId = tenantId,
            InvitedEmail = invitedEmail,
            SecretHash = HashSecret(secret),
            Status = TenantInvitationStatuses.Pending,
            ExpiresAtUtc = expiresAt,
            IdempotencyKey = idempotencyKey,
            RequestFingerprint = fingerprint,
            CreatedByIssuer = actor.Issuer,
            CreatedBySubject = actor.Subject,
            Reason = reason
        };

        foreach (var requested in validated)
        {
            var assignment = new TenantInvitationRoleAssignment
            {
                TenantId = tenantId,
                InvitationId = invitation.Id,
                RoleId = requested.Role.Id,
                PermissionsRevision = requested.Role.PermissionsRevision,
                EffectiveFromUtc = requested.EffectiveFromUtc,
                EffectiveUntilUtc = requested.EffectiveUntilUtc,
                Reason = reason
            };
            AddRequestedScopes(assignment, requested.Scopes);
            invitation.RoleAssignments.Add(assignment);
        }

        db.TenantInvitations.Add(invitation);
        AddInvitationAudit(
            invitation,
            action: "Created",
            previousStatus: string.Empty,
            newStatus: TenantInvitationStatuses.Pending,
            actor.Issuer,
            actor.Subject,
            reason);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Failure<TenantInvitationDto>(
                "An invitation with this idempotency key or secret already exists. Retry with a new idempotency key.",
                409);
        }

        var roleCodes = validated.ToDictionary(value => value.Role.Id, value => value.Role.Code);
        var deliveryStatus = await TrySendInvitationEmailAsync(
            invitation, secret, roleCodes.Values.ToArray(), isInitialAdministrator: false, cancellationToken);
        return TenantInvitationResult<TenantInvitationDto>.Success(
            ToDto(invitation, roleCodes, CanExposeLocalSecret() ? secret : null, now, deliveryStatus),
            201);
    }

    public async Task<TenantInvitationResult<TenantInvitationDto>> CreateInitialAdministratorInvitationAsync(
        Guid tenantId,
        TenantInitialAdministratorInvitationCreateInput input,
        string? actorIssuer,
        string? actorSubject,
        CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty)
            return Failure<TenantInvitationDto>("A non-empty tenant identifier is required.", 400);
        if (string.IsNullOrWhiteSpace(actorIssuer) || actorIssuer.Length > 255 ||
            string.IsNullOrWhiteSpace(actorSubject) || actorSubject.Length > 255)
            return Failure<TenantInvitationDto>("A validated PlatformOperator identity is required.", 401);
        if (!TryNormalizeEmail(input.InvitedEmail, out var invitedEmail))
            return Failure<TenantInvitationDto>("A valid invitation email address is required.", 400);
        if (!TryNormalizeReason(input.Reason, out var reason))
            return Failure<TenantInvitationDto>("A reason between 3 and 500 characters is required.", 400);

        var idempotencyKey = string.IsNullOrWhiteSpace(input.IdempotencyKey)
            ? null
            : input.IdempotencyKey.Trim();
        if (idempotencyKey is { Length: > 100 })
            return Failure<TenantInvitationDto>("The idempotency key must not exceed 100 characters.", 400);

        var now = DateTimeOffset.UtcNow;
        var expiresAt = input.ExpiresAtUtc?.ToUniversalTime() ?? now.AddDays(_options.DefaultExpiryDays);
        if (expiresAt <= now.AddMinutes(1) || expiresAt > now.AddDays(_options.MaximumExpiryDays))
            return Failure<TenantInvitationDto>(
                $"Invitation expiry must be at least one minute in the future and no more than {_options.MaximumExpiryDays} days away.",
                400);

        if (!await db.PlatformOperators.IgnoreQueryFilters().AnyAsync(
                value => value.Issuer == actorIssuer.Trim() &&
                         value.Subject == actorSubject.Trim() &&
                         value.IsActive,
                cancellationToken))
            return Failure<TenantInvitationDto>("The acting PlatformOperator is no longer active.", 403);

        // Serialize creation and acceptance against the tenant row so concurrent
        // first-admin requests cannot both become the bootstrap administrator.
        if (!await LockTenantAsync(tenantId, cancellationToken))
            return Failure<TenantInvitationDto>("Tenant not found.", 404);

        var tenant = await db.Tenants.IgnoreQueryFilters()
            .SingleOrDefaultAsync(value => value.Id == tenantId, cancellationToken);
        if (tenant is null)
            return Failure<TenantInvitationDto>("Tenant not found.", 404);

        var targetRoleCode = string.IsNullOrWhiteSpace(input.InitialRoleCode)
            ? TenantRoles.TenantAdmin
            : input.InitialRoleCode.Trim();
        if (targetRoleCode is not (TenantRoles.TenantAdmin or TenantRoles.SoloDoctor))
            return Failure<TenantInvitationDto>(
                "Initial onboarding role must be either TenantAdmin (Large Hospital) or SoloDoctor (Solo / Small Clinic).",
                400);

        tenantContext.SetTenant(tenantId);
        await TenantRoleBootstrapper.EnsureSystemRolesAsync(db, tenantId, cancellationToken);

        var initialRole = await db.TenantRoles.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId &&
                         value.Code == targetRoleCode &&
                         value.IsSystem &&
                         value.IsActive,
                cancellationToken);
        if (initialRole is null)
            return Failure<TenantInvitationDto>($"The canonical {targetRoleCode} system role is unavailable.", 409);

        if (targetRoleCode == TenantRoles.TenantAdmin)
        {
            var tenantAdminPermissions = await db.TenantRolePermissions.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(value => value.TenantId == tenantId && value.RoleId == initialRole.Id)
                .Select(value => value.PermissionCode)
                .ToArrayAsync(cancellationToken);
            var forbiddenPrefixes = new[]
            {
                "patient.", "encounter.", "clinical.", "opd.", "ipd.", "billing.",
                "prescription.", "pharmacy.", "nursing.", "diagnostic.", "credential.", "staff.credential."
            };
            if (tenantAdminPermissions.Length == 0 ||
                tenantAdminPermissions.Any(permission => forbiddenPrefixes.Any(prefix =>
                    permission.StartsWith(prefix, StringComparison.Ordinal))))
                return Failure<TenantInvitationDto>(
                    "TenantAdmin contains a patient, clinical, billing, IPD or credential permission and cannot be provisioned.",
                    409);
        }

        var tenantScope = new OrganizationScope(OrganizationScopeTypes.Tenant);
        var requestedRole = new ValidatedInvitationRole(
            initialRole, [tenantScope], now, null, null, null, reason);
        var fingerprint = CreateRequestFingerprint(
            invitedEmail, input.ExpiresAtUtc?.ToUniversalTime(), reason, [requestedRole]);
        var roleCodes = new Dictionary<Guid, string> { [initialRole.Id] = initialRole.Code };

        if (idempotencyKey is not null)
        {
            var existing = await db.TenantInvitations
                .Include(value => value.RoleAssignments)
                    .ThenInclude(value => value.Scopes)
                .SingleOrDefaultAsync(
                    value => value.TenantId == tenantId && value.IdempotencyKey == idempotencyKey,
                    cancellationToken);
            if (existing is not null)
            {
                if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    return Failure<TenantInvitationDto>(
                        "The idempotency key has already been used for a different invitation request.", 409);
                return TenantInvitationResult<TenantInvitationDto>.Success(
                    ToDto(existing, roleCodes, localSecret: null, now));
            }
        }

        if (tenant.Status != TenantStatuses.Provisioning)
            return Failure<TenantInvitationDto>(
                "A first TenantAdmin invitation can only be created while the tenant is provisioning.", 409);

        var hasAnyMembership = await db.TenantMemberships.IgnoreQueryFilters()
            .AnyAsync(value => value.TenantId == tenantId, cancellationToken);
        if (hasAnyMembership)
            return Failure<TenantInvitationDto>(
                "The tenant already has a membership; initial-administrator invitation is no longer available.", 409);

        var pendingInvitations = await db.TenantInvitations
            .IgnoreQueryFilters()
            .Include(value => value.RoleAssignments)
                .ThenInclude(value => value.Scopes)
            .Where(value => value.TenantId == tenantId && value.Status == TenantInvitationStatuses.Pending)
            .ToArrayAsync(cancellationToken);
        foreach (var pending in pendingInvitations.Where(value =>
                     IsInitialAdministratorInvitation(value, initialRole.Id)))
        {
            if (pending.ExpiresAtUtc > now)
                return Failure<TenantInvitationDto>(
                    $"A pending first {targetRoleCode} invitation already exists for this tenant.", 409);

            pending.Status = TenantInvitationStatuses.Expired;
            AddInvitationAudit(
                pending,
                action: "Expired",
                previousStatus: TenantInvitationStatuses.Pending,
                newStatus: TenantInvitationStatuses.Expired,
                actorIssuer.Trim(),
                actorSubject.Trim(),
                "Initial administrator invitation expired before acceptance.");
        }

        var secret = GenerateSecret();
        var invitation = new TenantInvitation
        {
            TenantId = tenantId,
            InvitedEmail = invitedEmail,
            SecretHash = HashSecret(secret),
            RequestFingerprint = fingerprint,
            Status = TenantInvitationStatuses.Pending,
            ExpiresAtUtc = expiresAt,
            IdempotencyKey = idempotencyKey,
            CreatedByIssuer = actorIssuer.Trim(),
            CreatedBySubject = actorSubject.Trim(),
            Reason = reason
        };
        var assignment = new TenantInvitationRoleAssignment
        {
            TenantId = tenantId,
            InvitationId = invitation.Id,
            RoleId = initialRole.Id,
            PermissionsRevision = initialRole.PermissionsRevision,
            EffectiveFromUtc = now,
            Reason = reason
        };
        AddRequestedScopes(assignment, [tenantScope]);
        invitation.RoleAssignments.Add(assignment);
        db.TenantInvitations.Add(invitation);
        AddInvitationAudit(
            invitation,
            action: "Created",
            previousStatus: string.Empty,
            newStatus: TenantInvitationStatuses.Pending,
            actorIssuer.Trim(),
            actorSubject.Trim(),
            reason);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Failure<TenantInvitationDto>(
                "An initial administrator invitation with this idempotency key already exists. Retry the original request.",
                409);
        }

        var deliveryStatus = await TrySendInvitationEmailAsync(
            invitation, secret, roleCodes.Values.ToArray(), isInitialAdministrator: true, cancellationToken);
        return TenantInvitationResult<TenantInvitationDto>.Success(
            ToDto(invitation, roleCodes, CanExposeLocalSecret() ? secret : null, now, deliveryStatus),
            201);
    }

    public async Task<TenantInvitationResult<TenantInvitationDto>> ResendAsync(
        Guid invitationId,
        string? reasonInput,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantInvitationDto>("Tenant context is required.", 400);
        if (!HasMembershipManagementPermission())
            return Failure<TenantInvitationDto>("Access denied.", 403);
        if (!TryNormalizeReason(reasonInput, out var reason))
            return Failure<TenantInvitationDto>("A reason between 3 and 500 characters is required.", 400);

        var actor = await GetActiveActorAsync(tenantId, cancellationToken);
        if (actor is null)
            return Failure<TenantInvitationDto>("The acting tenant membership is no longer active.", 403);
        if (!await LockInvitationAsync(tenantId, invitationId, cancellationToken))
            return Failure<TenantInvitationDto>("Invitation not found.", 404);
        var invitation = await LoadInvitationAsync(tenantId, invitationId, cancellationToken);
        if (invitation is null || !CanManageInvitation(invitation))
            return Failure<TenantInvitationDto>("Invitation not found.", 404);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = invitation.Status == TenantInvitationStatuses.Pending &&
                             invitation.ExpiresAtUtc <= now
            ? TenantInvitationStatuses.Expired
            : invitation.Status;
        if (previousStatus is not (TenantInvitationStatuses.Pending or TenantInvitationStatuses.Expired))
            return Failure<TenantInvitationDto>("Only pending or expired invitations can be resent.", 409);

        var secret = GenerateSecret();
        invitation.SecretHash = HashSecret(secret);
        invitation.Status = TenantInvitationStatuses.Pending;
        invitation.ExpiresAtUtc = now.AddDays(_options.DefaultExpiryDays);
        AddInvitationAudit(
            invitation,
            action: "Resent",
            previousStatus,
            TenantInvitationStatuses.Pending,
            actor.Issuer,
            actor.Subject,
            reason);
        await db.SaveChangesAsync(cancellationToken);

        var roleCodes = await GetRoleCodesAsync(tenantId, invitation, cancellationToken);
        var deliveryStatus = await TrySendInvitationEmailAsync(
            invitation, secret, roleCodes.Values.ToArray(), isInitialAdministrator: false, cancellationToken);
        return TenantInvitationResult<TenantInvitationDto>.Success(
            ToDto(invitation, roleCodes, CanExposeLocalSecret() ? secret : null, now, deliveryStatus));
    }

    public async Task<TenantInvitationResult<TenantInvitationDto>> RevokeAsync(
        Guid invitationId,
        string? reasonInput,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantInvitationDto>("Tenant context is required.", 400);
        if (!HasMembershipManagementPermission())
            return Failure<TenantInvitationDto>("Access denied.", 403);
        if (!TryNormalizeReason(reasonInput, out var reason))
            return Failure<TenantInvitationDto>("A reason between 3 and 500 characters is required.", 400);

        var actor = await GetActiveActorAsync(tenantId, cancellationToken);
        if (actor is null)
            return Failure<TenantInvitationDto>("The acting tenant membership is no longer active.", 403);
        if (!await LockInvitationAsync(tenantId, invitationId, cancellationToken))
            return Failure<TenantInvitationDto>("Invitation not found.", 404);
        var invitation = await LoadInvitationAsync(tenantId, invitationId, cancellationToken);
        if (invitation is null || !CanManageInvitation(invitation))
            return Failure<TenantInvitationDto>("Invitation not found.", 404);
        if (invitation.Status != TenantInvitationStatuses.Pending ||
            invitation.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            return Failure<TenantInvitationDto>("Only an unexpired pending invitation can be revoked.", 409);

        invitation.Status = TenantInvitationStatuses.Revoked;
        invitation.RevokedByIssuer = actor.Issuer;
        invitation.RevokedBySubject = actor.Subject;
        invitation.RevokedAtUtc = DateTimeOffset.UtcNow;
        AddInvitationAudit(
            invitation,
            action: "Revoked",
            previousStatus: TenantInvitationStatuses.Pending,
            newStatus: TenantInvitationStatuses.Revoked,
            actor.Issuer,
            actor.Subject,
            reason);
        await db.SaveChangesAsync(cancellationToken);

        var roleCodes = await GetRoleCodesAsync(tenantId, invitation, cancellationToken);
        return TenantInvitationResult<TenantInvitationDto>.Success(
            ToDto(invitation, roleCodes, localSecret: null, DateTimeOffset.UtcNow));
    }

    public async Task<TenantInvitationResult<TenantInvitationDto>> ExpireAsync(
        Guid invitationId,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantInvitationDto>("Tenant context is required.", 400);
        if (!HasMembershipManagementPermission())
            return Failure<TenantInvitationDto>("Access denied.", 403);

        var actor = await GetActiveActorAsync(tenantId, cancellationToken);
        if (actor is null)
            return Failure<TenantInvitationDto>("The acting tenant membership is no longer active.", 403);
        if (!await LockInvitationAsync(tenantId, invitationId, cancellationToken))
            return Failure<TenantInvitationDto>("Invitation not found.", 404);
        var invitation = await LoadInvitationAsync(tenantId, invitationId, cancellationToken);
        if (invitation is null || !CanManageInvitation(invitation))
            return Failure<TenantInvitationDto>("Invitation not found.", 404);
        if (invitation.Status == TenantInvitationStatuses.Expired)
        {
            var codes = await GetRoleCodesAsync(tenantId, invitation, cancellationToken);
            return TenantInvitationResult<TenantInvitationDto>.Success(
                ToDto(invitation, codes, localSecret: null, DateTimeOffset.UtcNow));
        }
        if (invitation.Status != TenantInvitationStatuses.Pending ||
            invitation.ExpiresAtUtc > DateTimeOffset.UtcNow)
            return Failure<TenantInvitationDto>(
                "Only a pending invitation whose UTC expiry time has passed can be expired.", 409);

        invitation.Status = TenantInvitationStatuses.Expired;
        AddInvitationAudit(
            invitation,
            action: "Expired",
            previousStatus: TenantInvitationStatuses.Pending,
            newStatus: TenantInvitationStatuses.Expired,
            actor.Issuer,
            actor.Subject,
            "Invitation expired at its configured UTC expiry.");
        await db.SaveChangesAsync(cancellationToken);

        var roleCodes = await GetRoleCodesAsync(tenantId, invitation, cancellationToken);
        return TenantInvitationResult<TenantInvitationDto>.Success(
            ToDto(invitation, roleCodes, localSecret: null, DateTimeOffset.UtcNow));
    }

    public async Task<TenantInvitationResult<TenantInvitationAcceptanceDto>> AcceptAsync(
        TenantInvitationAcceptInput input,
        CancellationToken cancellationToken)
    {
        if (!IsValidSecret(input.Secret))
            return Failure<TenantInvitationAcceptanceDto>("A valid invitation secret is required.", 400);
        if (string.IsNullOrWhiteSpace(input.Issuer) || input.Issuer.Length > 255 ||
            string.IsNullOrWhiteSpace(input.Subject) || input.Subject.Length > 255)
            return Failure<TenantInvitationAcceptanceDto>("The validated OIDC issuer and subject are required.", 401);
        if (!input.EmailVerified || !TryNormalizeEmail(input.VerifiedEmail, out var verifiedEmail))
            return Failure<TenantInvitationAcceptanceDto>(
                "The authenticated identity must provide a verified email address.", 403);

        var secretHash = HashSecret(input.Secret!);
        var lockedInvitation = await LockInvitationBySecretHashAsync(secretHash, cancellationToken);
        if (lockedInvitation is null)
            return Failure<TenantInvitationAcceptanceDto>("Invitation not found or no longer valid.", 404);

        tenantContext.SetTenant(lockedInvitation.Value.TenantId);
        var invitation = await db.TenantInvitations
            .Include(value => value.RoleAssignments)
                .ThenInclude(value => value.Scopes)
            .SingleOrDefaultAsync(
                value => value.Id == lockedInvitation.Value.Id &&
                         value.TenantId == lockedInvitation.Value.TenantId,
                cancellationToken);
        if (invitation is null)
            return Failure<TenantInvitationAcceptanceDto>("Invitation not found or no longer valid.", 404);

        var now = DateTimeOffset.UtcNow;
        if (invitation.Status != TenantInvitationStatuses.Pending)
            return Failure<TenantInvitationAcceptanceDto>("The invitation has already been used or is no longer active.", 409);
        if (invitation.ExpiresAtUtc <= now)
        {
            invitation.Status = TenantInvitationStatuses.Expired;
            AddInvitationAudit(
                invitation,
                action: "Expired",
                previousStatus: TenantInvitationStatuses.Pending,
                newStatus: TenantInvitationStatuses.Expired,
                input.Issuer,
                input.Subject,
                "Invitation expired before it was accepted.");
            await db.SaveChangesAsync(cancellationToken);
            return Failure<TenantInvitationAcceptanceDto>("The invitation has expired.", 409);
        }
        if (!string.Equals(invitation.InvitedEmail, verifiedEmail, StringComparison.Ordinal))
            return Failure<TenantInvitationAcceptanceDto>(
                "The verified email address does not match this invitation.", 403);

        if (invitation.RoleAssignments.Count == 0)
            return Failure<TenantInvitationAcceptanceDto>("The invitation has no requested roles.", 409);

        var roleIds = invitation.RoleAssignments.Select(value => value.RoleId).Distinct().ToArray();
        var roles = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == invitation.TenantId && roleIds.Contains(value.Id))
            .ToDictionaryAsync(value => value.Id, cancellationToken);

        var tenant = await db.Tenants.IgnoreQueryFilters()
            .SingleOrDefaultAsync(value => value.Id == invitation.TenantId, cancellationToken);
        if (tenant is null)
            return Failure<TenantInvitationAcceptanceDto>("The invited tenant is no longer available.", 409);

        var isInitialAdministratorInvitation =
            invitation.RoleAssignments.Count == 1 &&
            roles.TryGetValue(invitation.RoleAssignments.Single().RoleId, out var initialAdministratorRole) &&
            (initialAdministratorRole.Code == TenantRoles.TenantAdmin ||
             initialAdministratorRole.Code == TenantRoles.SoloDoctor) &&
            IsTenantWideInvitationScope(invitation.RoleAssignments.Single());

        if (tenant.Status != TenantStatuses.Active &&
            !(tenant.Status == TenantStatuses.Provisioning && isInitialAdministratorInvitation))
            return Failure<TenantInvitationAcceptanceDto>("The invited tenant is not active.", 409);

        if (isInitialAdministratorInvitation)
        {
            var creatorIsActivePlatformOperator = await db.PlatformOperators.IgnoreQueryFilters()
                .AnyAsync(
                    value => value.Issuer == invitation.CreatedByIssuer &&
                             value.Subject == invitation.CreatedBySubject &&
                             value.IsActive,
                    cancellationToken);
            if (!creatorIsActivePlatformOperator)
                return Failure<TenantInvitationAcceptanceDto>(
                    "The PlatformOperator who issued this initial administrator invitation is no longer active.",
                    403);

            if (!await LockTenantAsync(invitation.TenantId, cancellationToken))
                return Failure<TenantInvitationAcceptanceDto>("The invited tenant is no longer available.", 409);
            tenant = await db.Tenants.IgnoreQueryFilters()
                .SingleOrDefaultAsync(value => value.Id == invitation.TenantId, cancellationToken);
            if (tenant is null || tenant.Status != TenantStatuses.Provisioning)
                return Failure<TenantInvitationAcceptanceDto>(
                    "The initial administrator invitation is only valid while the tenant is provisioning.", 409);
            var hasAnyMembership = await db.TenantMemberships.IgnoreQueryFilters()
                .AnyAsync(value => value.TenantId == invitation.TenantId, cancellationToken);
            if (hasAnyMembership)
                return Failure<TenantInvitationAcceptanceDto>(
                    "The initial administrator has already been provisioned for this tenant.", 409);
        }
        foreach (var requested in invitation.RoleAssignments)
        {
            if (!roles.TryGetValue(requested.RoleId, out var role) ||
                !role.IsActive ||
                role.PermissionsRevision != requested.PermissionsRevision)
                return Failure<TenantInvitationAcceptanceDto>(
                    "A requested role has changed or is no longer active. Ask the tenant administrator for a new invitation.",
                    409);
            if (!await AreScopesStillValidAsync(invitation.TenantId, ToScopes(requested), cancellationToken))
                return Failure<TenantInvitationAcceptanceDto>(
                    "A requested organization scope is no longer valid. Ask the tenant administrator for a new invitation.",
                    409);
            if (!await AreRoleGrantsStillAssignableAsync(invitation.TenantId, role, cancellationToken))
                return Failure<TenantInvitationAcceptanceDto>(
                    "A requested role now contains a gated permission and cannot be assigned.",
                    409);
            if (requested.EffectiveUntilUtc.HasValue && requested.EffectiveUntilUtc.Value <= now)
                return Failure<TenantInvitationAcceptanceDto>(
                    "A requested role assignment has already expired.", 409);
        }

        var membership = await db.TenantMemberships
            .IgnoreQueryFilters()
            .Include(value => value.Scopes)
            .SingleOrDefaultAsync(
                value => value.TenantId == invitation.TenantId &&
                         value.Issuer == input.Issuer &&
                         value.Subject == input.Subject,
                cancellationToken);
        var membershipCreated = false;
        if (membership is not null && !membership.IsActive)
            return Failure<TenantInvitationAcceptanceDto>(
                "The existing tenant membership is deactivated. Ask the tenant administrator to reactivate it before accepting this invitation.",
                409);

        if (membership is null)
        {
            var firstRequested = invitation.RoleAssignments
                .OrderBy(value => value.Id)
                .First();
            var firstRole = roles[firstRequested.RoleId];
            var identity = await UserIdentityResolver.ResolveAsync(
                db, input.Issuer!, input.Subject!, cancellationToken);
            membership = new TenantMembership
            {
                TenantId = invitation.TenantId,
                UserIdentityId = identity.Id,
                Issuer = input.Issuer!,
                Subject = input.Subject!,
                Role = firstRole.Code,
                IsActive = true
            };
            AddLegacyScopes(membership, ToScopes(firstRequested));
            db.TenantMemberships.Add(membership);
            membershipCreated = true;
        }

        var requestedRoleIds = invitation.RoleAssignments.Select(value => value.RoleId).ToArray();
        var alreadyAssignedRoleIds = await db.MembershipRoleAssignments
            .IgnoreQueryFilters()
            .Where(value => value.TenantId == invitation.TenantId &&
                            value.MembershipId == membership.Id &&
                            requestedRoleIds.Contains(value.RoleId) &&
                            value.Status == MembershipRoleAssignmentStatuses.Active)
            .Select(value => value.RoleId)
            .ToArrayAsync(cancellationToken);
        if (alreadyAssignedRoleIds.Length > 0)
            return Failure<TenantInvitationAcceptanceDto>(
                "The membership already has an active assignment for one or more requested roles. Ask the tenant administrator to revise the invitation.",
                409);

        var assignedRoles = new List<string>(invitation.RoleAssignments.Count);
        foreach (var requested in invitation.RoleAssignments)
        {
            var role = roles[requested.RoleId];
            var scopes = ToScopes(requested);
            var assignment = new MembershipRoleAssignment
            {
                TenantId = invitation.TenantId,
                MembershipId = membership.Id,
                RoleId = role.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = requested.EffectiveFromUtc,
                EffectiveUntilUtc = requested.EffectiveUntilUtc,
                AssignedByIssuer = invitation.CreatedByIssuer,
                AssignedBySubject = invitation.CreatedBySubject,
                Reason = requested.Reason
            };
            foreach (var scope in scopes)
            {
                assignment.Scopes.Add(new MembershipRoleAssignmentScope
                {
                    TenantId = invitation.TenantId,
                    RoleAssignmentId = assignment.Id,
                    ScopeType = scope.ScopeType,
                    HospitalId = scope.HospitalId,
                    DepartmentId = scope.DepartmentId
                });
            }

            db.MembershipRoleAssignments.Add(assignment);
            db.MembershipRoleAssignmentAudits.Add(new MembershipRoleAssignmentAudit
            {
                TenantId = invitation.TenantId,
                MembershipId = membership.Id,
                RoleAssignmentId = assignment.Id,
                Action = "Created",
                ActorIssuer = input.Issuer,
                ActorSubject = input.Subject,
                Reason = $"Accepted tenant invitation {invitation.Id:D}",
                PreviousStateJson = null,
                NewStateJson = JsonSerializer.Serialize(
                    CreateAssignmentSnapshot(role.Code, MembershipRoleAssignmentStatuses.Active,
                        requested.EffectiveFromUtc, requested.EffectiveUntilUtc, scopes),
                    FingerprintJsonOptions)
            });
            assignedRoles.Add(role.Code);
        }

        invitation.Status = TenantInvitationStatuses.Accepted;
        invitation.AcceptedByIssuer = input.Issuer;
        invitation.AcceptedBySubject = input.Subject;
        invitation.AcceptedAtUtc = now;
        AddInvitationAudit(
            invitation,
            action: "Accepted",
            previousStatus: TenantInvitationStatuses.Pending,
            newStatus: TenantInvitationStatuses.Accepted,
            input.Issuer,
            input.Subject,
            "Invitation accepted by the validated OIDC identity.");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Failure<TenantInvitationAcceptanceDto>(
                "The tenant membership or role assignment already exists. Ask the administrator to review the invitation.",
                409);
        }

        if (emailSender is not null && emailSender.IsEnabled)
        {
            await emailSender.SendInvitationAcceptedNotificationAsync(
                new TenantInvitationAcceptedEmailMessage(
                    invitation.Id,
                    invitation.TenantId,
                    invitation.InvitedEmail,
                    Array.AsReadOnly(assignedRoles.ToArray()),
                    now),
                cancellationToken);
        }

        return TenantInvitationResult<TenantInvitationAcceptanceDto>.Success(
            new TenantInvitationAcceptanceDto(
                invitation.Id,
                invitation.TenantId,
                membership.Id,
                membershipCreated,
                Array.AsReadOnly(assignedRoles.ToArray()),
                now),
            201);
    }

    private async Task<ValidatedInvitationRoleResult> ValidateRequestedRoleAsync(
        Guid tenantId,
        TenantInvitationRequestedRoleInput input,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.RoleCode) || input.RoleCode.Length > 50)
            return ValidatedInvitationRoleResult.Failure("A valid tenant role code is required.", 400);

        var scopeResult = await ResolveScopesAsync(input.Scopes, cancellationToken);
        if (scopeResult.Error is not null)
            return ValidatedInvitationRoleResult.Failure(scopeResult.Error, scopeResult.StatusCode);

        var role = await db.TenantRoles
            .AsNoTracking()
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId &&
                         value.Code == input.RoleCode.Trim() &&
                         value.IsActive,
                cancellationToken);
        if (role is null)
            return ValidatedInvitationRoleResult.Failure(
                "The requested tenant role is not active or does not exist.", 400);

        if (!await AreRoleGrantsStillAssignableAsync(tenantId, role, cancellationToken))
            return ValidatedInvitationRoleResult.Failure(
                "The requested role contains no valid grants or includes a gated permission.", 409);

        var permissions = await db.TenantRolePermissions
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
            .Select(value => value.PermissionCode)
            .ToArrayAsync(cancellationToken);

        IReadOnlyList<OrganizationScope> delegatedScopes;
        if (role.IsSystem)
        {
            // Allowlisted operational system roles may be delegated by HospitalAdmin/TenantAdmin.
            // ClinicalUser (Doctor / Clinician) may be invited by TenantAdmin (or any future
            // holder of membership.role.assign.clinical-system) at Tenant scope.
            var canDelegateClinical =
                TenantPermissionCatalog.CanAssignClinicalSystemRole(role.Code) &&
                (roleAssignmentContext.GetAuthorizedScopes(
                        TenantPermissions.MembershipManage,
                        TenantPermissions.MembershipRoleAssignClinicalSystem)
                    .Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant) ||
                 roleAssignmentContext.GetAuthorizedScopes(
                        TenantPermissions.MembershipManage,
                        TenantPermissions.MembershipRoleAssignNonClinicalSystem)
                    .Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant));
            if (!TenantPermissionCatalog.CanAssignNonClinicalSystemRole(role.Code) && !canDelegateClinical)
                return ValidatedInvitationRoleResult.Failure(
                    "This system role is not available through operational role delegation.",
                    403);

            // A newly invited HospitalAdmin is an operational administrator for
            // one physical hospital only; invitations must not create a tenant-wide
            // or multi-Hospital administrator.
            if (role.Code == TenantRoles.HospitalAdmin &&
                (scopeResult.Scopes.Count != 1 ||
                 scopeResult.Scopes[0].ScopeType != OrganizationScopeTypes.Hospital ||
                 !scopeResult.Scopes[0].HospitalId.HasValue))
            {
                return ValidatedInvitationRoleResult.Failure(
                    "New HospitalAdmin assignments must be scoped to exactly one Hospital. Tenant-wide and multi-Hospital assignments are not allowed.",
                    403);
            }

            // Preserve the legacy HospitalAdmin delegation capability while
            // allowing the narrow TenantAdmin-only non-clinical capability.
            // Each permission pair is evaluated on the same active assignment.
            delegatedScopes = roleAssignmentContext.GetAuthorizedScopes(
                    new[] { TenantPermissions.MembershipManage, TenantPermissions.MembershipRoleAssignSystem })
                .Concat(roleAssignmentContext.GetAuthorizedScopes(
                    new[] { TenantPermissions.MembershipManage, TenantPermissions.MembershipRoleAssignNonClinicalSystem }))
                .Distinct()
                .ToArray();
        }
        else
        {
            var requiredPermissions = new[] { TenantPermissions.MembershipManage }
                .Concat(permissions)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            delegatedScopes = roleAssignmentContext.GetAuthorizedScopes(requiredPermissions);
        }

        if (!CanScopesBeManagedBy(scopeResult.Scopes, delegatedScopes))
            return ValidatedInvitationRoleResult.Failure(
                role.IsSystem
                    ? "You do not have explicit authority to invite this system role within the requested scopes."
                    : "You cannot invite a custom role that grants permissions beyond your delegated authority.",
                403);

        var effectiveFrom = input.EffectiveFromUtc?.ToUniversalTime() ?? now;
        var effectiveUntil = input.EffectiveUntilUtc?.ToUniversalTime();
        if (effectiveUntil.HasValue &&
            (effectiveUntil.Value <= effectiveFrom || effectiveUntil.Value <= now))
            return ValidatedInvitationRoleResult.Failure(
                "A requested role assignment must have an end time later than now and its effective start time.",
                400);

        return ValidatedInvitationRoleResult.Success(
            new ValidatedInvitationRole(
                role,
                scopeResult.Scopes,
                effectiveFrom,
                effectiveUntil,
                input.EffectiveFromUtc?.ToUniversalTime(),
                input.EffectiveUntilUtc?.ToUniversalTime(),
                reason));
    }

    private async Task<ScopeResolution> ResolveScopesAsync(
        IReadOnlyList<TenantMembershipScopeInput>? inputs,
        CancellationToken cancellationToken)
    {
        if (inputs is null || inputs.Count is < 1 or > 25)
            return ScopeResolution.Failure("At least one and no more than 25 organization scopes are required.", 400);

        var scopes = new List<OrganizationScope>(inputs.Count);
        foreach (var input in inputs)
        {
            if (!OrganizationScopeTypes.IsKnown(input.ScopeType))
                return ScopeResolution.Failure("An organization scope type is not supported.", 400);

            switch (input.ScopeType)
            {
                case OrganizationScopeTypes.Tenant:
                    if (input.HospitalId.HasValue || input.DepartmentId.HasValue)
                        return ScopeResolution.Failure(
                            "Tenant scope must not include hospital or department identifiers.", 400);
                    scopes.Add(new OrganizationScope(OrganizationScopeTypes.Tenant));
                    break;

                case OrganizationScopeTypes.Hospital:
                    if (!input.HospitalId.HasValue || input.HospitalId == Guid.Empty || input.DepartmentId.HasValue)
                        return ScopeResolution.Failure(
                            "Hospital scope requires a hospital ID and no department ID.", 400);
                    if (!await db.Hospitals.AnyAsync(
                            value => value.Id == input.HospitalId.Value, cancellationToken))
                        return ScopeResolution.Failure(
                            "The selected hospital does not exist in this tenant.", 404);
                    scopes.Add(new OrganizationScope(OrganizationScopeTypes.Hospital, input.HospitalId));
                    break;

                case OrganizationScopeTypes.Department:
                    if (!input.DepartmentId.HasValue || input.DepartmentId == Guid.Empty)
                        return ScopeResolution.Failure("Department scope requires a department ID.", 400);
                    var department = await db.Departments.AsNoTracking()
                        .Where(value => value.Id == input.DepartmentId.Value)
                        .Select(value => new { value.Id, value.HospitalId })
                        .SingleOrDefaultAsync(cancellationToken);
                    if (department is null)
                        return ScopeResolution.Failure(
                            "The selected department does not exist in this tenant.", 404);
                    if (input.HospitalId.HasValue && input.HospitalId.Value != department.HospitalId)
                        return ScopeResolution.Failure(
                            "The department does not belong to the supplied hospital.", 400);
                    scopes.Add(new OrganizationScope(
                        OrganizationScopeTypes.Department, department.HospitalId, department.Id));
                    break;
            }
        }

        if (scopes.Distinct().Count() != scopes.Count)
            return ScopeResolution.Failure("Duplicate organization scopes are not allowed.", 400);
        if (scopes.Any(value => value.ScopeType == OrganizationScopeTypes.Tenant) && scopes.Count != 1)
            return ScopeResolution.Failure(
                "Tenant-wide scope cannot be combined with hospital or department scopes.", 400);

        var hospitalScopes = scopes
            .Where(value => value.ScopeType == OrganizationScopeTypes.Hospital)
            .Select(value => value.HospitalId)
            .ToHashSet();
        if (scopes.Any(value =>
                value.ScopeType == OrganizationScopeTypes.Department &&
                hospitalScopes.Contains(value.HospitalId)))
            return ScopeResolution.Failure(
                "A department scope is redundant when its hospital scope is already assigned.", 400);

        return ScopeResolution.Success(scopes);
    }

    private async Task<bool> AreRoleGrantsStillAssignableAsync(
        Guid tenantId,
        TenantRole role,
        CancellationToken cancellationToken)
    {
        var permissions = await db.TenantRolePermissions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
            .Select(value => value.PermissionCode)
            .ToArrayAsync(cancellationToken);

        return permissions.Length > 0 &&
               permissions.All(permission =>
               {
                   var definition = TenantPermissionCatalog.Find(permission);
                   return definition is not null &&
                          (definition.IsAssignable || (role.IsSystem && definition.IsSystemOnly));
               });
    }

    private async Task<bool> AreScopesStillValidAsync(
        Guid tenantId,
        IReadOnlyList<OrganizationScope> scopes,
        CancellationToken cancellationToken)
    {
        if (scopes.Count == 0)
            return false;
        if (scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant))
            return scopes.Count == 1 &&
                   scopes[0].HospitalId is null &&
                   scopes[0].DepartmentId is null;

        foreach (var scope in scopes)
        {
            if (scope.ScopeType == OrganizationScopeTypes.Hospital)
            {
                if (!scope.HospitalId.HasValue ||
                    !await db.Hospitals.IgnoreQueryFilters().AnyAsync(
                        value => value.TenantId == tenantId && value.Id == scope.HospitalId.Value,
                        cancellationToken))
                    return false;
            }
            else if (scope.ScopeType == OrganizationScopeTypes.Department)
            {
                if (!scope.HospitalId.HasValue || !scope.DepartmentId.HasValue ||
                    !await db.Departments.IgnoreQueryFilters().AnyAsync(
                        value => value.TenantId == tenantId &&
                                 value.HospitalId == scope.HospitalId.Value &&
                                 value.Id == scope.DepartmentId.Value,
                        cancellationToken))
                    return false;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private async Task<bool> LockTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction;
        if (transaction is null)
            throw new InvalidOperationException(
                "Initial administrator invitation changes require the audited request transaction.");

        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = "SELECT \"Id\" FROM \"tenants\" WHERE \"Id\" = @tenantId FOR UPDATE";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "tenantId";
        parameter.Value = tenantId;
        command.Parameters.Add(parameter);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is not null and not DBNull;
    }

    private static bool IsInitialAdministratorInvitation(
        TenantInvitation invitation,
        Guid tenantAdminRoleId) =>
        invitation.RoleAssignments.Count == 1 &&
        invitation.RoleAssignments.Single().RoleId == tenantAdminRoleId &&
        IsTenantWideInvitationScope(invitation.RoleAssignments.Single());

    private static bool IsTenantWideInvitationScope(TenantInvitationRoleAssignment assignment) =>
        assignment.Scopes.Count == 1 &&
        assignment.Scopes.Single().ScopeType == OrganizationScopeTypes.Tenant &&
        !assignment.Scopes.Single().HospitalId.HasValue &&
        !assignment.Scopes.Single().DepartmentId.HasValue;

    private async Task<bool> LockInvitationAsync(
        Guid tenantId,
        Guid invitationId,
        CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction;
        if (transaction is null)
            throw new InvalidOperationException("Invitation lifecycle changes require the audited request transaction.");

        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = """
            SELECT "Id"
            FROM "tenant_invitations"
            WHERE "TenantId" = @tenantId AND "Id" = @invitationId
            FOR UPDATE
            """;
        var tenantParameter = command.CreateParameter();
        tenantParameter.ParameterName = "tenantId";
        tenantParameter.Value = tenantId;
        command.Parameters.Add(tenantParameter);
        var invitationParameter = command.CreateParameter();
        invitationParameter.ParameterName = "invitationId";
        invitationParameter.Value = invitationId;
        command.Parameters.Add(invitationParameter);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is not null and not DBNull;
    }

    private void AddInvitationAudit(
        TenantInvitation invitation,
        string action,
        string previousStatus,
        string newStatus,
        string? actorIssuer,
        string? actorSubject,
        string reason)
    {
        db.TenantInvitationAudits.Add(new TenantInvitationAudit
        {
            TenantId = invitation.TenantId,
            InvitationId = invitation.Id,
            Action = action,
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            ActorIssuer = actorIssuer,
            ActorSubject = actorSubject,
            Reason = reason
        });
    }

    private async Task<(Guid Id, Guid TenantId)?> LockInvitationBySecretHashAsync(
        string secretHash,
        CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction;
        if (transaction is null)
            throw new InvalidOperationException("Invitation acceptance requires the audited request transaction.");

        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = """
            SELECT "Id", "TenantId"
            FROM "tenant_invitations"
            WHERE "SecretHash" = @secretHash
            FOR UPDATE
            """;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "secretHash";
        parameter.Value = secretHash;
        command.Parameters.Add(parameter);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? (reader.GetGuid(0), reader.GetGuid(1))
            : null;
    }

    private async Task<TenantInvitation?> LoadInvitationAsync(
        Guid tenantId,
        Guid invitationId,
        CancellationToken cancellationToken) =>
        await db.TenantInvitations
            .Include(value => value.RoleAssignments)
                .ThenInclude(value => value.Scopes)
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId && value.Id == invitationId,
                cancellationToken);

    private bool CanManageInvitation(TenantInvitation invitation)
    {
        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(TenantPermissions.MembershipManage);
        return invitation.RoleAssignments.Count > 0 &&
               invitation.RoleAssignments.All(assignment =>
                   CanScopesBeManagedBy(ToScopes(assignment), authorizedScopes));
    }

    private async Task<Dictionary<Guid, string>> GetRoleCodesAsync(
        Guid tenantId,
        TenantInvitation invitation,
        CancellationToken cancellationToken)
    {
        var roleIds = invitation.RoleAssignments.Select(value => value.RoleId).Distinct().ToArray();
        return await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && roleIds.Contains(value.Id))
            .ToDictionaryAsync(value => value.Id, value => value.Code, cancellationToken);
    }

    private async Task<Actor?> GetActiveActorAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (roleAssignmentContext.MembershipId is not Guid membershipId)
            return null;

        return await db.TenantMemberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId &&
                            value.Id == membershipId &&
                            value.IsActive)
            .Select(value => new Actor(value.Issuer, value.Subject))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private bool HasMembershipManagementPermission() =>
        roleAssignmentContext.MembershipId.HasValue &&
        roleAssignmentContext.HasAnyAssignmentPermission(TenantPermissions.MembershipManage);

    private bool TryGetTenantId(out Guid tenantId)
    {
        tenantId = tenantContext.TenantId.GetValueOrDefault();
        return tenantId != Guid.Empty;
    }

    private bool CanExposeLocalSecret() =>
        _options.ExposeLocalInvitationSecret && environment.IsDevelopment();

    private static string GenerateSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string HashSecret(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    private static bool IsValidSecret(string? secret) =>
        !string.IsNullOrWhiteSpace(secret) &&
        secret.Length is >= 40 and <= 64 &&
        secret.All(character =>
            character is >= 'a' and <= 'z' or
                >= 'A' and <= 'Z' or
                >= '0' and <= '9' or '-' or '_');

    private static bool TryNormalizeEmail(string? input, out string normalized)
    {
        normalized = input?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Length is < 3 or > 254)
            return false;

        try
        {
            var address = new MailAddress(normalized);
            return string.Equals(address.Address, normalized, StringComparison.OrdinalIgnoreCase) &&
                   normalized.Contains('@');
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool TryNormalizeReason(string? input, out string reason)
    {
        reason = input?.Trim() ?? string.Empty;
        return reason.Length is >= 3 and <= 500;
    }

    private static bool CanScopesBeManagedBy(
        IReadOnlyList<OrganizationScope> targetScopes,
        IReadOnlyList<OrganizationScope> authorizedScopes) =>
        targetScopes.Count > 0 &&
        targetScopes.All(target => authorizedScopes.Any(authorized =>
            authorized.ScopeType == OrganizationScopeTypes.Tenant ||
            (authorized.ScopeType == OrganizationScopeTypes.Hospital &&
             authorized.HospitalId == target.HospitalId &&
             target.ScopeType is OrganizationScopeTypes.Hospital or OrganizationScopeTypes.Department) ||
            (authorized.ScopeType == OrganizationScopeTypes.Department &&
             target.ScopeType == OrganizationScopeTypes.Department &&
             authorized.HospitalId == target.HospitalId &&
             authorized.DepartmentId == target.DepartmentId)));

    private static IReadOnlyList<OrganizationScope> ToScopes(
        TenantInvitationRoleAssignment assignment) =>
        assignment.Scopes
            .Select(scope => new OrganizationScope(scope.ScopeType, scope.HospitalId, scope.DepartmentId))
            .OrderBy(scope => scope.ScopeType, StringComparer.Ordinal)
            .ThenBy(scope => scope.HospitalId)
            .ThenBy(scope => scope.DepartmentId)
            .ToArray();

    private static void AddRequestedScopes(
        TenantInvitationRoleAssignment assignment,
        IReadOnlyList<OrganizationScope> scopes)
    {
        foreach (var scope in scopes)
        {
            assignment.Scopes.Add(new TenantInvitationRoleAssignmentScope
            {
                TenantId = assignment.TenantId,
                InvitationRoleAssignmentId = assignment.Id,
                ScopeType = scope.ScopeType,
                HospitalId = scope.HospitalId,
                DepartmentId = scope.DepartmentId
            });
        }
    }

    private static void AddLegacyScopes(
        TenantMembership membership,
        IReadOnlyList<OrganizationScope> scopes)
    {
        foreach (var scope in scopes)
        {
            membership.Scopes.Add(new TenantMembershipScope
            {
                TenantId = membership.TenantId,
                MembershipId = membership.Id,
                ScopeType = scope.ScopeType,
                HospitalId = scope.HospitalId,
                DepartmentId = scope.DepartmentId
            });
        }
    }

    private async Task<string?> TrySendInvitationEmailAsync(
        TenantInvitation invitation,
        string secret,
        IReadOnlyList<string> roleCodes,
        bool isInitialAdministrator,
        CancellationToken cancellationToken)
    {
        if (emailSender is null || !emailSender.IsEnabled)
            return null;

        string? temporaryPassword = null;
        string? username = null;
        if (invitedUserProvisioner is not null && invitedUserProvisioner.IsEnabled)
        {
            var candidatePassword = GenerateTemporaryPassword();
            var provisioned = await invitedUserProvisioner.EnsureInvitedUserAsync(
                invitation.InvitedEmail,
                candidatePassword,
                cancellationToken);
            if (provisioned.Provisioned)
            {
                temporaryPassword = candidatePassword;
                username = provisioned.Username;
            }
        }

        var result = await emailSender.SendInvitationAsync(
            new TenantInvitationEmailMessage(
                invitation.Id,
                invitation.TenantId,
                invitation.InvitedEmail,
                secret,
                invitation.ExpiresAtUtc,
                roleCodes,
                isInitialAdministrator,
                temporaryPassword,
                username),
            cancellationToken);
        return result.DeliveryStatus;
    }

    private static string GenerateTemporaryPassword()
    {
        // CSPRNG 16-char password guaranteed to satisfy upper/lower/digit/special rules.
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        const string special = "!@#$%^&*_-+=";
        const string all = upper + lower + digits + special;

        var chars = new char[16];
        chars[0] = upper[RandomNumberGenerator.GetInt32(upper.Length)];
        chars[1] = lower[RandomNumberGenerator.GetInt32(lower.Length)];
        chars[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        chars[3] = special[RandomNumberGenerator.GetInt32(special.Length)];
        for (var i = 4; i < chars.Length; i++)
        {
            chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        }
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    private static TenantInvitationDto ToDto(
        TenantInvitation invitation,
        IReadOnlyDictionary<Guid, string> roleCodes,
        string? localSecret,
        DateTimeOffset now,
        string? deliveryStatusOverride = null)
    {
        var requestedRoles = invitation.RoleAssignments
            .Where(value => roleCodes.ContainsKey(value.RoleId))
            .OrderBy(value => roleCodes[value.RoleId], StringComparer.Ordinal)
            .Select(value => new TenantInvitationRoleAssignmentDto(
                roleCodes[value.RoleId],
                value.EffectiveFromUtc,
                value.EffectiveUntilUtc,
                Array.AsReadOnly(ToScopes(value).ToArray())))
            .ToArray();
        var status = invitation.Status == TenantInvitationStatuses.Pending &&
                     invitation.ExpiresAtUtc <= now
            ? TenantInvitationStatuses.Expired
            : invitation.Status;

        return new TenantInvitationDto(
            invitation.Id,
            invitation.InvitedEmail,
            status,
            invitation.ExpiresAtUtc,
            invitation.CreatedAtUtc,
            invitation.AcceptedAtUtc,
            invitation.RevokedAtUtc,
            invitation.Reason,
            Array.AsReadOnly(requestedRoles),
            localSecret,
            deliveryStatusOverride ?? (localSecret is null ? "NotConfigured" : "DevelopmentHandOff"));
    }

    private static string CreateRequestFingerprint(
        string email,
        DateTimeOffset? requestedExpiresAtUtc,
        string reason,
        IReadOnlyList<ValidatedInvitationRole> roles)
    {
        var canonical = new
        {
            email,
            requestedExpiresAtUtc,
            reason,
            assignments = roles
                .OrderBy(value => value.Role.Code, StringComparer.Ordinal)
                .Select(value => new
                {
                    role = value.Role.Code,
                    requestedEffectiveFromUtc = value.RequestedEffectiveFromUtc,
                    requestedEffectiveUntilUtc = value.RequestedEffectiveUntilUtc,
                    scopes = value.Scopes
                        .OrderBy(scope => scope.ScopeType, StringComparer.Ordinal)
                        .ThenBy(scope => scope.HospitalId)
                        .ThenBy(scope => scope.DepartmentId)
                        .ToArray()
                })
                .ToArray()
        };
        var json = JsonSerializer.Serialize(canonical, FingerprintJsonOptions);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static TenantRoleAssignmentSnapshotDto CreateAssignmentSnapshot(
        string roleCode,
        string status,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset? effectiveUntilUtc,
        IReadOnlyList<OrganizationScope> scopes) =>
        new(roleCode, status, effectiveFromUtc, effectiveUntilUtc, scopes);

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        };

    private static TenantInvitationResult<T> Failure<T>(string error, int statusCode) =>
        TenantInvitationResult<T>.Failure(error, statusCode);

    private sealed record Actor(string Issuer, string Subject);

    private sealed record ValidatedInvitationRole(
        TenantRole Role,
        IReadOnlyList<OrganizationScope> Scopes,
        DateTimeOffset EffectiveFromUtc,
        DateTimeOffset? EffectiveUntilUtc,
        DateTimeOffset? RequestedEffectiveFromUtc,
        DateTimeOffset? RequestedEffectiveUntilUtc,
        string Reason);

    private sealed record ValidatedInvitationRoleResult(
        ValidatedInvitationRole? Value,
        string? Error,
        int StatusCode)
    {
        public static ValidatedInvitationRoleResult Success(ValidatedInvitationRole value) =>
            new(value, null, 200);

        public static ValidatedInvitationRoleResult Failure(string error, int statusCode) =>
            new(null, error, statusCode);
    }

    private sealed record ScopeResolution(
        IReadOnlyList<OrganizationScope> Scopes,
        string? Error,
        int StatusCode)
    {
        public static ScopeResolution Success(IReadOnlyList<OrganizationScope> scopes) =>
            new(scopes, null, 200);

        public static ScopeResolution Failure(string error, int statusCode) =>
            new(Array.Empty<OrganizationScope>(), error, statusCode);
    }
}
