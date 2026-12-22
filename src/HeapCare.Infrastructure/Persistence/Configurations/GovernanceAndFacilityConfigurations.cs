using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

internal sealed class TenantEntitlementConfiguration : IEntityTypeConfiguration<TenantEntitlement>
{
    public void Configure(EntityTypeBuilder<TenantEntitlement> builder)
    {
        builder.ToTable("tenant_entitlements");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ModuleCode).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ActivationGateStatus).HasMaxLength(48).IsRequired();
        builder.Property(x => x.GateNotes).HasMaxLength(500);
        builder.Property(x => x.UpdatedBySubject).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.ModuleCode }).IsUnique();
    }
}

internal sealed class BreakGlassAccessSessionConfiguration : IEntityTypeConfiguration<BreakGlassAccessSession>
{
    public void Configure(EntityTypeBuilder<BreakGlassAccessSession> builder)
    {
        builder.ToTable("break_glass_sessions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ActorSubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Justification).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.RevokedBySubject).HasMaxLength(200);
        builder.Property(x => x.RevokeReason).HasMaxLength(500);
        builder.HasIndex(x => new { x.TenantId, x.Status, x.ExpiresAtUtc });
    }
}

internal sealed class AccessReviewCampaignConfiguration : IEntityTypeConfiguration<AccessReviewCampaign>
{
    public void Configure(EntityTypeBuilder<AccessReviewCampaign> builder)
    {
        builder.ToTable("access_review_campaigns");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ScopeSummary).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
        builder.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.CampaignId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AccessReviewItemConfiguration : IEntityTypeConfiguration<AccessReviewItem>
{
    public void Configure(EntityTypeBuilder<AccessReviewItem> builder)
    {
        builder.ToTable("access_review_items");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.TargetSubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RoleCode).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Decision).HasMaxLength(24).IsRequired();
        builder.Property(x => x.ReviewerSubject).HasMaxLength(200);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasIndex(x => new { x.TenantId, x.CampaignId });
    }
}

internal sealed class PrivacyConsentRecordConfiguration : IEntityTypeConfiguration<PrivacyConsentRecord>
{
    public void Configure(EntityTypeBuilder<PrivacyConsentRecord> builder)
    {
        builder.ToTable("privacy_consent_records");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PurposeCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ConsentStatus).HasMaxLength(24).IsRequired();
        builder.Property(x => x.NoticeVersion).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.RecordedBySubject).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId });
    }
}

internal sealed class DataSubjectRequestConfiguration : IEntityTypeConfiguration<DataSubjectRequest>
{
    public void Configure(EntityTypeBuilder<DataSubjectRequest> builder)
    {
        builder.ToTable("data_subject_requests");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.RequestType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.Details).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.ResolutionNotes).HasMaxLength(1000);
        builder.Property(x => x.RequestedBySubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ResolvedBySubject).HasMaxLength(200);
        builder.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class AssetMaintenanceWorkOrderConfiguration : IEntityTypeConfiguration<AssetMaintenanceWorkOrder>
{
    public void Configure(EntityTypeBuilder<AssetMaintenanceWorkOrder> builder)
    {
        builder.ToTable("asset_maintenance_work_orders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.WorkOrderType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();
        builder.Property(x => x.AssignedTo).HasMaxLength(200);
        builder.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CompletionNotes).HasMaxLength(1000);
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.AssetId });
    }
}

internal sealed class AssetCalibrationCertificateConfiguration : IEntityTypeConfiguration<AssetCalibrationCertificate>
{
    public void Configure(EntityTypeBuilder<AssetCalibrationCertificate> builder)
    {
        builder.ToTable("asset_calibration_certificates");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CertificateNumber).HasMaxLength(64).IsRequired();
        builder.Property(x => x.VendorName).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Outcome).HasMaxLength(24).IsRequired();
        builder.Property(x => x.RecordedBySubject).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.AssetId });
    }
}

internal sealed class FacilityUtilityInspectionConfiguration : IEntityTypeConfiguration<FacilityUtilityInspection>
{
    public void Configure(EntityTypeBuilder<FacilityUtilityInspection> builder)
    {
        builder.ToTable("facility_utility_inspections");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UtilityType).HasMaxLength(48).IsRequired();
        builder.Property(x => x.AreaName).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Findings).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.InspectedBySubject).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.UtilityType });
    }
}
