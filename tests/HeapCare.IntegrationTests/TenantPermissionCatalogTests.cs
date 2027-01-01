using HeapCare.Application.Appointments;
using HeapCare.Application.Auditing;
using HeapCare.Application.Billing;
using HeapCare.Application.Clinical;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Procurement;
using HeapCare.Application.Patients;
using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using Xunit;

namespace HeapCare.IntegrationTests;

public sealed class TenantPermissionCatalogTests
{
    [Fact]
    public void PermissionCatalog_ContainsUniqueStableCodesAndDescriptiveMetadata()
    {
        var definitions = TenantPermissionCatalog.Definitions;

        Assert.NotEmpty(definitions);
        Assert.Equal(
            definitions.Count,
            definitions.Select(permission => permission.Code).Distinct(StringComparer.Ordinal).Count());

        Assert.All(definitions, permission =>
        {
            Assert.False(string.IsNullOrWhiteSpace(permission.Code));
            Assert.False(string.IsNullOrWhiteSpace(permission.Module));
            Assert.False(string.IsNullOrWhiteSpace(permission.Resource));
            Assert.False(string.IsNullOrWhiteSpace(permission.Action));
            Assert.False(string.IsNullOrWhiteSpace(permission.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(permission.Description));
        });
    }

    [Fact]
    public void SystemRoleCatalog_PreservesLegacyGrantsAndDefinesLeastPrivilegeTenantAdmin()
    {
        var expectedRoles = new[]
        {
            TenantRoles.HospitalAdmin,
            TenantRoles.TenantAdmin,
            TenantRoles.FacilityManager,
            TenantRoles.FacilityViewer,
            TenantRoles.PatientRegistrar,
            TenantRoles.ClinicalUser,
            TenantRoles.SoloDoctor,
            TenantRoles.Nurse,
            TenantRoles.Pharmacist,
            TenantRoles.BillingOperator
        };

        Assert.Equal(
            expectedRoles.OrderBy(role => role, StringComparer.Ordinal),
            TenantPermissionCatalog.SystemRoles
                .Select(role => role.Code)
                .OrderBy(role => role, StringComparer.Ordinal));

        AssertGrants(
            TenantRoles.HospitalAdmin,
            TenantPermissions.FacilityRead,
            TenantPermissions.FacilityWrite,
            TenantPermissions.FacilityDelete,
            TenantPermissions.MembershipManage,
            TenantPermissions.MembershipRoleAssignSystem,
            AuditPermissions.Read,
            PatientPermissions.Read,
            PatientPermissions.IdentityRead,
            PatientPermissions.Register,
            PatientDuplicatePermissions.Review,
            PatientIdentifierPermissions.Read,
            PatientIdentifierPermissions.Assign,
            PatientIdentifierPermissions.PolicyRead,
            PatientIdentifierPermissions.PolicyManage,
            StaffPermissions.Read,
            StaffPermissions.Manage,
            AppointmentPermissions.AvailabilityRead,
            AppointmentPermissions.AvailabilityManage,
            AppointmentPermissions.AppointmentRead,
            AppointmentPermissions.AppointmentManage,
            QueuePermissions.Read,
            QueuePermissions.Manage,
            BillingPermissions.CatalogueManage,
            BillingPermissions.InvoiceRead,
            BillingPermissions.InvoiceManage,
            BillingPermissions.PaymentManage,
            BillingPermissions.ReportRead);
        AssertGrants(
            TenantRoles.TenantAdmin,
            TenantPermissions.FacilityRead,
            TenantPermissions.FacilityWrite,
            TenantPermissions.MembershipManage,
            TenantPermissions.MembershipRoleAssignNonClinicalSystem);
        AssertGrants(
            TenantRoles.FacilityManager,
            TenantPermissions.FacilityRead,
            TenantPermissions.FacilityWrite);
        AssertGrants(TenantRoles.FacilityViewer, TenantPermissions.FacilityRead);
        AssertGrants(
            TenantRoles.PatientRegistrar,
            TenantPermissions.FacilityRead,
            PatientPermissions.Read,
            PatientPermissions.IdentityRead,
            PatientPermissions.Register,
            PatientDuplicatePermissions.Review,
            PatientIdentifierPermissions.Read,
            PatientIdentifierPermissions.Assign,
            AppointmentPermissions.AvailabilityRead,
            AppointmentPermissions.AppointmentRead,
            AppointmentPermissions.AppointmentManage,
            QueuePermissions.Read,
            QueuePermissions.Manage,
            BillingPermissions.InvoiceRead,
            BillingPermissions.InvoiceManage,
            BillingPermissions.PaymentManage,
            BillingPermissions.ReportRead);
        AssertGrants(
            TenantRoles.ClinicalUser,
            PatientPermissions.IdentityRead,
            TenantPermissions.FacilityRead,
            QueuePermissions.Read,
            OpdEncounterPermissions.Read,
            OpdEncounterPermissions.Manage,
            OpdEncounterPermissions.Sign,
            OpdEncounterPermissions.Amend);

        Assert.Empty(TenantPermissionCatalog.GetDefaultPermissions("UnknownRole"));
        Assert.Empty(TenantPermissionCatalog.GetDefaultPermissions(null));
    }

    private static void AssertGrants(string roleCode, params string[] expectedPermissions)
    {
        var actualPermissions = TenantPermissionCatalog.GetDefaultPermissions(roleCode);
        Assert.Equal(
            expectedPermissions.OrderBy(permission => permission, StringComparer.Ordinal),
            actualPermissions.OrderBy(permission => permission, StringComparer.Ordinal));
    }

    [Fact]
    public void EveryBaselineRoleGrant_ResolvesToAnAssignableCatalogEntry()
    {
        foreach (var role in TenantPermissionCatalog.SystemRoles)
        {
            Assert.NotEmpty(role.PermissionCodes);
            Assert.Equal(
                role.PermissionCodes.Count,
                role.PermissionCodes.Distinct(StringComparer.Ordinal).Count());

            foreach (var permissionCode in role.PermissionCodes)
            {
                var definition = TenantPermissionCatalog.Find(permissionCode);
                Assert.NotNull(definition);
                Assert.True(
                    definition!.IsAssignable ||
                    ((role.Code == TenantRoles.HospitalAdmin || role.Code == TenantRoles.TenantAdmin || role.Code == TenantRoles.SoloDoctor) &&
                     definition.IsSystemOnly));
            }
        }
    }

    [Fact]
    public void SystemRoleAssignmentCapabilities_AreSplitBetweenLegacyAndTenantAdminAndCannotAssignClinicalRoles()
    {
        var legacyPermission = TenantPermissionCatalog.Find(TenantPermissions.MembershipRoleAssignSystem);
        var tenantAdminPermission = TenantPermissionCatalog.Find(TenantPermissions.MembershipRoleAssignNonClinicalSystem);
        var clinicalPermission = TenantPermissionCatalog.Find(TenantPermissions.MembershipRoleAssignClinicalSystem);

        Assert.NotNull(legacyPermission);
        Assert.False(legacyPermission!.IsAssignable);
        Assert.True(legacyPermission.IsSystemOnly);
        Assert.NotNull(tenantAdminPermission);
        Assert.False(tenantAdminPermission!.IsAssignable);
        Assert.True(tenantAdminPermission.IsSystemOnly);
        Assert.NotNull(clinicalPermission);
        Assert.False(clinicalPermission!.IsAssignable);
        Assert.True(clinicalPermission.IsSystemOnly);

        Assert.Contains(
            TenantPermissions.MembershipRoleAssignSystem,
            TenantPermissionCatalog.GetDefaultPermissions(TenantRoles.HospitalAdmin));
        Assert.Contains(
            TenantPermissions.MembershipRoleAssignNonClinicalSystem,
            TenantPermissionCatalog.GetDefaultPermissions(TenantRoles.TenantAdmin));
        Assert.DoesNotContain(
            TenantPermissions.MembershipRoleAssignSystem,
            TenantPermissionCatalog.GetDefaultPermissions(TenantRoles.TenantAdmin));
        Assert.DoesNotContain(
            TenantPermissions.MembershipRoleAssignClinicalSystem,
            TenantPermissionCatalog.SystemRoles
                .Where(role => role.Code != TenantRoles.SoloDoctor)
                .SelectMany(role => role.PermissionCodes));

        foreach (var role in TenantPermissionCatalog.SystemRoles)
        {
            if (role.Code != TenantRoles.HospitalAdmin)
                Assert.DoesNotContain(TenantPermissions.MembershipRoleAssignSystem, role.PermissionCodes);
            if (role.Code != TenantRoles.TenantAdmin && role.Code != TenantRoles.SoloDoctor)
                Assert.DoesNotContain(TenantPermissions.MembershipRoleAssignNonClinicalSystem, role.PermissionCodes);
        }

        Assert.True(TenantPermissionCatalog.CanAssignNonClinicalSystemRole(TenantRoles.HospitalAdmin));
        Assert.True(TenantPermissionCatalog.CanAssignNonClinicalSystemRole(TenantRoles.FacilityManager));
        Assert.True(TenantPermissionCatalog.CanAssignNonClinicalSystemRole(TenantRoles.FacilityViewer));
        Assert.True(TenantPermissionCatalog.CanAssignNonClinicalSystemRole(TenantRoles.PatientRegistrar));
        Assert.False(TenantPermissionCatalog.CanAssignNonClinicalSystemRole(TenantRoles.TenantAdmin));
        Assert.False(TenantPermissionCatalog.CanAssignNonClinicalSystemRole(TenantRoles.ClinicalUser));
        Assert.False(TenantPermissionCatalog.CanAssignNonClinicalSystemRole("UnknownRole"));
    }

    [Fact]
    public void OpdLinkedAdmissionRequestPermissions_AreExplicitlyAssignableButNotDefaultedToAnySystemRole()
    {
        var request = TenantPermissionCatalog.Find(InpatientPermissions.AdmissionRequest);
        var approve = TenantPermissionCatalog.Find(InpatientPermissions.AdmissionApprove);
        Assert.NotNull(request);
        Assert.NotNull(approve);
        Assert.True(request!.IsAssignable);
        Assert.True(approve!.IsAssignable);

        foreach (var role in TenantPermissionCatalog.SystemRoles)
        {
            Assert.DoesNotContain(InpatientPermissions.AdmissionRequest, role.PermissionCodes);
            Assert.DoesNotContain(InpatientPermissions.AdmissionApprove, role.PermissionCodes);
        }
    }

    [Fact]
    public void ClinicianGovernancePermissions_AreAssignableOnlyThroughExplicitCustomRoles()
    {
        var permissions = new[]
        {
            (ClinicianIdentityPermissions.Read, TenantPermissionRisk.Sensitive),
            (ClinicianIdentityPermissions.LinkRequest, TenantPermissionRisk.Critical),
            (ClinicianIdentityPermissions.LinkApprove, TenantPermissionRisk.Critical),
            (ClinicianIdentityPermissions.CredentialRead, TenantPermissionRisk.Sensitive),
            (ClinicianIdentityPermissions.CredentialManage, TenantPermissionRisk.Critical),
            (ClinicianIdentityPermissions.PrivilegeRead, TenantPermissionRisk.Sensitive),
            (ClinicianIdentityPermissions.PrivilegeManage, TenantPermissionRisk.Critical)
        };

        var systemRoleGrants = TenantPermissionCatalog.SystemRoles
            .SelectMany(role => role.PermissionCodes)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (permissionCode, expectedRisk) in permissions)
        {
            var definition = TenantPermissionCatalog.Find(permissionCode);
            Assert.NotNull(definition);
            Assert.True(TenantPermissionCatalog.IsAssignable(permissionCode));
            Assert.Equal("Clinical governance", definition!.Module);
            Assert.Equal(expectedRisk, definition.Risk);
            Assert.DoesNotContain(permissionCode, systemRoleGrants);
        }
    }

