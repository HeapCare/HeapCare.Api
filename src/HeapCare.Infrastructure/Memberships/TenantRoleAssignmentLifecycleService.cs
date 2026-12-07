using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Memberships;

public sealed partial class TenantMembershipAdministrationService
{
    public async Task<TenantMembershipResult<IReadOnlyList<TenantRoleAssignmentDto>>> ListRoleAssignmentsAsync(
        Guid membershipId,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<IReadOnlyList<TenantRoleAssignmentDto>>("Tenant context is required.", 400);
        if (!HasRoleAssignmentManagementPermission())
            return Failure<IReadOnlyList<TenantRoleAssignmentDto>>("Access denied.", 403);
        if (membershipId == Guid.Empty)
            return Failure<IReadOnlyList<TenantRoleAssignmentDto>>("A valid membership identifier is required.", 400);

        var membershipExists = await db.TenantMemberships.AnyAsync(
            value => value.TenantId == tenantId && value.Id == membershipId,
            cancellationToken);
        if (!membershipExists)
            return Failure<IReadOnlyList<TenantRoleAssignmentDto>>("Membership not found.", 404);

        var assignments = await db.MembershipRoleAssignments
            .AsNoTracking()
            .Include(value => value.Scopes)
            .Where(value => value.TenantId == tenantId && value.MembershipId == membershipId)
            .OrderBy(value => value.EffectiveFromUtc)
            .ThenBy(value => value.Id)
            .ToArrayAsync(cancellationToken);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(TenantPermissions.MembershipManage);
        var visibleAssignments = assignments
            .Where(value => CanScopesBeManagedBy(ToAssignmentScopes(value), authorizedScopes))
            .ToArray();

        // A scoped administrator must not learn about assignments outside the
        // exact organization scopes they are delegated to administer.
        if (assignments.Length > 0 && visibleAssignments.Length == 0)
            return Failure<IReadOnlyList<TenantRoleAssignmentDto>>("Membership not found.", 404);

        if (visibleAssignments.Length == 0)
            return TenantMembershipResult<IReadOnlyList<TenantRoleAssignmentDto>>.Success(
                Array.Empty<TenantRoleAssignmentDto>());

        var roleIds = visibleAssignments.Select(value => value.RoleId).Distinct().ToArray();
        var roleCodes = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && roleIds.Contains(value.Id))
            .ToDictionaryAsync(value => value.Id, value => value.Code, cancellationToken);

        var result = visibleAssignments
            .Where(value => roleCodes.ContainsKey(value.RoleId))
            .Select(value => ToRoleAssignmentDto(value, roleCodes[value.RoleId]))
            .ToArray();

