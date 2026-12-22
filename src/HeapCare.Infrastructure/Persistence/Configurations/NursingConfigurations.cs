using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class NursingAssessmentConfiguration : IEntityTypeConfiguration<NursingAssessment>
{
    public void Configure(EntityTypeBuilder<NursingAssessment> b)
    {
        b.ToTable("nursing_assessments", table =>
        {
            table.HasCheckConstraint(
                "CK_nursing_assessments_type",
                "\"AssessmentType\" IN ('Initial', 'Shift', 'Focused', 'FallRiskReassessment')");
            table.HasCheckConstraint(
                "CK_nursing_assessments_shift",
                "\"ShiftName\" IN ('Morning', 'Afternoon', 'Night')");
            table.HasCheckConstraint(
                "CK_nursing_assessments_fall_risk",
                "\"FallRiskScore\" BETWEEN 0 AND 100 AND \"FallRiskLevel\" IN ('Low', 'Moderate', 'High')");
            table.HasCheckConstraint(
                "CK_nursing_assessments_pain_acuity",
                "\"PainScore\" BETWEEN 0 AND 10 AND \"AcuityLevel\" IN ('Routine', 'Moderate', 'High', 'Critical')");
            table.HasCheckConstraint(
                "CK_nursing_assessments_notes",
                "length(trim(\"SummaryNotes\")) BETWEEN 1 AND 2000");
        });

        b.Property(x => x.AssessmentType).HasMaxLength(32).IsRequired();
        b.Property(x => x.ShiftName).HasMaxLength(24).IsRequired();
        b.Property(x => x.FallRiskLevel).HasMaxLength(20).IsRequired();
        b.Property(x => x.AcuityLevel).HasMaxLength(24).IsRequired();
        b.Property(x => x.ConsciousnessLevel).HasMaxLength(24);
        b.Property(x => x.SummaryNotes).HasMaxLength(2000).IsRequired();
        b.Property(x => x.IsolationType).HasMaxLength(100);
        b.Property(x => x.AssessedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.AssessedBySubject).HasMaxLength(255).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.AssessedAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NursingCarePlanConfiguration : IEntityTypeConfiguration<NursingCarePlan>
{
    public void Configure(EntityTypeBuilder<NursingCarePlan> b)
    {
        b.ToTable("nursing_care_plans", table =>
        {
            table.HasCheckConstraint(
                "CK_nursing_care_plans_status",
                "\"Status\" IN ('Active', 'Completed', 'Discontinued')");
            table.HasCheckConstraint(
                "CK_nursing_care_plans_content",
                "length(trim(\"Title\")) BETWEEN 1 AND 200 AND length(trim(\"CareGoal\")) BETWEEN 1 AND 1000");
        });

        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.CareGoal).HasMaxLength(1000).IsRequired();
        b.Property(x => x.InterventionsSummary).HasMaxLength(2000).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.CreatedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.CreatedBySubject).HasMaxLength(255).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.StartedAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NursingTaskConfiguration : IEntityTypeConfiguration<NursingTask>
{
    public void Configure(EntityTypeBuilder<NursingTask> b)
    {
        b.ToTable("nursing_tasks", table =>
        {
            table.HasCheckConstraint(
                "CK_nursing_tasks_category",
                "\"Category\" IN ('Vitals', 'MedicationCheck', 'Mobility', 'Hygiene', 'WoundCare', 'Observation', 'Other')");
            table.HasCheckConstraint(
                "CK_nursing_tasks_priority",
                "\"Priority\" IN ('Routine', 'Urgent', 'Stat')");
            table.HasCheckConstraint(
                "CK_nursing_tasks_status",
                "\"Status\" IN ('Open', 'InProgress', 'Completed', 'Escalated')");
            table.HasCheckConstraint(
                "CK_nursing_tasks_due_window",
                "\"DueWindowEndUtc\" >= \"DueWindowStartUtc\"");
            table.HasCheckConstraint(
                "CK_nursing_tasks_escalation_reason",
                "\"Status\" <> 'Escalated' OR (\"EscalationReason\" IS NOT NULL AND length(trim(\"EscalationReason\")) BETWEEN 1 AND 500 AND \"EscalatedAtUtc\" IS NOT NULL)");
        });

        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Category).HasMaxLength(32).IsRequired();
        b.Property(x => x.Priority).HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.AssignedNurseSubject).HasMaxLength(255);
        b.Property(x => x.CompletionNote).HasMaxLength(1000);
        b.Property(x => x.CompletedByIssuer).HasMaxLength(255);
        b.Property(x => x.CompletedBySubject).HasMaxLength(255);
        b.Property(x => x.EscalationReason).HasMaxLength(500);
        b.Property(x => x.EscalatedByIssuer).HasMaxLength(255);
        b.Property(x => x.EscalatedBySubject).HasMaxLength(255);
        b.Property(x => x.CreatedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.CreatedBySubject).HasMaxLength(255).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.Status, x.DueWindowStartUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<NursingCarePlan>().WithMany(x => x.Tasks)
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.CarePlanId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NursingObservationFlowsheetConfiguration : IEntityTypeConfiguration<NursingObservationFlowsheet>
{
    public void Configure(EntityTypeBuilder<NursingObservationFlowsheet> b)
    {
        b.ToTable("nursing_observation_flowsheets", table =>
        {
            table.HasCheckConstraint(
                "CK_nursing_flowsheets_vitals_ranges",
                """
                ("TemperatureCelsius" IS NULL OR ("TemperatureCelsius" >= 25.0 AND "TemperatureCelsius" <= 46.0))
                AND ("SystolicBpMmHg" IS NULL OR ("SystolicBpMmHg" BETWEEN 30 AND 300))
                AND ("DiastolicBpMmHg" IS NULL OR ("DiastolicBpMmHg" BETWEEN 15 AND 200))
                AND ("HeartRateBpm" IS NULL OR ("HeartRateBpm" BETWEEN 20 AND 260))
                AND ("RespiratoryRatePerMin" IS NULL OR ("RespiratoryRatePerMin" BETWEEN 4 AND 80))
                AND ("SpO2Percent" IS NULL OR ("SpO2Percent" BETWEEN 30 AND 100))
                AND ("PainScore" IS NULL OR ("PainScore" BETWEEN 0 AND 10))
                AND ("FluidIntakeMl" IS NULL OR ("FluidIntakeMl" BETWEEN 0 AND 20000))
                AND ("FluidOutputMl" IS NULL OR ("FluidOutputMl" BETWEEN 0 AND 20000))
                """);
            table.HasCheckConstraint(
                "CK_nursing_flowsheets_escalation",
                "\"EscalatedToClinician\" = FALSE OR (\"EscalationReason\" IS NOT NULL AND length(trim(\"EscalationReason\")) BETWEEN 1 AND 500)");
        });

        b.Property(x => x.TemperatureCelsius).HasPrecision(4, 1);
        b.Property(x => x.ShiftNotes).HasMaxLength(2000);
        b.Property(x => x.EscalationReason).HasMaxLength(500);
        b.Property(x => x.RecordedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.RecordedBySubject).HasMaxLength(255).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.ObservedAtUtc });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.ObservedAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NursingShiftHandoverConfiguration : IEntityTypeConfiguration<NursingShiftHandover>
{
    public void Configure(EntityTypeBuilder<NursingShiftHandover> b)
    {
        b.ToTable("nursing_shift_handovers", table =>
        {
            table.HasCheckConstraint(
                "CK_nursing_shift_handovers_shifts",
                "\"FromShift\" IN ('Morning', 'Afternoon', 'Night') AND \"ToShift\" IN ('Morning', 'Afternoon', 'Night')");
            table.HasCheckConstraint(
                "CK_nursing_shift_handovers_status",
                "\"Status\" IN ('PendingAck', 'Acknowledged')");
            table.HasCheckConstraint(
                "CK_nursing_shift_handovers_ack",
                "(\"Status\" = 'PendingAck' AND \"AcknowledgedAtUtc\" IS NULL) OR (\"Status\" = 'Acknowledged' AND \"AcknowledgedAtUtc\" IS NOT NULL AND \"AcknowledgedByIssuer\" IS NOT NULL AND \"AcknowledgedBySubject\" IS NOT NULL)");
        });

        b.Property(x => x.FromShift).HasMaxLength(24).IsRequired();
        b.Property(x => x.ToShift).HasMaxLength(24).IsRequired();
        b.Property(x => x.Situation).HasMaxLength(1500).IsRequired();
        b.Property(x => x.Background).HasMaxLength(1500).IsRequired();
        b.Property(x => x.Assessment).HasMaxLength(1500).IsRequired();
        b.Property(x => x.Recommendation).HasMaxLength(1500).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.OutgoingByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.OutgoingBySubject).HasMaxLength(255).IsRequired();
        b.Property(x => x.AcknowledgedByIssuer).HasMaxLength(255);
        b.Property(x => x.AcknowledgedBySubject).HasMaxLength(255);
        b.Property(x => x.AcknowledgementNote).HasMaxLength(500);

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.HandedOverAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class MedicationAdministrationRecordConfiguration : IEntityTypeConfiguration<MedicationAdministrationRecord>
{
    public void Configure(EntityTypeBuilder<MedicationAdministrationRecord> b)
    {
        b.ToTable("nursing_mar_entries", table =>
        {
            table.HasCheckConstraint(
                "CK_nursing_mar_entries_status",
                "\"AdministrationStatus\" IN ('Given', 'Held', 'Refused', 'Missed', 'Delayed')");
            table.HasCheckConstraint(
                "CK_nursing_mar_entries_identity_confirmed",
                "\"IdentityConfirmed\" = TRUE");
            table.HasCheckConstraint(
                "CK_nursing_mar_entries_exception_reason",
                "\"AdministrationStatus\" = 'Given' OR (\"ExceptionReason\" IS NOT NULL AND length(trim(\"ExceptionReason\")) BETWEEN 1 AND 500)");
            table.HasCheckConstraint(
                "CK_nursing_mar_entries_high_alert_witness",
                "\"IsHighAlert\" = FALSE OR \"AdministrationStatus\" <> 'Given' OR (\"WitnessNote\" IS NOT NULL AND length(trim(\"WitnessNote\")) BETWEEN 1 AND 300)");
        });

        b.Property(x => x.OrderReference).HasMaxLength(80).IsRequired();
        b.Property(x => x.MedicationName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Dose).HasMaxLength(80).IsRequired();
        b.Property(x => x.Route).HasMaxLength(60).IsRequired();
        b.Property(x => x.ScheduleSlotKey).HasMaxLength(80).IsRequired();
        b.Property(x => x.AdministrationStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.ExceptionReason).HasMaxLength(500);
        b.Property(x => x.WitnessNote).HasMaxLength(300);
        b.Property(x => x.ClinicalObservationNote).HasMaxLength(500);
        b.Property(x => x.AdministeredByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.AdministeredBySubject).HasMaxLength(255).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.OrderReference, x.ScheduleSlotKey })
            .IsUnique();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.ScheduledForUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.AdmissionId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