    [Fact]
    public void ProcurementVendorPermissions_AreAssignableOnlyThroughExplicitCustomRoles()
    {
        var systemRoleGrants = TenantPermissionCatalog.SystemRoles
            .SelectMany(role => role.PermissionCodes)
            .ToHashSet(StringComparer.Ordinal);

        var read = TenantPermissionCatalog.Find(ProcurementVendorPermissions.Read);
        var manage = TenantPermissionCatalog.Find(ProcurementVendorPermissions.Manage);

        Assert.NotNull(read);
        Assert.NotNull(manage);
        Assert.True(read!.IsAssignable);
        Assert.True(manage!.IsAssignable);
        Assert.Equal("Procurement", read.Module);
        Assert.Equal("Procurement", manage.Module);
        Assert.Equal(TenantPermissionRisk.Sensitive, read.Risk);
        Assert.Equal(TenantPermissionRisk.Critical, manage.Risk);
        Assert.DoesNotContain(ProcurementVendorPermissions.Read, systemRoleGrants);
        Assert.DoesNotContain(ProcurementVendorPermissions.Manage, systemRoleGrants);
    }

    [Fact]
    public void IpdPermissions_AreRegisteredForPolicyMetadataButCannotBeAssignedToRolesYet()
    {
        var ipdPermissions = new[]
        {
            InpatientPermissions.Read,
            InpatientPermissions.Admit,
            InpatientPermissions.BedAssign,
            InpatientPermissions.BedTransfer,
            InpatientPermissions.CancelAdmission,
            InpatientPermissions.Discharge
        };

        foreach (var permissionCode in ipdPermissions)
        {
            Assert.NotNull(TenantPermissionCatalog.Find(permissionCode));
            Assert.True(TenantPermissionCatalog.IsAssignable(permissionCode));
            Assert.DoesNotContain(
                TenantPermissionCatalog.SystemRoles.SelectMany(role => role.PermissionCodes),
                grantedPermission => grantedPermission == permissionCode);
        }
    }
}
