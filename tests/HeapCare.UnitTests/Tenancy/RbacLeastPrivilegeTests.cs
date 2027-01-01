using HeapCare.Application.Billing;
using HeapCare.Application.Clinical;
using HeapCare.Application.Pharmacy;
using HeapCare.Application.Tenancy;
using Xunit;

namespace HeapCare.UnitTests.Tenancy;

public sealed class RbacLeastPrivilegeTests
{
    [Fact]
    public void BillingOperator_CannotManagePricingCatalogueByDefault()
    {
        var permissions = TenantPermissionCatalog.GetDefaultPermissions(TenantRoles.BillingOperator);

        Assert.Contains(BillingPermissions.InvoiceRead, permissions);
        Assert.Contains(BillingPermissions.InvoiceManage, permissions);
        Assert.Contains(BillingPermissions.PaymentManage, permissions);
        Assert.Contains(BillingPermissions.ReportRead, permissions);
        Assert.DoesNotContain(BillingPermissions.CatalogueManage, permissions);
    }

    [Fact]
    public void SoloDoctor_IsNotDelegableThroughClinicalRoleAssignment()
    {
        Assert.False(TenantPermissionCatalog.CanAssignClinicalSystemRole(TenantRoles.SoloDoctor));
        Assert.False(TenantPermissionCatalog.CanAssignNonClinicalSystemRole(TenantRoles.SoloDoctor));
        Assert.True(TenantPermissionCatalog.CanAssignClinicalSystemRole(TenantRoles.ClinicalUser));
        Assert.True(TenantPermissionCatalog.CanAssignClinicalSystemRole(TenantRoles.Nurse));
    }

    [Fact]
    public void Nurse_DoesNotReceivePrescribingDispensingOrBillingPermissions()
    {
        var permissions = TenantPermissionCatalog.GetDefaultPermissions(TenantRoles.Nurse);

        Assert.DoesNotContain(PrescriptionPermissions.Sign, permissions);
        Assert.DoesNotContain(PrescriptionPermissions.Manage, permissions);
        Assert.DoesNotContain(PharmacyPermissions.DispenseManage, permissions);
        Assert.DoesNotContain(BillingPermissions.InvoiceManage, permissions);
        Assert.DoesNotContain(BillingPermissions.PaymentManage, permissions);
        Assert.DoesNotContain(TenantPermissions.MembershipManage, permissions);
    }

    [Fact]
    public void Pharmacist_DoesNotReceiveEncounterSigningOrMembershipManagement()
    {
        var permissions = TenantPermissionCatalog.GetDefaultPermissions(TenantRoles.Pharmacist);

        Assert.Contains(PharmacyPermissions.DispenseManage, permissions);
        Assert.DoesNotContain(OpdEncounterPermissions.Sign, permissions);
        Assert.DoesNotContain(PrescriptionPermissions.Sign, permissions);
        Assert.DoesNotContain(BillingPermissions.PaymentManage, permissions);
        Assert.DoesNotContain(TenantPermissions.MembershipManage, permissions);
    }
}
