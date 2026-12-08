using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class CareFacilityConfiguration : IEntityTypeConfiguration<CareFacility>
{
    public void Configure(EntityTypeBuilder<CareFacility> b)
    {
        b.ToTable("care_facilities", table =>
        {
            table.HasCheckConstraint(
                "CK_care_facilities_kind_legacy_hospital",
                "\"Kind\" IN ('Hospital', 'Clinic') AND " +
                "((\"Kind\" = 'Hospital' AND \"LegacyHospitalId\" IS NOT NULL) OR " +
                "(\"Kind\" = 'Clinic' AND \"LegacyHospitalId\" IS NULL))");
        });
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Code).HasMaxLength(50);
        b.Property(x => x.Kind).HasMaxLength(30).IsRequired();
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.Code })
            .IsUnique()
            .HasFilter("\"Code\" IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.LegacyHospitalId })
            .IsUnique()
            .HasFilter("\"LegacyHospitalId\" IS NOT NULL");
        b.HasOne<Hospital>()
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.LegacyHospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Sites)
            .WithOne(x => x.CareFacility)
            .HasForeignKey(x => new { x.TenantId, x.CareFacilityId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class FacilitySiteConfiguration : IEntityTypeConfiguration<FacilitySite>
{
    public void Configure(EntityTypeBuilder<FacilitySite> b)
    {
        b.ToTable("facility_sites", table =>
        {
            table.HasCheckConstraint(
                "CK_facility_sites_kind",
                "\"SiteKind\" IN ('Hospital', 'Campus', 'Branch', 'Clinic')");
            table.HasCheckConstraint(
                "CK_facility_sites_not_own_parent",
                "\"ParentSiteId\" IS NULL OR \"ParentSiteId\" <> \"Id\"");
        });
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Code).HasMaxLength(50);
        b.Property(x => x.SiteKind).HasMaxLength(30).IsRequired();
        b.Property(x => x.TimeZoneId).HasMaxLength(100);
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.Code })
            .IsUnique()
            .HasFilter("\"Code\" IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.ParentSiteId });
        b.HasOne(x => x.ParentSite)
            .WithMany(x => x.ChildSites)
            .HasForeignKey(x => new { x.TenantId, x.ParentSiteId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.CareFacilities)
            .WithOne(x => x.FacilitySite)
            .HasForeignKey(x => new { x.TenantId, x.FacilitySiteId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CareFacilitySiteConfiguration : IEntityTypeConfiguration<CareFacilitySite>
{
    public void Configure(EntityTypeBuilder<CareFacilitySite> b)
    {
        b.ToTable("care_facility_sites");
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.CareFacilityId, x.FacilitySiteId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.CareFacilityId })
            .IsUnique()
            .HasFilter("\"IsPrimary\" = TRUE");
    }
}
