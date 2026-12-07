using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Tenancy;
using HeapCare.Application.Billing;
using HeapCare.Application.Clinical;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Patients;
using HeapCare.Application.Staff;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class TenantRoleAdministrationApiTests(FacilityApiFactory factory)
{
    [Fact]
    public async Task CustomRolePermissions_ArePersistedAuditedAndAppliedOnTheNextRequest()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-tenant-admin");

        using var admin = CreateClient("rbac-tenant-admin", tenantId);
        var createRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Facility Read Only",
                description = "Can read the facility hierarchy but cannot create or delete it.",
                permissionCodes = new[] { TenantPermissions.FacilityRead },
                reason = "Create a restricted role for facility inspection."
            });

        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var createdRole = await createRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(createdRole);
        Assert.StartsWith("custom_", createdRole!.Code, StringComparison.Ordinal);
        Assert.False(createdRole.IsSystem);
        Assert.Single(createdRole.PermissionCodes);

        var createMembership = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-custom-role-user",
                role = createdRole.Code,
                scopes = new[]
                {
                    new { scopeType = OrganizationScopeTypes.Tenant }
                }
            });
        Assert.Equal(HttpStatusCode.Created, createMembership.StatusCode);
        var membership = await createMembership.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(membership);

        using var member = CreateClient("rbac-custom-role-user", tenantId);
        var initialRead = await member.GetAsync("/api/v1/hospitals");
        var initialCreate = await member.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Must not be created", code = "RBAC-READ-ONLY" });

        Assert.Equal(HttpStatusCode.OK, initialRead.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, initialCreate.StatusCode);

        var updateRole = await admin.PutAsJsonAsync(
            $"/api/v1/tenant/roles/{createdRole.Id:D}",
            new
            {
                name = "Facility Creator",
                description = "Can create or update facility structure but cannot read facility listings.",
                permissionCodes = new[] { TenantPermissions.FacilityWrite },
                reason = "Change the delegated capability to facility maintenance."
            });
        Assert.Equal(HttpStatusCode.OK, updateRole.StatusCode);

        var updatedRead = await member.GetAsync("/api/v1/hospitals");
        var updatedCreate = await member.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Created with persisted role", code = "RBAC-CUSTOM-WRITE" });

        Assert.Equal(HttpStatusCode.Forbidden, updatedRead.StatusCode);
        Assert.Equal(HttpStatusCode.Created, updatedCreate.StatusCode);

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var persistedRole = await db.TenantRoles.AsNoTracking()
            .SingleAsync(value => value.Id == createdRole.Id);
        Assert.Equal("Facility Creator", persistedRole.Name);
        Assert.Equal(2, persistedRole.PermissionsRevision);

        var currentGrants = await db.TenantRolePermissions.AsNoTracking()
            .Where(value => value.RoleId == createdRole.Id)
            .Select(value => value.PermissionCode)
            .ToArrayAsync();
        Assert.Equal(new[] { TenantPermissions.FacilityWrite }, currentGrants);

        var roleAudits = await db.TenantRoleChangeAudits.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantId && value.RoleId == createdRole.Id)
            .OrderBy(value => value.CreatedAtUtc)
            .ToListAsync();
        Assert.Equal(
            new[] { "Created", "PermissionsUpdated" },
            roleAudits.Select(value => value.Action));
        Assert.Equal("rbac-tenant-admin", roleAudits[1].ActorSubject);
        Assert.Equal(string.Empty, roleAudits[0].PreviousName);
        Assert.Equal("Facility Read Only", roleAudits[0].NewName);
        Assert.Equal(string.Empty, roleAudits[0].PreviousDescription);
        Assert.Equal("Can read the facility hierarchy but cannot create or delete it.", roleAudits[0].NewDescription);
        Assert.Equal("Facility Read Only", roleAudits[1].PreviousName);
        Assert.Equal("Facility Creator", roleAudits[1].NewName);
        Assert.Equal("Can read the facility hierarchy but cannot create or delete it.", roleAudits[1].PreviousDescription);
        Assert.Equal("Can create or update facility structure but cannot read facility listings.", roleAudits[1].NewDescription);
        Assert.Equal("Create a restricted role for facility inspection.", roleAudits[0].Reason);
        Assert.Equal("Change the delegated capability to facility maintenance.", roleAudits[1].Reason);

        using var previous = JsonDocument.Parse(roleAudits[1].PreviousPermissionCodesJson);
        using var current = JsonDocument.Parse(roleAudits[1].NewPermissionCodesJson);
        Assert.Equal(
            TenantPermissions.FacilityRead,
            Assert.Single(previous.RootElement.EnumerateArray()).GetString());
        Assert.Equal(
            TenantPermissions.FacilityWrite,
            Assert.Single(current.RootElement.EnumerateArray()).GetString());

        var persistedMembership = await db.TenantMemberships.AsNoTracking()
            .SingleAsync(value => value.Id == membership!.Id);
        Assert.Equal(createdRole.Code, persistedMembership.Role);
    }

    [Fact]
    public async Task HospitalAdmin_CanDelegateClinicianGovernanceThroughAnAuditedCustomRole()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-clinician-governance-admin");

        using var admin = CreateClient("rbac-clinician-governance-admin", tenantId);
        var governedPermissions = new[]
        {
            StaffPermissions.Read,
            StaffPermissions.Manage,
            ClinicianIdentityPermissions.Read,
            ClinicianIdentityPermissions.LinkRequest,
            ClinicianIdentityPermissions.LinkApprove,
            ClinicianIdentityPermissions.CredentialRead,
            ClinicianIdentityPermissions.CredentialManage,
            ClinicianIdentityPermissions.PrivilegeRead,
            ClinicianIdentityPermissions.PrivilegeManage
        };

        var createRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Clinical Governance Reviewer",
                description = "Can administer clinician identity, credential and privilege workflows within staff scope.",
                permissionCodes = governedPermissions,
                reason = "Create a separately assigned role for clinical governance duties."
            });

        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var role = await createRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(role);
        Assert.False(role!.IsSystem);
        Assert.Equal(
            governedPermissions.OrderBy(value => value, StringComparer.Ordinal),
            role.PermissionCodes.OrderBy(value => value, StringComparer.Ordinal));

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var persistedGrants = await db.TenantRolePermissions.AsNoTracking()
            .Where(value => value.TenantId == tenantId && value.RoleId == role.Id)
            .Select(value => value.PermissionCode)
            .OrderBy(value => value)
            .ToArrayAsync();
        Assert.Equal(
            governedPermissions.OrderBy(value => value, StringComparer.Ordinal),
            persistedGrants);

        var audit = await db.TenantRoleChangeAudits.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(value => value.TenantId == tenantId && value.RoleId == role.Id);
        Assert.Equal("Created", audit.Action);
        Assert.Equal("rbac-clinician-governance-admin", audit.ActorSubject);
        Assert.Equal("Create a separately assigned role for clinical governance duties.", audit.Reason);

        // The same tenant-wide HospitalAdmin who configures this governed role
        // must be able to assign it without already holding clinician powers.
        // Two target memberships model the independent requester/reviewer pair.
        var requesterMembershipResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-clinician-governance-requester",
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, requesterMembershipResponse.StatusCode);
        var requesterMembership = await requesterMembershipResponse.Content
            .ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(requesterMembership);

        var reviewerMembershipResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-clinician-governance-reviewer",
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, reviewerMembershipResponse.StatusCode);
        var reviewerMembership = await reviewerMembershipResponse.Content
            .ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(reviewerMembership);

        foreach (var membership in new[] { requesterMembership!, reviewerMembership! })
        {
            var assignment = await admin.PostAsJsonAsync(
                $"/api/v1/tenant/memberships/{membership.Id:D}/role-assignments",
                new
                {
                    roleCode = role.Code,
                    scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } },
                    effectiveFromUtc = (DateTimeOffset?)null,
                    effectiveUntilUtc = (DateTimeOffset?)null,
                    reason = "Assign independent clinician governance access for CI."
                });

            var assignmentBody = await assignment.Content.ReadAsStringAsync();
            Assert.True(
                assignment.StatusCode == HttpStatusCode.Created,
                $"Clinician governance role assignment returned {(int)assignment.StatusCode}: {assignmentBody}");
        }

        // Both membership assignments must succeed independently. The assigned
        // clinician-governance role is intentionally not a tenant-role-catalogue
        // management role, so these users are not expected to list role definitions.
    }

    [Fact]
    public async Task TenantWideHospitalAdmin_CanDelegateBillingPatientIdentityThroughScopedCustomRoleButFacilityViewerCannot()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-billing-identity-admin");
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.FacilityViewer,
            subject: "rbac-billing-identity-facility-viewer");

        using var admin = CreateClient("rbac-billing-identity-admin", tenantId);
        var availablePermissions = await admin.GetFromJsonAsync<PermissionDefinitionResponse[]>(
            "/api/v1/tenant/roles/permissions");
        Assert.NotNull(availablePermissions);
        Assert.Contains(availablePermissions!, permission =>
            permission.Code == BillingPermissions.PatientIdentityRead &&
            permission.Risk == TenantPermissionRisk.Critical);

        var permissionsToDelegate = new[]
        {
            BillingPermissions.InvoiceRead,
            BillingPermissions.PatientIdentityRead
        };
        var createRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Scoped Billing Patient Identity Reader",
                description = "Can read invoice data and the minimum patient identity required by Billing.",
                permissionCodes = permissionsToDelegate,
                reason = "Provision a separately assigned billing identity capability after hospital finance/privacy review."
            });

        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var role = await createRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(role);
        Assert.False(role!.IsSystem);
        Assert.Equal(
            permissionsToDelegate.OrderBy(value => value, StringComparer.Ordinal),
            role.PermissionCodes.OrderBy(value => value, StringComparer.Ordinal));

        var systemRoles = await admin.GetFromJsonAsync<TenantRoleResponse[]>("/api/v1/tenant/roles");
        Assert.NotNull(systemRoles);
        foreach (var baselineRole in systemRoles!.Where(value => value.IsSystem))
        {
            Assert.DoesNotContain(BillingPermissions.PatientIdentityRead, baselineRole.PermissionCodes);
        }

        using var facilityViewer = CreateClient("rbac-billing-identity-facility-viewer", tenantId);
        var unauthorizedRoleCreate = await facilityViewer.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "FacilityViewer Must Not Delegate Billing Identity",
                description = "A membership without membership.manage cannot provision billing patient identity.",
                permissionCodes = permissionsToDelegate,
                reason = "Verify role definitions remain restricted to authorized tenant-wide membership administrators."
            });
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedRoleCreate.StatusCode);

        var hospitalResponse = await admin.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Billing Identity Scope Hospital", code = "RBAC-BILL-ID" });
        Assert.Equal(HttpStatusCode.Created, hospitalResponse.StatusCode);
        using var hospitalJson = await hospitalResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(hospitalJson);
        var hospitalId = hospitalJson!.RootElement.GetProperty("id").GetGuid();

        var departmentResponse = await admin.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/departments",
            new { name = "Billing Identity Scope Department", code = "RBAC-BILL-ID-MED" });
        Assert.Equal(HttpStatusCode.Created, departmentResponse.StatusCode);
        using var departmentJson = await departmentResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(departmentJson);
        var departmentId = departmentJson!.RootElement.GetProperty("id").GetGuid();

        var membershipResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-billing-identity-reader",
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, membershipResponse.StatusCode);
        var membership = await membershipResponse.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(membership);

        var unauthorizedAssignment = await facilityViewer.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}/role-assignments",
            new
            {
                roleCode = role.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Department, hospitalId, departmentId } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "A FacilityViewer cannot assign the separately governed billing identity capability."
            });
        Assert.Equal(HttpStatusCode.Forbidden, unauthorizedAssignment.StatusCode);

        var assignmentResponse = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}/role-assignments",
            new
            {
                roleCode = role.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Department, hospitalId, departmentId } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "Assign billing identity access to one Department after approval."
            });
        var assignmentBody = await assignmentResponse.Content.ReadAsStringAsync();
        Assert.True(
            assignmentResponse.StatusCode == HttpStatusCode.Created,
            $"Billing identity assignment returned {(int)assignmentResponse.StatusCode}: {assignmentBody}");

        using var member = CreateClient("rbac-billing-identity-reader", tenantId);
        using var contexts = await member.GetFromJsonAsync<JsonDocument>(
            "/api/v1/me/tenant-contexts?page=1&pageSize=50");
        Assert.NotNull(contexts);
        var matchingContext = contexts!.RootElement.GetProperty("items")
            .EnumerateArray()
            .Single(value => value.GetProperty("tenantId").GetGuid() == tenantId);
        var effectivePermissions = matchingContext.GetProperty("permissions")
            .EnumerateArray()
            .Select(value => value.GetString())
            .ToArray();
        Assert.Contains(BillingPermissions.InvoiceRead, effectivePermissions);
        Assert.Contains(BillingPermissions.PatientIdentityRead, effectivePermissions);

        using var adminContexts = await admin.GetFromJsonAsync<JsonDocument>(
            "/api/v1/me/tenant-contexts?page=1&pageSize=50");
        Assert.NotNull(adminContexts);
        var adminContext = adminContexts!.RootElement.GetProperty("items")
            .EnumerateArray()
            .Single(value => value.GetProperty("tenantId").GetGuid() == tenantId);
        Assert.DoesNotContain(
            BillingPermissions.PatientIdentityRead,
            adminContext.GetProperty("permissions").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public async Task TenantRoleAdministration_CannotReadOrMutateAnotherTenantsCustomRole()
    {
        factory.ResetDatabase();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantA,
            TenantRoles.HospitalAdmin,
            subject: "rbac-isolation-admin-a");
        await factory.SeedTenantMembershipAsync(
            tenantB,
            TenantRoles.HospitalAdmin,
            subject: "rbac-isolation-admin-b");

        using var adminA = CreateClient("rbac-isolation-admin-a", tenantA);
        using var adminB = CreateClient("rbac-isolation-admin-b", tenantB);

        var createRole = await adminA.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Tenant A Private Role",
                description = "A custom role owned exclusively by tenant A.",
                permissionCodes = new[] { TenantPermissions.FacilityRead },
                reason = "Create a private role for tenant isolation testing."
            });
        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var role = await createRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(role);

        var tenantBRolesResponse = await adminB.GetAsync("/api/v1/tenant/roles");
        Assert.Equal(HttpStatusCode.OK, tenantBRolesResponse.StatusCode);
        var tenantBRoles = await tenantBRolesResponse.Content.ReadFromJsonAsync<TenantRoleResponse[]>();
        Assert.NotNull(tenantBRoles);
        Assert.DoesNotContain(tenantBRoles!, value => value.Id == role!.Id);
        Assert.DoesNotContain(tenantBRoles!, value => value.Code == role!.Code);

        var foreignRoleAssignment = await adminB.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-cross-tenant-role-assignment",
                role = role!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.BadRequest, foreignRoleAssignment.StatusCode);

        var crossTenantUpdate = await adminB.PutAsJsonAsync(
            $"/api/v1/tenant/roles/{role!.Id:D}",
            new
            {
                name = "Attacked Role",
                description = "A cross-tenant update must never be applied.",
                permissionCodes = new[] { TenantPermissions.FacilityWrite },
                reason = "Attempt a cross-tenant role mutation."
            });
        Assert.Equal(HttpStatusCode.NotFound, crossTenantUpdate.StatusCode);

        var crossTenantDeactivate = await adminB.PostAsJsonAsync(
            $"/api/v1/tenant/roles/{role.Id:D}/deactivate",
            new { reason = "Attempt to deactivate another tenant's role." });
        Assert.Equal(HttpStatusCode.NotFound, crossTenantDeactivate.StatusCode);

        var crossTenantReactivate = await adminB.PostAsJsonAsync(
            $"/api/v1/tenant/roles/{role.Id:D}/reactivate",
            new { reason = "Attempt to reactivate another tenant's role." });
        Assert.Equal(HttpStatusCode.NotFound, crossTenantReactivate.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var crossTenantMembershipWasCreated = await db.TenantMemberships.IgnoreQueryFilters()
            .AnyAsync(value =>
                value.TenantId == tenantB &&
                value.Subject == "rbac-cross-tenant-role-assignment");
        Assert.False(crossTenantMembershipWasCreated);

        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantA);
        var persistedRole = await db.TenantRoles.AsNoTracking()
            .SingleAsync(value => value.Id == role.Id);
        Assert.Equal("Tenant A Private Role", persistedRole.Name);
        Assert.True(persistedRole.IsActive);
        Assert.Equal(1, persistedRole.PermissionsRevision);

        var persistedGrants = await db.TenantRolePermissions.AsNoTracking()
            .Where(value => value.RoleId == role.Id)
            .Select(value => value.PermissionCode)
            .ToArrayAsync();
        Assert.Equal(new[] { TenantPermissions.FacilityRead }, persistedGrants);

        var auditActions = await db.TenantRoleChangeAudits.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(value => value.TenantId == tenantA && value.RoleId == role.Id)
            .Select(value => new { value.Action, value.ActorSubject })
            .ToArrayAsync();
        var audit = Assert.Single(auditActions);
        Assert.Equal("Created", audit.Action);
        Assert.Equal("rbac-isolation-admin-a", audit.ActorSubject);
    }

    [Fact]
    public async Task TenantWideHospitalAdmin_CanDelegateTheTwoExplicitIpdRequestPermissions()
        {
            factory.ResetDatabase();
            var tenantId = Guid.NewGuid();
            await factory.SeedTenantMembershipAsync(
                tenantId,
                TenantRoles.HospitalAdmin,
                subject: "rbac-ipd-delegation-admin");
    
            using var admin = CreateClient("rbac-ipd-delegation-admin", tenantId);
            var availablePermissions = await admin.GetFromJsonAsync<PermissionDefinitionResponse[]>(
                "/api/v1/tenant/roles/permissions");
            Assert.NotNull(availablePermissions);
            Assert.Contains(availablePermissions!, permission =>
                permission.Code == InpatientPermissions.AdmissionRequest);
            Assert.Contains(availablePermissions!, permission =>
                permission.Code == InpatientPermissions.AdmissionApprove);
            Assert.DoesNotContain(availablePermissions!, permission =>
                permission.Code == InpatientPermissions.Read);
            Assert.DoesNotContain(availablePermissions!, permission =>
                permission.Code == InpatientPermissions.Admit);
    
            var requesterResponse = await admin.PostAsJsonAsync(
                "/api/v1/tenant/roles",
                new
                {
                    name = "IPD Admission Requester",
                    description = "May submit requests after independent verified-clinician authorization.",
                    permissionCodes = new[] { InpatientPermissions.AdmissionRequest },
                    reason = "Create the explicitly governed IPD requester role."
                });
            Assert.Equal(HttpStatusCode.Created, requesterResponse.StatusCode);
            var requesterRole = await requesterResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
            Assert.NotNull(requesterRole);
            Assert.False(requesterRole!.IsSystem);
            Assert.Equal(
                new[] { InpatientPermissions.AdmissionRequest },
                requesterRole.PermissionCodes);
    
            var coordinatorResponse = await admin.PostAsJsonAsync(
                "/api/v1/tenant/roles",
                new
                {
                    name = "IPD Admission Coordinator",
                    description = "May approve or reject requests at the hospital boundary.",
                    permissionCodes = new[] { InpatientPermissions.AdmissionApprove },
                    reason = "Create the explicitly governed IPD coordinator role."
                });
            Assert.Equal(HttpStatusCode.Created, coordinatorResponse.StatusCode);
            var coordinatorRole = await coordinatorResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
            Assert.NotNull(coordinatorRole);
            Assert.False(coordinatorRole!.IsSystem);
            Assert.Equal(
                new[] { InpatientPermissions.AdmissionApprove },
                coordinatorRole.PermissionCodes);
    
            var requesterMembershipResponse = await admin.PostAsJsonAsync(
                "/api/v1/tenant/memberships",
                new
                {
                    issuer = TestJwtTokenFactory.Issuer,
                    subject = "rbac-ipd-requester-assignment-target",
                    role = TenantRoles.ClinicalUser,
                    scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
                });
            Assert.Equal(HttpStatusCode.Created, requesterMembershipResponse.StatusCode);
            var requesterMembership = await requesterMembershipResponse.Content.ReadFromJsonAsync<TenantMembershipResponse>();
            Assert.NotNull(requesterMembership);
    
            var requesterAssignmentResponse = await admin.PostAsJsonAsync(
                $"/api/v1/tenant/memberships/{requesterMembership!.Id:D}/role-assignments",
                new
                {
                    roleCode = requesterRole!.Code,
                    scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } },
                    effectiveFromUtc = (DateTimeOffset?)null,
                    effectiveUntilUtc = (DateTimeOffset?)null,
                    reason = "Grant the governed admission-request capability to a synthetic clinician."
                });
            Assert.Equal(HttpStatusCode.Created, requesterAssignmentResponse.StatusCode);
    
            var coordinatorMembershipResponse = await admin.PostAsJsonAsync(
                "/api/v1/tenant/memberships",
                new
                {
                    issuer = TestJwtTokenFactory.Issuer,
                    subject = "rbac-ipd-coordinator-assignment-target",
                    role = TenantRoles.FacilityViewer,
                    scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
                });
            Assert.Equal(HttpStatusCode.Created, coordinatorMembershipResponse.StatusCode);
            var coordinatorMembership = await coordinatorMembershipResponse.Content.ReadFromJsonAsync<TenantMembershipResponse>();
            Assert.NotNull(coordinatorMembership);
    
            var coordinatorAssignmentResponse = await admin.PostAsJsonAsync(
                $"/api/v1/tenant/memberships/{coordinatorMembership!.Id:D}/role-assignments",
                new
                {
                    roleCode = coordinatorRole!.Code,
                    scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } },
                    effectiveFromUtc = (DateTimeOffset?)null,
                    effectiveUntilUtc = (DateTimeOffset?)null,
                    reason = "Grant the governed approval capability to a synthetic coordinator."
                });
            Assert.Equal(HttpStatusCode.Created, coordinatorAssignmentResponse.StatusCode);
    
            var roles = await admin.GetFromJsonAsync<TenantRoleResponse[]>("/api/v1/tenant/roles");
            Assert.NotNull(roles);
            foreach (var baselineRoleCode in new[]
            {
                TenantRoles.HospitalAdmin,
                TenantRoles.FacilityManager,
                TenantRoles.FacilityViewer,
                TenantRoles.PatientRegistrar,
                TenantRoles.ClinicalUser
            })
            {
                var baselineRole = Assert.Single(roles!, role =>
                    role.IsSystem && role.Code == baselineRoleCode);
                Assert.DoesNotContain(InpatientPermissions.AdmissionRequest, baselineRole.PermissionCodes);
                Assert.DoesNotContain(InpatientPermissions.AdmissionApprove, baselineRole.PermissionCodes);
            }
        }

    [Fact]
    public async Task TenantRoleAdministration_RejectsIpdGrantsAndHospitalScopedRoleChanges()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-security-admin");

        using var admin = CreateClient("rbac-security-admin", tenantId);
        var ipdRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Unapproved IPD Role",
                description = "This role must not receive an unapproved inpatient permission.",
                permissionCodes = new[] { "inpatient.admit" },
                reason = "Attempt to test the IPD permission gate."
            });
        Assert.Equal(HttpStatusCode.Forbidden, ipdRole.StatusCode);

        var hospitalResponse = await admin.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Scope Boundary Hospital", code = "RBAC-SCOPE" });
        Assert.Equal(HttpStatusCode.Created, hospitalResponse.StatusCode);
        var hospital = await hospitalResponse.Content.ReadFromJsonAsync<HospitalResponse>();
        Assert.NotNull(hospital);

        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospital!.Id)],
            subject: "rbac-hospital-admin");

        using var hospitalAdmin = CreateClient("rbac-hospital-admin", tenantId);
        var createRole = await hospitalAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Hospital Scoped Role",
                description = "A hospital-scoped administrator must not change tenant-wide role definitions.",
                permissionCodes = new[] { TenantPermissions.FacilityRead },
                reason = "This change must be denied outside tenant scope."
            });

        Assert.Equal(HttpStatusCode.Forbidden, createRole.StatusCode);
    }

    [Fact]
    public async Task TenantWideHospitalAdmin_CanCreateAndAssignGovernedPrescriptionRoles()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-prescription-admin");

        using var admin = CreateClient("rbac-prescription-admin", tenantId);
        var availablePermissions = await admin.GetFromJsonAsync<PermissionDefinitionResponse[]>(
            "/api/v1/tenant/roles/permissions");
        Assert.NotNull(availablePermissions);
        var assignableCodes = availablePermissions!.Select(item => item.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var code in new[]
        {
            PrescriptionPermissions.Read,
            PrescriptionPermissions.Manage,
            PrescriptionPermissions.Sign,
            PrescriptionPermissions.Cancel,
            PrescriptionPermissions.CatalogueRead,
            PrescriptionPermissions.CatalogueManage
        })
        {
            Assert.Contains(code, assignableCodes);
        }

        var clinicalRolePermissions = new[]
        {
            PrescriptionPermissions.Read,
            PrescriptionPermissions.Manage,
            PrescriptionPermissions.Sign,
            PrescriptionPermissions.Cancel
        };
        var clinicalRoleResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "OPD Prescription Clinician",
                description = "Department/hospital-scoped prescription operations; signing and cancellation still require verified clinical privileges.",
                permissionCodes = clinicalRolePermissions,
                reason = "Create governed OPD prescription custom role."
            });
        Assert.Equal(HttpStatusCode.Created, clinicalRoleResponse.StatusCode);
        var clinicalRole = await clinicalRoleResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(clinicalRole);
        Assert.False(clinicalRole!.IsSystem);
        Assert.Equal(
            clinicalRolePermissions.OrderBy(code => code, StringComparer.Ordinal),
            clinicalRole.PermissionCodes.OrderBy(code => code, StringComparer.Ordinal));

        var catalogueRolePermissions = new[]
        {
            PrescriptionPermissions.CatalogueRead,
            PrescriptionPermissions.CatalogueManage
        };
        var catalogueRoleResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Hospital Medication Catalogue Manager",
                description = "Manages the hospital-owned medication catalogue.",
                permissionCodes = catalogueRolePermissions,
                reason = "Create governed medication catalogue custom role."
            });
        Assert.Equal(HttpStatusCode.Created, catalogueRoleResponse.StatusCode);
        var catalogueRole = await catalogueRoleResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(catalogueRole);
        Assert.False(catalogueRole!.IsSystem);
        Assert.Equal(
            catalogueRolePermissions.OrderBy(code => code, StringComparer.Ordinal),
            catalogueRole.PermissionCodes.OrderBy(code => code, StringComparer.Ordinal));

        var clinicianMembershipResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-prescription-clinician",
                role = TenantRoles.ClinicalUser,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, clinicianMembershipResponse.StatusCode);
        var clinicianMembership = await clinicianMembershipResponse.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(clinicianMembership);

        var assignClinicalRole = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{clinicianMembership!.Id:D}/role-assignments",
            new
            {
                roleCode = clinicalRole!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "Assign the governed clinical prescription role to a synthetic clinician."
            });
        Assert.Equal(HttpStatusCode.Created, assignClinicalRole.StatusCode);

        var pharmacyMembershipResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-prescription-pharmacy",
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, pharmacyMembershipResponse.StatusCode);
        var pharmacyMembership = await pharmacyMembershipResponse.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(pharmacyMembership);

        var assignCatalogueRole = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{pharmacyMembership!.Id:D}/role-assignments",
            new
            {
                roleCode = catalogueRole!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "Assign the governed catalogue role to a synthetic pharmacy user."
            });
        Assert.Equal(HttpStatusCode.Created, assignCatalogueRole.StatusCode);

        var roles = await admin.GetFromJsonAsync<TenantRoleResponse[]>("/api/v1/tenant/roles");
        Assert.NotNull(roles);
        foreach (var baselineRoleCode in new[]
        {
            TenantRoles.HospitalAdmin,
            TenantRoles.FacilityManager,
            TenantRoles.FacilityViewer,
            TenantRoles.PatientRegistrar,
            TenantRoles.ClinicalUser
        })
        {
            var baselineRole = Assert.Single(roles!, role =>
                role.IsSystem && role.Code == baselineRoleCode);
            Assert.DoesNotContain(baselineRole.PermissionCodes, code =>
                clinicalRolePermissions.Contains(code, StringComparer.Ordinal));
            Assert.DoesNotContain(baselineRole.PermissionCodes, code =>
                catalogueRolePermissions.Contains(code, StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task DelegatedMembershipAdministrator_CannotAssignPermissionsBeyondTheirOwnGrantSet()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-root-admin");

        using var rootAdmin = CreateClient("rbac-root-admin", tenantId);
        var createDelegatedRole = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Membership Delegator",
                description = "May manage memberships but cannot grant operational permissions.",
                permissionCodes = new[] { TenantPermissions.MembershipManage },
                reason = "Create a least-privilege membership administrator."
            });
        Assert.Equal(HttpStatusCode.Created, createDelegatedRole.StatusCode);
        var delegatedRole = await createDelegatedRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(delegatedRole);

        var createDelegatedMembership = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-delegated-admin",
                role = delegatedRole!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, createDelegatedMembership.StatusCode);

        using var delegatedAdmin = CreateClient("rbac-delegated-admin", tenantId);
        var availablePermissions = await delegatedAdmin.GetFromJsonAsync<PermissionDefinitionResponse[]>(
            "/api/v1/tenant/roles/permissions");
        Assert.NotNull(availablePermissions);
        var delegatedPermission = Assert.Single(availablePermissions!);
        Assert.Equal(TenantPermissions.MembershipManage, delegatedPermission.Code);
        foreach (var prescriptionPermission in new[]
        {
            PrescriptionPermissions.Read,
            PrescriptionPermissions.Manage,
            PrescriptionPermissions.Sign,
            PrescriptionPermissions.Cancel,
            PrescriptionPermissions.CatalogueRead,
            PrescriptionPermissions.CatalogueManage
        })
        {
            Assert.DoesNotContain(availablePermissions!, permission =>
                permission.Code == prescriptionPermission);
        }

        var prescriptionRoleResponse = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Governed Prescription Role",
                description = "A role to verify restricted delegation.",
                permissionCodes = new[] { PrescriptionPermissions.Sign },
                reason = "Create a prescription role before testing restricted assignment."
            });
        Assert.Equal(HttpStatusCode.Created, prescriptionRoleResponse.StatusCode);
        var prescriptionRole = await prescriptionRoleResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(prescriptionRole);

        var prescriptionTargetResponse = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-prescription-restricted-target",
                role = TenantRoles.ClinicalUser,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, prescriptionTargetResponse.StatusCode);
        var prescriptionTarget = await prescriptionTargetResponse.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(prescriptionTarget);

        var createPrescriptionRoleAttempt = await delegatedAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Restricted Prescription Role",
                description = "A restricted delegator cannot create a role with prescription grants.",
                permissionCodes = new[] { PrescriptionPermissions.Sign },
                reason = "Verify restricted prescription role creation is denied."
            });
        Assert.Equal(HttpStatusCode.Forbidden, createPrescriptionRoleAttempt.StatusCode);

        var assignPrescriptionRoleAttempt = await delegatedAdmin.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{prescriptionTarget!.Id:D}/role-assignments",
            new
            {
                roleCode = prescriptionRole!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "A restricted delegator must not assign prescription capabilities."
            });
        Assert.Equal(HttpStatusCode.Forbidden, assignPrescriptionRoleAttempt.StatusCode);

        var escalationAttempt = await delegatedAdmin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-escalation-target",
                role = TenantRoles.FacilityManager,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });

        Assert.Equal(HttpStatusCode.Forbidden, escalationAttempt.StatusCode);

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        Assert.False(await db.TenantMemberships.AnyAsync(
            value => value.Subject == "rbac-escalation-target"));
    }

    [Fact]
    public async Task SystemRolesCannotBeChanged_AndCustomRoleCannotBeDeactivatedWhileAssigned()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-lifecycle-admin");

        using var admin = CreateClient("rbac-lifecycle-admin", tenantId);
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var systemRole = await db.TenantRoles.AsNoTracking()
            .SingleAsync(value => value.TenantId == tenantId && value.Code == TenantRoles.HospitalAdmin);
        var systemUpdate = await admin.PutAsJsonAsync(
            $"/api/v1/tenant/roles/{systemRole.Id:D}",
            new
            {
                name = "Overwritten System Administrator",
                description = "System roles must remain immutable.",
                permissionCodes = new[] { TenantPermissions.FacilityRead },
                reason = "Verify the system role immutability boundary."
            });
        Assert.Equal(HttpStatusCode.Conflict, systemUpdate.StatusCode);

        var createRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Temporary Facility Viewer",
                description = "Temporary custom role for lifecycle verification.",
                permissionCodes = new[] { TenantPermissions.FacilityRead },
                reason = "Create a temporary role for assignment lifecycle testing."
            });
        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var role = await createRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(role);

        var createMembership = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-temporary-user",
                role = role!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, createMembership.StatusCode);
        var membership = await createMembership.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(membership);

        var deniedDeactivation = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/roles/{role.Id:D}/deactivate",
            new { reason = "Deactivate this role while a member is still active." });
        Assert.Equal(HttpStatusCode.Conflict, deniedDeactivation.StatusCode);

        var deactivateMembership = await admin.PostAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivateMembership.StatusCode);

        var deactivateRole = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/roles/{role.Id:D}/deactivate",
            new { reason = "Retire this custom role after its membership was deactivated." });
        Assert.Equal(HttpStatusCode.OK, deactivateRole.StatusCode);
    }


    [Fact]
    public async Task MembershipCannotBeReactivatedWhileItsCustomRoleIsInactive()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-reactivation-admin");

        using var admin = CreateClient("rbac-reactivation-admin", tenantId);
        var createRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Temporary Reactivation Role",
                description = "Used to verify membership and role lifecycle ordering.",
                permissionCodes = new[] { TenantPermissions.FacilityRead },
                reason = "Create a role for the reactivation lifecycle test."
            });
        Assert.Equal(HttpStatusCode.Created, createRole.StatusCode);
        var role = await createRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(role);

        var createMembership = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-reactivation-target",
                role = role!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, createMembership.StatusCode);
        var membership = await createMembership.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(membership);

        var deactivateMembership = await admin.PostAsync(
            $"/api/v1/tenant/memberships/{membership!.Id:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivateMembership.StatusCode);

        var deactivateRole = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/roles/{role.Id:D}/deactivate",
            new { reason = "Retire the role while no active membership uses it." });
        Assert.Equal(HttpStatusCode.OK, deactivateRole.StatusCode);

        var blockedReactivation = await admin.PostAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/reactivate",
            content: null);
        Assert.Equal(HttpStatusCode.BadRequest, blockedReactivation.StatusCode);

        var reactivateRole = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/roles/{role.Id:D}/reactivate",
            new { reason = "Restore the role before restoring its membership." });
        Assert.Equal(HttpStatusCode.OK, reactivateRole.StatusCode);

        var reactivateMembership = await admin.PostAsync(
            $"/api/v1/tenant/memberships/{membership.Id:D}/reactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, reactivateMembership.StatusCode);

        using var member = CreateClient("rbac-reactivation-target", tenantId);
        var authorizedRead = await member.GetAsync("/api/v1/hospitals");
        Assert.Equal(HttpStatusCode.OK, authorizedRead.StatusCode);
    }


    [Fact]
    public async Task MembershipReactivation_RejectsGrantsOutsideTheActorsCurrentDelegation()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "rbac-reactivation-root");

        using var rootAdmin = CreateClient("rbac-reactivation-root", tenantId);
        var createDormantRole = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Dormant Membership Manager",
                description = "Initially grants membership management only.",
                permissionCodes = new[] { TenantPermissions.MembershipManage },
                reason = "Create a role for testing reactivation delegation."
            });
        Assert.Equal(HttpStatusCode.Created, createDormantRole.StatusCode);
        var dormantRole = await createDormantRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(dormantRole);

        var createTarget = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-reactivation-delegation-target",
                role = dormantRole!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, createTarget.StatusCode);
        var target = await createTarget.Content.ReadFromJsonAsync<TenantMembershipResponse>();
        Assert.NotNull(target);

        var deactivateTarget = await rootAdmin.PostAsync(
            $"/api/v1/tenant/memberships/{target!.Id:D}/deactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, deactivateTarget.StatusCode);

        var createDelegateRole = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Restricted Membership Delegate",
                description = "Can manage memberships but cannot grant facility access.",
                permissionCodes = new[] { TenantPermissions.MembershipManage },
                reason = "Create a restricted administrator for the delegation test."
            });
        Assert.Equal(HttpStatusCode.Created, createDelegateRole.StatusCode);
        var delegateRole = await createDelegateRole.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(delegateRole);

        var createDelegate = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "rbac-reactivation-delegate",
                role = delegateRole!.Code,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, createDelegate.StatusCode);

        var expandDormantRole = await rootAdmin.PutAsJsonAsync(
            $"/api/v1/tenant/roles/{dormantRole.Id:D}",
            new
            {
                name = "Dormant Membership Manager",
                description = "Now also grants facility read access.",
                permissionCodes = new[]
                {
                    TenantPermissions.MembershipManage,
                    TenantPermissions.FacilityRead
                },
                reason = "Verify reactivation checks the current persisted grants."
            });
        Assert.Equal(HttpStatusCode.OK, expandDormantRole.StatusCode);

        using var delegatedAdmin = CreateClient("rbac-reactivation-delegate", tenantId);
        var deniedReactivation = await delegatedAdmin.PostAsync(
            $"/api/v1/tenant/memberships/{target.Id:D}/reactivate",
            content: null);
        Assert.Equal(HttpStatusCode.Forbidden, deniedReactivation.StatusCode);

        var allowedReactivation = await rootAdmin.PostAsync(
            $"/api/v1/tenant/memberships/{target.Id:D}/reactivate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, allowedReactivation.StatusCode);
    }

    [Fact]
    public async Task TenantRoleAdministration_RequiresTenantScopeOnTheSameRoleAssignment()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        const string subject = "rbac-legacy-tenant-scope";

        // Preserve the broad legacy membership scope while narrowing the new
        // role-assignment snapshot to one Hospital. The old route policy still
        // admits the request, but role-definition administration must fail
        // because membership.manage has no Tenant scope on that assignment.
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: subject);

        Guid hospitalId;
        using (var setupScope = factory.Services.CreateScope())
        {
            setupScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var setupDb = setupScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var hospital = new Hospital
            {
                Name = "Role Assignment Scope Hospital",
                Code = $"ROLE-{Guid.NewGuid():N}"[..10]
            };
            setupDb.Hospitals.Add(hospital);
            await setupDb.SaveChangesAsync();
            hospitalId = hospital.Id;

            var membership = await setupDb.TenantMemberships
                .Include(value => value.Scopes)
                .SingleAsync(value => value.TenantId == tenantId && value.Subject == subject);
            Assert.Contains(membership.Scopes, value =>
                value.ScopeType == OrganizationScopeTypes.Tenant);

            var assignment = await setupDb.MembershipRoleAssignments
                .Include(value => value.Scopes)
                .SingleAsync(value =>
                    value.TenantId == tenantId &&
                    value.MembershipId == membership.Id &&
                    value.Status == MembershipRoleAssignmentStatuses.Active);
            setupDb.MembershipRoleAssignmentScopes.RemoveRange(assignment.Scopes.ToArray());
            await setupDb.SaveChangesAsync();
            setupDb.MembershipRoleAssignmentScopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = assignment.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalId
            });
            await setupDb.SaveChangesAsync();
        }

        using var admin = CreateClient(subject, tenantId);

        var assignablePermissionsResponse = await admin.GetAsync("/api/v1/tenant/roles/permissions");
        Assert.Equal(HttpStatusCode.OK, assignablePermissionsResponse.StatusCode);
        var assignablePermissions =
            await assignablePermissionsResponse.Content.ReadFromJsonAsync<PermissionDefinitionResponse[]>();
        Assert.NotNull(assignablePermissions);
        Assert.Empty(assignablePermissions!);

        var rolesResponse = await admin.GetAsync("/api/v1/tenant/roles");
        Assert.Equal(HttpStatusCode.OK, rolesResponse.StatusCode);
        var roles = await rolesResponse.Content.ReadFromJsonAsync<TenantRoleResponse[]>();
        Assert.NotNull(roles);
        Assert.Empty(roles!);

        var createRole = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Unauthorized Hospital Role",
                description = "A Hospital-scoped assignment cannot manage tenant-wide role definitions.",
                permissionCodes = new[] { TenantPermissions.FacilityRead },
                reason = "Verify the role-definition tenant scope cannot be borrowed from legacy membership."
            });
        Assert.Equal(HttpStatusCode.Forbidden, createRole.StatusCode);

        using var verificationScope = factory.Services.CreateScope();
        verificationScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        Assert.Empty(await verificationDb.TenantRoles.AsNoTracking()
            .Where(value => value.TenantId == tenantId && !value.IsSystem)
            .ToListAsync());

        var legacyMembershipScopes = await verificationDb.TenantMembershipScopes.AsNoTracking()
            .Where(value => value.TenantId == tenantId)
            .ToListAsync();
        Assert.Contains(legacyMembershipScopes, value =>
            value.ScopeType == OrganizationScopeTypes.Tenant);
    }

    [Fact]
    public async Task DelegatedRolePermissions_CannotBeCombinedAcrossSeparateTenantAssignments()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        const string rootSubject = "rbac-split-delegation-root";
        const string delegateSubject = "rbac-split-delegation-user";

        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: rootSubject);
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Tenant)],
            subject: delegateSubject);

        using var rootAdmin = CreateClient(rootSubject, tenantId);
        var membershipManagerResponse = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Membership Delegator",
                description = "Has only membership management authority.",
                permissionCodes = new[] { TenantPermissions.MembershipManage },
                reason = "Create an isolated membership delegation grant."
            });
        Assert.Equal(HttpStatusCode.Created, membershipManagerResponse.StatusCode);
        var membershipManagerRole =
            await membershipManagerResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(membershipManagerRole);

        var facilityReaderResponse = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Membership and Facility Reader",
                description = "Has membership management and facility read authority on this assignment.",
                permissionCodes = new[] { TenantPermissions.MembershipManage, TenantPermissions.FacilityRead },
                reason = "Create a membership and facility read assignment."
            });
        Assert.Equal(HttpStatusCode.Created, facilityReaderResponse.StatusCode);
        var facilityReaderRole =
            await facilityReaderResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(facilityReaderRole);

        var patientReaderResponse = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Membership and Patient Reader",
                description = "Has membership management and patient read authority on this assignment.",
                permissionCodes = new[] { TenantPermissions.MembershipManage, PatientPermissions.Read },
                reason = "Create a separate membership and patient read assignment."
            });
        Assert.Equal(HttpStatusCode.Created, patientReaderResponse.StatusCode);
        var patientReaderRole =
            await patientReaderResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(patientReaderRole);

        var combinedReaderResponse = await rootAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Combined Facility and Patient Reader",
                description = "A role with two independently delegable permissions.",
                permissionCodes = new[] { TenantPermissions.FacilityRead, PatientPermissions.Read },
                reason = "Create a combined role to verify visibility requires the complete permission set."
            });
        Assert.Equal(HttpStatusCode.Created, combinedReaderResponse.StatusCode);
        var combinedReaderRole =
            await combinedReaderResponse.Content.ReadFromJsonAsync<TenantRoleResponse>();
        Assert.NotNull(combinedReaderRole);

        using (var scope = factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var membership = await db.TenantMemberships
                .SingleAsync(value => value.TenantId == tenantId && value.Subject == delegateSubject);
            var previousAssignment = await db.MembershipRoleAssignments
                .SingleAsync(value =>
                    value.TenantId == tenantId &&
                    value.MembershipId == membership.Id &&
                    value.Status == MembershipRoleAssignmentStatuses.Active);
            previousAssignment.Status = MembershipRoleAssignmentStatuses.Revoked;
            previousAssignment.EffectiveUntilUtc = DateTimeOffset.UtcNow;

            var membershipManagerAssignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = membershipManagerRole!.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Separate membership.manage assignment"
            };
            membershipManagerAssignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = membershipManagerAssignment.Id,
                ScopeType = OrganizationScopeTypes.Tenant
            });

            var facilityReadAssignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = facilityReaderRole!.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Separate facility.read assignment"
            };
            facilityReadAssignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = facilityReadAssignment.Id,
                ScopeType = OrganizationScopeTypes.Tenant
            });

            var patientReadAssignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = patientReaderRole!.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Separate patient.read assignment"
            };
            patientReadAssignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = patientReadAssignment.Id,
                ScopeType = OrganizationScopeTypes.Tenant
            });

            db.MembershipRoleAssignments.AddRange(
                membershipManagerAssignment,
                facilityReadAssignment,
                patientReadAssignment);
            await db.SaveChangesAsync();
        }

        using var delegatedAdmin = CreateClient(delegateSubject, tenantId);
        var availablePermissions = await delegatedAdmin.GetFromJsonAsync<PermissionDefinitionResponse[]>(
            "/api/v1/tenant/roles/permissions");
        Assert.NotNull(availablePermissions);
        Assert.Contains(availablePermissions!, permission =>
            permission.Code == TenantPermissions.MembershipManage);
        Assert.Contains(availablePermissions!, permission =>
            permission.Code == TenantPermissions.FacilityRead);
        Assert.Contains(availablePermissions!, permission =>
            permission.Code == PatientPermissions.Read);
        Assert.DoesNotContain(availablePermissions!, permission =>
            permission.Code == InpatientPermissions.AdmissionRequest);
        Assert.DoesNotContain(availablePermissions!, permission =>
            permission.Code == InpatientPermissions.AdmissionApprove);

        var visibleRoles = await delegatedAdmin.GetFromJsonAsync<TenantRoleResponse[]>(
            "/api/v1/tenant/roles");
        Assert.NotNull(visibleRoles);
        Assert.DoesNotContain(visibleRoles!, role => role.Id == combinedReaderRole!.Id);

        // Legacy membership claims expose both permissions, so the request
        // reaches the service. Each active Tenant-scoped assignment carries
        // membership.manage and only one additional permission. The requested
        // combination must be rejected because no single assignment carries
        // membership.manage, facility.read and patient.read together.
        var escalationAttempt = await delegatedAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Cross Assignment Escalation",
                description = "Must not combine permissions from distinct assignments.",
                permissionCodes = new[] { TenantPermissions.FacilityRead, PatientPermissions.Read },
                reason = "Attempt to combine facility.read and patient.read from separate assignments."
            });
        Assert.Equal(HttpStatusCode.Forbidden, escalationAttempt.StatusCode);

        using var verificationScope = factory.Services.CreateScope();
        verificationScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        Assert.False(await verificationDb.TenantRoles.AsNoTracking().AnyAsync(value =>
            value.TenantId == tenantId && value.Name == "Cross Assignment Escalation"));
    }

    private HttpClient CreateClient(string subject, Guid tenantId)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken(subject: subject));
        client.DefaultRequestHeaders.Add(
            TenantContextMiddleware.HeaderName,
            tenantId.ToString("D"));
        return client;
    }

    private sealed record PermissionDefinitionResponse(
        string Code,
        string Module,
        string Resource,
        string Action,
        string DisplayName,
        string Description,
        TenantPermissionRisk Risk,
        bool IsAssignable);

    private sealed record TenantRoleResponse(
        Guid Id,
        string Code,
        string Name,
        string Description,
        bool IsSystem,
        bool IsActive,
        IReadOnlyList<string> PermissionCodes);

    private sealed record TenantMembershipResponse(Guid Id, string Role, bool IsActive);
    private sealed record HospitalResponse(Guid Id, string Name, string? Code);
}
