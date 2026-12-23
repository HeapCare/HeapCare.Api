using HeapCare.Application.Appointments;
using HeapCare.Application.Billing;
using HeapCare.Application.Clinical;
using HeapCare.Application.Patients;
using HeapCare.Application.Staff;
using HeapCare.Application.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Persistence;

public sealed class HeapCareDbContext(
    DbContextOptions<HeapCareDbContext> options,
    ITenantContext tenantContext) : DbContext(options)
{
    public Guid? CurrentTenantId => tenantContext.TenantId;
    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<CareFacility> CareFacilities => Set<CareFacility>();
    public DbSet<FacilitySite> FacilitySites => Set<FacilitySite>();
    public DbSet<CareFacilitySite> CareFacilitySites => Set<CareFacilitySite>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Ward> Wards => Set<Ward>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<HospitalAsset> HospitalAssets => Set<HospitalAsset>();
    public DbSet<HospitalAssetServiceRecord> HospitalAssetServiceRecords => Set<HospitalAssetServiceRecord>();
    public DbSet<HospitalVendor> HospitalVendors => Set<HospitalVendor>();
    public DbSet<ProcurementRequisition> ProcurementRequisitions => Set<ProcurementRequisition>();
    public DbSet<ProcurementRequisitionLine> ProcurementRequisitionLines => Set<ProcurementRequisitionLine>();
    public DbSet<ProcurementQuotation> ProcurementQuotations => Set<ProcurementQuotation>();
    public DbSet<ProcurementQuotationLine> ProcurementQuotationLines => Set<ProcurementQuotationLine>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<InventoryStockLot> InventoryStockLots => Set<InventoryStockLot>();
    public DbSet<StoreStockMovement> StoreStockMovements => Set<StoreStockMovement>();
    public DbSet<ProcurementWorkflowAudit> ProcurementWorkflowAudits => Set<ProcurementWorkflowAudit>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<UserIdentity> UserIdentities => Set<UserIdentity>();
    public DbSet<PlatformOperator> PlatformOperators => Set<PlatformOperator>();
    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();
    public DbSet<TenantMembershipScope> TenantMembershipScopes => Set<TenantMembershipScope>();
    public DbSet<MembershipRoleAssignment> MembershipRoleAssignments => Set<MembershipRoleAssignment>();
    public DbSet<MembershipRoleAssignmentScope> MembershipRoleAssignmentScopes => Set<MembershipRoleAssignmentScope>();
    public DbSet<MembershipRoleAssignmentAudit> MembershipRoleAssignmentAudits => Set<MembershipRoleAssignmentAudit>();
    public DbSet<TenantInvitation> TenantInvitations => Set<TenantInvitation>();
    public DbSet<TenantInvitationRoleAssignment> TenantInvitationRoleAssignments => Set<TenantInvitationRoleAssignment>();
    public DbSet<TenantInvitationRoleAssignmentScope> TenantInvitationRoleAssignmentScopes => Set<TenantInvitationRoleAssignmentScope>();
    public DbSet<TenantInvitationAudit> TenantInvitationAudits => Set<TenantInvitationAudit>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<HospitalPatientRegistration> HospitalPatientRegistrations => Set<HospitalPatientRegistration>();
    public DbSet<PatientIdentifier> PatientIdentifiers => Set<PatientIdentifier>();
    public DbSet<HospitalPatientIdentifierPolicy> HospitalPatientIdentifierPolicies => Set<HospitalPatientIdentifierPolicy>();
    public DbSet<StaffProfile> StaffProfiles => Set<StaffProfile>();
    public DbSet<StaffAssignment> StaffAssignments => Set<StaffAssignment>();
    public DbSet<ProviderAvailabilitySession> ProviderAvailabilitySessions => Set<ProviderAvailabilitySession>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<QueueEntry> QueueEntries => Set<QueueEntry>();
    public DbSet<OpdEncounter> OpdEncounters => Set<OpdEncounter>();
    public DbSet<OpdEncounterAmendment> OpdEncounterAmendments => Set<OpdEncounterAmendment>();
    public DbSet<BillingServiceItem> BillingServiceItems => Set<BillingServiceItem>();
    public DbSet<BillingInvoice> BillingInvoices => Set<BillingInvoice>();
    public DbSet<BillingInvoiceLine> BillingInvoiceLines => Set<BillingInvoiceLine>();
    public DbSet<BillingPaymentBatch> BillingPaymentBatches => Set<BillingPaymentBatch>();
    public DbSet<BillingPayment> BillingPayments => Set<BillingPayment>();
    public DbSet<PatientBillingCharge> PatientBillingCharges => Set<PatientBillingCharge>();
    public DbSet<PatientAdvanceDeposit> PatientAdvanceDeposits => Set<PatientAdvanceDeposit>();
    public DbSet<PatientDepositTransaction> PatientDepositTransactions => Set<PatientDepositTransaction>();
    public DbSet<BillingRefundRequest> BillingRefundRequests => Set<BillingRefundRequest>();
    public DbSet<BillingReconciliationBatch> BillingReconciliationBatches => Set<BillingReconciliationBatch>();
    public DbSet<InpatientAdmission> InpatientAdmissions => Set<InpatientAdmission>();
    public DbSet<InpatientBedPlacement> InpatientBedPlacements => Set<InpatientBedPlacement>();
    public DbSet<InpatientAdmissionRequest> InpatientAdmissionRequests => Set<InpatientAdmissionRequest>();
    public DbSet<InpatientAdmissionRequestAudit> InpatientAdmissionRequestAudits => Set<InpatientAdmissionRequestAudit>();
    public DbSet<InpatientBedReservation> InpatientBedReservations => Set<InpatientBedReservation>();
    public DbSet<InpatientBedLifecycleAudit> InpatientBedLifecycleAudits => Set<InpatientBedLifecycleAudit>();
    public DbSet<PatientAllergy> PatientAllergies => Set<PatientAllergy>();
    public DbSet<PatientProblem> PatientProblems => Set<PatientProblem>();
    public DbSet<PatientMedicationHistory> PatientMedicationHistory => Set<PatientMedicationHistory>();
    public DbSet<StructuredDiagnosis> StructuredDiagnoses => Set<StructuredDiagnosis>();
    public DbSet<NursingAssessment> NursingAssessments => Set<NursingAssessment>();
    public DbSet<NursingCarePlan> NursingCarePlans => Set<NursingCarePlan>();
    public DbSet<NursingTask> NursingTasks => Set<NursingTask>();
    public DbSet<NursingObservationFlowsheet> NursingObservationFlowsheets => Set<NursingObservationFlowsheet>();
    public DbSet<NursingShiftHandover> NursingShiftHandovers => Set<NursingShiftHandover>();
    public DbSet<MedicationAdministrationRecord> MedicationAdministrationRecords => Set<MedicationAdministrationRecord>();
    public DbSet<TenantEntitlement> TenantEntitlements => Set<TenantEntitlement>();
    public DbSet<BreakGlassAccessSession> BreakGlassAccessSessions => Set<BreakGlassAccessSession>();
    public DbSet<AccessReviewCampaign> AccessReviewCampaigns => Set<AccessReviewCampaign>();
    public DbSet<AccessReviewItem> AccessReviewItems => Set<AccessReviewItem>();
    public DbSet<PrivacyConsentRecord> PrivacyConsentRecords => Set<PrivacyConsentRecord>();
    public DbSet<DataSubjectRequest> DataSubjectRequests => Set<DataSubjectRequest>();
    public DbSet<AssetMaintenanceWorkOrder> AssetMaintenanceWorkOrders => Set<AssetMaintenanceWorkOrder>();
    public DbSet<AssetCalibrationCertificate> AssetCalibrationCertificates => Set<AssetCalibrationCertificate>();
    public DbSet<FacilityUtilityInspection> FacilityUtilityInspections => Set<FacilityUtilityInspection>();
    public DbSet<LabOrder> LabOrders => Set<LabOrder>();
    public DbSet<ImagingOrder> ImagingOrders => Set<ImagingOrder>();
    public DbSet<BloodBankUnit> BloodBankUnits => Set<BloodBankUnit>();
    public DbSet<EmergencyVisit> EmergencyVisits => Set<EmergencyVisit>();
    public DbSet<OtBooking> OtBookings => Set<OtBooking>();
    public DbSet<IcuStay> IcuStays => Set<IcuStay>();
    public DbSet<SpecialtySession> SpecialtySessions => Set<SpecialtySession>();
    public DbSet<InsuranceClaim> InsuranceClaims => Set<InsuranceClaim>();
    public DbSet<GlJournalEntry> GlJournalEntries => Set<GlJournalEntry>();
    public DbSet<QualityAuditIndicator> QualityAuditIndicators => Set<QualityAuditIndicator>();
    public DbSet<SafetyInfectionEvent> SafetyInfectionEvents => Set<SafetyInfectionEvent>();
    public DbSet<MedicoLegalRecord> MedicoLegalRecords => Set<MedicoLegalRecord>();
    public DbSet<WorkflowSlaRule> WorkflowSlaRules => Set<WorkflowSlaRule>();
    public DbSet<DocumentTemplateRecord> DocumentTemplateRecords => Set<DocumentTemplateRecord>();
    public DbSet<TenantSubscriptionPlan> TenantSubscriptionPlans => Set<TenantSubscriptionPlan>();
    public DbSet<MpiMergeRequest> MpiMergeRequests => Set<MpiMergeRequest>();
    public DbSet<AppointmentWaitlistEntry> AppointmentWaitlistEntries => Set<AppointmentWaitlistEntry>();
    public DbSet<PatientCommunicationLog> PatientCommunicationLogs => Set<PatientCommunicationLog>();
    public DbSet<TelemedicineSession> TelemedicineSessions => Set<TelemedicineSession>();
    public DbSet<InteroperabilityExchangeMessage> InteroperabilityExchangeMessages => Set<InteroperabilityExchangeMessage>();
    public DbSet<HrRosterEntry> HrRosterEntries => Set<HrRosterEntry>();
    public DbSet<PatientPortalLinkRequest> PatientPortalLinkRequests => Set<PatientPortalLinkRequest>();
    public DbSet<AiAssistSuggestion> AiAssistSuggestions => Set<AiAssistSuggestion>();
    public DbSet<IotDeviceReading> IotDeviceReadings => Set<IotDeviceReading>();
    public DbSet<TenantRole> TenantRoles => Set<TenantRole>();
    public DbSet<TenantRolePermission> TenantRolePermissions => Set<TenantRolePermission>();
    public DbSet<TenantRoleChangeAudit> TenantRoleChangeAudits => Set<TenantRoleChangeAudit>();
    public DbSet<StaffIdentityLink> StaffIdentityLinks => Set<StaffIdentityLink>();
    public DbSet<ProfessionalCredentialEvidence> ProfessionalCredentialEvidence => Set<ProfessionalCredentialEvidence>();
    public DbSet<ClinicalPrivilege> ClinicalPrivileges => Set<ClinicalPrivilege>();
    public DbSet<MedicationCatalogueItem> MedicationCatalogueItems => Set<MedicationCatalogueItem>();
    public DbSet<OpdPrescription> OpdPrescriptions => Set<OpdPrescription>();
    public DbSet<OpdPrescriptionItem> OpdPrescriptionItems => Set<OpdPrescriptionItem>();
    public DbSet<PrescriptionPharmacyHandoff> PrescriptionPharmacyHandoffs => Set<PrescriptionPharmacyHandoff>();
    public DbSet<GovernanceApprovalRecord> GovernanceApprovalRecords => Set<GovernanceApprovalRecord>();
    public DbSet<GovernanceApprovalAuditEntry> GovernanceApprovalAuditEntries => Set<GovernanceApprovalAuditEntry>();
    public DbSet<TerminologyReleaseLicense> TerminologyReleaseLicenses => Set<TerminologyReleaseLicense>();
    public DbSet<HospitalIpdPolicy> HospitalIpdPolicies => Set<HospitalIpdPolicy>();
    public DbSet<PrivacyNoticeTemplate> PrivacyNoticeTemplates => Set<PrivacyNoticeTemplate>();
    public DbSet<RetentionPolicyRule> RetentionPolicyRules => Set<RetentionPolicyRule>();
    public DbSet<RetentionDisposalRequest> RetentionDisposalRequests => Set<RetentionDisposalRequest>();
    public DbSet<HospitalTaxProfile> HospitalTaxProfiles => Set<HospitalTaxProfile>();
    public DbSet<KeyCustodyAuditEvent> KeyCustodyAuditEvents => Set<KeyCustodyAuditEvent>();
    public DbSet<PharmacyStockLot> PharmacyStockLots => Set<PharmacyStockLot>();
    public DbSet<PharmacyStockMovement> PharmacyStockMovements => Set<PharmacyStockMovement>();
    public DbSet<PharmacyStockReservation> PharmacyStockReservations => Set<PharmacyStockReservation>();
    public DbSet<PharmacyIntervention> PharmacyInterventions => Set<PharmacyIntervention>();
    public DbSet<PharmacyDispense> PharmacyDispenses => Set<PharmacyDispense>();
    public DbSet<PharmacyDispenseItem> PharmacyDispenseItems => Set<PharmacyDispenseItem>();
    public DbSet<PharmacyDispenseAllocation> PharmacyDispenseAllocations => Set<PharmacyDispenseAllocation>();
    public DbSet<PharmacyDispenseReturn> PharmacyDispenseReturns => Set<PharmacyDispenseReturn>();
    public DbSet<PharmacyDispenseReturnItem> PharmacyDispenseReturnItems => Set<PharmacyDispenseReturnItem>();
    public DbSet<PharmacyBatchRecall> PharmacyBatchRecalls => Set<PharmacyBatchRecall>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HeapCareDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(TenantOwnedEntity).IsAssignableFrom(entityType.ClrType) && !entityType.ClrType.IsAbstract)
                modelBuilder.Entity(entityType.ClrType).Property(nameof(TenantOwnedEntity.Version)).IsConcurrencyToken();
            if (typeof(IPlatformEntity).IsAssignableFrom(entityType.ClrType))
                modelBuilder.Entity(entityType.ClrType).Property(nameof(IPlatformEntity.Version)).IsConcurrencyToken();
        }

        modelBuilder.Entity<Hospital>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CareFacility>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<FacilitySite>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CareFacilitySite>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Department>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Ward>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Room>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Bed>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<HospitalAsset>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<HospitalAssetServiceRecord>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<HospitalVendor>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProcurementRequisition>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProcurementRequisitionLine>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProcurementQuotation>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProcurementQuotationLine>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PurchaseOrder>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PurchaseOrderLine>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<GoodsReceipt>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<GoodsReceiptLine>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InventoryStockLot>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<StoreStockMovement>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProcurementWorkflowAudit>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantRole>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantRolePermission>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantRoleChangeAudit>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantMembership>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MembershipRoleAssignment>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MembershipRoleAssignmentScope>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MembershipRoleAssignmentAudit>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantInvitation>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantInvitationAudit>().HasOne<TenantInvitation>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.InvitationId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantInvitationRoleAssignment>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantInvitationRoleAssignmentScope>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantInvitationAudit>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TenantMembershipScope>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AuditEvent>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Patient>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<HospitalPatientRegistration>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PatientIdentifier>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<HospitalPatientIdentifierPolicy>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<StaffProfile>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<StaffAssignment>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProviderAvailabilitySession>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Appointment>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<QueueEntry>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<OpdEncounter>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<OpdEncounterAmendment>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BillingServiceItem>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BillingInvoice>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BillingInvoiceLine>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BillingPaymentBatch>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BillingPayment>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PatientBillingCharge>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PatientAdvanceDeposit>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PatientDepositTransaction>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BillingRefundRequest>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<BillingReconciliationBatch>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InpatientAdmission>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InpatientBedPlacement>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InpatientAdmissionRequest>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InpatientAdmissionRequestAudit>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InpatientBedReservation>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InpatientBedLifecycleAudit>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PatientAllergy>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PatientProblem>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PatientMedicationHistory>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<NursingAssessment>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<NursingCarePlan>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<NursingTask>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<NursingObservationFlowsheet>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<NursingShiftHandover>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MedicationAdministrationRecord>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<StaffIdentityLink>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProfessionalCredentialEvidence>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ClinicalPrivilege>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MedicationCatalogueItem>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<OpdPrescription>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<OpdPrescriptionItem>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PrescriptionPharmacyHandoff>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyStockLot>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyStockMovement>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyStockReservation>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyIntervention>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyDispense>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyDispenseItem>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyDispenseAllocation>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyDispenseReturn>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyDispenseReturnItem>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PharmacyBatchRecall>().HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);

        TenantModelConfiguration.ApplyTenantFilters(modelBuilder, this);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditAndTenantRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyAuditAndTenantRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ApplyAuditAndTenantRules()
    {
        foreach (var entry in ChangeTracker.Entries<Patient>()
                     .Where(entry => entry.State is EntityState.Added or EntityState.Modified))
        {
            entry.Entity.NormalizedGivenName =
                PatientNameNormalizer.Normalize(entry.Entity.GivenName) ?? string.Empty;
            entry.Entity.NormalizedMiddleName = PatientNameNormalizer.Normalize(entry.Entity.MiddleName);
            entry.Entity.NormalizedFamilyName = PatientNameNormalizer.Normalize(entry.Entity.FamilyName);
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<AuditEvent>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.TenantId.HasValue &&
                    (CurrentTenantId is null || entry.Entity.TenantId != CurrentTenantId))
                    throw new InvalidOperationException("An audit event cannot claim an unvalidated tenant context.");
                entry.Entity.TenantId = CurrentTenantId;
                if (entry.Entity.Id == Guid.Empty ||
                    string.IsNullOrWhiteSpace(entry.Entity.Action) ||
                    string.IsNullOrWhiteSpace(entry.Entity.ResourceType) ||
                    string.IsNullOrWhiteSpace(entry.Entity.Outcome) ||
                    string.IsNullOrWhiteSpace(entry.Entity.CorrelationId))
                    throw new InvalidOperationException("An audit event requires its identifier, action, resource type, outcome and correlation ID.");
                if (entry.Entity.OccurredAtUtc == default)
                    entry.Entity.OccurredAtUtc = now;
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Audit events are append-only and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<IPlatformEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.Id == Guid.Empty)
                    throw new InvalidOperationException("A platform entity requires a non-empty identifier.");
                entry.Entity.CreatedAtUtc = now;
                entry.Entity.UpdatedAtUtc = now;
                entry.Entity.Version = Guid.NewGuid();
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(x => x.Id).IsModified = false;
                entry.Property(x => x.CreatedAtUtc).IsModified = false;
                entry.Entity.UpdatedAtUtc = now;
                entry.Entity.Version = Guid.NewGuid();
            }
            else if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Platform records cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<MembershipRoleAssignment>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Role assignments are retained and must be revoked instead of deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<TenantRole>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Tenant roles are retained and must be deactivated instead of deleted.");
            if (entry.State == EntityState.Modified &&
                (entry.Property(nameof(TenantRole.IsSystem)).OriginalValue is true || entry.Entity.IsSystem))
                throw new InvalidOperationException("System tenant roles are immutable and cannot be converted to custom roles.");
        }

        foreach (var entry in ChangeTracker.Entries<TenantRoleChangeAudit>())
        {
            if (entry.State == EntityState.Added &&
                (string.IsNullOrWhiteSpace(entry.Entity.Action) ||
                 string.IsNullOrWhiteSpace(entry.Entity.ActorIssuer) ||
                 string.IsNullOrWhiteSpace(entry.Entity.ActorSubject) ||
                 string.IsNullOrWhiteSpace(entry.Entity.Reason)))
                throw new InvalidOperationException("A tenant role change audit requires an action, actor and reason.");
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Tenant role change history is append-only.");
        }

        foreach (var entry in ChangeTracker.Entries<MembershipRoleAssignmentAudit>())
        {
            if (entry.State == EntityState.Added &&
                (string.IsNullOrWhiteSpace(entry.Entity.Action) ||
                 string.IsNullOrWhiteSpace(entry.Entity.Reason) ||
                 string.IsNullOrWhiteSpace(entry.Entity.NewStateJson) ||
                 (entry.Entity.ActorIssuer is null) != (entry.Entity.ActorSubject is null)))
                throw new InvalidOperationException(
                    "A membership role assignment audit requires a valid action, reason, after-state and a complete optional actor identity.");
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Membership role assignment history is append-only.");
        }

        foreach (var entry in ChangeTracker.Entries<TenantInvitationAudit>())
        {
            if (entry.State == EntityState.Added &&
                (string.IsNullOrWhiteSpace(entry.Entity.Action) ||
                 string.IsNullOrWhiteSpace(entry.Entity.NewStatus) ||
                 string.IsNullOrWhiteSpace(entry.Entity.Reason) ||
                 (entry.Entity.ActorIssuer is null) != (entry.Entity.ActorSubject is null)))
                throw new InvalidOperationException("An invitation audit requires an action, status, reason and a complete optional actor identity.");
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Invitation history is append-only.");
        }


        foreach (var entry in ChangeTracker.Entries<InpatientAdmission>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Inpatient admissions are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<InpatientBedPlacement>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Inpatient bed-placement history is retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<InpatientAdmissionRequest>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Inpatient admission requests are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<InpatientAdmissionRequestAudit>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Inpatient admission request audit history is append-only.");
        }

        foreach (var entry in ChangeTracker.Entries<InpatientBedReservation>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Inpatient bed reservations are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<InpatientBedLifecycleAudit>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Inpatient bed lifecycle audit history is append-only.");
        }

        foreach (var entry in ChangeTracker.Entries<PatientAllergy>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Patient allergy records are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PatientProblem>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Patient problem records are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PatientMedicationHistory>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Patient medication history records are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<NursingAssessment>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Nursing assessments are append-only clinical records and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<NursingCarePlan>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Nursing care plans are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<NursingTask>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Nursing tasks are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<NursingObservationFlowsheet>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Nursing observation flowsheet entries are append-only and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<NursingShiftHandover>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Nursing shift handovers are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<MedicationAdministrationRecord>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Medication administration records (MAR) are append-only and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<BillingInvoiceLine>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Issued invoice lines are immutable and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<BillingPayment>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Billing payments are append-only and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<BillingPaymentBatch>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Billing payment batches are append-only and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PatientDepositTransaction>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Patient deposit transactions are append-only and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PatientAdvanceDeposit>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Patient advance deposit wallets are retained and cannot be deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PatientBillingCharge>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Captured patient billing charges are retained and cannot be deleted.");
            if (entry.State == EntityState.Modified)
            {
                var originalStatus = entry.Property(nameof(PatientBillingCharge.Status)).OriginalValue as string;
                var currentStatus = entry.Property(nameof(PatientBillingCharge.Status)).CurrentValue as string;
                if (originalStatus != BillingChargeStatuses.Pending ||
                    currentStatus is not (BillingChargeStatuses.Posted or BillingChargeStatuses.Voided))
                    throw new InvalidOperationException("Captured billing charges can only transition from Pending to Posted or Voided.");
            }
        }

        foreach (var entry in ChangeTracker.Entries<BillingRefundRequest>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Billing refund and credit note requests are retained and cannot be deleted.");
            if (entry.State == EntityState.Modified)
            {
                var originalStatus = entry.Property(nameof(BillingRefundRequest.Status)).OriginalValue as string;
                var currentStatus = entry.Property(nameof(BillingRefundRequest.Status)).CurrentValue as string;
                var valid = (originalStatus == RefundRequestStatuses.Requested &&
                             currentStatus is RefundRequestStatuses.Approved or RefundRequestStatuses.Rejected) ||
                            (originalStatus == RefundRequestStatuses.Approved &&
                             currentStatus == RefundRequestStatuses.Settled);
                if (!valid)
                    throw new InvalidOperationException("Billing refund request status transition is invalid.");
            }
        }

        foreach (var entry in ChangeTracker.Entries<BillingReconciliationBatch>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Billing reconciliation batches are retained and cannot be deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<BillingInvoice>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Issued invoices are retained and cannot be deleted.");
            if (entry.State != EntityState.Modified) continue;

            var allowedNames = new HashSet<string>(StringComparer.Ordinal)
            {
                nameof(BillingInvoice.PaymentSequence),
                nameof(BillingInvoice.RefundSequence),
                nameof(BillingInvoice.Status),
                nameof(BillingInvoice.SponsorName),
                nameof(BillingInvoice.TpaHandoffStatus),
                nameof(BillingInvoice.TpaReference),
                nameof(BillingInvoice.TpaUpdatedAtUtc)
            };

            if (entry.Properties.Any(property => property.IsModified && !allowedNames.Contains(property.Metadata.Name)))
                throw new InvalidOperationException("Issued invoice details are immutable after issue.");

            var paymentSeq = entry.Property(nameof(BillingInvoice.PaymentSequence));
            var refundSeq = entry.Property(nameof(BillingInvoice.RefundSequence));
            var status = entry.Property(nameof(BillingInvoice.Status));

            if (paymentSeq.IsModified && paymentSeq.CurrentValue is int currentPaySeq &&
                paymentSeq.OriginalValue is int originalPaySeq && currentPaySeq != originalPaySeq + 1)
                throw new InvalidOperationException("Invoice payment sequence must advance exactly once per payment.");

            if (refundSeq.IsModified && refundSeq.CurrentValue is int currentRefSeq &&
                refundSeq.OriginalValue is int originalRefSeq && currentRefSeq != originalRefSeq + 1)
                throw new InvalidOperationException("Invoice refund sequence must advance exactly once per refund or credit note settlement.");

            if (status.IsModified && !paymentSeq.IsModified && !refundSeq.IsModified)
                throw new InvalidOperationException("Invoice settlement status can only change with a payment or refund settlement.");

            if (status.IsModified)
            {
                var previousStatus = status.OriginalValue as string;
                var currentStatus = status.CurrentValue as string;
                var validTransition =
                    (paymentSeq.IsModified &&
                     ((previousStatus == InvoiceStatuses.Issued &&
                       currentStatus is InvoiceStatuses.PartiallyPaid or InvoiceStatuses.Paid) ||
                      (previousStatus == InvoiceStatuses.PartiallyPaid &&
                       currentStatus is InvoiceStatuses.PartiallyPaid or InvoiceStatuses.Paid) ||
                      (previousStatus is InvoiceStatuses.PartiallyRefunded or InvoiceStatuses.Refunded &&
                       currentStatus is InvoiceStatuses.PartiallyPaid or InvoiceStatuses.Paid))) ||
                    (refundSeq.IsModified &&
                     ((previousStatus is InvoiceStatuses.Issued or InvoiceStatuses.PartiallyPaid or InvoiceStatuses.Paid &&
                       currentStatus is InvoiceStatuses.PartiallyPaid or InvoiceStatuses.Paid or InvoiceStatuses.PartiallyRefunded or InvoiceStatuses.Refunded) ||
                      (previousStatus == InvoiceStatuses.PartiallyRefunded &&
                       currentStatus is InvoiceStatuses.PartiallyRefunded or InvoiceStatuses.Refunded)));
                if (!validTransition)
                    throw new InvalidOperationException("Invoice settlement status transition is invalid.");
            }
        }

        foreach (var entry in ChangeTracker.Entries<MedicationCatalogueItem>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Medication catalogue items are deactivated and retained, never physically deleted.");
            if (entry.State == EntityState.Modified &&
                entry.Properties.Any(property => property.IsModified && property.Metadata.Name != nameof(MedicationCatalogueItem.IsActive)))
                throw new InvalidOperationException("Medication catalogue definitions are immutable after creation; deactivate and create a replacement item instead.");
        }

        foreach (var entry in ChangeTracker.Entries<OpdPrescription>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Prescriptions are retained and cannot be physically deleted.");
            if (entry.State != EntityState.Modified) continue;

            var originalStatus = entry.Property(nameof(OpdPrescription.Status)).OriginalValue as string;
            var currentStatus = entry.Property(nameof(OpdPrescription.Status)).CurrentValue as string;
            var modified = entry.Properties.Where(property => property.IsModified)
                .Select(property => property.Metadata.Name).ToHashSet(StringComparer.Ordinal);

            if (originalStatus == PrescriptionStatuses.Draft && currentStatus == PrescriptionStatuses.Signed)
            {
                if (modified.Any(name => name is not (nameof(OpdPrescription.Status) or nameof(OpdPrescription.SignedAtUtc)
                    or nameof(OpdPrescription.SignedByIssuer) or nameof(OpdPrescription.SignedBySubject))) ||
                    entry.Entity.SignedAtUtc is null ||
                    string.IsNullOrWhiteSpace(entry.Entity.SignedByIssuer) ||
                    string.IsNullOrWhiteSpace(entry.Entity.SignedBySubject))
                    throw new InvalidOperationException("Signing may only add signer attribution and transition a draft prescription to Signed.");
            }
            else if (originalStatus == PrescriptionStatuses.Signed && currentStatus == PrescriptionStatuses.Cancelled)
            {
                if (modified.Any(name => name is not (nameof(OpdPrescription.Status) or nameof(OpdPrescription.CancelledAtUtc)
                    or nameof(OpdPrescription.CancelledByIssuer) or nameof(OpdPrescription.CancelledBySubject)
                    or nameof(OpdPrescription.CancellationReason))) ||
                    entry.Entity.CancelledAtUtc is null ||
                    string.IsNullOrWhiteSpace(entry.Entity.CancelledByIssuer) ||
                    string.IsNullOrWhiteSpace(entry.Entity.CancelledBySubject) ||
                    string.IsNullOrWhiteSpace(entry.Entity.CancellationReason))
                    throw new InvalidOperationException("Cancellation may only add attributed cancellation metadata to a signed prescription.");
            }
            else
            {
                throw new InvalidOperationException("Prescription state transitions are Draft to Signed to Cancelled; signed content cannot be edited.");
            }
        }

        foreach (var entry in ChangeTracker.Entries<OpdPrescriptionItem>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Prescription lines are retained and may only be voided while the prescription is Draft.");
        }

        foreach (var entry in ChangeTracker.Entries<PrescriptionPharmacyHandoff>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Prescription pharmacy hand-off events are retained and cannot be deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyStockMovement>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy stock movement ledger entries are append-only and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyDispenseReturn>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy dispense return records are immutable and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyDispenseReturnItem>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy dispense return items are immutable and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyStockLot>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy stock lots are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyDispense>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy dispenses are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyDispenseItem>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy dispense items are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyDispenseAllocation>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy dispense allocations are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyBatchRecall>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy batch recalls are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PharmacyIntervention>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Pharmacy interventions are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PatientIdentifier>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Patient identifiers are append-only and cannot be edited or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<StoreStockMovement>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Store stock movements are immutable and append-only.");
        }

        foreach (var entry in ChangeTracker.Entries<ProcurementWorkflowAudit>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Procurement workflow audit records are immutable and append-only.");
        }

        foreach (var entry in ChangeTracker.Entries<ProcurementRequisition>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Procurement requisitions are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<ProcurementQuotation>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Procurement quotations are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<PurchaseOrder>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Purchase orders are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<GoodsReceipt>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Goods receipts are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<InventoryStockLot>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Inventory stock lots are retained and cannot be physically deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<TenantOwnedEntity>())
        {
            if (entry.State is EntityState.Added)
            {
                if (CurrentTenantId is null || CurrentTenantId == Guid.Empty)
                    throw new InvalidOperationException("A validated tenant context is required to persist tenant-owned data.");
                if (entry.Entity.TenantId != Guid.Empty && entry.Entity.TenantId != CurrentTenantId)
                    throw new InvalidOperationException("The entity tenant does not match the current tenant context.");
                entry.Entity.TenantId = CurrentTenantId.Value;
                entry.Entity.CreatedAtUtc = now;
                entry.Entity.UpdatedAtUtc = now;
                entry.Entity.Version = Guid.NewGuid();
            }
            else if (entry.State is EntityState.Modified)
            {
                if (CurrentTenantId is null || entry.Entity.TenantId != CurrentTenantId)
                    throw new InvalidOperationException("Tenant context mismatch while updating tenant-owned data.");
                entry.Property(x => x.TenantId).IsModified = false;
                entry.Property(x => x.CreatedAtUtc).IsModified = false;
                entry.Entity.UpdatedAtUtc = now;
                entry.Entity.Version = Guid.NewGuid();
            }
            else if (entry.State is EntityState.Deleted)
            {
                if (CurrentTenantId is null || entry.Entity.TenantId != CurrentTenantId)
                    throw new InvalidOperationException("Tenant context mismatch while deleting tenant-owned data.");
            }
        }
    }
}
