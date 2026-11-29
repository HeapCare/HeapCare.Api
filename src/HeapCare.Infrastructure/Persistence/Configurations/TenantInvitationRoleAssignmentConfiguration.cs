using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class TenantInvitationRoleAssignmentConfiguration
    : IEntityTypeConfiguration<TenantInvitationRoleAssignment>
{
    public void Configure(EntityTypeBuilder<TenantInvitationRoleAssignment> builder)
    {
        builder.ToTable("tenant_invitation_role_assignments", table =>
            table.HasCheckConstraint(
                "CK_tenant_invitation_role_assignments_effective_range",
                "\"EffectiveUntilUtc\" IS NULL OR \"EffectiveUntilUtc\" > \"EffectiveFromUtc\""));

        builder.Property(value => value.PermissionsRevision).IsRequired();
        builder.Property(value => value.Reason).HasMaxLength(500).IsRequired();
        builder.HasAlternateKey(value => new { value.TenantId, value.Id });

        builder.HasOne(value => value.Invitation).WithMany(value => value.RoleAssignments)
            .HasForeignKey(value => new { value.TenantId, value.InvitationId })
            .HasPrincipalKey(value => new { value.TenantId, value.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TenantRole>().WithMany()
            .HasForeignKey(value => new { value.TenantId, value.RoleId })
            .HasPrincipalKey(value => new { value.TenantId, value.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany()
            .HasForeignKey(value => value.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(value => new { value.TenantId, value.InvitationId, value.RoleId })
            .IsUnique()
            .HasDatabaseName("UX_tenant_invitation_role_assignment_role");
        builder.HasIndex(value => new { value.TenantId, value.InvitationId });
    }
}
