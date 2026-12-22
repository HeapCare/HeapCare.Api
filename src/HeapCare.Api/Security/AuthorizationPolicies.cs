using System.Security.Claims;
using HeapCare.Application.Assets;
using HeapCare.Application.Appointments;
using HeapCare.Application.Auditing;
using HeapCare.Application.Billing;
using HeapCare.Application.Clinical;
using HeapCare.Application.DiagnosticsAcute;
using HeapCare.Application.Wave3;
using HeapCare.Application.Wave4;
using HeapCare.Application.Governance;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Nursing;
using HeapCare.Application.Pharmacy;
using HeapCare.Application.Procurement;
using HeapCare.Application.Patients;
using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace HeapCare.Api.Security;

public static class AuthorizationPolicies
{
    public const string FacilityRead = "FacilityRead";
    public const string FacilityWrite = "FacilityWrite";
    public const string FacilityDelete = "FacilityDelete";
    public const string AssetRead = "AssetRead";
    public const string AssetManage = "AssetManage";
    public const string AssetServiceRead = "AssetServiceRead";
    public const string AssetServiceRecord = "AssetServiceRecord";
    public const string ProcurementVendorRead = "ProcurementVendorRead";
    public const string ProcurementVendorManage = "ProcurementVendorManage";
    public const string ProcurementRequisitionRead = "ProcurementRequisitionRead";
    public const string ProcurementRequisitionManage = "ProcurementRequisitionManage";
    public const string ProcurementRequisitionApprove = "ProcurementRequisitionApprove";
    public const string ProcurementQuotationRead = "ProcurementQuotationRead";
    public const string ProcurementQuotationManage = "ProcurementQuotationManage";
    public const string PurchaseOrderRead = "PurchaseOrderRead";
    public const string PurchaseOrderManage = "PurchaseOrderManage";
    public const string PurchaseOrderApprove = "PurchaseOrderApprove";
    public const string GoodsReceiptRead = "GoodsReceiptRead";
    public const string GoodsReceiptManage = "GoodsReceiptManage";
    public const string InventoryStockRead = "InventoryStockRead";
    public const string InventoryStockManage = "InventoryStockManage";
    public const string ProcurementAuditRead = "ProcurementAuditRead";
    public const string TenantMembershipManage = "TenantMembershipManage";
    public const string PlatformOperator = "PlatformOperator";
    public const string PatientRead = "PatientRead";
    public const string PatientIdentityRead = "PatientIdentityRead";
    public const string PatientRegister = "PatientRegister";
    public const string PatientDuplicateReview = "PatientDuplicateReview";
    public const string PatientIdentifierRead = "PatientIdentifierRead";
    public const string PatientIdentifierAssign = "PatientIdentifierAssign";
    public const string PatientIdentifierPolicyRead = "PatientIdentifierPolicyRead";
    public const string PatientIdentifierPolicyManage = "PatientIdentifierPolicyManage";
    public const string StaffRead = "StaffRead";
    public const string StaffManage = "StaffManage";
    public const string ClinicianIdentityRead = "ClinicianIdentityRead";
    public const string ClinicianIdentityLinkRequest = "ClinicianIdentityLinkRequest";
    public const string ClinicianIdentityLinkApprove = "ClinicianIdentityLinkApprove";
    public const string ClinicianCredentialRead = "ClinicianCredentialRead";
    public const string ClinicianCredentialManage = "ClinicianCredentialManage";
    public const string ClinicianPrivilegeRead = "ClinicianPrivilegeRead";
    public const string ClinicianPrivilegeManage = "ClinicianPrivilegeManage";
    public const string AvailabilityRead = "AvailabilityRead";
    public const string AvailabilityManage = "AvailabilityManage";
    public const string AppointmentRead = "AppointmentRead";
    public const string AppointmentManage = "AppointmentManage";
    public const string QueueRead = "QueueRead";
    public const string QueueManage = "QueueManage";
    public const string EncounterRead = "EncounterRead";
    public const string EncounterManage = "EncounterManage";
    public const string EncounterSign = "EncounterSign";
    public const string EncounterAmend = "EncounterAmend";
    public const string MedicationCatalogueRead = "MedicationCatalogueRead";
    public const string MedicationCatalogueManage = "MedicationCatalogueManage";
    public const string PrescriptionRead = "PrescriptionRead";
    public const string PrescriptionManage = "PrescriptionManage";
    public const string PrescriptionSign = "PrescriptionSign";
    public const string PrescriptionCancel = "PrescriptionCancel";
    public const string PharmacyInboxRead = "PharmacyInboxRead";
    public const string PharmacyInboxManage = "PharmacyInboxManage";
    public const string PharmacyDispenseManage = "PharmacyDispenseManage";
    public const string PharmacyInventoryRead = "PharmacyInventoryRead";
    public const string PharmacyInventoryManage = "PharmacyInventoryManage";
    public const string PharmacyReturnManage = "PharmacyReturnManage";
    public const string PharmacyRecallManage = "PharmacyRecallManage";
    public const string BillingCatalogueManage = "BillingCatalogueManage";
    public const string BillingInvoiceRead = "BillingInvoiceRead";
    public const string BillingPatientIdentityRead = "BillingPatientIdentityRead";
    public const string BillingInvoiceManage = "BillingInvoiceManage";
    public const string BillingChargeRead = "BillingChargeRead";
    public const string BillingChargeManage = "BillingChargeManage";
    public const string BillingDepositRead = "BillingDepositRead";
    public const string BillingDepositManage = "BillingDepositManage";
    public const string BillingPaymentManage = "BillingPaymentManage";
    public const string BillingRefundRead = "BillingRefundRead";
    public const string BillingRefundRequest = "BillingRefundRequest";
    public const string BillingRefundApprove = "BillingRefundApprove";
    public const string BillingReconciliationRead = "BillingReconciliationRead";
    public const string BillingReconciliationManage = "BillingReconciliationManage";
    public const string BillingReportRead = "BillingReportRead";
    public const string AuditRead = "AuditRead";
    public const string InpatientRead = "InpatientRead";
    public const string InpatientAdmit = "InpatientAdmit";
    public const string InpatientBedAssign = "InpatientBedAssign";
    public const string InpatientBedTransfer = "InpatientBedTransfer";
    public const string InpatientAdmissionCancel = "InpatientAdmissionCancel";
    public const string InpatientDischarge = "InpatientDischarge";
    public const string InpatientAdmissionRequest = "InpatientAdmissionRequest";
    public const string InpatientAdmissionApprove = "InpatientAdmissionApprove";
    public const string InpatientAdmissionRequestRead = "InpatientAdmissionRequestRead";
    public const string InpatientBedBoardRead = "InpatientBedBoardRead";
    public const string InpatientBedReserve = "InpatientBedReserve";
    public const string InpatientBedHousekeeping = "InpatientBedHousekeeping";
    public const string InpatientBedBlockManage = "InpatientBedBlockManage";
    public const string ClinicalChartRead = "ClinicalChartRead";
    public const string ClinicalChartManage = "ClinicalChartManage";
    public const string NursingCareRead = "NursingCareRead";
    public const string NursingCareManage = "NursingCareManage";
    public const string NursingMarManage = "NursingMarManage";
    public const string PlatformEntitlementRead = "PlatformEntitlementRead";
    public const string PlatformEntitlementManage = "PlatformEntitlementManage";
    public const string SecurityBreakGlassManage = "SecurityBreakGlassManage";
    public const string SecurityAccessReviewManage = "SecurityAccessReviewManage";
    public const string PrivacyConsentManage = "PrivacyConsentManage";
    public const string PrivacyDsrManage = "PrivacyDsrManage";
    public const string AssetWorkOrderManage = "AssetWorkOrderManage";
    public const string AssetCalibrationManage = "AssetCalibrationManage";
    public const string FacilityInspectionManage = "FacilityInspectionManage";
    public const string LisRead = "LisRead";
    public const string LisManage = "LisManage";
    public const string RisRead = "RisRead";
    public const string RisManage = "RisManage";
    public const string BloodBankRead = "BloodBankRead";
    public const string BloodBankManage = "BloodBankManage";
    public const string EmergencyRead = "EmergencyRead";
    public const string EmergencyManage = "EmergencyManage";
    public const string OtRead = "OtRead";
    public const string OtManage = "OtManage";
    public const string IcuRead = "IcuRead";
    public const string IcuManage = "IcuManage";
    public const string SpecialtyRead = "SpecialtyRead";
    public const string SpecialtyManage = "SpecialtyManage";
    public const string InsuranceManage = "InsuranceManage";
    public const string AccountingManage = "AccountingManage";
    public const string QualityManage = "QualityManage";
    public const string SafetyManage = "SafetyManage";
    public const string LegalManage = "LegalManage";
    public const string AnalyticsRead = "AnalyticsRead";
    public const string WorkflowManage = "WorkflowManage";
    public const string DocumentManage = "DocumentManage";
    public const string SubscriptionManage = "SubscriptionManage";
    public const string MpiMergeManage = "MpiMergeManage";
    public const string WaitlistManage = "WaitlistManage";
    public const string CommunicationManage = "CommunicationManage";
    public const string TelemedicineManage = "TelemedicineManage";
    public const string InteropManage = "InteropManage";
    public const string HrRosterManage = "HrRosterManage";
    public const string PortalManage = "PortalManage";
    public const string AiAssistManage = "AiAssistManage";
    public const string IotTelemetryManage = "IotTelemetryManage";

