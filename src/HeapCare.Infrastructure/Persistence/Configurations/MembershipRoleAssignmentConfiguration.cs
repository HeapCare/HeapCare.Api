using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class MembershipRoleAssignmentConfiguration
    : IEntityTypeConfiguration<MembershipRoleAssignment>
{
    public void Configure(EntityTypeBuilder<MembershipRoleAssignment> builder)
    {
        builder.ToTable("membership_role_assignments", table =>
        {
            table.HasCheckConstraint(
                "CK_membership_role_assignments_status",
                "\"Status\" IN ('Pending', 'Active', 'Revoked', 'Expired')");
            table.HasCheckConstraint(
                "CK_membership_role_assignments_effective_range",
                "\"EffectiveUntilUtc\" IS NULL OR \"EffectiveUntilUtc\" > \"EffectiveFromUtc\"");
            table.HasCheckConstraint(
                "CK_membership_role_assignments_actor_identity",
                "(\"AssignedByIssuer\" IS NULL AND \"AssignedBySubject\" IS NULL) OR (\"AssignedByIssuer\" IS NOT NULL AND \"AssignedBySubject\" IS NOT NULL)");
        });

        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.AssignedByIssuer).HasMaxLength(255);
        builder.Property(x => x.AssignedBySubject).HasMaxLength(255);
        builder.Property(x => x.Reason).HasMaxLength(500);

        builder.HasAlternateKey(x => new { x.TenantId, x.Id });

        builder.HasOne(x => x.Membership).WithMany(x => x.RoleAssignments)
            .HasForeignKey(x => new { x.TenantId, x.MembershipId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TenantRole>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.RoleId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.MembershipId, x.RoleId })
            .IsUnique()
            .HasDatabaseName("IX_mra_tenant_membership_role_active")
            .HasFilter("\"Status\" = 'Active'");

        builder.HasIndex(x => new { x.TenantId, x.MembershipId, x.Status, x.EffectiveFromUtc })
            .HasDatabaseName("IX_mra_tenant_membership_status_effective");
        builder.HasIndex(x => new { x.TenantId, x.RoleId, x.Status })
            .HasDatabaseName("IX_mra_tenant_role_status");
    }
}
