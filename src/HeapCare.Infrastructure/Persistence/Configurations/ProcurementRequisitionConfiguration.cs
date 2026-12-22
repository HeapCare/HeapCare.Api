using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

internal sealed class ProcurementRequisitionConfiguration : IEntityTypeConfiguration<ProcurementRequisition>
{
    public void Configure(EntityTypeBuilder<ProcurementRequisition> builder)
    {
        builder.ToTable("procurement_requisitions", table => table.HasCheckConstraint(
            "CK_procurement_requisitions_status",
            "\"Status\" IN ('Draft', 'Submitted', 'PendingApproval', 'Approved', 'Rejected', 'Cancelled')"));
        builder.Property(x => x.RequisitionNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Justification).HasMaxLength(1000);
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.CancelReason).HasMaxLength(250);
        builder.Property(x => x.CreatedByIssuer).HasMaxLength(255);
        builder.Property(x => x.CreatedBySubject).HasMaxLength(255);
        builder.Property(x => x.SubmittedByIssuer).HasMaxLength(255);
        builder.Property(x => x.SubmittedBySubject).HasMaxLength(255);
        builder.Property(x => x.DecidedByIssuer).HasMaxLength(255);
        builder.Property(x => x.DecidedBySubject).HasMaxLength(255);
        builder.Property(x => x.DecisionNotes).HasMaxLength(500);
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.RequisitionNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status, x.CreatedAtUtc });
        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne(x => x.ProcurementRequisition)
            .HasForeignKey(x => new { x.TenantId, x.ProcurementRequisitionId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProcurementRequisitionLineConfiguration : IEntityTypeConfiguration<ProcurementRequisitionLine>
{
    public void Configure(EntityTypeBuilder<ProcurementRequisitionLine> builder)
    {
        builder.ToTable("procurement_requisition_lines", table => table.HasCheckConstraint(
            "CK_procurement_requisition_lines_quantity_positive", "\"Quantity\" > 0"));
        builder.Property(x => x.ItemCode).HasMaxLength(64);
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(18, 3);
        builder.Property(x => x.Unit).HasMaxLength(40).IsRequired();
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.ProcurementRequisitionId, x.SortOrder }).IsUnique();
    }
}
