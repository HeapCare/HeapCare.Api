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

namespace HeapCare.Application.Tenancy;

/// <summary>
/// Classifies a permission by the operational risk of granting it.
/// This metadata does not replace resource-scope or clinical-privilege checks.
/// </summary>
public enum TenantPermissionRisk
{
    Standard,
    Sensitive,
    Critical
}

/// <summary>
/// Describes one permission known to the HeapCare API.
/// Permission codes are stable identifiers; display metadata may evolve independently.
/// </summary>
public sealed record TenantPermissionDefinition(
    string Code,
    string Module,
    string Resource,
    string Action,
    string DisplayName,
    string Description,
    TenantPermissionRisk Risk,
    bool IsAssignable = true,
    bool IsSystemOnly = false);

/// <summary>
/// Describes a system-managed baseline role retained for compatibility with existing memberships.
/// These definitions are the migration baseline for the future persisted role-permission model.
/// </summary>
public sealed record TenantSystemRoleDefinition(
    string Code,
    string DisplayName,
    string Description,
    IReadOnlyList<string> PermissionCodes);

/// <summary>
/// Canonical permission metadata and the exact baseline grants for the supported tenant
/// system roles. Tenant-custom roles remain persisted separately and cannot receive system-only
/// capabilities through the delegated permission editor.
/// </summary>
public static class TenantPermissionCatalog
{
    private static readonly IReadOnlyList<TenantPermissionDefinition> PermissionDefinitions =
        Array.AsReadOnly(new[]
        {
            new TenantPermissionDefinition(
                TenantPermissions.FacilityRead, "Facilities", "facility", "read",
                "View facility structure", "Read physical care-delivery sites and the hospital, department, ward, room and bed structures allowed by the active assignment scope.",
                TenantPermissionRisk.Standard),
            new TenantPermissionDefinition(
                TenantPermissions.FacilityWrite, "Facilities", "facility", "write",
                "Create and update facilities", "Create and update tenant organization facilities and physical site registry records within the active assignment scope; deletion is separately authorized.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                TenantPermissions.FacilityDelete, "Facilities", "facility", "delete",
                "Delete facilities", "Delete eligible facility records subject to relationship and lifecycle rules.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                AssetPermissions.Read, "Assets", "asset", "read",
                "View hospital assets", "Read the asset inventory for hospitals covered by the active role assignment.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                AssetPermissions.Manage, "Assets", "asset", "manage",
                "Manage hospital assets", "Register and update hospital-owned asset inventory records. This does not grant accounting, depreciation, maintenance or calibration authority.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                AssetPermissions.ServiceRead, "Assets", "asset.service", "read",
                "View asset service history", "Read actor-attributed service, repair, inspection and maintenance-history entries for assets in the assigned hospital scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                AssetPermissions.ServiceRecord, "Assets", "asset.service", "record",
                "Record asset service activity", "Append an actor-attributed asset service-history entry and optional next-due date. This does not certify calibration, authorize device use or change asset availability.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                ProcurementVendorPermissions.Read, "Procurement", "procurement.vendor", "read",
                "View hospital vendors", "Read the vendor directory for the hospital covered by the active role assignment.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                ProcurementVendorPermissions.Manage, "Procurement", "procurement.vendor", "manage",
                "Manage hospital vendors", "Create and update hospital vendor master records. This does not grant purchase-order, payment, stock or approval authority.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                ProcurementRequisitionPermissions.Read, "Procurement", "procurement.requisition", "read",
                "View procurement requisitions", "Read hospital-scoped procurement requisition drafts, pending approvals and decided requests.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                ProcurementRequisitionPermissions.Manage, "Procurement", "procurement.requisition", "manage",
                "Manage procurement requisitions", "Create, submit and cancel hospital-scoped procurement requisition drafts. This does not grant requisition approval authority.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                ProcurementRequisitionPermissions.Approve, "Procurement", "procurement.requisition", "approve",
                "Approve procurement requisitions", "Approve or reject submitted procurement requisitions with strict maker-checker separation from the requisition creator and submitter.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                ProcurementQuotationPermissions.Read, "Procurement", "procurement.quotation", "read",
                "View vendor quotations", "Read hospital-scoped vendor quotations and side-by-side comparison summaries.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                ProcurementQuotationPermissions.Manage, "Procurement", "procurement.quotation", "manage",
                "Manage vendor quotations", "Record vendor quotations and select a winning quotation with documented justification.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PurchaseOrderPermissions.Read, "Procurement", "procurement.purchase_order", "read",
                "View purchase orders", "Read hospital-scoped purchase orders and ordered-versus-received line tracking.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PurchaseOrderPermissions.Manage, "Procurement", "procurement.purchase_order", "manage",
                "Manage purchase orders", "Create draft purchase orders, submit them for approval and cancel eligible orders.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PurchaseOrderPermissions.Approve, "Procurement", "procurement.purchase_order", "approve",
                "Approve purchase orders", "Approve or reject pending purchase orders with strict maker-checker separation from the order creator and submitter.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                GoodsReceiptPermissions.Read, "Procurement", "procurement.grn", "read",
                "View goods receipts", "Read hospital-scoped goods receipt notes, inspection outcomes and batch/serial/expiry records.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                GoodsReceiptPermissions.Manage, "Procurement", "procurement.grn", "manage",
                "Record goods receipts", "Receive goods against approved or partially received purchase orders, record inspection results and post accepted stock.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                InventoryPermissions.Read, "Inventory", "inventory.stock", "read",
                "View store inventory", "Read store and department stock lot balances, immutable ledger movements and inventory valuation summaries.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                InventoryPermissions.Manage, "Inventory", "inventory.stock", "manage",
                "Manage store inventory", "Execute intra-hospital store transfers, stock adjustments, vendor returns and wastage or expiry write-offs.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                TenantPermissions.MembershipManage, "Administration", "membership", "manage",
                "Manage tenant memberships", "Create, update, deactivate and reactivate user memberships and their organization scopes.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                AuditPermissions.Read, "Administration", "audit", "read",
                "View audit events", "Query and export the audit events visible to the current tenant-wide scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                TenantPermissions.MembershipRoleAssignSystem, "Administration", "membership.role", "assign-operational-system",
                "Assign allowlisted operational roles", "Legacy system-only capability retained for existing HospitalAdmin assignments. The API limits it to an explicit non-clinical system-role allowlist; it cannot assign ClinicalUser or TenantAdmin.",
                TenantPermissionRisk.Critical, IsAssignable: false, IsSystemOnly: true),
            new TenantPermissionDefinition(
                TenantPermissions.MembershipRoleAssignNonClinicalSystem, "Administration", "membership.role", "assign-nonclinical-system",
                "Assign allowlisted operational roles", "System-only capability for TenantAdmin to assign the explicit allowlist of non-clinical system roles within its Tenant scope.",
                TenantPermissionRisk.Critical, IsAssignable: false, IsSystemOnly: true),
            new TenantPermissionDefinition(
                TenantPermissions.MembershipRoleAssignClinicalSystem, "Clinical governance", "membership.role", "assign-clinical-system",
                "Assign clinical system roles", "Reserved for a future separately approved medical-administration authority. No current system role receives this capability.",
                TenantPermissionRisk.Critical, IsAssignable: false, IsSystemOnly: true),

            new TenantPermissionDefinition(
                PatientPermissions.Read, "Patients", "patient", "read",
                "Search and view patient records", "Search and read patient records within the assigned organization scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PatientPermissions.IdentityRead, "Patients", "patient.identity", "read",
                "View patient identity", "View the minimum patient identity details required by an authorized workflow.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PatientPermissions.Register, "Patients", "patient", "register",
                "Register patients", "Register a patient and create a hospital-specific registration.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PatientDuplicatePermissions.Review, "Patients", "patient.duplicate", "review",
                "Review possible duplicates", "Review duplicate-candidate matches before completing an eligible registration workflow.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PatientIdentifierPermissions.Read, "Patient identifiers", "patient.identifier", "read",
                "View patient identifiers", "Read patient identifiers that are visible in the assigned organization scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PatientIdentifierPermissions.Assign, "Patient identifiers", "patient.identifier", "assign",
                "Assign patient identifiers", "Assign an identifier under the hospital's active identifier policy.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PatientIdentifierPermissions.PolicyRead, "Patient identifiers", "patient.identifier.policy", "read",
                "View identifier policy", "Read hospital patient-identifier policy configuration.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PatientIdentifierPermissions.PolicyManage, "Patient identifiers", "patient.identifier.policy", "manage",
                "Manage identifier policy", "Change hospital patient-identifier policy configuration.",
                TenantPermissionRisk.Critical),

            new TenantPermissionDefinition(
                StaffPermissions.Read, "Staff", "staff", "read",
                "View staff", "Read staff profiles and assignments within the assigned organization scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                StaffPermissions.Manage, "Staff", "staff", "manage",
                "Manage staff", "Create, update, deactivate and reactivate staff profiles and assignments.",
                TenantPermissionRisk.Critical),

            // Clinician governance permissions are explicitly delegable through governed custom roles.
            // They are deliberately absent from every baseline system-role grant set.
            new TenantPermissionDefinition(
                ClinicianIdentityPermissions.Read, "Clinical governance", "clinician.identity", "read",
                "View clinician identity links", "View the reviewed link between a staff profile and a tenant identity.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                ClinicianIdentityPermissions.LinkRequest, "Clinical governance", "clinician.identity.link", "request",
                "Request clinician identity links", "Request a staff-to-identity link; a different validated actor must approve it.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                ClinicianIdentityPermissions.LinkApprove, "Clinical governance", "clinician.identity.link", "approve",
                "Approve clinician identity links", "Approve, reject or revoke identity links with independent reviewer attribution.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                ClinicianIdentityPermissions.CredentialRead, "Clinical governance", "clinician.credential", "read",
                "View credential evidence", "View restricted credential verification metadata without accessing document content.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                ClinicianIdentityPermissions.CredentialManage, "Clinical governance", "clinician.credential", "manage",
                "Manage credential evidence", "Register, verify, reject or revoke credential evidence with independent review.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                ClinicianIdentityPermissions.PrivilegeRead, "Clinical governance", "clinician.privilege", "read",
                "View clinical privileges", "View hospital- and department-scoped effective clinical capability records.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                ClinicianIdentityPermissions.PrivilegeManage, "Clinical governance", "clinician.privilege", "manage",
                "Manage clinical privileges", "Request and independently review effective-dated clinical privileges.",
                TenantPermissionRisk.Critical),

            new TenantPermissionDefinition(
                AppointmentPermissions.AvailabilityRead, "Appointments", "availability", "read",
                "View provider availability", "Read provider availability and bookable slots.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                AppointmentPermissions.AvailabilityManage, "Appointments", "availability", "manage",
                "Manage provider availability", "Publish and update provider availability sessions.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                AppointmentPermissions.AppointmentRead, "Appointments", "appointment", "read",
                "View appointments", "Read appointments visible within the assigned organization scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                AppointmentPermissions.AppointmentManage, "Appointments", "appointment", "manage",
                "Manage appointments", "Book, reschedule, cancel and check in appointments where supported by the workflow.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                QueuePermissions.Read, "OPD queue", "queue", "read",
                "View OPD queue", "Read queue entries visible within the assigned organization scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                QueuePermissions.Manage, "OPD queue", "queue", "manage",
                "Manage OPD queue", "Perform supported queue transitions and walk-in operations.",
                TenantPermissionRisk.Sensitive),

            new TenantPermissionDefinition(
                OpdEncounterPermissions.Read, "Clinical", "encounter", "read",
                "Read OPD encounters", "Read clinical encounters visible within the assigned organization scope.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                OpdEncounterPermissions.Manage, "Clinical", "encounter", "manage",
                "Manage OPD encounters", "Create and update encounter drafts subject to clinical lifecycle rules.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                OpdEncounterPermissions.Sign, "Clinical", "encounter", "sign",
                "Sign clinical encounters", "Sign an encounter using the authenticated and authorized clinical actor.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                OpdEncounterPermissions.Amend, "Clinical", "encounter", "amend",
                "Amend signed encounters", "Append an attributed amendment under the signed-record amendment workflow.",
                TenantPermissionRisk.Critical),

            new TenantPermissionDefinition(
                PrescriptionPermissions.CatalogueRead, "Pharmacy", "medication.catalogue", "read",
                "Read medication catalogue", "Read the hospital-owned medication catalogue available to the active facility.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PrescriptionPermissions.CatalogueManage, "Pharmacy", "medication.catalogue", "manage",
                "Manage medication catalogue", "Create and deactivate hospital-owned medication catalogue definitions.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PrescriptionPermissions.Read, "Clinical", "prescription", "read",
                "Read OPD prescriptions", "Read prescriptions linked to encounters in the authorized hospital and department scope.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PrescriptionPermissions.Manage, "Clinical", "prescription", "manage",
                "Manage prescription drafts", "Create and update unsigned OPD prescription drafts before clinician signing.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PrescriptionPermissions.Sign, "Clinical", "prescription", "sign",
                "Sign OPD prescriptions", "Sign a prescription only with an active verified clinician identity and effective hospital/department privilege.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PrescriptionPermissions.Cancel, "Clinical", "prescription", "cancel",
                "Cancel signed OPD prescriptions", "Cancel a signed prescription with an attributed reason and effective clinical cancellation privilege.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PrescriptionPermissions.PharmacyInboxRead, "Pharmacy", "pharmacy.prescription", "read",
                "View pharmacy hand-offs", "View signed and cancelled prescription hand-offs, dispense progress and interventions in the assigned hospital.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PrescriptionPermissions.PharmacyInboxManage, "Pharmacy", "pharmacy.prescription", "manage",
                "Acknowledge pharmacy hand-offs", "Acknowledge or reject a signed prescription hand-off in the assigned hospital. This does not grant dispensing, substitution, inventory or medication-administration authority.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PharmacyPermissions.DispenseManage, "Pharmacy", "pharmacy.dispense", "manage",
                "Dispense pharmacy prescriptions", "Reserve FEFO stock, dispense full or partial prescription quantities, record pharmacist clinical interventions and record approved substitutions in the assigned hospital. Does not grant bedside MAR administration.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PharmacyPermissions.InventoryRead, "Pharmacy", "pharmacy.inventory", "read",
                "View pharmacy stock and movements", "Read hospital pharmacy batch/lot balances, expiry dates and immutable stock movement history.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                PharmacyPermissions.InventoryManage, "Pharmacy", "pharmacy.inventory", "manage",
                "Manage pharmacy stock lots", "Receive stock lots, adjust balances with reason and manage lot quarantine in the assigned hospital.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PharmacyPermissions.ReturnManage, "Pharmacy", "pharmacy.return", "manage",
                "Process pharmacy returns and wastage", "Process dispense returns or reversals into restock or wastage and record shelf wastage in the assigned hospital.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                PharmacyPermissions.RecallManage, "Pharmacy", "pharmacy.recall", "manage",
                "Manage pharmacy batch recalls", "Initiate and close batch recalls, quarantine recalled lots and inspect affected dispense traceability within the assigned hospital.",
                TenantPermissionRisk.Critical),

            new TenantPermissionDefinition(
                BillingPermissions.CatalogueManage, "Billing", "billing.catalogue", "manage",
                "Manage billing catalogue", "Create and update billing service catalogue items.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                BillingPermissions.InvoiceRead, "Billing", "invoice", "read",
                "View invoices", "Read invoices visible within the assigned organization scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                BillingPermissions.PatientIdentityRead, "Billing", "billing.patient.identity", "read",
                "View billing patient identity", "Read only patient name and selected-Hospital MRN for billing when invoice-read is granted on the same active scoped assignment.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.InvoiceManage, "Billing", "invoice", "manage",
                "Create invoices", "Create invoices under supported billing workflows.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.ChargeManage, "Billing", "billing.charge", "manage",
                "Capture and post billable charges", "Capture OPD and IPD pending charges, void pending charges, and post charges onto invoices within authorized hospital/department scope.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.DepositRead, "Billing", "billing.deposit", "read",
                "View patient advance deposits", "Read patient advance deposit balances and deposit transaction history within the authorized hospital scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                BillingPermissions.DepositManage, "Billing", "billing.deposit", "manage",
                "Manage patient advance deposits", "Collect patient advance deposits, allocate advances to open invoices, and refund unapplied advance balances.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.PaymentManage, "Billing", "payment", "manage",
                "Record payments", "Record invoice payments under the supported settlement lifecycle.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.RefundRead, "Billing", "billing.refund", "read",
                "View refund and credit note requests", "Read refund and credit note requests within the authorized hospital and department scope.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                BillingPermissions.RefundRequest, "Billing", "billing.refund", "request",
                "Request refunds and credit notes", "Create refund and credit note requests subject to independent approval.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.RefundApprove, "Billing", "billing.refund", "approve",
                "Approve and settle refunds and credit notes", "Independently approve, reject and settle refund and credit note requests created by another user.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.ReconciliationRead, "Billing", "billing.reconciliation", "read",
                "View cashier shift reconciliations", "Read cashier shift reconciliation batches and variance summaries.",
                TenantPermissionRisk.Sensitive),
            new TenantPermissionDefinition(
                BillingPermissions.ReconciliationManage, "Billing", "billing.reconciliation", "manage",
                "Manage cashier shift reconciliations", "Open, submit counted drawer totals, and independently review/close cashier shift reconciliation batches.",
                TenantPermissionRisk.Critical),
            new TenantPermissionDefinition(
                BillingPermissions.ReportRead, "Billing", "billing.report", "read",
                "View billing reports", "Read billing collection reports within the authorized scope.",
                TenantPermissionRisk.Sensitive),

            // Dedicated IPD permissions unlocked for governed hospital-scoped assignment per #200 standards decision
            // (remain absent from baseline SystemRoles).
            new TenantPermissionDefinition(
                InpatientPermissions.Read, "IPD", "inpatient.admission", "read",
                "View inpatient admissions", "Read inpatient admissions and placement history within the assigned hospital and department scope.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.Admit, "IPD", "inpatient.admission", "admit",
                "Admit patients", "Create an inpatient admission using an existing registration at the same hospital.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.BedAssign, "IPD", "inpatient.bed", "assign",
                "Assign inpatient beds", "Assign an eligible bed to an active inpatient admission.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.BedTransfer, "IPD", "inpatient.bed", "transfer",
                "Transfer inpatient beds", "Transfer an active placement to another eligible bed in the same hospital.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.CancelAdmission, "IPD", "inpatient.admission", "cancel",
                "Cancel inpatient admissions", "Cancel an eligible inpatient admission with validated attribution and reason.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.Discharge, "IPD", "inpatient.admission", "discharge",
                "Discharge inpatients", "Discharge an eligible inpatient admission with validated attribution.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.AdmissionRequest, "IPD", "inpatient.admission.request", "request",
                "Request inpatient admission", "Submit an admission recommendation linked to a signed OPD encounter after independent clinician verification.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.AdmissionApprove, "IPD", "inpatient.admission.request", "approve",
                "Approve inpatient admission requests", "Approve or reject a pending admission request and create its inpatient episode on approval.",
                TenantPermissionRisk.Critical, IsAssignable: true),

            new TenantPermissionDefinition(
                InpatientPermissions.BedBoardRead, "IPD", "inpatient.bed.board", "read",
                "View ward occupancy and bed operational board", "View aggregated ward occupancy counts and bed operational statuses without disclosing patient identity.",
                TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.BedReserve, "IPD", "inpatient.bed", "reserve",
                "Reserve and release inpatient beds", "Place or release time-bounded bed holds for registered patients or pending admissions.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.BedHousekeeping, "IPD", "inpatient.bed", "housekeeping",
                "Complete bed housekeeping cleaning", "Transition beds in Cleaning state back to Available after sanitization.",
                TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.BedBlockManage, "IPD", "inpatient.bed", "block",
                "Block, unblock, or mark beds out of service", "Place operational blocks or out-of-service flags on hospital beds with an explicit reason.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                InpatientPermissions.BedBlockedOverride, "IPD", "inpatient.bed", "override",
                "Override blocked bed status during placement", "Authorize assigning or transferring an admission into a Blocked bed with mandatory reason and audit trail.",
                TenantPermissionRisk.Critical, IsAssignable: true),

            new TenantPermissionDefinition(
                ClinicalChartPermissions.Read, "Clinical", "clinical.chart", "read",
                "Read longitudinal patient chart", "View longitudinal patient chart timeline, allergies, problems and reconciled medication history within the authorized hospital scope.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                ClinicalChartPermissions.Manage, "Clinical", "clinical.chart", "manage",
                "Manage longitudinal patient chart entries", "Record and verify allergies, clinician problem narratives (under ADR-022 terminology governance), and medication history reconciliations.",
                TenantPermissionRisk.Critical, IsAssignable: true),

            new TenantPermissionDefinition(
                NursingPermissions.CareRead, "Nursing", "nursing.care", "read",
                "View inpatient nursing care records", "Read nursing assessments, care plans, tasks, observation flowsheets, shift handovers, and MAR entries for authorized inpatient admissions.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                NursingPermissions.CareManage, "Nursing", "nursing.care", "manage",
                "Document inpatient nursing care", "Record nursing assessments, care plans, task transitions, observation/I&O flowsheets, and SBAR shift handovers.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                NursingPermissions.MarManage, "Nursing", "nursing.mar", "manage",
                "Record bedside medication administration (MAR)", "Record bedside medication administration and MAR exceptions (Given, Held, Refused, Missed, Delayed) with mandatory patient identity confirmation. Does not modify pharmacy inventory.",
                TenantPermissionRisk.Critical, IsAssignable: true),

            new TenantPermissionDefinition(
                GovernancePermissions.EntitlementRead, "Platform", "platform.entitlement", "read",
                "View tenant module entitlements", "Inspect tenant module activation states and approval gates.",
                TenantPermissionRisk.Standard, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.EntitlementManage, "Platform", "platform.entitlement", "manage",
                "Manage tenant module entitlements", "Configure tenant module flags while enforcing activation gates for deferred/restricted modules.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.BreakGlassManage, "Security", "security.breakglass", "manage",
                "Start and revoke emergency break-glass access", "Record time-bounded, justified emergency break-glass access sessions with audit trail.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.AccessReviewManage, "Security", "security.access_review", "manage",
                "Manage periodic access review campaigns", "Create access review campaigns and record non-self reviewer Keep/Revoke decisions.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.PrivacyConsentManage, "Privacy", "privacy.consent", "manage",
                "Manage patient privacy consent records", "Record and withdraw purpose-specific patient privacy consent notices.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.PrivacyDsrManage, "Privacy", "privacy.dsr", "manage",
                "Manage DPDP data subject requests", "Track and resolve data access, correction, erasure, and grievance requests.",
                TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.AssetWorkOrderManage, "Facilities", "asset.workorder", "manage",
                "Manage preventive and corrective maintenance work orders", "Create and complete hospital asset maintenance work orders.",
                TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.AssetCalibrationManage, "Facilities", "asset.calibration", "manage",
                "Record asset calibration certificates", "Record biomedical equipment calibration certificates and expiry dates.",
                TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(
                GovernancePermissions.FacilityInspectionManage, "Facilities", "facility.inspection", "manage",
                "Record facility utility and safety inspections", "Record medical gas, power, water, HVAC, and fire safety inspection results.",
                TenantPermissionRisk.Sensitive, IsAssignable: true),

            new TenantPermissionDefinition(DiagnosticsAcutePermissions.LisRead, "LIS", "lis.order", "read", "View lab orders", "Read LIS orders, specimens, and verified reports.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.LisManage, "LIS", "lis.order", "manage", "Manage lab orders and verification", "Create LIS orders, collect specimens, and verify lab reports.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.RisRead, "RIS", "ris.order", "read", "View imaging orders", "Read RIS orders, DICOM study UIDs, and radiology reports.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.RisManage, "RIS", "ris.order", "manage", "Manage imaging orders and reports", "Create imaging orders, record acquisition, and verify reports.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.BloodBankRead, "BloodBank", "bloodbank.unit", "read", "View blood bank inventory", "Read blood bank component units and crossmatch status.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.BloodBankManage, "BloodBank", "bloodbank.unit", "manage", "Manage blood bank units and transfusions", "Register units, crossmatch, issue, and log transfusion reactions.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.EmergencyRead, "Emergency", "ed.visit", "read", "View emergency visits", "Read ED triage visits, bay assignments, and dispositions.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.EmergencyManage, "Emergency", "ed.visit", "manage", "Manage emergency triage and disposition", "Triage emergency arrivals, assign bays, and record disposition.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.OtRead, "OT", "ot.surgery", "read", "View OT bookings", "Read theatre schedules, WHO checklists, and surgery notes.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.OtManage, "OT", "ot.surgery", "manage", "Manage OT bookings and checklists", "Schedule surgeries, complete WHO checklists, and record intra-op notes.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.IcuRead, "ICU", "icu.stay", "read", "View ICU/CCU/HDU stays", "Read critical care admissions, ventilator settings, and severity scores.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.IcuManage, "ICU", "icu.stay", "manage", "Manage ICU/CCU/HDU flowsheets", "Admit critical care patients and record ventilator/severity flowsheets.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.SpecialtyRead, "Specialty", "specialty.session", "read", "View specialty clinic sessions", "Read dialysis, oncology, cardiology, physio, and dental sessions.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(DiagnosticsAcutePermissions.SpecialtyManage, "Specialty", "specialty.session", "manage", "Record specialty clinic sessions", "Record specialty and allied healthcare clinical sessions.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.InsuranceManage, "Insurance", "insurance.claim", "manage", "Manage insurance & TPA claims", "Submit, track, and adjudicate insurance/TPA/government scheme claims.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.AccountingManage, "Accounting", "accounting.ledger", "manage", "Manage GL journals", "Post balanced double-entry GL journal entries.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.QualityManage, "Quality", "quality.nabh", "manage", "Manage NABH quality indicators", "Record NABH quality audit indicators and compliance findings.", TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.SafetyManage, "Safety", "safety.incident", "manage", "Manage patient safety & infection events", "Report incidents, HAIs, and CSSD sterilization exceptions.", TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.LegalManage, "Legal", "legal.mlc", "manage", "Manage MLC & medico-legal records", "Record MLC, legal hold, and subpoena metadata.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.AnalyticsRead, "Analytics", "analytics.kpi", "read", "View hospital KPI analytics", "Read aggregated hospital operational KPI summaries.", TenantPermissionRisk.Standard, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.WorkflowManage, "Workflow", "workflow.sla", "manage", "Manage workflow SLA rules", "Configure SLA escalation rules across modules.", TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.DocumentManage, "Documents", "document.template", "manage", "Manage document templates", "Author and publish versioned clinical/operational templates.", TenantPermissionRisk.Standard, IsAssignable: true),
            new TenantPermissionDefinition(Wave3Permissions.SubscriptionManage, "Commercial", "commercial.subscription", "manage", "Manage tenant subscription plan", "Configure commercial plan tier, hospital/user limits, and billing cycle.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.MpiMergeManage, "Patients", "patient.mpi.merge", "manage", "Request and review MPI merges", "Propose and independently review duplicate patient merge requests.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.WaitlistManage, "Appointments", "appointment.waitlist", "manage", "Manage appointment waitlists", "Add and manage patient appointment waitlists.", TenantPermissionRisk.Standard, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.CommunicationManage, "CRM", "crm.communication", "manage", "Log patient communications", "Queue consent-verified patient communications.", TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.TelemedicineManage, "Telemedicine", "telemedicine.session", "manage", "Manage telemedicine sessions", "Schedule consent-verified virtual care sessions.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.InteropManage, "Interoperability", "interop.exchange", "manage", "Manage FHIR/HL7/ABDM/DICOM messages", "Queue and track external interoperability exchange messages.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.HrRosterManage, "HR", "hr.roster", "manage", "Manage staff shift rosters (gated)", "Manage staff shift rosters when M22 gate is approved.", TenantPermissionRisk.Sensitive, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.PortalManage, "Portal", "portal.link", "manage", "Manage patient portal links (gated)", "Request patient portal access links when M23 gate is approved.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.AiAssistManage, "AI", "ai.assist", "manage", "Review AI-assisted suggestions (gated)", "Create and human-review AI suggestions when M38 gate is approved.", TenantPermissionRisk.Critical, IsAssignable: true),
            new TenantPermissionDefinition(Wave4Permissions.IotTelemetryManage, "IoT", "iot.device", "manage", "Record smart hospital IoT readings (gated)", "Record device telemetry for human review when M39 gate is approved.", TenantPermissionRisk.Sensitive, IsAssignable: true)
        });

    private static readonly IReadOnlyList<TenantSystemRoleDefinition> SystemRoleDefinitions =
        Array.AsReadOnly(new[]
        {
            new TenantSystemRoleDefinition(
                TenantRoles.HospitalAdmin,
                "Hospital Administrator",
                "Current broad tenant/hospital administration role. Effective access remains constrained by membership organization scopes.",
                PermissionCodes(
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
                    BillingPermissions.ReportRead)),
            new TenantSystemRoleDefinition(
                TenantRoles.TenantAdmin,
                "Tenant Administrator",
                "Organization and membership administrator for one Tenant. No default patient, clinical, staff-credential, billing or financial access.",
                PermissionCodes(
                    TenantPermissions.FacilityRead,
                    TenantPermissions.FacilityWrite,
                    TenantPermissions.MembershipManage,
                    TenantPermissions.MembershipRoleAssignNonClinicalSystem)),
            new TenantSystemRoleDefinition(
                TenantRoles.FacilityManager,
                "Facility Manager",
                "Can read and create/update facility structure; cannot delete facilities or administer memberships.",
                PermissionCodes(TenantPermissions.FacilityRead, TenantPermissions.FacilityWrite)),
            new TenantSystemRoleDefinition(
                TenantRoles.FacilityViewer,
                "Facility Viewer",
                "Read-only access to facility structure.",
                PermissionCodes(TenantPermissions.FacilityRead)),
            new TenantSystemRoleDefinition(
                TenantRoles.PatientRegistrar,
                "Patient Registrar",
                "Current reception/registration baseline, including appointment, queue and cashier operations already present in the API.",
                PermissionCodes(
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
                    BillingPermissions.ReportRead)),
            new TenantSystemRoleDefinition(
                TenantRoles.ClinicalUser,
                "Clinical User",
                "Current OPD clinical baseline. Professional registration, specialty, department assignment and clinical privileges remain separate controls.",
                PermissionCodes(
                    PatientPermissions.IdentityRead,
                    TenantPermissions.FacilityRead,
                    QueuePermissions.Read,
                    OpdEncounterPermissions.Read,
                    OpdEncounterPermissions.Manage,
                    OpdEncounterPermissions.Sign,
                    OpdEncounterPermissions.Amend)),
            new TenantSystemRoleDefinition(
                TenantRoles.SoloDoctor,
                "Solo Doctor / Clinic Owner",
                "All-in-one preset for solo doctors and small clinics: patient registration, duplicate review, MRN policy, staff, appointments, walk-in queue, consultations, prescriptions, pharmacy, billing, reports, audit, and adding staff later.",
                PermissionCodes(
                    TenantPermissions.FacilityRead,
                    TenantPermissions.FacilityWrite,
                    TenantPermissions.MembershipManage,
                    TenantPermissions.MembershipRoleAssignNonClinicalSystem,
                    TenantPermissions.MembershipRoleAssignClinicalSystem,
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
                    OpdEncounterPermissions.Read,
                    OpdEncounterPermissions.Manage,
                    OpdEncounterPermissions.Sign,
                    OpdEncounterPermissions.Amend,
                    PrescriptionPermissions.Read,
                    PrescriptionPermissions.Manage,
                    PrescriptionPermissions.Sign,
                    PrescriptionPermissions.Cancel,
                    PrescriptionPermissions.CatalogueRead,
                    PrescriptionPermissions.PharmacyInboxRead,
                    PrescriptionPermissions.PharmacyInboxManage,
                    PharmacyPermissions.DispenseManage,
                    PharmacyPermissions.InventoryRead,
                    PharmacyPermissions.InventoryManage,
                    PharmacyPermissions.ReturnManage,
                    PharmacyPermissions.RecallManage,
                    ClinicalChartPermissions.Read,
                    ClinicalChartPermissions.Manage,
                    BillingPermissions.CatalogueManage,
                    BillingPermissions.InvoiceRead,
                    BillingPermissions.InvoiceManage,
                    BillingPermissions.PaymentManage,
                    BillingPermissions.ReportRead,
                    BillingPermissions.PatientIdentityRead)),
            new TenantSystemRoleDefinition(
                TenantRoles.Nurse,
                "Nurse / Clinical Assistant",
                "Supports patient intake, queue flow, clinical chart reading/updates, and OPD encounter viewing.",
                PermissionCodes(
                    TenantPermissions.FacilityRead,
                    PatientPermissions.Read,
                    PatientPermissions.IdentityRead,
                    QueuePermissions.Read,
                    QueuePermissions.Manage,
                    OpdEncounterPermissions.Read,
                    ClinicalChartPermissions.Read,
                    ClinicalChartPermissions.Manage)),
            new TenantSystemRoleDefinition(
                TenantRoles.Pharmacist,
                "Pharmacist",
                "Manages pharmacy prescription inbox, dispensing, inventory stock lots, returns, and recalls.",
                PermissionCodes(
                    TenantPermissions.FacilityRead,
                    PrescriptionPermissions.Read,
                    PrescriptionPermissions.CatalogueRead,
                    PrescriptionPermissions.PharmacyInboxRead,
                    PrescriptionPermissions.PharmacyInboxManage,
                    PharmacyPermissions.DispenseManage,
                    PharmacyPermissions.InventoryRead,
                    PharmacyPermissions.InventoryManage,
                    PharmacyPermissions.ReturnManage,
                    PharmacyPermissions.RecallManage)),
            new TenantSystemRoleDefinition(
                TenantRoles.BillingOperator,
                "Billing Operator / Cashier",
                "Manages invoices, payments, receipts, service catalogue, and daily collection reports.",
                PermissionCodes(
                    TenantPermissions.FacilityRead,
                    PatientPermissions.IdentityRead,
                    QueuePermissions.Read,
                    BillingPermissions.CatalogueManage,
                    BillingPermissions.InvoiceRead,
                    BillingPermissions.InvoiceManage,
                    BillingPermissions.PaymentManage,
                    BillingPermissions.ReportRead))
        });

    private static readonly IReadOnlySet<string> NonClinicalSystemRoleAssignmentAllowlist =
        new HashSet<string>(StringComparer.Ordinal)
        {
            TenantRoles.HospitalAdmin,
            TenantRoles.FacilityManager,
            TenantRoles.FacilityViewer,
            TenantRoles.PatientRegistrar,
            TenantRoles.BillingOperator,
            TenantRoles.Pharmacist
        };

    private static readonly IReadOnlyDictionary<string, TenantPermissionDefinition> PermissionLookup =
        PermissionDefinitions.ToDictionary(permission => permission.Code, StringComparer.Ordinal);

    public static IReadOnlyList<TenantPermissionDefinition> Definitions => PermissionDefinitions;

    public static IReadOnlyList<TenantSystemRoleDefinition> SystemRoles => SystemRoleDefinitions;

    public static bool CanAssignNonClinicalSystemRole(string? roleCode) =>
        !string.IsNullOrWhiteSpace(roleCode) && NonClinicalSystemRoleAssignmentAllowlist.Contains(roleCode);

    public static bool CanAssignClinicalSystemRole(string? roleCode) =>
        roleCode is TenantRoles.ClinicalUser or TenantRoles.SoloDoctor or TenantRoles.Nurse;

    public static IReadOnlyList<string> GetDefaultPermissions(string? roleCode)
    {
        if (string.IsNullOrWhiteSpace(roleCode))
            return Array.Empty<string>();

        return SystemRoleDefinitions
            .FirstOrDefault(role => string.Equals(role.Code, roleCode, StringComparison.Ordinal))
            ?.PermissionCodes ?? Array.Empty<string>();
    }

    public static TenantPermissionDefinition? Find(string? permissionCode)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
            return null;

        return PermissionLookup.GetValueOrDefault(permissionCode);
    }

    public static bool IsAssignable(string? permissionCode) =>
        Find(permissionCode) is { IsAssignable: true };

    private static IReadOnlyList<string> PermissionCodes(params string[] values) =>
        Array.AsReadOnly(values);
}
