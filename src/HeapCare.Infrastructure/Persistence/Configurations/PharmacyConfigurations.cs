using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class PharmacyStockLotConfiguration : IEntityTypeConfiguration<PharmacyStockLot>
{
    public void Configure(EntityTypeBuilder<PharmacyStockLot> builder)
    {
        builder.ToTable("pharmacy_stock_lots", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_stock_lots_batch", "length(trim(\"BatchNumber\")) BETWEEN 1 AND 64");
            table.HasCheckConstraint("CK_pharmacy_stock_lots_qty_non_negative", "\"QuantityOnHand\" >= 0");
            table.HasCheckConstraint("CK_pharmacy_stock_lots_reserved_bounds", "\"ReservedQuantity\" >= 0 AND \"ReservedQuantity\" <= \"QuantityOnHand\"");
            table.HasCheckConstraint("CK_pharmacy_stock_lots_unit_cost", "\"UnitCost\" >= 0");
            table.HasCheckConstraint("CK_pharmacy_stock_lots_status", "\"Status\" IN ('Active', 'Quarantined', 'Recalled', 'Depleted')");
            table.HasCheckConstraint("CK_pharmacy_stock_lots_recall_consistency", "(\"IsRecalled\" = FALSE) OR (\"Status\" = 'Recalled')");
        });

        builder.Property(x => x.MedicationCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.MedicationDisplayName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.GenericName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.DosageForm).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Strength).HasMaxLength(80).IsRequired();
        builder.Property(x => x.BatchNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExpiryDate).HasColumnType("date");
        builder.Property(x => x.QuantityOnHand).HasPrecision(18, 3);
        builder.Property(x => x.ReservedQuantity).HasPrecision(18, 3);
        builder.Property(x => x.UnitCost).HasPrecision(18, 2);
        builder.Property(x => x.VendorReference).HasMaxLength(120);
        builder.Property(x => x.GrnReference).HasMaxLength(80);
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.RecallReason).HasMaxLength(500);
        builder.Property(x => x.QuarantineReason).HasMaxLength(500);
        builder.Property(x => x.ReceivedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ReceivedBySubject).HasMaxLength(255).IsRequired();

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });

        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId, x.BatchNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId, x.Status, x.ExpiryDate });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.ExpiryDate });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationCatalogueItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyBatchRecall>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.RecallId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyStockMovementConfiguration : IEntityTypeConfiguration<PharmacyStockMovement>
{
    public void Configure(EntityTypeBuilder<PharmacyStockMovement> builder)
    {
        builder.ToTable("pharmacy_stock_movements", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_stock_movements_type",
                "\"MovementType\" IN ('Receipt', 'Reserve', 'ReleaseReservation', 'Dispense', 'ReturnRestock', 'ReturnWastage', 'RecallQuarantine', 'Quarantine', 'ReleaseQuarantine', 'Adjustment', 'Wastage')");
            table.HasCheckConstraint("CK_pharmacy_stock_movements_balances",
                "\"BalanceOnHandAfter\" >= 0 AND \"BalanceReservedAfter\" >= 0 AND \"BalanceReservedAfter\" <= \"BalanceOnHandAfter\"");
        });

        builder.Property(x => x.MovementType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.QuantityDelta).HasPrecision(18, 3);
        builder.Property(x => x.ReservedDelta).HasPrecision(18, 3);
        builder.Property(x => x.BalanceOnHandAfter).HasPrecision(18, 3);
        builder.Property(x => x.BalanceReservedAfter).HasPrecision(18, 3);
        builder.Property(x => x.ReferenceType).HasMaxLength(40);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.ActorIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ActorSubject).HasMaxLength(255).IsRequired();

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.StockLotId, x.OccurredAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId, x.OccurredAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ReferenceType, x.ReferenceId });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyStockLot>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.StockLotId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationCatalogueItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyStockReservationConfiguration : IEntityTypeConfiguration<PharmacyStockReservation>
{
    public void Configure(EntityTypeBuilder<PharmacyStockReservation> builder)
    {
        builder.ToTable("pharmacy_stock_reservations", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_stock_reservations_qty", "\"QuantityReserved\" > 0");
            table.HasCheckConstraint("CK_pharmacy_stock_reservations_status", "\"Status\" IN ('Active', 'Consumed', 'Released', 'Expired')");
        });

        builder.Property(x => x.QuantityReserved).HasPrecision(18, 3);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReservedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ReservedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ResolutionReason).HasMaxLength(250);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PrescriptionId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.StockLotId, x.Status });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescription>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PrescriptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescriptionItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PrescriptionItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationCatalogueItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyStockLot>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.StockLotId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyInterventionConfiguration : IEntityTypeConfiguration<PharmacyIntervention>
{
    public void Configure(EntityTypeBuilder<PharmacyIntervention> builder)
    {
        builder.ToTable("pharmacy_interventions", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_interventions_severity", "\"Severity\" IN ('Low', 'Moderate', 'High', 'Critical')");
            table.HasCheckConstraint("CK_pharmacy_interventions_status", "\"ClarificationStatus\" IN ('Open', 'ClarificationRequested', 'Resolved', 'Dismissed')");
            table.HasCheckConstraint("CK_pharmacy_interventions_note", "length(trim(\"ClinicalNote\")) BETWEEN 1 AND 1000");
        });

        builder.Property(x => x.ReasonCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Severity).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ClarificationStatus).HasMaxLength(24).IsRequired();
        builder.Property(x => x.ClinicalNote).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.ResolutionNote).HasMaxLength(1000);
        builder.Property(x => x.RecordedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.RecordedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ResolvedByIssuer).HasMaxLength(255);
        builder.Property(x => x.ResolvedBySubject).HasMaxLength(255);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PrescriptionId, x.RecordedAtUtc });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescription>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PrescriptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescriptionItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PrescriptionItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyDispenseConfiguration : IEntityTypeConfiguration<PharmacyDispense>
{
    public void Configure(EntityTypeBuilder<PharmacyDispense> builder)
    {
        builder.ToTable("pharmacy_dispenses", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_dispenses_status", "\"Status\" IN ('Completed', 'PartiallyReturned', 'Returned')");
            table.HasCheckConstraint("CK_pharmacy_dispenses_number", "length(trim(\"DispenseNumber\")) BETWEEN 1 AND 40");
        });

        builder.Property(x => x.DispenseNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(160);
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.DispensedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.DispensedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DispenseNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PrescriptionId, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PrescriptionId, x.DispensedAtUtc });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId, x.DispensedAtUtc });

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
        builder.HasOne<OpdPrescription>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PrescriptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyDispenseItemConfiguration : IEntityTypeConfiguration<PharmacyDispenseItem>
{
    public void Configure(EntityTypeBuilder<PharmacyDispenseItem> builder)
    {
        builder.ToTable("pharmacy_dispense_items", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_dispense_items_qty", "\"QuantityDispensed\" > 0");
            table.HasCheckConstraint("CK_pharmacy_dispense_items_returned", "\"QuantityReturned\" >= 0 AND \"QuantityReturned\" <= \"QuantityDispensed\"");
            table.HasCheckConstraint("CK_pharmacy_dispense_items_reversed", "\"QuantityReversed\" >= 0 AND \"QuantityReversed\" <= \"QuantityReturned\"");
            table.HasCheckConstraint("CK_pharmacy_dispense_items_substitution",
                "(\"IsSubstitution\" = FALSE) OR (\"DispensedMedicationCatalogueItemId\" <> \"PrescribedMedicationCatalogueItemId\" AND length(trim(COALESCE(\"SubstitutionReason\", ''))) BETWEEN 1 AND 500 AND length(trim(COALESCE(\"SubstitutionApprovedBy\", ''))) BETWEEN 1 AND 255)");
        });

        builder.Property(x => x.DispensedMedicationCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.DispensedMedicationDisplayName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.QuantityDispensed).HasPrecision(18, 3);
        builder.Property(x => x.QuantityReturned).HasPrecision(18, 3);
        builder.Property(x => x.QuantityReversed).HasPrecision(18, 3);
        builder.Property(x => x.SubstitutionReason).HasMaxLength(500);
        builder.Property(x => x.SubstitutionApprovedBy).HasMaxLength(255);
        builder.Property(x => x.SubstitutionApprovedByIssuer).HasMaxLength(255);
        builder.Property(x => x.SubstitutionApprovedBySubject).HasMaxLength(255);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DispenseId });
        builder.HasIndex(x => new { x.TenantId, x.PrescriptionItemId });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyDispense>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DispenseId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescriptionItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PrescriptionItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationCatalogueItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PrescribedMedicationCatalogueItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationCatalogueItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DispensedMedicationCatalogueItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyIntervention>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.InterventionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyDispenseAllocationConfiguration : IEntityTypeConfiguration<PharmacyDispenseAllocation>
{
    public void Configure(EntityTypeBuilder<PharmacyDispenseAllocation> builder)
    {
        builder.ToTable("pharmacy_dispense_allocations", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_dispense_allocations_qty", "\"QuantityAllocated\" > 0");
            table.HasCheckConstraint("CK_pharmacy_dispense_allocations_returned", "\"QuantityReturned\" >= 0 AND \"QuantityReturned\" <= \"QuantityAllocated\"");
            table.HasCheckConstraint("CK_pharmacy_dispense_allocations_unit_cost", "\"UnitCost\" >= 0");
        });

        builder.Property(x => x.BatchNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExpiryDate).HasColumnType("date");
        builder.Property(x => x.QuantityAllocated).HasPrecision(18, 3);
        builder.Property(x => x.QuantityReturned).HasPrecision(18, 3);
        builder.Property(x => x.UnitCost).HasPrecision(18, 2);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DispenseItemId });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.StockLotId });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyDispense>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DispenseId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyDispenseItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DispenseItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyStockLot>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.StockLotId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyStockReservation>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.StockReservationId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyDispenseReturnConfiguration : IEntityTypeConfiguration<PharmacyDispenseReturn>
{
    public void Configure(EntityTypeBuilder<PharmacyDispenseReturn> builder)
    {
        builder.ToTable("pharmacy_dispense_returns", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_dispense_returns_mode", "\"ReturnMode\" IN ('PatientReturn', 'DispenseReversal')");
            table.HasCheckConstraint("CK_pharmacy_dispense_returns_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
        });

        builder.Property(x => x.ReturnNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ReturnMode).HasMaxLength(24).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.ProcessedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ProcessedBySubject).HasMaxLength(255).IsRequired();

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ReturnNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DispenseId, x.ProcessedAtUtc });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyDispense>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DispenseId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OpdPrescription>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.PrescriptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyDispenseReturnItemConfiguration : IEntityTypeConfiguration<PharmacyDispenseReturnItem>
{
    public void Configure(EntityTypeBuilder<PharmacyDispenseReturnItem> builder)
    {
        builder.ToTable("pharmacy_dispense_return_items", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_dispense_return_items_qty", "\"Quantity\" > 0");
            table.HasCheckConstraint("CK_pharmacy_dispense_return_items_disposition", "\"Disposition\" IN ('ReturnRestock', 'ReturnWastage')");
        });

        builder.Property(x => x.Quantity).HasPrecision(18, 3);
        builder.Property(x => x.Disposition).HasMaxLength(24).IsRequired();
        builder.Property(x => x.ConditionNote).HasMaxLength(250);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.ReturnId });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyDispenseReturn>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.ReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyDispenseItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DispenseItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyDispenseAllocation>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DispenseAllocationId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PharmacyStockLot>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.StockLotId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PharmacyBatchRecallConfiguration : IEntityTypeConfiguration<PharmacyBatchRecall>
{
    public void Configure(EntityTypeBuilder<PharmacyBatchRecall> builder)
    {
        builder.ToTable("pharmacy_batch_recalls", table =>
        {
            table.HasCheckConstraint("CK_pharmacy_batch_recalls_batch", "length(trim(\"BatchNumber\")) BETWEEN 1 AND 64");
            table.HasCheckConstraint("CK_pharmacy_batch_recalls_reason", "length(trim(\"Reason\")) BETWEEN 1 AND 500");
            table.HasCheckConstraint("CK_pharmacy_batch_recalls_status", "\"Status\" IN ('Active', 'Closed')");
        });

        builder.Property(x => x.BatchNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RecallNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.RegulatoryReference).HasMaxLength(120);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.UnitsQuarantined).HasPrecision(18, 3);
        builder.Property(x => x.InitiatedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.InitiatedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ClosedByIssuer).HasMaxLength(255);
        builder.Property(x => x.ClosedBySubject).HasMaxLength(255);
        builder.Property(x => x.ClosureNotes).HasMaxLength(500);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.RecallNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.BatchNumber, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.InitiatedAtUtc });

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicationCatalogueItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.MedicationCatalogueItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
