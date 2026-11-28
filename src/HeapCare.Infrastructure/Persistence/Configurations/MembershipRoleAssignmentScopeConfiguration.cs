using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

public sealed class MembershipRoleAssignmentScopeConfiguration
    : IEntityTypeConfiguration<MembershipRoleAssignmentScope>
{
    public void Configure(EntityTypeBuilder<MembershipRoleAssignmentScope> builder)
    {
        builder.ToTable("membership_role_assignment_scopes", table =>
            table.HasCheckConstraint(
                "CK_membership_role_assignment_scopes_shape",
                "(\"ScopeType\" = 'Tenant' AND \"HospitalId\" IS NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Hospital' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NULL) OR (\"ScopeType\" = 'Department' AND \"HospitalId\" IS NOT NULL AND \"DepartmentId\" IS NOT NULL)"));

        builder.Property(x => x.ScopeType).HasMaxLength(20).IsRequired();

        builder.HasOne(x => x.RoleAssignment).WithMany(x => x.Scopes)
            .HasForeignKey(x => new { x.TenantId, x.RoleAssignmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Tenant>().WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Hospital>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Department>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.HospitalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.HospitalId, x.DepartmentId })
            .HasDatabaseName("IX_mras_tenant_hospital_department");

        builder.HasIndex(x => new { x.TenantId, x.RoleAssignmentId })
            .IsUnique()
            .HasDatabaseName("UX_mras_assignment_tenant_scope")
            .HasFilter("\"ScopeType\" = 'Tenant'");
        builder.HasIndex(x => new { x.TenantId, x.RoleAssignmentId, x.HospitalId })
            .IsUnique()
            .HasDatabaseName("UX_mras_assignment_hospital_scope")
            .HasFilter("\"ScopeType\" = 'Hospital'");
        builder.HasIndex(x => new { x.TenantId, x.RoleAssignmentId, x.DepartmentId })
            .IsUnique()
            .HasDatabaseName("UX_mras_assignment_department_scope")
            .HasFilter("\"ScopeType\" = 'Department'");
    }
}
