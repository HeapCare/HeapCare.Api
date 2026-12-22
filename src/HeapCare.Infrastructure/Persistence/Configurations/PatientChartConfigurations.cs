using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class PatientAllergyConfiguration : IEntityTypeConfiguration<PatientAllergy>
{
    public void Configure(EntityTypeBuilder<PatientAllergy> b)
    {
        b.ToTable("patient_allergies", table =>
        {
            table.HasCheckConstraint(
                "CK_patient_allergies_category",
                "\"Category\" IN ('Medication', 'Food', 'Environment', 'Biologic', 'Other')");
            table.HasCheckConstraint(
                "CK_patient_allergies_severity",
                "\"Severity\" IN ('Mild', 'Moderate', 'Severe', 'LifeThreatening')");
            table.HasCheckConstraint(
                "CK_patient_allergies_criticality",
                "\"Criticality\" IN ('Low', 'High', 'UnableToAssess')");
            table.HasCheckConstraint(
                "CK_patient_allergies_verification_status",
                "\"VerificationStatus\" IN ('Unconfirmed', 'Confirmed', 'Refuted', 'EnteredInError')");
            table.HasCheckConstraint(
                "CK_patient_allergies_clinical_status",
                "\"ClinicalStatus\" IN ('Active', 'Inactive', 'Resolved')");
            table.HasCheckConstraint(
                "CK_patient_allergies_allergen",
                "length(trim(\"Allergen\")) BETWEEN 1 AND 200 AND length(trim(\"Reaction\")) BETWEEN 1 AND 500");
        });

        b.Property(x => x.Allergen).HasMaxLength(200).IsRequired();
        b.Property(x => x.Category).HasMaxLength(32).IsRequired();
        b.Property(x => x.Reaction).HasMaxLength(500).IsRequired();
        b.Property(x => x.Severity).HasMaxLength(24).IsRequired();
        b.Property(x => x.Criticality).HasMaxLength(24).IsRequired();
        b.Property(x => x.VerificationStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.ClinicalStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.RecordedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.RecordedBySubject).HasMaxLength(255).IsRequired();
        b.Property(x => x.VerifiedByIssuer).HasMaxLength(255);
        b.Property(x => x.VerifiedBySubject).HasMaxLength(255);
        b.Property(x => x.StatusTransitionReason).HasMaxLength(500);

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.ClinicalStatus, x.RecordedAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PatientProblemConfiguration : IEntityTypeConfiguration<PatientProblem>
{
    public void Configure(EntityTypeBuilder<PatientProblem> b)
    {
        b.ToTable("patient_problems", table =>
        {
            table.HasCheckConstraint(
                "CK_patient_problems_clinical_status",
                "\"ClinicalStatus\" IN ('Active', 'Resolved', 'Inactive')");
            table.HasCheckConstraint(
                "CK_patient_problems_verification_status",
                "\"VerificationStatus\" IN ('Provisional', 'Confirmed', 'Refuted', 'EnteredInError')");
            table.HasCheckConstraint(
                "CK_patient_problems_terminology_governance",
                "\"TerminologyGovernanceStatus\" IN ('PendingTerminologyApproval', 'HospitalNarrativeNote', 'EnteredInError')");
            table.HasCheckConstraint(
                "CK_patient_problems_description",
                "length(trim(\"ProblemDescription\")) BETWEEN 1 AND 500");
        });

        b.Property(x => x.ProblemDescription).HasMaxLength(500).IsRequired();
        b.Property(x => x.ClinicalStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.VerificationStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.TerminologyGovernanceStatus).HasMaxLength(40).IsRequired();
        b.Property(x => x.TerminologyGovernanceNote).HasMaxLength(500);
        b.Property(x => x.RecordedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.RecordedBySubject).HasMaxLength(255).IsRequired();
        b.Property(x => x.VerifiedByIssuer).HasMaxLength(255);
        b.Property(x => x.VerifiedBySubject).HasMaxLength(255);
        b.Property(x => x.StatusTransitionReason).HasMaxLength(500);

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.ClinicalStatus, x.RecordedAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<OpdEncounter>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.SourceOpdEncounterId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InpatientAdmission>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.SourceAdmissionId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PatientMedicationHistoryConfiguration : IEntityTypeConfiguration<PatientMedicationHistory>
{
    public void Configure(EntityTypeBuilder<PatientMedicationHistory> b)
    {
        b.ToTable("patient_medication_history", table =>
        {
            table.HasCheckConstraint(
                "CK_patient_medication_history_source_kind",
                "\"SourceKind\" IN ('HomeMedication', 'ExternalPrescription', 'HospitalReconciled', 'PatientReported')");
            table.HasCheckConstraint(
                "CK_patient_medication_history_status",
                "\"ReconciliationStatus\" IN ('Active', 'Stopped', 'Verified')");
            table.HasCheckConstraint(
                "CK_patient_medication_history_name",
                "length(trim(\"MedicationName\")) BETWEEN 1 AND 200");
        });

        b.Property(x => x.SourceKind).HasMaxLength(32).IsRequired();
        b.Property(x => x.MedicationName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Dosage).HasMaxLength(100);
        b.Property(x => x.Route).HasMaxLength(60);
        b.Property(x => x.Frequency).HasMaxLength(100);
        b.Property(x => x.Instructions).HasMaxLength(500);
        b.Property(x => x.ReconciliationStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.ReconciliationNote).HasMaxLength(500);
        b.Property(x => x.RecordedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.RecordedBySubject).HasMaxLength(255).IsRequired();
        b.Property(x => x.ReconciledByIssuer).HasMaxLength(255);
        b.Property(x => x.ReconciledBySubject).HasMaxLength(255);

        b.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.ReconciliationStatus, x.RecordedAtUtc });

        b.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StructuredDiagnosisConfiguration : IEntityTypeConfiguration<StructuredDiagnosis>
{
    public void Configure(EntityTypeBuilder<StructuredDiagnosis> b)
    {
        b.ToTable("structured_diagnoses");
        b.HasKey(x => x.Id);
        b.Property(x => x.TerminologySystem).HasMaxLength(24).IsRequired();
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        b.Property(x => x.DisplayTerm).HasMaxLength(300).IsRequired();
        b.Property(x => x.DiagnosisRole).HasMaxLength(24).IsRequired();
        b.Property(x => x.ClinicalStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.CorrectionReason).HasMaxLength(500);
        b.Property(x => x.SignedByIssuer).HasMaxLength(255).IsRequired();
        b.Property(x => x.SignedBySubject).HasMaxLength(255).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.SignedAtUtc });
    }
}
