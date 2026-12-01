using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class MedicationCatalogueItemConfiguration : IEntityTypeConfiguration<MedicationCatalogueItem>
{
    public void Configure(EntityTypeBuilder<MedicationCatalogueItem> builder)
    {
        builder.ToTable("medication_catalogue_items", table =>
        {
            table.HasCheckConstraint("CK_medication_catalogue_items_code", "length(trim(\"Code\")) BETWEEN 1 AND 64");
            table.HasCheckConstraint("CK_medication_catalogue_items_display_name", "length(trim(\"DisplayName\")) BETWEEN 1 AND 200");
            table.HasCheckConstraint("CK_medication_catalogue_items_generic_name", "length(trim(\"GenericName\")) BETWEEN 1 AND 200");
            table.HasCheckConstraint("CK_medication_catalogue_items_form", "length(trim(\"DosageForm\")) BETWEEN 1 AND 80");
            table.HasCheckConstraint("CK_medication_catalogue_items_strength", "length(trim(\"Strength\")) BETWEEN 1 AND 80");
            table.HasCheckConstraint("CK_medication_catalogue_items_route", "length(trim(\"DefaultRoute\")) BETWEEN 1 AND 80");
        });

        builder.Property(x => x.Code).HasMaxLength(64).IsRequired();
        builder.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.GenericName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.BrandName).HasMaxLength(200);
        builder.Property(x => x.DosageForm).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Strength).HasMaxLength(80).IsRequired();
        builder.Property(x => x.DefaultRoute).HasMaxLength(80).IsRequired();

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Code }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.IsActive, x.DisplayName });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class OpdPrescriptionConfiguration : IEntityTypeConfiguration<OpdPrescription>
{
    public void Configure(EntityTypeBuilder<OpdPrescription> builder)
    {
        builder.ToTable("opd_prescriptions", table =>
        {
            table.HasCheckConstraint("CK_opd_prescriptions_status",
                "\"Status\" IN ('Draft', 'Signed', 'Cancelled')");
            table.HasCheckConstraint("CK_opd_prescriptions_signed_attribution",
                "\"Status\" = 'Draft' OR (\"SignedAtUtc\" IS NOT NULL AND \"SignedByIssuer\" IS NOT NULL AND \"SignedBySubject\" IS NOT NULL)");
            table.HasCheckConstraint("CK_opd_prescriptions_cancelled_attribution",
                "\"Status\" <> 'Cancelled' OR (\"CancelledAtUtc\" IS NOT NULL AND \"CancelledByIssuer\" IS NOT NULL AND \"CancelledBySubject\" IS NOT NULL AND length(trim(\"CancellationReason\")) BETWEEN 1 AND 250)");
        });

        builder.Property(x => x.PrescriptionNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PrescriberIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.PrescriberSubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.SignedByIssuer).HasMaxLength(255);
        builder.Property(x => x.SignedBySubject).HasMaxLength(255);
        builder.Property(x => x.CancelledByIssuer).HasMaxLength(255);
        builder.Property(x => x.CancelledBySubject).HasMaxLength(255);
        builder.Property(x => x.CancellationReason).HasMaxLength(250);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        // Keep the prescription's patient and encounter tuple immutable at the relational boundary.
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id, x.EncounterId, x.PatientId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PrescriptionNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.EncounterId, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.CreatedAtUtc });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdEncounter>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.EncounterId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StaffProfile>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PrescriberStaffProfileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescription>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.ReissueOfPrescriptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class OpdPrescriptionItemConfiguration : IEntityTypeConfiguration<OpdPrescriptionItem>
{
    public void Configure(EntityTypeBuilder<OpdPrescriptionItem> builder)
    {
        builder.ToTable("opd_prescription_items", table =>
        {
            table.HasCheckConstraint("CK_opd_prescription_items_dose", "length(trim(\"Dose\")) BETWEEN 1 AND 120");
            table.HasCheckConstraint("CK_opd_prescription_items_route", "length(trim(\"Route\")) BETWEEN 1 AND 80");
            table.HasCheckConstraint("CK_opd_prescription_items_frequency", "length(trim(\"Frequency\")) BETWEEN 1 AND 120");
            table.HasCheckConstraint("CK_opd_prescription_items_duration", "\"DurationDays\" BETWEEN 1 AND 365");
            table.HasCheckConstraint("CK_opd_prescription_items_quantity", "\"Quantity\" > 0 AND \"Quantity\" <= 100000");
            table.HasCheckConstraint("CK_opd_prescription_items_sort_order", "\"SortOrder\" >= 0");
        });

        builder.Property(x => x.MedicationCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.MedicationDisplayName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.GenericName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.BrandName).HasMaxLength(200);
        builder.Property(x => x.DosageForm).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Strength).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Dose).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Route).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Frequency).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(12, 3);
        builder.Property(x => x.IsVoided).HasDefaultValue(false);
        builder.Property(x => x.Instructions).HasMaxLength(1000);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.PrescriptionId, x.SortOrder }).IsUnique();

        builder.HasOne<OpdPrescription>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PrescriptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationCatalogueItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PrescriptionPharmacyHandoffConfiguration : IEntityTypeConfiguration<PrescriptionPharmacyHandoff>
{
    public void Configure(EntityTypeBuilder<PrescriptionPharmacyHandoff> builder)
    {
        builder.ToTable("prescription_pharmacy_handoffs", table =>
        {
            table.HasCheckConstraint("CK_prescription_pharmacy_handoffs_event",
                "\"EventType\" IN ('PrescriptionSigned', 'PrescriptionCancelled')");
            table.HasCheckConstraint("CK_prescription_pharmacy_handoffs_status",
                "\"Status\" IN ('Pending', 'Acknowledged', 'Rejected')");
        });

        builder.Property(x => x.EventType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.AcknowledgedByIssuer).HasMaxLength(255);
        builder.Property(x => x.AcknowledgedBySubject).HasMaxLength(255);
        builder.Property(x => x.RejectionReason).HasMaxLength(250);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.IdempotencyKey }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.CreatedAtUtc });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescription>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PrescriptionId, x.EncounterId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id, x.EncounterId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HospitalPatientRegistration>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.PatientId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdEncounter>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.EncounterId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