        return TenantMembershipResult<IReadOnlyList<TenantRoleAssignmentDto>>.Success(result);
    }

    public async Task<TenantMembershipResult<TenantRoleAssignmentDto>> CreateRoleAssignmentAsync(
        Guid membershipId,
        TenantRoleAssignmentCreateInput input,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantRoleAssignmentDto>("Tenant context is required.", 400);
        if (!HasRoleAssignmentManagementPermission())
            return Failure<TenantRoleAssignmentDto>("Access denied.", 403);
        if (membershipId == Guid.Empty || roleAssignmentContext.MembershipId == membershipId)
            return Failure<TenantRoleAssignmentDto>(
                "Administrators cannot create or change role assignments for their own membership.", 409);
        if (!TryNormalizeAssignmentReason(input.Reason, out var reason))
            return Failure<TenantRoleAssignmentDto>("A reason between 3 and 500 characters is required.", 400);

        // Serialize assignment lifecycle changes within one tenant. This also
        // protects the active (membership, role) uniqueness rule from races.
        if (!await LockTenantAsync(tenantId, cancellationToken))
            return Failure<TenantRoleAssignmentDto>("Tenant not found.", 404);

        var membership = await db.TenantMemberships.SingleOrDefaultAsync(
            value => value.TenantId == tenantId && value.Id == membershipId,
            cancellationToken);
        if (membership is null)
            return Failure<TenantRoleAssignmentDto>("Membership not found.", 404);
        if (!membership.IsActive)
            return Failure<TenantRoleAssignmentDto>(
                "Role assignments cannot be added to an inactive membership.", 409);

        var scopeResolution = await ResolveScopesAsync(input.Scopes, cancellationToken);
        if (scopeResolution.Error is not null)
            return Failure<TenantRoleAssignmentDto>(scopeResolution.Error, scopeResolution.StatusCode);
        if (!CanAssignScopes(scopeResolution.Scopes))
            return Failure<TenantRoleAssignmentDto>(
                "The requested organization scope exceeds your delegated membership-management scope.", 403);

        var roleValidation = await ValidateRoleAssignmentAsync(
            input.RoleCode,
            tenantId,
            scopeResolution.Scopes,
            cancellationToken,
            enforceHospitalAdminHospitalScope: true);
        if (roleValidation.Error is not null)
            return Failure<TenantRoleAssignmentDto>(roleValidation.Error, roleValidation.StatusCode);
        if (!roleValidation.RoleId.HasValue)
            return Failure<TenantRoleAssignmentDto>("The requested tenant role is unavailable.", 409);

        var effectiveFrom = input.EffectiveFromUtc?.ToUniversalTime() ?? DateTimeOffset.UtcNow;
        var effectiveUntil = input.EffectiveUntilUtc?.ToUniversalTime();
        if (effectiveUntil.HasValue && effectiveUntil.Value <= effectiveFrom)
            return Failure<TenantRoleAssignmentDto>(
                "The assignment end time must be later than its effective start time.", 400);

        var duplicate = await db.MembershipRoleAssignments.AnyAsync(
            value => value.TenantId == tenantId &&
                     value.MembershipId == membershipId &&
                     value.RoleId == roleValidation.RoleId!.Value &&
                     value.Status == MembershipRoleAssignmentStatuses.Active,
            cancellationToken);
        if (duplicate)
            return Failure<TenantRoleAssignmentDto>(
                "This membership already has an active assignment for the selected role.", 409);

        var actorMembershipId = roleAssignmentContext.MembershipId;
        var actor = actorMembershipId.HasValue
            ? await db.TenantMemberships.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(value => value.TenantId == tenantId &&
                                value.Id == actorMembershipId.Value &&
                                value.IsActive)
                .Select(value => new { value.Issuer, value.Subject })
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        if (actor is null)
            return Failure<TenantRoleAssignmentDto>("The acting membership is no longer active.", 403);

        var assignment = new MembershipRoleAssignment
        {
            TenantId = tenantId,
            MembershipId = membershipId,
            RoleId = roleValidation.RoleId.Value,
            Status = MembershipRoleAssignmentStatuses.Active,
            EffectiveFromUtc = effectiveFrom,
            EffectiveUntilUtc = effectiveUntil,
            AssignedByIssuer = actor.Issuer,
            AssignedBySubject = actor.Subject,
            Reason = reason
        };
        foreach (var scope in scopeResolution.Scopes)
        {
            assignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = assignment.Id,
                ScopeType = scope.ScopeType,
                HospitalId = scope.HospitalId,
                DepartmentId = scope.DepartmentId
            });
        }

        var roleCode = input.RoleCode!.Trim();
        AddAssignmentHistory(
            tenantId,
            membershipId,
            assignment.Id,
            "Created",
            new AssignmentAuditActor(actor.Issuer, actor.Subject),
            reason,
            previousState: null,
            CreateAssignmentSnapshot(
                roleCode,
                assignment.Status,
                assignment.EffectiveFromUtc,
                assignment.EffectiveUntilUtc,
                scopeResolution.Scopes));

        db.MembershipRoleAssignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);

        return TenantMembershipResult<TenantRoleAssignmentDto>.Success(
            ToRoleAssignmentDto(assignment, roleCode));
    }

    public async Task<TenantMembershipResult<TenantRoleAssignmentDto>> UpdateRoleAssignmentScopesAsync(
        Guid membershipId,
        Guid assignmentId,
        TenantRoleAssignmentScopeUpdateInput input,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantRoleAssignmentDto>("Tenant context is required.", 400);
        if (!HasRoleAssignmentManagementPermission())
            return Failure<TenantRoleAssignmentDto>("Access denied.", 403);
        if (membershipId == Guid.Empty || assignmentId == Guid.Empty ||
            roleAssignmentContext.MembershipId == membershipId)
            return Failure<TenantRoleAssignmentDto>(
                "Administrators cannot change role assignments for their own membership.", 409);
        if (!TryNormalizeAssignmentReason(input.Reason, out var reason))
            return Failure<TenantRoleAssignmentDto>("A reason between 3 and 500 characters is required.", 400);
        if (!await LockTenantAsync(tenantId, cancellationToken))
            return Failure<TenantRoleAssignmentDto>("Tenant not found.", 404);

        var membershipExists = await db.TenantMemberships.AnyAsync(
            value => value.TenantId == tenantId && value.Id == membershipId,
            cancellationToken);
        if (!membershipExists)
            return Failure<TenantRoleAssignmentDto>("Membership not found.", 404);

        var assignment = await db.MembershipRoleAssignments
            .Include(value => value.Scopes)
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId &&
                         value.MembershipId == membershipId &&
                         value.Id == assignmentId,
                cancellationToken);
        if (assignment is null)
            return Failure<TenantRoleAssignmentDto>("Role assignment not found.", 404);
        if (assignment.Status != MembershipRoleAssignmentStatuses.Active)
            return Failure<TenantRoleAssignmentDto>("Only active role assignments can be updated.", 409);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(TenantPermissions.MembershipManage);
        if (!CanScopesBeManagedBy(ToAssignmentScopes(assignment), authorizedScopes))
            return Failure<TenantRoleAssignmentDto>("Role assignment not found.", 404);

        var scopeResolution = await ResolveScopesAsync(input.Scopes, cancellationToken);
        if (scopeResolution.Error is not null)
            return Failure<TenantRoleAssignmentDto>(scopeResolution.Error, scopeResolution.StatusCode);
        if (!CanAssignScopes(scopeResolution.Scopes))
            return Failure<TenantRoleAssignmentDto>(
                "The requested organization scope exceeds your delegated membership-management scope.", 403);

        var roleCode = await db.TenantRoles
            .IgnoreQueryFilters()
            .Where(value => value.TenantId == tenantId && value.Id == assignment.RoleId && value.IsActive)
            .Select(value => value.Code)
            .SingleOrDefaultAsync(cancellationToken);
        if (roleCode is null)
            return Failure<TenantRoleAssignmentDto>("The assigned role is no longer active.", 409);

        var oldScopes = ToAssignmentScopes(assignment);
        var scopeChanged = !oldScopes.ToHashSet().SetEquals(scopeResolution.Scopes);
        var roleValidation = await ValidateRoleAssignmentAsync(
            roleCode,
            tenantId,
            scopeResolution.Scopes,
            cancellationToken,
            enforceHospitalAdminHospitalScope: scopeChanged);
        if (roleValidation.Error is not null)
            return Failure<TenantRoleAssignmentDto>(roleValidation.Error, roleValidation.StatusCode);
        var previousState = CreateAssignmentSnapshot(
            roleCode,
            assignment.Status,
            assignment.EffectiveFromUtc,
            assignment.EffectiveUntilUtc,
            oldScopes);
        var actor = await GetCurrentAssignmentAuditActorAsync(tenantId, cancellationToken);
        if (actor is null)
            return Failure<TenantRoleAssignmentDto>("The acting membership is no longer active.", 403);

        if (!oldScopes.ToHashSet().SetEquals(scopeResolution.Scopes))
        {
            var previousScopes = assignment.Scopes.ToArray();
            db.MembershipRoleAssignmentScopes.RemoveRange(previousScopes);
            await db.SaveChangesAsync(cancellationToken);

            // Keep EF's deleted child rows tracked until their DELETE statements
            // have executed; do not clear this required relationship navigation.
            foreach (var scope in scopeResolution.Scopes)
            {
                db.MembershipRoleAssignmentScopes.Add(new MembershipRoleAssignmentScope
                {
                    TenantId = tenantId,
                    RoleAssignmentId = assignment.Id,
                    ScopeType = scope.ScopeType,
                    HospitalId = scope.HospitalId,
                    DepartmentId = scope.DepartmentId
                });
            }
        }

        assignment.Reason = reason;
        AddAssignmentHistory(
            tenantId,
            membershipId,
            assignment.Id,
            "ScopesUpdated",
            actor,
            reason,
            previousState,
            CreateAssignmentSnapshot(
                roleCode,
                assignment.Status,
                assignment.EffectiveFromUtc,
                assignment.EffectiveUntilUtc,
                scopeResolution.Scopes));
        await db.SaveChangesAsync(cancellationToken);

        return TenantMembershipResult<TenantRoleAssignmentDto>.Success(
            ToRoleAssignmentDto(assignment, roleCode, scopeResolution.Scopes));
    }

    public Task<TenantMembershipResult<TenantRoleAssignmentDto>> RevokeRoleAssignmentAsync(
        Guid membershipId,
        Guid assignmentId,
        string? reason,
        CancellationToken cancellationToken) =>
        SetRoleAssignmentLifecycleAsync(
            membershipId, assignmentId, MembershipRoleAssignmentStatuses.Revoked, reason, cancellationToken);

    public Task<TenantMembershipResult<TenantRoleAssignmentDto>> ExpireRoleAssignmentAsync(
        Guid membershipId,
        Guid assignmentId,
        string? reason,
        CancellationToken cancellationToken) =>
        SetRoleAssignmentLifecycleAsync(
            membershipId, assignmentId, MembershipRoleAssignmentStatuses.Expired, reason, cancellationToken);

    private async Task<TenantMembershipResult<TenantRoleAssignmentDto>> SetRoleAssignmentLifecycleAsync(
        Guid membershipId,
        Guid assignmentId,
        string targetStatus,
        string? reasonInput,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantRoleAssignmentDto>("Tenant context is required.", 400);
        if (!HasRoleAssignmentManagementPermission())
            return Failure<TenantRoleAssignmentDto>("Access denied.", 403);
        if (membershipId == Guid.Empty || assignmentId == Guid.Empty ||
            roleAssignmentContext.MembershipId == membershipId)
            return Failure<TenantRoleAssignmentDto>(
                "Administrators cannot change role assignments for their own membership.", 409);
        if (!TryNormalizeAssignmentReason(reasonInput, out var reason))
            return Failure<TenantRoleAssignmentDto>("A reason between 3 and 500 characters is required.", 400);
        if (!await LockTenantAsync(tenantId, cancellationToken))
            return Failure<TenantRoleAssignmentDto>("Tenant not found.", 404);

        var membership = await db.TenantMemberships
            .SingleOrDefaultAsync(value => value.TenantId == tenantId && value.Id == membershipId,
                cancellationToken);
        if (membership is null)
            return Failure<TenantRoleAssignmentDto>("Membership not found.", 404);

        var assignment = await db.MembershipRoleAssignments
            .Include(value => value.Scopes)
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId &&
                         value.MembershipId == membershipId &&
                         value.Id == assignmentId,
                cancellationToken);
        if (assignment is null)
            return Failure<TenantRoleAssignmentDto>("Role assignment not found.", 404);
        if (assignment.Status != MembershipRoleAssignmentStatuses.Active)
            return Failure<TenantRoleAssignmentDto>("Only active role assignments can change lifecycle.", 409);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(TenantPermissions.MembershipManage);
        if (!CanScopesBeManagedBy(ToAssignmentScopes(assignment), authorizedScopes))
            return Failure<TenantRoleAssignmentDto>("Role assignment not found.", 404);

        var role = await db.TenantRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && value.Id == assignment.RoleId)
            .Select(value => new { value.Code })
            .SingleOrDefaultAsync(cancellationToken);
        if (role is null)
            return Failure<TenantRoleAssignmentDto>("The assigned role no longer exists.", 409);

        var now = DateTimeOffset.UtcNow;
        if (targetStatus == MembershipRoleAssignmentStatuses.Expired &&
            (!assignment.EffectiveUntilUtc.HasValue || assignment.EffectiveUntilUtc.Value > now))
        {
            return Failure<TenantRoleAssignmentDto>(
                "An assignment can be marked expired only after its effective end time has passed.", 409);
        }

        if (membership.IsActive &&
            (role.Code == TenantRoles.TenantAdmin || role.Code == TenantRoles.HospitalAdmin) &&
            assignment.Scopes.Any(value => value.ScopeType == OrganizationScopeTypes.Tenant) &&
            assignment.EffectiveFromUtc <= now &&
            (!assignment.EffectiveUntilUtc.HasValue || assignment.EffectiveUntilUtc.Value > now) &&
            !await HasAnotherActiveTenantWideAdministratorAssignmentAsync(
                tenantId, membershipId, assignmentId, now, cancellationToken))
        {
            return Failure<TenantRoleAssignmentDto>(
                "The last effective tenant-wide administrator assignment cannot be revoked or expired.", 409);
        }

        var actor = await GetCurrentAssignmentAuditActorAsync(tenantId, cancellationToken);
        if (actor is null)
            return Failure<TenantRoleAssignmentDto>("The acting membership is no longer active.", 403);

        var previousState = CreateAssignmentSnapshot(
            role.Code,
            assignment.Status,
            assignment.EffectiveFromUtc,
            assignment.EffectiveUntilUtc,
            ToAssignmentScopes(assignment));

        assignment.Status = targetStatus;
        assignment.Reason = reason;
        if (targetStatus == MembershipRoleAssignmentStatuses.Revoked)
        {
            var revokedAt = now > assignment.EffectiveFromUtc
                ? now
                : assignment.EffectiveFromUtc.AddTicks(1);
            if (!assignment.EffectiveUntilUtc.HasValue || assignment.EffectiveUntilUtc.Value > revokedAt)
                assignment.EffectiveUntilUtc = revokedAt;
        }

        AddAssignmentHistory(
            tenantId,
            membershipId,
            assignment.Id,
            targetStatus,
            actor,
            reason,
            previousState,
            CreateAssignmentSnapshot(
                role.Code,
                assignment.Status,
                assignment.EffectiveFromUtc,
                assignment.EffectiveUntilUtc,
                ToAssignmentScopes(assignment)));

        await db.SaveChangesAsync(cancellationToken);
        return TenantMembershipResult<TenantRoleAssignmentDto>.Success(
            ToRoleAssignmentDto(assignment, role.Code));
    }

    private bool HasRoleAssignmentManagementPermission() =>
        roleAssignmentContext.MembershipId.HasValue &&
        roleAssignmentContext.HasAnyAssignmentPermission(TenantPermissions.MembershipManage);

    private async Task<bool> HasAnotherActiveTenantWideAdministratorAssignmentAsync(
        Guid tenantId,
        Guid excludedMembershipId,
        Guid excludedAssignmentId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Locking the tenant serializes last-admin checks with other assignment
        // changes and avoids two concurrent revocations removing all tenant admins.
        if (!await LockTenantAsync(tenantId, cancellationToken))
            return false;

        var adminRoleIds = await db.TenantRoles
            .IgnoreQueryFilters()
            .Where(value => value.TenantId == tenantId &&
                            (value.Code == TenantRoles.TenantAdmin || value.Code == TenantRoles.HospitalAdmin) &&
                            value.IsActive)
            .Select(value => value.Id)
            .ToArrayAsync(cancellationToken);
        if (adminRoleIds.Length == 0)
            return false;

        return await db.MembershipRoleAssignments
            .IgnoreQueryFilters()
            .AnyAsync(value =>
                value.TenantId == tenantId &&
                value.Id != excludedAssignmentId &&
                value.MembershipId != excludedMembershipId &&
                adminRoleIds.Contains(value.RoleId) &&
                value.Status == MembershipRoleAssignmentStatuses.Active &&
                value.EffectiveFromUtc <= now &&
                (!value.EffectiveUntilUtc.HasValue || value.EffectiveUntilUtc.Value > now) &&
                value.Scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant) &&
                db.TenantMemberships.IgnoreQueryFilters().Any(member =>
                    member.TenantId == tenantId &&
                    member.Id == value.MembershipId &&
                    member.IsActive),
                cancellationToken);
    }

    private static IReadOnlyList<OrganizationScope> ToAssignmentScopes(
        MembershipRoleAssignment assignment) =>
        assignment.Scopes
            .Select(value => new OrganizationScope(
                value.ScopeType, value.HospitalId, value.DepartmentId))
            .OrderBy(value => value.ScopeType, StringComparer.Ordinal)
            .ThenBy(value => value.HospitalId)
            .ThenBy(value => value.DepartmentId)
            .ToArray();

    private static TenantRoleAssignmentDto ToRoleAssignmentDto(
        MembershipRoleAssignment assignment,
        string roleCode,
        IReadOnlyList<OrganizationScope>? scopes = null) =>
        new(
            assignment.Id,
            assignment.RoleId,
            roleCode,
            assignment.Status,
            assignment.EffectiveFromUtc,
            assignment.EffectiveUntilUtc,
            scopes ?? ToAssignmentScopes(assignment),
            assignment.Reason);

    private static bool TryNormalizeAssignmentReason(string? input, out string reason)
    {
        reason = input?.Trim() ?? string.Empty;
        return reason.Length is >= 3 and <= 500;
    }
}
