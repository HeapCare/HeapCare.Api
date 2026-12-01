using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class StaffIdentityLinkConfiguration : IEntityTypeConfiguration<StaffIdentityLink>
{
    public void Configure(EntityTypeBuilder<StaffIdentityLink> builder)
    {
        builder.ToTable("staff_identity_links", table =>
        {
            table.HasCheckConstraint("CK_staff_identity_links_status",
                "\"Status\" IN ('Pending', 'Active', 'Revoked', 'Rejected')");
            table.HasCheckConstraint("CK_staff_identity_links_actor",
                "\"RequestedByIssuer\" <> '' AND \"RequestedBySubject\" <> ''");
            table.HasCheckConstraint("CK_staff_identity_links_approval",
                "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" IS NOT NULL AND \"ApprovedBySubject\" <> '' AND (\"RequestedByIssuer\" <> \"ApprovedByIssuer\" OR \"RequestedBySubject\" <> \"ApprovedBySubject\"))");
        });
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.RequestedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.RequestedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ApprovedByIssuer).HasMaxLength(255);
        builder.Property(x => x.ApprovedBySubject).HasMaxLength(255);
        builder.Property(x => x.RevokedByIssuer).HasMaxLength(255);
        builder.Property(x => x.RevokedBySubject).HasMaxLength(255);
        builder.Property(x => x.ReasonCode).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.StaffProfileId })
            .IsUnique().HasFilter("\"Status\" = 'Active'");
        builder.HasIndex(x => new { x.TenantId, x.UserIdentityId })
            .IsUnique().HasFilter("\"Status\" = 'Active'");
        builder.HasOne<StaffProfile>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.StaffProfileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserIdentity>().WithMany()
            .HasForeignKey(x => x.UserIdentityId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.UserIdentityId });
    }
}

public sealed class ProfessionalCredentialEvidenceConfiguration : IEntityTypeConfiguration<ProfessionalCredentialEvidence>
{
    public void Configure(EntityTypeBuilder<ProfessionalCredentialEvidence> builder)
    {
        builder.ToTable("professional_credential_evidence", table =>
        {
            table.HasCheckConstraint("CK_professional_credential_evidence_status",
                "\"Status\" IN ('Pending', 'Verified', 'Rejected', 'Expired', 'Revoked')");
            table.HasCheckConstraint("CK_professional_credential_evidence_validity",
                "\"ValidUntil\" IS NULL OR \"ValidFrom\" IS NULL OR \"ValidUntil\" >= \"ValidFrom\" ");
            table.HasCheckConstraint("CK_professional_credential_evidence_registered",
                "\"RegisteredAtUtc\" IS NOT NULL AND \"RegisteredByIssuer\" <> '' AND \"RegisteredBySubject\" <> ''");
            table.HasCheckConstraint("CK_professional_credential_evidence_review",
                "\"Status\" = 'Pending' OR (\"ReviewedAtUtc\" IS NOT NULL AND \"ReviewedByIssuer\" IS NOT NULL AND \"ReviewedByIssuer\" <> '' AND \"ReviewedBySubject\" IS NOT NULL AND \"ReviewedBySubject\" <> '' AND (\"RegisteredByIssuer\" <> \"ReviewedByIssuer\" OR \"RegisteredBySubject\" <> \"ReviewedBySubject\"))");
            table.HasCheckConstraint("CK_professional_credential_evidence_verified",
                "\"Status\" <> 'Verified' OR (\"VerifiedAtUtc\" IS NOT NULL AND \"VerifiedByIssuer\" IS NOT NULL AND \"VerifiedByIssuer\" <> '' AND \"VerifiedBySubject\" IS NOT NULL AND \"VerifiedBySubject\" <> '' AND \"ReviewedByIssuer\" IS NOT NULL AND \"ReviewedByIssuer\" = \"VerifiedByIssuer\" AND \"ReviewedBySubject\" IS NOT NULL AND \"ReviewedBySubject\" = \"VerifiedBySubject\")");
        });
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.Property(x => x.EvidenceReference).HasMaxLength(200).IsRequired();
        builder.Property(x => x.EvidenceType).HasMaxLength(64).IsRequired();
        builder.Property(x => x.IssuingAuthority).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.RegisteredByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.RegisteredBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ReviewedByIssuer).HasMaxLength(255);
        builder.Property(x => x.ReviewedBySubject).HasMaxLength(255);
        builder.Property(x => x.VerifiedByIssuer).HasMaxLength(255);
        builder.Property(x => x.VerifiedBySubject).HasMaxLength(255);
        builder.Property(x => x.ReviewReasonCode).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.StaffProfileId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.EvidenceReference }).IsUnique();
        builder.HasOne<StaffProfile>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.StaffProfileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ClinicalPrivilegeConfiguration : IEntityTypeConfiguration<ClinicalPrivilege>
{
    public void Configure(EntityTypeBuilder<ClinicalPrivilege> builder)
    {
        builder.ToTable("clinical_privileges", table =>
        {
            table.HasCheckConstraint("CK_clinical_privileges_status",
                "\"Status\" IN ('Pending', 'Active', 'Suspended', 'Revoked', 'Expired')");
            table.HasCheckConstraint("CK_clinical_privileges_validity",
                "\"EffectiveUntil\" IS NULL OR \"EffectiveUntil\" >= \"EffectiveFrom\"");
            table.HasCheckConstraint("CK_clinical_privileges_scope",
                "\"DepartmentId\" IS NULL OR \"HospitalId\" IS NOT NULL");
            table.HasCheckConstraint("CK_clinical_privileges_grantor",
                "\"GrantedByIssuer\" <> '' AND \"GrantedBySubject\" <> ''");
            table.HasCheckConstraint("CK_clinical_privileges_approval",
                "\"Status\" <> 'Active' OR (\"ApprovedAtUtc\" IS NOT NULL AND \"ApprovedByIssuer\" IS NOT NULL AND \"ApprovedByIssuer\" <> '' AND \"ApprovedBySubject\" IS NOT NULL AND \"ApprovedBySubject\" <> '' AND (\"GrantedByIssuer\" <> \"ApprovedByIssuer\" OR \"GrantedBySubject\" <> \"ApprovedBySubject\"))");
            table.HasCheckConstraint("CK_clinical_privileges_revocation",
                "\"Status\" <> 'Revoked' OR (\"RevokedAtUtc\" IS NOT NULL AND \"RevokedByIssuer\" IS NOT NULL AND \"RevokedByIssuer\" <> '' AND \"RevokedBySubject\" IS NOT NULL AND \"RevokedBySubject\" <> '')");
        });
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder.Property(x => x.CapabilityCode).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.GrantedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(x => x.GrantedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ApprovedByIssuer).HasMaxLength(255);
        builder.Property(x => x.ApprovedBySubject).HasMaxLength(255);
        builder.Property(x => x.RevokedByIssuer).HasMaxLength(255);
        builder.Property(x => x.RevokedBySubject).HasMaxLength(255);
        builder.Property(x => x.ReasonCode).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.StaffProfileId, x.HospitalId, x.DepartmentId, x.CapabilityCode, x.Status });
        builder.HasOne<StaffProfile>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.StaffProfileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
