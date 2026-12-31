using System.Text.Json;
using HeapCare.Application.Assets;
using HeapCare.Application.Clinical;
using HeapCare.Application.DiagnosticsAcute;
using HeapCare.Application.Governance;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Nursing;
using HeapCare.Application.Pharmacy;
using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Application.Wave3;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HeapCare.Infrastructure.Memberships;

public sealed class TenantRoleAdministrationService(
    HeapCareDbContext db,
    ITenantContext tenantContext,
    ITenantRoleAssignmentContext roleAssignmentContext) : ITenantRoleAdministrationService
{
    public Task<IReadOnlyList<TenantPermissionDefinition>> ListAssignablePermissionsAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanManageRoleDefinitions())
            return Task.FromResult<IReadOnlyList<TenantPermissionDefinition>>(Array.Empty<TenantPermissionDefinition>());

        IReadOnlyList<TenantPermissionDefinition> permissions = TenantPermissionCatalog.Definitions
            .Where(definition =>
                definition.IsAssignable &&
                CanDelegatePermission(definition.Code))
            .OrderBy(definition => definition.Module, StringComparer.Ordinal)
            .ThenBy(definition => definition.Resource, StringComparer.Ordinal)
            .ThenBy(definition => definition.Action, StringComparer.Ordinal)
            .ToArray();

        return Task.FromResult(permissions);
    }

    public async Task<IReadOnlyList<TenantRoleDto>> ListAsync(CancellationToken cancellationToken)
    {
        if (!CanManageRoleDefinitions())
            return Array.Empty<TenantRoleDto>();

        if (!TryGetTenantId(out var tenantId))
            return Array.Empty<TenantRoleDto>();

        var roles = await db.TenantRoles
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId)
            .OrderBy(value => value.IsSystem ? 0 : 1)
            .ThenBy(value => value.Name)
            .ThenBy(value => value.Code)
            .ToListAsync(cancellationToken);

        if (roles.Count == 0)
            return Array.Empty<TenantRoleDto>();

        var roleIds = roles.Select(value => value.Id).ToArray();
        var permissions = await db.TenantRolePermissions
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && roleIds.Contains(value.RoleId))
            .Select(value => new { value.RoleId, value.PermissionCode })
            .ToListAsync(cancellationToken);
        var grantsByRole = permissions
            .GroupBy(value => value.RoleId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(value => value.PermissionCode)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray());

        // A membership administrator may see only roles whose complete grants
        // are within their own delegation authority. This prevents exposing
        // or offering role definitions they are not allowed to reproduce.
        return roles
            .Select(role => new
            {
                Role = role,
                Permissions = grantsByRole.GetValueOrDefault(role.Id) ?? Array.Empty<string>()
            })
            .Where(value =>
                value.Role.IsSystem
                    ? (TenantPermissionCatalog.CanAssignNonClinicalSystemRole(value.Role.Code) &&
                       CanDelegateOperationalSystemRoles()) ||
                      (TenantPermissionCatalog.CanAssignClinicalSystemRole(value.Role.Code) &&
                       CanDelegateClinicalSystemRoles())
                    : value.Permissions.Count > 0 &&
                      value.Permissions.All(TenantPermissionCatalog.IsAssignable) &&
                      CanDelegatePermissionSet(value.Permissions))
            .Select(value => ToDto(value.Role, value.Permissions))
            .ToArray();
    }

    public async Task<TenantRoleAdministrationResult<TenantRoleDto>> CreateAsync(
        TenantRoleCreateInput input,
        string actorIssuer,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (!CanManageRoleDefinitions())
            return Failure<TenantRoleDto>(
                "Role definitions can be changed only by a tenant-wide membership administrator.",
                403);
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantRoleDto>("A validated tenant context is required.", 400);
        if (!ValidateActorAndReason(actorIssuer, actorSubject, input.Reason, out var validationError))
            return Failure<TenantRoleDto>(validationError!, 400);
        if (!ValidateDetails(input.Name, input.Description, out var normalizedName, out var normalizedDescription, out validationError))
            return Failure<TenantRoleDto>(validationError!, 400);
        if (!TryValidateDelegatedPermissions(input.PermissionCodes, out var permissionCodes, out validationError))
            return Failure<TenantRoleDto>(validationError!, 403);

        var role = new TenantRole
        {
            TenantId = tenantId,
            Code = CreateCustomRoleCode(),
            Name = normalizedName!,
            Description = normalizedDescription!,
            IsSystem = false,
            IsActive = true,
            PermissionsRevision = 1
        };

        db.TenantRoles.Add(role);
        foreach (var permissionCode in permissionCodes)
        {
            db.TenantRolePermissions.Add(new TenantRolePermission
            {
                TenantId = tenantId,
                RoleId = role.Id,
                PermissionCode = permissionCode
            });
        }

        db.TenantRoleChangeAudits.Add(CreateChangeAudit(
            tenantId,
            role.Id,
            "Created",
            actorIssuer,
            actorSubject,
            input.Reason!,
            string.Empty,
            role.Name,
            string.Empty,
            role.Description,
            Array.Empty<string>(),
            permissionCodes));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Failure<TenantRoleDto>("The custom role could not be created. Retry the request.", 409);
        }

        return TenantRoleAdministrationResult<TenantRoleDto>.Created(
            ToDto(role, permissionCodes));
    }

    public async Task<TenantRoleAdministrationResult<TenantRoleDto>> UpdateAsync(
        Guid roleId,
        TenantRoleUpdateInput input,
        string actorIssuer,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (!CanManageRoleDefinitions())
            return Failure<TenantRoleDto>(
                "Role definitions can be changed only by a tenant-wide membership administrator.",
                403);
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantRoleDto>("A validated tenant context is required.", 400);
        if (roleId == Guid.Empty)
            return Failure<TenantRoleDto>("A valid role identifier is required.", 400);
        if (!ValidateActorAndReason(actorIssuer, actorSubject, input.Reason, out var validationError))
            return Failure<TenantRoleDto>(validationError!, 400);
        if (!ValidateDetails(input.Name, input.Description, out var normalizedName, out var normalizedDescription, out validationError))
            return Failure<TenantRoleDto>(validationError!, 400);
        if (!TryValidateDelegatedPermissions(input.PermissionCodes, out var newPermissions, out validationError))
            return Failure<TenantRoleDto>(validationError!, 403);

        if (!await LockRoleForUpdateAsync(tenantId, roleId, cancellationToken))
            return Failure<TenantRoleDto>("Tenant role not found.", 404);

        var role = await db.TenantRoles
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId && value.Id == roleId,
                cancellationToken);
        if (role is null)
            return Failure<TenantRoleDto>("Tenant role not found.", 404);
        if (role.IsSystem)
            return Failure<TenantRoleDto>("System roles are immutable. Create a custom role instead.", 409);

        var previousName = role.Name;
        var previousDescription = role.Description;
        var oldPermissions = await db.TenantRolePermissions
            .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
            .OrderBy(value => value.PermissionCode)
            .Select(value => value.PermissionCode)
            .ToArrayAsync(cancellationToken);

        var detailsChanged =
            !string.Equals(role.Name, normalizedName, StringComparison.Ordinal) ||
            !string.Equals(role.Description, normalizedDescription, StringComparison.Ordinal);
        var permissionsChanged = !oldPermissions.ToHashSet(StringComparer.Ordinal)
            .SetEquals(newPermissions);

        if (!detailsChanged && !permissionsChanged)
            return TenantRoleAdministrationResult<TenantRoleDto>.Success(ToDto(role, oldPermissions));

        role.Name = normalizedName!;
        role.Description = normalizedDescription!;
        var action = permissionsChanged ? "PermissionsUpdated" : "DetailsUpdated";

        if (permissionsChanged)
        {
            db.TenantRolePermissions.RemoveRange(
                db.TenantRolePermissions.Local.Where(value => value.RoleId == role.Id).ToArray());
            var persistedPermissions = await db.TenantRolePermissions
                .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
                .ToListAsync(cancellationToken);
            db.TenantRolePermissions.RemoveRange(persistedPermissions);

            // Delete and insert in two SaveChanges calls. The middleware's request
            // transaction keeps them atomic with the role update and the audit snapshot.
            await db.SaveChangesAsync(cancellationToken);

            role.PermissionsRevision = checked(role.PermissionsRevision + 1);
            foreach (var permissionCode in newPermissions)
            {
                db.TenantRolePermissions.Add(new TenantRolePermission
                {
                    TenantId = tenantId,
                    RoleId = role.Id,
                    PermissionCode = permissionCode
                });
            }
        }

        db.TenantRoleChangeAudits.Add(CreateChangeAudit(
            tenantId,
            role.Id,
            action,
            actorIssuer,
            actorSubject,
            input.Reason!,
            previousName,
            normalizedName!,
            previousDescription,
            normalizedDescription!,
            oldPermissions,
            newPermissions));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<TenantRoleDto>("The role changed concurrently. Reload it and retry.", 409);
        }
        catch (DbUpdateException)
        {
            return Failure<TenantRoleDto>("The role update could not be persisted. Retry the request.", 409);
        }

        return TenantRoleAdministrationResult<TenantRoleDto>.Success(
            ToDto(role, newPermissions));
    }

    public async Task<TenantRoleAdministrationResult<TenantRoleDto>> SetActiveAsync(
        Guid roleId,
        bool isActive,
        string? reason,
        string actorIssuer,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (!CanManageRoleDefinitions())
            return Failure<TenantRoleDto>(
                "Role definitions can be changed only by a tenant-wide membership administrator.",
                403);
        if (!TryGetTenantId(out var tenantId))
            return Failure<TenantRoleDto>("A validated tenant context is required.", 400);
        if (roleId == Guid.Empty)
            return Failure<TenantRoleDto>("A valid role identifier is required.", 400);
        if (!ValidateActorAndReason(actorIssuer, actorSubject, reason, out var validationError))
            return Failure<TenantRoleDto>(validationError!, 400);

        if (!await LockRoleForUpdateAsync(tenantId, roleId, cancellationToken))
            return Failure<TenantRoleDto>("Tenant role not found.", 404);

        var role = await db.TenantRoles
            .SingleOrDefaultAsync(
                value => value.TenantId == tenantId && value.Id == roleId,
                cancellationToken);
        if (role is null)
            return Failure<TenantRoleDto>("Tenant role not found.", 404);
        if (role.IsSystem)
            return Failure<TenantRoleDto>("System roles cannot be deactivated.", 409);
        if (role.IsActive == isActive)
            return Failure<TenantRoleDto>("The role is already in the requested state.", 409);

        var hasActiveMemberships = await db.TenantMemberships
            .AnyAsync(
                value => value.TenantId == tenantId &&
                         value.Role == role.Code &&
                         value.IsActive,
                cancellationToken);
        if (!isActive && hasActiveMemberships)
            return Failure<TenantRoleDto>(
                "Reassign or deactivate active memberships before deactivating this role.",
                409);

        var permissions = await db.TenantRolePermissions
            .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
            .OrderBy(value => value.PermissionCode)
            .Select(value => value.PermissionCode)
            .ToArrayAsync(cancellationToken);

        role.IsActive = isActive;
        db.TenantRoleChangeAudits.Add(CreateChangeAudit(
            tenantId,
            role.Id,
            isActive ? "Reactivated" : "Deactivated",
            actorIssuer,
            actorSubject,
            reason!,
            role.Name,
            role.Name,
            role.Description,
            role.Description,
            permissions,
            permissions));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<TenantRoleDto>("The role changed concurrently. Reload it and retry.", 409);
        }

        return TenantRoleAdministrationResult<TenantRoleDto>.Success(ToDto(role, permissions));
    }

    private async Task<bool> LockRoleForUpdateAsync(
        Guid tenantId,
        Guid roleId,
        CancellationToken cancellationToken)
    {
        var transaction = db.Database.CurrentTransaction;
        if (transaction is null)
            throw new InvalidOperationException("Role updates require the audited request transaction.");

        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = """
            SELECT "Id" FROM "tenant_roles"
            WHERE "TenantId" = @tenantId AND "Id" = @roleId
            FOR UPDATE
            """;

        var tenantParameter = command.CreateParameter();
        tenantParameter.ParameterName = "tenantId";
        tenantParameter.Value = tenantId;
        command.Parameters.Add(tenantParameter);

        var roleParameter = command.CreateParameter();
        roleParameter.ParameterName = "roleId";
        roleParameter.Value = roleId;
        command.Parameters.Add(roleParameter);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is not null and not DBNull;
    }

    private bool CanManageRoleDefinitions() =>
        roleAssignmentContext.CanAccessTenant(TenantPermissions.MembershipManage);

    private bool CanDelegatePermission(string permissionCode) =>
        CanDelegatePermissionSet([permissionCode]);

    private bool CanDelegateOperationalSystemRoles() =>
        roleAssignmentContext.GetAuthorizedScopes(
                TenantPermissions.MembershipManage,
                TenantPermissions.MembershipRoleAssignSystem)
            .Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant) ||
        roleAssignmentContext.GetAuthorizedScopes(
                TenantPermissions.MembershipManage,
                TenantPermissions.MembershipRoleAssignNonClinicalSystem)
            .Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant);

    private bool CanDelegateClinicalSystemRoles() =>
        roleAssignmentContext.GetAuthorizedScopes(
                TenantPermissions.MembershipManage,
                TenantPermissions.MembershipRoleAssignClinicalSystem)
            .Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant) ||
        roleAssignmentContext.GetAuthorizedScopes(
                TenantPermissions.MembershipManage,
                TenantPermissions.MembershipRoleAssignNonClinicalSystem)
            .Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant);

    private bool CanDelegatePermissionSet(IReadOnlyCollection<string> permissionCodes)
    {
        if (permissionCodes.Count == 0)
            return false;

        // Asset inventory, prescription, IPD request and clinician-governance permissions
        // can be delegated only through explicit custom roles configured by a tenant-wide
        // HospitalAdmin. The administrator does not inherit the delegated capability.
        // Asset APIs still require the target user's separate hospital-scoped assignment;
        // clinical domain services retain their own verified-actor and review gates.
        // Ordinary permissions mixed into the custom role must still be held by the
        // same active tenant-wide HospitalAdmin assignment.
        if (permissionCodes.Any(IsHospitalAdminDelegablePermission))
        {
            var ordinaryPermissions = permissionCodes
                .Where(permission => !IsHospitalAdminDelegablePermission(permission))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            return roleAssignmentContext.Assignments.Any(assignment =>
                assignment.RoleCode == TenantRoles.HospitalAdmin &&
                assignment.Status == "Active" &&
                assignment.Scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant) &&
                assignment.Permissions.Contains(TenantPermissions.MembershipManage, StringComparer.Ordinal) &&
                ordinaryPermissions.All(permission =>
                    assignment.Permissions.Contains(permission, StringComparer.Ordinal)));
        }

        var requiredPermissions = new[] { TenantPermissions.MembershipManage }
            .Concat(permissionCodes)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return roleAssignmentContext.GetAuthorizedScopes(requiredPermissions)
            .Any(scope => scope.ScopeType == OrganizationScopeTypes.Tenant);
    }

    internal static bool IsHospitalAdminDelegablePermission(string permissionCode) =>
        IsHospitalAdminDelegableAssetPermission(permissionCode) ||
        IsHospitalAdminDelegablePrescriptionPermission(permissionCode) ||
        IsHospitalAdminDelegablePharmacyPermission(permissionCode) ||
        IsHospitalAdminDelegableIpdPermission(permissionCode) ||
        IsHospitalAdminDelegableClinicianGovernancePermission(permissionCode) ||
        IsHospitalAdminDelegableProcurementPermission(permissionCode) ||
        IsHospitalAdminDelegableClinicalChartPermission(permissionCode) ||
        IsHospitalAdminDelegableNursingPermission(permissionCode) ||
        IsHospitalAdminDelegableDiagnosticsAcutePermission(permissionCode) ||
        IsHospitalAdminDelegableEnterpriseOpsPermission(permissionCode) ||
        IsHospitalAdminDelegableGovernancePermission(permissionCode);

    private static bool IsHospitalAdminDelegablePharmacyPermission(string permissionCode) =>
        permissionCode is
            PrescriptionPermissions.PharmacyInboxRead or
            PrescriptionPermissions.PharmacyInboxManage or
            PharmacyPermissions.DispenseManage or
            PharmacyPermissions.InventoryRead or
            PharmacyPermissions.InventoryManage or
            PharmacyPermissions.ReturnManage or
            PharmacyPermissions.RecallManage;

    private static bool IsHospitalAdminDelegableProcurementPermission(string permissionCode) =>
        permissionCode is
            ProcurementVendorPermissions.Read or
            ProcurementVendorPermissions.Manage or
            ProcurementRequisitionPermissions.Read or
            ProcurementRequisitionPermissions.Manage or
            ProcurementRequisitionPermissions.Approve or
            ProcurementQuotationPermissions.Read or
            ProcurementQuotationPermissions.Manage or
            PurchaseOrderPermissions.Read or
            PurchaseOrderPermissions.Manage or
            PurchaseOrderPermissions.Approve or
            GoodsReceiptPermissions.Read or
            GoodsReceiptPermissions.Manage or
            InventoryPermissions.Read or
            InventoryPermissions.Manage;

    private static bool IsHospitalAdminDelegableDiagnosticsAcutePermission(string permissionCode) =>
        permissionCode is
            DiagnosticsAcutePermissions.LisRead or
            DiagnosticsAcutePermissions.LisManage or
            DiagnosticsAcutePermissions.RisRead or
            DiagnosticsAcutePermissions.RisManage or
            DiagnosticsAcutePermissions.BloodBankRead or
            DiagnosticsAcutePermissions.BloodBankManage or
            DiagnosticsAcutePermissions.EmergencyRead or
            DiagnosticsAcutePermissions.EmergencyManage or
            DiagnosticsAcutePermissions.OtRead or
            DiagnosticsAcutePermissions.OtManage or
            DiagnosticsAcutePermissions.IcuRead or
            DiagnosticsAcutePermissions.IcuManage or
            DiagnosticsAcutePermissions.SpecialtyRead or
            DiagnosticsAcutePermissions.SpecialtyManage;

    // Deliberately excludes Wave3Permissions.SubscriptionManage (platform/tenant commercial scope).
    private static bool IsHospitalAdminDelegableEnterpriseOpsPermission(string permissionCode) =>
        permissionCode is
            Wave3Permissions.InsuranceManage or
            Wave3Permissions.AccountingManage or
            Wave3Permissions.QualityManage or
            Wave3Permissions.SafetyManage or
            Wave3Permissions.LegalManage or
            Wave3Permissions.AnalyticsRead or
            Wave3Permissions.WorkflowManage or
            Wave3Permissions.DocumentManage;

    // Deliberately excludes GovernancePermissions.EntitlementManage, BreakGlassManage,
    // and all activation-gated / security-held Wave 4 permissions (M22, M23, M24, M38, M39).
    private static bool IsHospitalAdminDelegableGovernancePermission(string permissionCode) =>
        permissionCode is
            GovernancePermissions.AssetWorkOrderManage or
            GovernancePermissions.AssetCalibrationManage or
            GovernancePermissions.FacilityInspectionManage or
            GovernancePermissions.AccessReviewManage or
            GovernancePermissions.PrivacyConsentManage or
            GovernancePermissions.PrivacyDsrManage;

    private static bool IsHospitalAdminDelegableAssetPermission(string permissionCode) =>
        permissionCode is AssetPermissions.Read or AssetPermissions.Manage or
            AssetPermissions.ServiceRead or AssetPermissions.ServiceRecord;

    private static bool IsHospitalAdminDelegablePrescriptionPermission(string permissionCode) =>
        permissionCode is
            PrescriptionPermissions.CatalogueRead or
            PrescriptionPermissions.CatalogueManage or
            PrescriptionPermissions.Read or
            PrescriptionPermissions.Manage or
            PrescriptionPermissions.Sign or
            PrescriptionPermissions.Cancel;

    // Core IPD admission/bed/transfer/discharge grants remain excluded from HospitalAdmin
    // delegation pending hospital #200 SOP approval (enforced by TenantRoleAdministrationApiTests).
    private static bool IsHospitalAdminDelegableIpdPermission(string permissionCode) =>
        permissionCode is
            InpatientPermissions.AdmissionRequest or
            InpatientPermissions.AdmissionApprove or
            InpatientPermissions.BedBoardRead or
            InpatientPermissions.BedReserve or
            InpatientPermissions.BedHousekeeping or
            InpatientPermissions.BedBlockManage or
            InpatientPermissions.BedBlockedOverride;

    private static bool IsHospitalAdminDelegableClinicalChartPermission(string permissionCode) =>
        permissionCode is ClinicalChartPermissions.Read or ClinicalChartPermissions.Manage;

    private static bool IsHospitalAdminDelegableNursingPermission(string permissionCode) =>
        permissionCode is NursingPermissions.CareRead or NursingPermissions.CareManage or NursingPermissions.MarManage;

    private static bool IsHospitalAdminDelegableClinicianGovernancePermission(string permissionCode) =>
        permissionCode is
            ClinicianIdentityPermissions.Read or
            ClinicianIdentityPermissions.LinkRequest or
            ClinicianIdentityPermissions.LinkApprove or
            ClinicianIdentityPermissions.CredentialRead or
            ClinicianIdentityPermissions.CredentialManage or
            ClinicianIdentityPermissions.PrivilegeRead or
            ClinicianIdentityPermissions.PrivilegeManage;

    private bool TryGetTenantId(out Guid tenantId)
    {
        tenantId = tenantContext.TenantId.GetValueOrDefault();
        return tenantId != Guid.Empty;
    }

    private bool TryValidateDelegatedPermissions(
        IReadOnlyList<string>? requested,
        out IReadOnlyList<string> normalized,
        out string? error)
    {
        normalized = Array.Empty<string>();
        error = null;

        if (requested is null || requested.Count == 0 || requested.Count > 100)
        {
            error = "Select at least one and no more than 100 permissions.";
            return false;
        }

        var values = requested
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .ToArray();
        if (values.Length != requested.Count ||
            values.Distinct(StringComparer.Ordinal).Count() != values.Length)
        {
            error = "Permission codes must be non-empty and unique.";
            return false;
        }

        if (values.Any(value => !TenantPermissionCatalog.IsAssignable(value)))
        {
            error = "One or more requested permissions are unknown or gated from assignment.";
            return false;
        }

        if (!CanDelegatePermissionSet(values))
        {
            error = "All delegated permissions and membership.manage must be held together on one tenant-scoped role assignment.";
            return false;
        }

        normalized = values.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        return true;
    }

    private static bool ValidateDetails(
        string? nameInput,
        string? descriptionInput,
        out string? name,
        out string? description,
        out string? error)
    {
        name = nameInput?.Trim();
        description = descriptionInput?.Trim();
        error = null;

        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            error = "Role name is required and must not exceed 100 characters.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(description) || description.Length > 500)
        {
            error = "Role description is required and must not exceed 500 characters.";
            return false;
        }

        return true;
    }

    private static bool ValidateActorAndReason(
        string actorIssuer,
        string actorSubject,
        string? reasonInput,
        out string? error)
    {
        var reason = reasonInput?.Trim();
        error = null;
        if (string.IsNullOrWhiteSpace(actorIssuer) || actorIssuer.Length > 255 ||
            string.IsNullOrWhiteSpace(actorSubject) || actorSubject.Length > 255)
        {
            error = "A validated actor issuer and subject are required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Length < 10 || reason.Length > 500)
        {
            error = "A change reason between 10 and 500 characters is required.";
            return false;
        }

        return true;
    }

    private static string CreateCustomRoleCode() =>
        "custom_" + Guid.NewGuid().ToString("N")[..20];

    private static TenantRoleChangeAudit CreateChangeAudit(
        Guid tenantId,
        Guid roleId,
        string action,
        string actorIssuer,
        string actorSubject,
        string reason,
        string previousName,
        string newName,
        string previousDescription,
        string newDescription,
        IReadOnlyList<string> previousPermissions,
        IReadOnlyList<string> newPermissions) =>
        new()
        {
            TenantId = tenantId,
            RoleId = roleId,
            Action = action,
            ActorIssuer = actorIssuer,
            ActorSubject = actorSubject,
            Reason = reason.Trim(),
            PreviousName = previousName,
            NewName = newName,
            PreviousDescription = previousDescription,
            NewDescription = newDescription,
            PreviousPermissionCodesJson = JsonSerializer.Serialize(previousPermissions),
            NewPermissionCodesJson = JsonSerializer.Serialize(newPermissions)
        };

    private static TenantRoleDto ToDto(TenantRole role, IReadOnlyList<string> permissions) =>
        new(
            role.Id,
            role.Code,
            role.Name,
            role.Description,
            role.IsSystem,
            role.IsActive,
            permissions,
            role.CreatedAtUtc,
            role.UpdatedAtUtc);

    private static TenantRoleAdministrationResult<T> Failure<T>(string error, int statusCode) =>
        TenantRoleAdministrationResult<T>.Failure(error, statusCode);
}
