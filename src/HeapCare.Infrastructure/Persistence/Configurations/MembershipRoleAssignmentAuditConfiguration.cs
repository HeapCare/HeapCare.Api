using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class MembershipRoleAssignmentAuditConfiguration
    : IEntityTypeConfiguration<MembershipRoleAssignmentAudit>
{
    public void Configure(EntityTypeBuilder<MembershipRoleAssignmentAudit> builder)
    {
        builder.ToTable("membership_role_assignment_audits", table =>
        {
            table.HasCheckConstraint(
                "CK_membership_role_assignment_audits_action",
                "\"Action\" IN ('Created', 'ScopesUpdated', 'Revoked', 'Expired', 'LegacyRoleReplaced', 'LegacyScopesUpdated')");
            table.HasCheckConstraint(
                "CK_membership_role_assignment_audits_actor_identity",
                "(\"ActorIssuer\" IS NULL AND \"ActorSubject\" IS NULL) OR (\"ActorIssuer\" IS NOT NULL AND \"ActorSubject\" IS NOT NULL)");
        });

        builder.Property(x => x.Action).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ActorIssuer).HasMaxLength(255);
        builder.Property(x => x.ActorSubject).HasMaxLength(255);
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.PreviousStateJson).HasColumnType("jsonb");
        builder.Property(x => x.NewStateJson).HasColumnType("jsonb").IsRequired();

        builder.HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.MembershipId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MembershipRoleAssignment>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.RoleAssignmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.MembershipId });

        builder.HasIndex(x => new { x.TenantId, x.RoleAssignmentId, x.CreatedAtUtc, x.Id })
            .HasDatabaseName("IX_mraa_tenant_assignment_created");
        builder.HasIndex(x => new { x.TenantId, x.ActorIssuer, x.ActorSubject, x.CreatedAtUtc })
            .HasDatabaseName("IX_mraa_tenant_actor_created");
    }
}
