using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class HospitalAssetConfiguration : IEntityTypeConfiguration<HospitalAsset>
{
    public void Configure(EntityTypeBuilder<HospitalAsset> builder)
    {
        builder.ToTable("hospital_assets", table =>
        {
            table.HasCheckConstraint(
                "CK_hospital_assets_asset_tag",
                "length(trim(\"AssetTag\")) BETWEEN 1 AND 64");
            table.HasCheckConstraint(
                "CK_hospital_assets_name",
                "length(trim(\"Name\")) BETWEEN 1 AND 200");
            table.HasCheckConstraint(
                "CK_hospital_assets_category",
                "length(trim(\"Category\")) BETWEEN 1 AND 80");
        });

        builder.Property(x => x.AssetTag).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Manufacturer).HasMaxLength(120);
        builder.Property(x => x.Model).HasMaxLength(120);
        builder.Property(x => x.SerialNumber).HasMaxLength(120);
        builder.Property(x => x.Location).HasMaxLength(200);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.AssetTag }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Name });

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