    public const string TenantIdClaim = "heapcare:tenant_id";
    public const string TenantRoleClaim = "heapcare:tenant_role";
    public const string PermissionClaim = "heapcare:permission";
    public const string ValidatedIssuerClaim = "heapcare:validated_issuer";

    // Old request-local claim names are scrubbed on ingress. They are never
    // accepted as an authorization source after the HeapCare namespace migration.
    internal static readonly IReadOnlySet<string> LegacyInternalClaimTypes =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "compilecare:tenant_id",
            "compilecare:tenant_role",
            "compilecare:permission",
            "compilecare:validated_issuer"
        };
    public const string MembershipIdentityAuthenticationType = "HeapCareTenantMembership";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(FacilityRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, TenantPermissions.FacilityRead)));
        options.AddPolicy(FacilityWrite, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, TenantPermissions.FacilityWrite)));
        options.AddPolicy(FacilityDelete, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, TenantPermissions.FacilityDelete)));
        options.AddPolicy(AssetRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AssetPermissions.Read)));
        options.AddPolicy(AssetManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AssetPermissions.Manage)));
        options.AddPolicy(AssetServiceRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AssetPermissions.ServiceRead)));
        options.AddPolicy(AssetServiceRecord, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AssetPermissions.ServiceRecord)));
        options.AddPolicy(ProcurementVendorRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ProcurementVendorPermissions.Read)));
        options.AddPolicy(ProcurementVendorManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ProcurementVendorPermissions.Manage)));
        options.AddPolicy(ProcurementRequisitionRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ProcurementRequisitionPermissions.Read)));
        options.AddPolicy(ProcurementRequisitionManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ProcurementRequisitionPermissions.Manage)));
        options.AddPolicy(ProcurementRequisitionApprove, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ProcurementRequisitionPermissions.Approve)));
        options.AddPolicy(ProcurementQuotationRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ProcurementQuotationPermissions.Read)));
        options.AddPolicy(ProcurementQuotationManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ProcurementQuotationPermissions.Manage)));
        options.AddPolicy(PurchaseOrderRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PurchaseOrderPermissions.Read)));
        options.AddPolicy(PurchaseOrderManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PurchaseOrderPermissions.Manage)));
        options.AddPolicy(PurchaseOrderApprove, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PurchaseOrderPermissions.Approve)));
        options.AddPolicy(GoodsReceiptRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, GoodsReceiptPermissions.Read)));
        options.AddPolicy(GoodsReceiptManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, GoodsReceiptPermissions.Manage)));
        options.AddPolicy(InventoryStockRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InventoryPermissions.Read)));
        options.AddPolicy(InventoryStockManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InventoryPermissions.Manage)));
        options.AddPolicy(ProcurementAuditRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    HasMembershipPermission(context, ProcurementRequisitionPermissions.Read) ||
                    HasMembershipPermission(context, ProcurementQuotationPermissions.Read) ||
                    HasMembershipPermission(context, PurchaseOrderPermissions.Read) ||
                    HasMembershipPermission(context, GoodsReceiptPermissions.Read)));
        options.AddPolicy(TenantMembershipManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, TenantPermissions.MembershipManage)));
        options.AddPolicy(PatientRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientPermissions.Read)));
        options.AddPolicy(PatientIdentityRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientPermissions.IdentityRead)));
        options.AddPolicy(PatientRegister, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientPermissions.Register)));
        options.AddPolicy(PatientDuplicateReview, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientDuplicatePermissions.Review)));
        options.AddPolicy(PatientIdentifierRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientIdentifierPermissions.Read)));
        options.AddPolicy(PatientIdentifierAssign, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientIdentifierPermissions.Assign)));
        options.AddPolicy(PatientIdentifierPolicyRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientIdentifierPermissions.PolicyRead)));
        options.AddPolicy(PatientIdentifierPolicyManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PatientIdentifierPermissions.PolicyManage)));
        options.AddPolicy(StaffRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, StaffPermissions.Read)));
        options.AddPolicy(StaffManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, StaffPermissions.Manage)));
        options.AddPolicy(ClinicianIdentityRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicianIdentityPermissions.Read)));
        options.AddPolicy(ClinicianIdentityLinkRequest, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicianIdentityPermissions.LinkRequest)));
        options.AddPolicy(ClinicianIdentityLinkApprove, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicianIdentityPermissions.LinkApprove)));
        options.AddPolicy(ClinicianCredentialRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicianIdentityPermissions.CredentialRead)));
        options.AddPolicy(ClinicianCredentialManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicianIdentityPermissions.CredentialManage)));
        options.AddPolicy(ClinicianPrivilegeRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicianIdentityPermissions.PrivilegeRead)));
        options.AddPolicy(ClinicianPrivilegeManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicianIdentityPermissions.PrivilegeManage)));
        options.AddPolicy(AvailabilityRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AppointmentPermissions.AvailabilityRead)));
        options.AddPolicy(AvailabilityManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AppointmentPermissions.AvailabilityManage)));
        options.AddPolicy(AppointmentRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AppointmentPermissions.AppointmentRead)));
        options.AddPolicy(AppointmentManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AppointmentPermissions.AppointmentManage)));
        options.AddPolicy(QueueRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, QueuePermissions.Read)));
        options.AddPolicy(QueueManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, QueuePermissions.Manage)));
        options.AddPolicy(EncounterRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, OpdEncounterPermissions.Read)));
        options.AddPolicy(EncounterManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, OpdEncounterPermissions.Manage)));
        options.AddPolicy(EncounterSign, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, OpdEncounterPermissions.Sign)));
        options.AddPolicy(BillingCatalogueManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.CatalogueManage)));
        options.AddPolicy(BillingInvoiceRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.InvoiceRead)));
        options.AddPolicy(BillingPatientIdentityRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.PatientIdentityRead)));
        options.AddPolicy(BillingInvoiceManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.InvoiceManage)));
        options.AddPolicy(BillingChargeRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context =>
                HasMembershipPermission(context, BillingPermissions.InvoiceRead) ||
                HasMembershipPermission(context, BillingPermissions.ChargeManage)));
        options.AddPolicy(BillingChargeManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.ChargeManage)));
        options.AddPolicy(BillingDepositRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context =>
                HasMembershipPermission(context, BillingPermissions.DepositRead) ||
                HasMembershipPermission(context, BillingPermissions.DepositManage)));
        options.AddPolicy(BillingDepositManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.DepositManage)));
        options.AddPolicy(BillingPaymentManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.PaymentManage)));
        options.AddPolicy(BillingRefundRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context =>
                HasMembershipPermission(context, BillingPermissions.RefundRead) ||
                HasMembershipPermission(context, BillingPermissions.RefundRequest) ||
                HasMembershipPermission(context, BillingPermissions.RefundApprove)));
        options.AddPolicy(BillingRefundRequest, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.RefundRequest)));
        options.AddPolicy(BillingRefundApprove, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.RefundApprove)));
        options.AddPolicy(BillingReconciliationRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context =>
                HasMembershipPermission(context, BillingPermissions.ReconciliationRead) ||
                HasMembershipPermission(context, BillingPermissions.ReconciliationManage) ||
                HasMembershipPermission(context, BillingPermissions.ReportRead)));
        options.AddPolicy(BillingReconciliationManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.ReconciliationManage)));
        options.AddPolicy(AuditRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, AuditPermissions.Read)));
        options.AddPolicy(BillingReportRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, BillingPermissions.ReportRead)));
        options.AddPolicy(EncounterAmend, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, OpdEncounterPermissions.Amend)));
        options.AddPolicy(MedicationCatalogueRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.CatalogueRead)));
        options.AddPolicy(MedicationCatalogueManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.CatalogueManage)));
        options.AddPolicy(PrescriptionRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.Read)));
        options.AddPolicy(PrescriptionManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.Manage)));
        options.AddPolicy(PrescriptionSign, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.Sign)));
        options.AddPolicy(PrescriptionCancel, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.Cancel)));
        options.AddPolicy(PharmacyInboxRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.PharmacyInboxRead)));
        options.AddPolicy(PharmacyInboxManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PrescriptionPermissions.PharmacyInboxManage)));
        options.AddPolicy(PharmacyDispenseManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PharmacyPermissions.DispenseManage)));
        options.AddPolicy(PharmacyInventoryRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PharmacyPermissions.InventoryRead)));
        options.AddPolicy(PharmacyInventoryManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PharmacyPermissions.InventoryManage)));
        options.AddPolicy(PharmacyReturnManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PharmacyPermissions.ReturnManage)));
        options.AddPolicy(PharmacyRecallManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, PharmacyPermissions.RecallManage)));
        options.AddPolicy(InpatientRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.Read)));
        options.AddPolicy(InpatientAdmit, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.Admit)));
        options.AddPolicy(InpatientBedAssign, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.BedAssign)));
        options.AddPolicy(InpatientBedTransfer, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.BedTransfer)));
        options.AddPolicy(InpatientAdmissionCancel, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.CancelAdmission)));
        options.AddPolicy(InpatientDischarge, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.Discharge)));
        options.AddPolicy(InpatientAdmissionRequestRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    HasMembershipPermission(context, InpatientPermissions.Read) ||
                    HasMembershipPermission(context, InpatientPermissions.AdmissionApprove) ||
                    HasMembershipPermission(context, InpatientPermissions.AdmissionRequest)));
        options.AddPolicy(InpatientAdmissionRequest, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.AdmissionRequest)));
        options.AddPolicy(InpatientAdmissionApprove, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.AdmissionApprove)));
        options.AddPolicy(InpatientBedBoardRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    HasMembershipPermission(context, InpatientPermissions.Read) ||
                    HasMembershipPermission(context, InpatientPermissions.BedBoardRead)));
        options.AddPolicy(InpatientBedReserve, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.BedReserve)));
        options.AddPolicy(InpatientBedHousekeeping, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.BedHousekeeping)));
        options.AddPolicy(InpatientBedBlockManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, InpatientPermissions.BedBlockManage)));
        options.AddPolicy(ClinicalChartRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicalChartPermissions.Read)));
        options.AddPolicy(ClinicalChartManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, ClinicalChartPermissions.Manage)));
        options.AddPolicy(NursingCareRead, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, NursingPermissions.CareRead)));
        options.AddPolicy(NursingCareManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, NursingPermissions.CareManage)));
        options.AddPolicy(PlatformEntitlementRead, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.EntitlementRead)));
        options.AddPolicy(PlatformEntitlementManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.EntitlementManage)));
        options.AddPolicy(SecurityBreakGlassManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.BreakGlassManage)));
        options.AddPolicy(SecurityAccessReviewManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.AccessReviewManage)));
        options.AddPolicy(PrivacyConsentManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.PrivacyConsentManage)));
        options.AddPolicy(PrivacyDsrManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.PrivacyDsrManage)));
        options.AddPolicy(AssetWorkOrderManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.AssetWorkOrderManage)));
        options.AddPolicy(AssetCalibrationManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.AssetCalibrationManage)));
        options.AddPolicy(FacilityInspectionManage, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => HasMembershipPermission(context, GovernancePermissions.FacilityInspectionManage)));
        options.AddPolicy(LisRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.LisRead) || HasMembershipPermission(c, DiagnosticsAcutePermissions.LisManage)));
        options.AddPolicy(LisManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.LisManage)));
        options.AddPolicy(RisRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.RisRead) || HasMembershipPermission(c, DiagnosticsAcutePermissions.RisManage)));
        options.AddPolicy(RisManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.RisManage)));
        options.AddPolicy(BloodBankRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.BloodBankRead) || HasMembershipPermission(c, DiagnosticsAcutePermissions.BloodBankManage)));
        options.AddPolicy(BloodBankManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.BloodBankManage)));
        options.AddPolicy(EmergencyRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.EmergencyRead) || HasMembershipPermission(c, DiagnosticsAcutePermissions.EmergencyManage)));
        options.AddPolicy(EmergencyManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.EmergencyManage)));
        options.AddPolicy(OtRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.OtRead) || HasMembershipPermission(c, DiagnosticsAcutePermissions.OtManage)));
        options.AddPolicy(OtManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.OtManage)));
        options.AddPolicy(IcuRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.IcuRead) || HasMembershipPermission(c, DiagnosticsAcutePermissions.IcuManage)));
        options.AddPolicy(IcuManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.IcuManage)));
        options.AddPolicy(SpecialtyRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.SpecialtyRead) || HasMembershipPermission(c, DiagnosticsAcutePermissions.SpecialtyManage)));
        options.AddPolicy(SpecialtyManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, DiagnosticsAcutePermissions.SpecialtyManage)));
        options.AddPolicy(InsuranceManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.InsuranceManage)));
        options.AddPolicy(AccountingManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.AccountingManage)));
        options.AddPolicy(QualityManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.QualityManage)));
        options.AddPolicy(SafetyManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.SafetyManage)));
        options.AddPolicy(LegalManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.LegalManage)));
        options.AddPolicy(AnalyticsRead, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.AnalyticsRead)));
        options.AddPolicy(WorkflowManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.WorkflowManage)));
        options.AddPolicy(DocumentManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.DocumentManage)));
        options.AddPolicy(SubscriptionManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave3Permissions.SubscriptionManage)));
        options.AddPolicy(MpiMergeManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.MpiMergeManage)));
        options.AddPolicy(WaitlistManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.WaitlistManage)));
        options.AddPolicy(CommunicationManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.CommunicationManage)));
        options.AddPolicy(TelemedicineManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.TelemedicineManage)));
        options.AddPolicy(InteropManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.InteropManage)));
        options.AddPolicy(HrRosterManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.HrRosterManage)));
        options.AddPolicy(PortalManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.PortalManage)));
        options.AddPolicy(AiAssistManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.AiAssistManage)));
        options.AddPolicy(IotTelemetryManage, policy => policy.RequireAuthenticatedUser().RequireAssertion(c => HasMembershipPermission(c, Wave4Permissions.IotTelemetryManage)));
        options.AddPolicy(NursingMarManage, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasMembershipPermission(context, NursingPermissions.MarManage)));
        options.AddPolicy(PlatformOperator, policy =>
            policy.RequireAuthenticatedUser()
                .AddRequirements(new PlatformOperatorRequirement()));
    }

    private static bool HasMembershipPermission(
        AuthorizationHandlerContext context,
        string permission)
    {
        // First retain the legacy membership-claim adapter for compatibility.
        if (HasMembershipPermission(context.User, permission))
            return true;

        // A role-assignment permission is a coarse route gate only. Resource
        // services must still prove that the same assignment grants the
        // permission and covers the requested Hospital/Department resource.
        if (context.Resource is not HttpContext httpContext)
            return false;

        var assignmentContext = httpContext.RequestServices
            .GetService<ITenantRoleAssignmentContext>();

        return assignmentContext?.HasAnyAssignmentPermission(permission) == true;
    }

    private static bool HasMembershipPermission(ClaimsPrincipal principal, string permission) =>
        principal.Identities.Any(identity =>
            string.Equals(identity.AuthenticationType, MembershipIdentityAuthenticationType, StringComparison.Ordinal) &&
            identity.HasClaim(PermissionClaim, permission));
}
