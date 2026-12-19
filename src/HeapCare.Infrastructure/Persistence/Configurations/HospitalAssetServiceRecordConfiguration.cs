using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class HospitalAssetServiceRecordConfiguration
    : IEntityTypeConfiguration<HospitalAssetServiceRecord>
{
    public void Configure(EntityTypeBuilder<HospitalAssetServiceRecord> builder)
    {
        builder.ToTable("hospital_asset_service_records", table =>
        {
            table.HasCheckConstraint(
                "CK_hospital_asset_service_records_activity_type",
                "length(trim(\"ActivityType\")) BETWEEN 1 AND 80");
            table.HasCheckConstraint(
                "CK_hospital_asset_service_records_summary",
                "length(trim(\"Summary\")) BETWEEN 1 AND 500");
            table.HasCheckConstraint(
                "CK_hospital_asset_service_records_notes",
                "\"Notes\" IS NULL OR length(\"Notes\") <= 2000");
            table.HasCheckConstraint(
                "CK_hospital_asset_service_records_next_due",
                "\"NextDueOn\" IS NULL OR \"NextDueOn\" >= \"PerformedOn\"");
        });

        builder.Property(x => x.ActivityType).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ReferenceNumber).HasMaxLength(80);
        builder.Property(x => x.ProviderName).HasMaxLength(160);
        builder.Property(x => x.Summary).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(2000);

        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new
        {
            x.TenantId,
            x.HospitalId,
            x.HospitalAssetId,
            x.PerformedOn
        });

        builder.HasOne(x => x.HospitalAsset)
            .WithMany(x => x.ServiceRecords)
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.HospitalAssetId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
