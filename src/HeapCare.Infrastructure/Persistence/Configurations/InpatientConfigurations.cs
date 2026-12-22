using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class InpatientAdmissionConfiguration : IEntityTypeConfiguration<InpatientAdmission>
{
    public void Configure(EntityTypeBuilder<InpatientAdmission> b)
    {
        b.ToTable("inpatient_admissions", table =>
        {
            table.HasCheckConstraint(
                "CK_inpatient_admissions_status",
                "\"Status\" IN ('Active', 'Cancelled', 'Discharged')");
            table.HasCheckConstraint(
                "CK_inpatient_admissions_lifecycle",
                """
                ("Status" = 'Active' AND "CancelledAtUtc" IS NULL AND "DischargedAtUtc" IS NULL)
                OR ("Status" = 'Cancelled' AND "CancelledAtUtc" IS NOT NULL AND "DischargedAtUtc" IS NULL)
                OR ("Status" = 'Discharged' AND "DischargedAtUtc" IS NOT NULL AND "CancelledAtUtc" IS NULL)
                """);
            table.HasCheckConstraint(
                "CK_inpatient_admissions_discharge_disposition",
                "\"DischargeDisposition\" IS NULL OR \"DischargeDisposition\" IN ('Home', 'TransferOut', 'AgainstMedicalAdvice', 'Deceased', 'StepDownFacility')");
            table.HasCheckConstraint(
                "CK_inpatient_admissions_billing_settlement_status",
                "\"BillingSettlementStatus\" IS NULL OR \"BillingSettlementStatus\" IN ('PendingSettlement', 'PartiallySettled', 'Settled', 'Waived')");
        });

        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.CancelledByIssuer).HasMaxLength(255);
        b.Property(x => x.CancelledBySubject).HasMaxLength(255);
        b.Property(x => x.CancellationReason).HasMaxLength(500);
        b.Property(x => x.DischargedByIssuer).HasMaxLength(255);
        b.Property(x => x.DischargedBySubject).HasMaxLength(255);
        b.Property(x => x.DischargeDisposition).HasMaxLength(40);
        b.Property(x => x.DischargeSummary).HasMaxLength(2000);
        b.Property(x => x.BillingSettlementStatus).HasMaxLength(40);
        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Active'");
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.AdmittedAtUtc });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.SourceAdmissionRequestId })
            .IsUnique()
            .HasFilter("\"SourceAdmissionRequestId\" IS NOT NULL");

        b.HasOne<InpatientAdmissionRequest>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.SourceAdmissionRequestId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Patient>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InpatientBedPlacementConfiguration : IEntityTypeConfiguration<InpatientBedPlacement>
{
    public void Configure(EntityTypeBuilder<InpatientBedPlacement> b)
    {
        b.ToTable("inpatient_bed_placements", table =>
            table.HasCheckConstraint(
                "CK_inpatient_bed_placements_time_range",
                "\"EndedAtUtc\" IS NULL OR \"EndedAtUtc\" > \"StartedAtUtc\""));

        b.Property(x => x.EndReason).HasMaxLength(250);

        b.HasIndex(x => new { x.TenantId, x.AdmissionId })
            .IsUnique()
            .HasFilter("\"EndedAtUtc\" IS NULL");
        b.HasIndex(x => new { x.TenantId, x.BedId })
            .IsUnique()
            .HasFilter("\"EndedAtUtc\" IS NULL");
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.StartedAtUtc });

        b.HasOne<InpatientAdmission>().WithMany(x => x.BedPlacements)
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Ward>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.DepartmentId, x.WardId })
            .HasPrincipalKey(x => new { x.TenantId, x.DepartmentId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Room>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.WardId, x.RoomId })
            .HasPrincipalKey(x => new { x.TenantId, x.WardId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Bed>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.RoomId, x.BedId })
            .HasPrincipalKey(x => new { x.TenantId, x.RoomId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}


public sealed class InpatientAdmissionRequestConfiguration
    : IEntityTypeConfiguration<InpatientAdmissionRequest>
{
    public void Configure(EntityTypeBuilder<InpatientAdmissionRequest> b)
    {
        b.ToTable("inpatient_admission_requests", table =>
        {
            table.HasCheckConstraint(
                "CK_inpatient_admission_requests_status",
                "\"Status\" IN ('Pending', 'Approved', 'Rejected', 'Cancelled')");
            table.HasCheckConstraint(
                "CK_inpatient_admission_requests_reason",
                "length(trim(\"Reason\")) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "CK_inpatient_admission_requests_requester_identity",
                "length(trim(\"RequestedByIssuer\")) BETWEEN 1 AND 255 AND length(trim(\"RequestedBySubject\")) BETWEEN 1 AND 255");
            table.HasCheckConstraint(
                "CK_inpatient_admission_requests_decision_attribution",
                """
                ("Status" = 'Pending'
                    AND "ApprovedAtUtc" IS NULL AND "ApprovedByIssuer" IS NULL AND "ApprovedBySubject" IS NULL AND "ApprovalReason" IS NULL
                    AND "RejectedAtUtc" IS NULL AND "RejectedByIssuer" IS NULL AND "RejectedBySubject" IS NULL AND "RejectionReason" IS NULL
                    AND "CancelledAtUtc" IS NULL AND "CancelledByIssuer" IS NULL AND "CancelledBySubject" IS NULL AND "CancellationReason" IS NULL)
                OR ("Status" = 'Approved'
                    AND "ApprovedAtUtc" IS NOT NULL AND "ApprovedByIssuer" IS NOT NULL AND "ApprovedBySubject" IS NOT NULL AND length(trim("ApprovalReason")) BETWEEN 1 AND 500
                    AND "RejectedAtUtc" IS NULL AND "RejectedByIssuer" IS NULL AND "RejectedBySubject" IS NULL AND "RejectionReason" IS NULL
                    AND "CancelledAtUtc" IS NULL AND "CancelledByIssuer" IS NULL AND "CancelledBySubject" IS NULL AND "CancellationReason" IS NULL)
                OR ("Status" = 'Rejected'
                    AND "RejectedAtUtc" IS NOT NULL AND "RejectedByIssuer" IS NOT NULL AND "RejectedBySubject" IS NOT NULL AND length(trim("RejectionReason")) BETWEEN 1 AND 500
                    AND "ApprovedAtUtc" IS NULL AND "ApprovedByIssuer" IS NULL AND "ApprovedBySubject" IS NULL AND "ApprovalReason" IS NULL
                    AND "CancelledAtUtc" IS NULL AND "CancelledByIssuer" IS NULL AND "CancelledBySubject" IS NULL AND "CancellationReason" IS NULL)
                OR ("Status" = 'Cancelled'
                    AND "CancelledAtUtc" IS NOT NULL AND "CancelledByIssuer" IS NOT NULL AND "CancelledBySubject" IS NOT NULL AND length(trim("CancellationReason")) BETWEEN 1 AND 500
                    AND "ApprovedAtUtc" IS NULL AND "ApprovedByIssuer" IS NULL AND "ApprovedBySubject" IS NULL AND "ApprovalReason" IS NULL
                    AND "RejectedAtUtc" IS NULL AND "RejectedByIssuer" IS NULL AND "RejectedBySubject" IS NULL AND "RejectionReason" IS NULL)
                """);
        });

        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.RequestedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.RequestedBySubject).HasMaxLength(255).IsRequired();
        b.Property(x => x.ApprovedByIssuer).HasMaxLength(255);
        b.Property(x => x.ApprovedBySubject).HasMaxLength(255);
        b.Property(x => x.ApprovalReason).HasMaxLength(500);
        b.Property(x => x.RejectedByIssuer).HasMaxLength(255);
        b.Property(x => x.RejectedBySubject).HasMaxLength(255);
        b.Property(x => x.RejectionReason).HasMaxLength(500);
        b.Property(x => x.CancelledByIssuer).HasMaxLength(255);
        b.Property(x => x.CancelledBySubject).HasMaxLength(255);
        b.Property(x => x.CancellationReason).HasMaxLength(500);

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.RequestedAtUtc });
        b.HasIndex(x => new
        {
            x.TenantId,
            x.HospitalId,
            x.RequestedByIssuer,
            x.RequestedBySubject,
            x.Status,
            x.RequestedAtUtc,
            x.Id
        });
        // Supports department-scoped coordinator lists ordered by request time.
        b.HasIndex(x => new
        {
            x.TenantId,
            x.HospitalId,
            x.SourceDepartmentId,
            x.Status,
            x.RequestedAtUtc,
            x.Id
        });
        // The partial uniqueness rule is intentionally limited to Pending so
        // terminal requests remain queryable as immutable lifecycle history.
        // Terminal requests retain their history; only one unresolved recommendation
        // may exist for a source OPD encounter at a time. This is a partial unique
        // index so a rejected/cancelled request never blocks a later recommendation.
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.EncounterId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Pending'");

        // Supports encounter-specific history reads ordered newest first across all lifecycle states.
        b.HasIndex(x => new
        {
            x.TenantId,
            x.HospitalId,
            x.EncounterId,
            x.RequestedAtUtc,
            x.Id
        })
            .IsDescending(false, false, false, true, false)
            .HasDatabaseName("IX_ipd_admission_requests_encounter_history");

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        // Audit evidence is anchored to the exact source encounter and patient.
        // This prevents cross-patient/cross-hospital references in retained history.
        b.HasOne<OpdEncounter>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.EncounterId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.SourceDepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.RequestedDepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InpatientAdmissionRequestAuditConfiguration
    : IEntityTypeConfiguration<InpatientAdmissionRequestAudit>
{
    public void Configure(EntityTypeBuilder<InpatientAdmissionRequestAudit> b)
    {
        b.ToTable("inpatient_admission_request_audits", table =>
        {
            table.HasCheckConstraint(
                "CK_inpatient_admission_request_audits_event",
                "\"EventType\" IN ('RequestSubmitted', 'RequestApproved', 'RequestRejected', 'RequestCancelled', 'AdmissionCreated')");
            table.HasCheckConstraint(
                "CK_inpatient_admission_request_audits_reason",
                "length(trim(\"Reason\")) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "CK_inpatient_admission_request_audits_actor",
                "length(trim(\"ActorIssuer\")) BETWEEN 1 AND 255 AND length(trim(\"ActorSubject\")) BETWEEN 1 AND 255");
            table.HasCheckConstraint(
                "CK_inpatient_admission_request_audits_correlation",
                "length(trim(\"CorrelationId\")) BETWEEN 1 AND 64");
        });

        b.Property(x => x.EventType).HasMaxLength(32).IsRequired();
        b.Property(x => x.ActorIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.ActorSubject).HasMaxLength(255).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.CorrelationId).HasMaxLength(64).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.AdmissionRequestId, x.OccurredAtUtc, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.OccurredAtUtc });

        b.HasOne<InpatientAdmissionRequest>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionRequestId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OpdEncounter>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.EncounterId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InpatientBedReservationConfiguration : IEntityTypeConfiguration<InpatientBedReservation>
{
    public void Configure(EntityTypeBuilder<InpatientBedReservation> b)
    {
        b.ToTable("inpatient_bed_reservations", table =>
        {
            table.HasCheckConstraint(
                "CK_inpatient_bed_reservations_status",
                "\"Status\" IN ('Active', 'Fulfilled', 'Released', 'Expired')");
            table.HasCheckConstraint(
                "CK_inpatient_bed_reservations_time_range",
                "\"ExpiresAtUtc\" > \"ReservedAtUtc\"");
            table.HasCheckConstraint(
                "CK_inpatient_bed_reservations_target",
                "\"PatientId\" IS NOT NULL OR \"AdmissionId\" IS NOT NULL");
            table.HasCheckConstraint(
                "CK_inpatient_bed_reservations_reason",
                "length(trim(\"Reason\")) BETWEEN 1 AND 500");
        });

        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.ReleaseReason).HasMaxLength(500);
        b.Property(x => x.ReservedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.ReservedBySubject).HasMaxLength(255).IsRequired();
        b.Property(x => x.ReleasedByIssuer).HasMaxLength(255);
        b.Property(x => x.ReleasedBySubject).HasMaxLength(255);

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.BedId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Active'");
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.ExpiresAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Ward>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.DepartmentId, x.WardId })
            .HasPrincipalKey(x => new { x.TenantId, x.DepartmentId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Room>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.WardId, x.RoomId })
            .HasPrincipalKey(x => new { x.TenantId, x.WardId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Bed>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.RoomId, x.BedId })
            .HasPrincipalKey(x => new { x.TenantId, x.RoomId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InpatientBedLifecycleAuditConfiguration : IEntityTypeConfiguration<InpatientBedLifecycleAudit>
{
    public void Configure(EntityTypeBuilder<InpatientBedLifecycleAudit> b)
    {
        b.ToTable("inpatient_bed_lifecycle_audits", table =>
        {
            table.HasCheckConstraint(
                "CK_inpatient_bed_lifecycle_audits_reason",
                "length(trim(\"Reason\")) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "CK_inpatient_bed_lifecycle_audits_actor",
                "length(trim(\"ActorIssuer\")) BETWEEN 1 AND 255 AND length(trim(\"ActorSubject\")) BETWEEN 1 AND 255");
        });

        b.Property(x => x.EventType).HasMaxLength(40).IsRequired();
        b.Property(x => x.PreviousStatus).HasMaxLength(30).IsRequired();
        b.Property(x => x.NewStatus).HasMaxLength(30).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.ActorIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.ActorSubject).HasMaxLength(255).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.BedId, x.OccurredAtUtc });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.OccurredAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Ward>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.DepartmentId, x.WardId })
            .HasPrincipalKey(x => new { x.TenantId, x.DepartmentId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Room>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.WardId, x.RoomId })
            .HasPrincipalKey(x => new { x.TenantId, x.WardId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Bed>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.RoomId, x.BedId })
            .HasPrincipalKey(x => new { x.TenantId, x.RoomId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientBedReservation>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.ReservationId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
