using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class TenantInvitationRoleAssignmentScopeConfiguration
    : IEntityTypeConfiguration<TenantInvitationRoleAssignmentScope>
{
    public void Configure(EntityTypeBuilder<TenantInvitationRoleAssignmentScope> builder)
    {
        builder.ToTable("tenant_invitation_role_assignment_scopes", table =>
            table.HasCheckConstraint(
                "CK_tenant_invitation_role_assignment_scopes_shape",
                "(\"ScopeType\" = 'Tenant' AND \"HospitalId\" IS NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Hospital' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Department' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NOT NULL)"));

        builder.Property(value => value.ScopeType).HasMaxLength(20).IsRequired();

        builder.HasOne(value => value.InvitationRoleAssignment).WithMany(value => value.Scopes)
            .HasForeignKey(value => new { value.TenantId, value.InvitationRoleAssignmentId })
            .HasPrincipalKey(value => new { value.TenantId, value.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany()
            .HasForeignKey(value => value.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(value => new { value.TenantId, value.HospitalId })
            .HasPrincipalKey(value => new { value.TenantId, value.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany()
            .HasForeignKey(value => new { value.TenantId, value.HospitalId, value.DepartmentId })
            .HasPrincipalKey(value => new { value.TenantId, value.HospitalId, value.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(value => new { value.TenantId, value.HospitalId, value.DepartmentId })
            .HasDatabaseName("IX_tenant_invitation_role_scopes_tenant_hospital_department");
        builder.HasIndex(value => new { value.TenantId, value.InvitationRoleAssignmentId })
            .IsUnique()
            .HasDatabaseName("UX_tenant_invitation_role_scopes_tenant")
            .HasFilter("\"ScopeType\" = 'Tenant'");
        builder.HasIndex(value => new { value.TenantId, value.InvitationRoleAssignmentId, value.HospitalId })
            .IsUnique()
            .HasDatabaseName("UX_tenant_invitation_role_scopes_hospital")
            .HasFilter("\"ScopeType\" = 'Hospital'");
        builder.HasIndex(value => new { value.TenantId, value.InvitationRoleAssignmentId, value.DepartmentId })
            .IsUnique()
            .HasDatabaseName("UX_tenant_invitation_role_scopes_department")
            .HasFilter("\"ScopeType\" = 'Department'");
    }
}
