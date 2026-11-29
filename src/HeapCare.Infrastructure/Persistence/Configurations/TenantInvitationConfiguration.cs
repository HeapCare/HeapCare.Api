using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class TenantInvitationConfiguration : IEntityTypeConfiguration<TenantInvitation>
{
    public void Configure(EntityTypeBuilder<TenantInvitation> builder)
    {
        builder.ToTable("tenant_invitations", table =>
        {
            table.HasCheckConstraint(
                "CK_tenant_invitations_status",
                "\"Status\" IN ('Pending', 'Accepted', 'Expired', 'Revoked')");
            table.HasCheckConstraint(
                "CK_tenant_invitations_accepted_identity",
                "(\"AcceptedByIssuer\" IS NULL AND \"AcceptedBySubject\" IS NULL AND \"AcceptedAtUtc\" IS NULL) OR (\"AcceptedByIssuer\" IS NOT NULL AND \"AcceptedBySubject\" IS NOT NULL AND \"AcceptedAtUtc\" IS NOT NULL)");
            table.HasCheckConstraint(
                "CK_tenant_invitations_revoked_identity",
                "(\"RevokedByIssuer\" IS NULL AND \"RevokedBySubject\" IS NULL AND \"RevokedAtUtc\" IS NULL) OR (\"RevokedByIssuer\" IS NOT NULL AND \"RevokedBySubject\" IS NOT NULL AND \"RevokedAtUtc\" IS NOT NULL)");
        });

        builder.Property(value => value.InvitedEmail).HasMaxLength(254).IsRequired();
        builder.Property(value => value.SecretHash).HasMaxLength(64).IsRequired();
        builder.Property(value => value.RequestFingerprint).HasMaxLength(64).IsRequired();
        builder.Property(value => value.Status).HasMaxLength(20).IsRequired();
        builder.Property(value => value.IdempotencyKey).HasMaxLength(100);
        builder.Property(value => value.CreatedByIssuer).HasMaxLength(255).IsRequired();
        builder.Property(value => value.CreatedBySubject).HasMaxLength(255).IsRequired();
        builder.Property(value => value.Reason).HasMaxLength(500).IsRequired();
        builder.Property(value => value.AcceptedByIssuer).HasMaxLength(255);
        builder.Property(value => value.AcceptedBySubject).HasMaxLength(255);
        builder.Property(value => value.RevokedByIssuer).HasMaxLength(255);
        builder.Property(value => value.RevokedBySubject).HasMaxLength(255);

        builder.HasAlternateKey(value => new { value.TenantId, value.Id });
        builder.HasOne<Tenant>().WithMany()
            .HasForeignKey(value => value.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(value => value.SecretHash)
            .IsUnique()
            .HasDatabaseName("UX_tenant_invitations_secret_hash");
        builder.HasIndex(value => new { value.TenantId, value.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("UX_tenant_invitations_idempotency")
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasIndex(value => new { value.TenantId, value.Status, value.ExpiresAtUtc })
            .HasDatabaseName("IX_tenant_invitations_status_expiry");
        builder.HasIndex(value => new { value.TenantId, value.CreatedAtUtc });
    }
}
