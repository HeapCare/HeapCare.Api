using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class TenantInvitationAuditConfiguration : IEntityTypeConfiguration<TenantInvitationAudit>
{
    public void Configure(EntityTypeBuilder<TenantInvitationAudit> builder)
    {
        builder.ToTable("tenant_invitation_audits", table =>
        {
            table.HasCheckConstraint(
                "CK_tenant_invitation_audits_action",
                "\"Action\" IN ('Created', 'Resent', 'Revoked', 'Expired', 'Accepted')");
            table.HasCheckConstraint(
                "CK_tenant_invitation_audits_status",
                "\"PreviousStatus\" IN ('', 'Pending', 'Accepted', 'Expired', 'Revoked') AND \"NewStatus\" IN ('Pending', 'Accepted', 'Expired', 'Revoked')");
            table.HasCheckConstraint(
                "CK_tenant_invitation_audits_actor_identity",
                "(\"ActorIssuer\" IS NULL AND \"ActorSubject\" IS NULL) OR (\"ActorIssuer\" IS NOT NULL AND \"ActorSubject\" IS NOT NULL)");
        });

        builder.Property(value => value.Action).HasMaxLength(20).IsRequired();
        builder.Property(value => value.PreviousStatus).HasMaxLength(20).IsRequired();
        builder.Property(value => value.NewStatus).HasMaxLength(20).IsRequired();
        builder.Property(value => value.ActorIssuer).HasMaxLength(255);
        builder.Property(value => value.ActorSubject).HasMaxLength(255);
        builder.Property(value => value.Reason).HasMaxLength(500).IsRequired();

        builder.HasAlternateKey(value => new { value.TenantId, value.Id });
        builder.HasOne<Tenant>().WithMany()
            .HasForeignKey(value => value.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TenantInvitation>().WithMany()
            .HasForeignKey(value => new { value.TenantId, value.InvitationId })
            .HasPrincipalKey(value => new { value.TenantId, value.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(value => new { value.TenantId, value.InvitationId, value.CreatedAtUtc, value.Id })
            .HasDatabaseName("IX_tenant_invitation_audits_tenant_invitation_created");
        builder.HasIndex(value => new { value.TenantId, value.ActorIssuer, value.ActorSubject, value.CreatedAtUtc })
            .HasDatabaseName("IX_tenant_invitation_audits_tenant_actor_created");
    }
}
