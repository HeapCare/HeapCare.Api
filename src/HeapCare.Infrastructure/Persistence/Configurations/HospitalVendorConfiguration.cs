using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class HospitalVendorConfiguration : IEntityTypeConfiguration<HospitalVendor>
{
    public void Configure(EntityTypeBuilder<HospitalVendor> builder)
    {
        builder.ToTable("hospital_vendors", table =>
        {
            table.HasCheckConstraint(
                "CK_hospital_vendors_code",
                "length(trim(\"Code\")) BETWEEN 1 AND 64");
            table.HasCheckConstraint(
                "CK_hospital_vendors_name",
                "length(trim(\"Name\")) BETWEEN 1 AND 200");
            table.HasCheckConstraint(
                "CK_hospital_vendors_category",
                "length(trim(\"Category\")) BETWEEN 1 AND 80");
        });

        builder.Property(x => x.Code).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();

        builder.HasAlternateKey(x => new { x.TenantId, x.HospitalId, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Code }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.Name });

        builder.HasOne(x => x.Hospital).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
