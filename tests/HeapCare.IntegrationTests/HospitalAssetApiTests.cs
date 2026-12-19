using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HeapCare.Api.Middleware;
using HeapCare.Application.Assets;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class HospitalAssetApiTests
{
    private readonly FacilityApiFactory _factory;

    public HospitalAssetApiTests(FacilityApiFactory factory)
    {
        _factory = factory;
        _factory.ResetDatabase();
    }

    [Fact]
    public async Task HospitalAssets_CrudIsHospitalScopedAndAuditedWithCustomRolePermission()
    {
        var tenantId = Guid.NewGuid();
        var hospitalId = Guid.NewGuid();
        var otherHospitalId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Asset inventory tenant",
                Slug = $"asset-{tenantId:N}",
                Status = TenantStatuses.Active
            });
            db.Hospitals.AddRange(
                new Hospital { Id = hospitalId, TenantId = tenantId, Name = "Asset Hospital", Code = "ASSET" },
                new Hospital { Id = otherHospitalId, TenantId = tenantId, Name = "Other Hospital", Code = "OTHER" });
            await db.SaveChangesAsync();
        }

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            scopes: [new OrganizationScope(OrganizationScopeTypes.Hospital, hospitalId)]);

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var membership = await db.TenantMemberships.SingleAsync(value =>
                value.TenantId == tenantId &&
                value.Issuer == TestJwtTokenFactory.Issuer &&
                value.Subject == TestJwtTokenFactory.Subject);
            var assetRole = new TenantRole
            {
                TenantId = tenantId,
                Code = "AssetInventoryManager",
                Name = "Asset inventory manager",
                Description = "Hospital-scoped asset register access",
                IsSystem = false,
                IsActive = true
            };
            db.TenantRoles.Add(assetRole);
            db.TenantRolePermissions.AddRange(
                new TenantRolePermission { TenantId = tenantId, RoleId = assetRole.Id, PermissionCode = AssetPermissions.Read },
                new TenantRolePermission { TenantId = tenantId, RoleId = assetRole.Id, PermissionCode = AssetPermissions.Manage },
                new TenantRolePermission { TenantId = tenantId, RoleId = assetRole.Id, PermissionCode = AssetPermissions.ServiceRead },
                new TenantRolePermission { TenantId = tenantId, RoleId = assetRole.Id, PermissionCode = AssetPermissions.ServiceRecord });
            var assignment = new MembershipRoleAssignment
            {
                TenantId = tenantId,
                MembershipId = membership.Id,
                RoleId = assetRole.Id,
                Status = MembershipRoleAssignmentStatuses.Active,
                EffectiveFromUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "Explicit asset module integration-test grant"
            };
            assignment.Scopes.Add(new MembershipRoleAssignmentScope
            {
                TenantId = tenantId,
                RoleAssignmentId = assignment.Id,
                ScopeType = OrganizationScopeTypes.Hospital,
                HospitalId = hospitalId
            });
            db.MembershipRoleAssignments.Add(assignment);
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtTokenFactory.CreateToken());
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));

        var collection = $"/api/v1/hospitals/{hospitalId:D}/assets";
        var create = await client.PostAsJsonAsync(collection, new HospitalAssetInput(
            "CT-001", "CT scanner", "Imaging", "Acme", "CT-64", "SER-001",
            new DateOnly(2025, 8, 12), "Radiology", true));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var assetId = created.GetProperty("id").GetGuid();

        var list = await client.GetFromJsonAsync<JsonElement>(collection + "?query=CT-001&page=1&pageSize=10");
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(assetId, list.GetProperty("items")[0].GetProperty("id").GetGuid());

        var update = await client.PutAsJsonAsync(collection + $"/{assetId:D}", new HospitalAssetInput(
            "CT-001", "CT scanner - main", "Imaging", "Acme", "CT-64", "SER-001",
            new DateOnly(2025, 8, 12), "Radiology / Room 2", false));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CT scanner - main", updated.GetProperty("name").GetString());
        Assert.False(updated.GetProperty("isActive").GetBoolean());

        var crossHospital = await client.GetAsync($"/api/v1/hospitals/{otherHospitalId:D}/assets");
        Assert.Equal(HttpStatusCode.NotFound, crossHospital.StatusCode);

        using var auditScope = _factory.Services.CreateScope();
        var auditTenant = auditScope.ServiceProvider.GetRequiredService<ITenantContext>();
        auditTenant.SetTenant(tenantId);
        var auditDb = auditScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var createAudit = await auditDb.AuditEvents.SingleAsync(value =>
            value.TenantId == tenantId && value.Action == "CreateHospitalAsset");
        Assert.Equal(assetId, createAudit.ResourceId);
        Assert.Equal(TestJwtTokenFactory.Issuer, createAudit.ActorIssuer);
        Assert.Equal(TestJwtTokenFactory.Subject, createAudit.ActorSubject);
        Assert.Equal("Succeeded", createAudit.Outcome);
    }

    [Fact]
    public async Task TenantWideHospitalAdmin_CanDelegateAssetPermissionsThroughAnExplicitHospitalScopedCustomRole()
    {
        _factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "asset-delegation-admin");

        using var admin = CreateClient("asset-delegation-admin", tenantId);
        var hospitalAResponse = await admin.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Asset Delegation Hospital A", code = "ASSET-DELEG-A" });
        Assert.Equal(HttpStatusCode.Created, hospitalAResponse.StatusCode);
        var hospitalA = await hospitalAResponse.Content.ReadFromJsonAsync<JsonElement>();
        var hospitalAId = hospitalA.GetProperty("id").GetGuid();

        var hospitalBResponse = await admin.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "Asset Delegation Hospital B", code = "ASSET-DELEG-B" });
        Assert.Equal(HttpStatusCode.Created, hospitalBResponse.StatusCode);
        var hospitalB = await hospitalBResponse.Content.ReadFromJsonAsync<JsonElement>();
        var hospitalBId = hospitalB.GetProperty("id").GetGuid();

        var assignable = await admin.GetFromJsonAsync<JsonElement[]>("/api/v1/tenant/roles/permissions");
        Assert.NotNull(assignable);
        Assert.Contains(assignable!, permission => permission.GetProperty("code").GetString() == AssetPermissions.Read);
        Assert.Contains(assignable!, permission => permission.GetProperty("code").GetString() == AssetPermissions.Manage);
        Assert.Contains(assignable!, permission => permission.GetProperty("code").GetString() == AssetPermissions.ServiceRead);
        Assert.Contains(assignable!, permission => permission.GetProperty("code").GetString() == AssetPermissions.ServiceRecord);

        var roleResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "Hospital Asset Inventory Operator",
                description = "Explicitly delegated hospital asset inventory management.",
                permissionCodes = new[]
                {
                    AssetPermissions.Read, AssetPermissions.Manage,
                    AssetPermissions.ServiceRead, AssetPermissions.ServiceRecord
                },
                reason = "Allow a named operational user to manage the hospital asset inventory and append service history at one hospital."
            });
        Assert.Equal(HttpStatusCode.Created, roleResponse.StatusCode);
        var role = await roleResponse.Content.ReadFromJsonAsync<JsonElement>();
        var roleCode = role.GetProperty("code").GetString();
        Assert.False(string.IsNullOrWhiteSpace(roleCode));

        var membershipResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/memberships",
            new
            {
                issuer = TestJwtTokenFactory.Issuer,
                subject = "asset-inventory-operator",
                role = TenantRoles.FacilityViewer,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Tenant } }
            });
        Assert.Equal(HttpStatusCode.Created, membershipResponse.StatusCode);
        var membership = await membershipResponse.Content.ReadFromJsonAsync<JsonElement>();
        var membershipId = membership.GetProperty("id").GetGuid();

        var assignmentResponse = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/memberships/{membershipId:D}/role-assignments",
            new
            {
                roleCode,
                scopes = new[] { new { scopeType = OrganizationScopeTypes.Hospital, hospitalId = hospitalAId } },
                effectiveFromUtc = (DateTimeOffset?)null,
                effectiveUntilUtc = (DateTimeOffset?)null,
                reason = "Limit asset inventory actions to Hospital A."
            });
        Assert.Equal(HttpStatusCode.Created, assignmentResponse.StatusCode);

        // The HospitalAdmin configured the custom role but must not inherit its asset permissions.
        var adminAssetRead = await admin.GetAsync($"/api/v1/hospitals/{hospitalAId:D}/assets");
        Assert.Equal(HttpStatusCode.Forbidden, adminAssetRead.StatusCode);
        var adminServiceDueRead = await admin.GetAsync(
            $"/api/v1/hospitals/{hospitalAId:D}/assets/service-due");
        Assert.Equal(HttpStatusCode.Forbidden, adminServiceDueRead.StatusCode);

        using var assetOperator = CreateClient("asset-inventory-operator", tenantId);
        var hospitalAAssets = $"/api/v1/hospitals/{hospitalAId:D}/assets";
        var createAsset = await assetOperator.PostAsJsonAsync(
            hospitalAAssets,
            new
            {
                assetTag = "XR-INV-001",
                name = "X-Ray system",
                category = "Radiology",
                manufacturer = "Synthetic Vendor",
                model = "XR-1",
                serialNumber = "SYNTH-XR-001",
                acquiredOn = "2026-01-01",
                location = "Radiology",
                isActive = true
            });
        Assert.Equal(HttpStatusCode.Created, createAsset.StatusCode);

        var searchAssets = await assetOperator.GetFromJsonAsync<JsonElement>(
            hospitalAAssets + "?query=XR-INV-001&page=1&pageSize=10");
        Assert.Equal(1, searchAssets.GetProperty("totalCount").GetInt32());
        Assert.Equal("XR-INV-001", searchAssets.GetProperty("items")[0].GetProperty("assetTag").GetString());

        var crossHospital = await assetOperator.GetAsync($"/api/v1/hospitals/{hospitalBId:D}/assets");
        Assert.Equal(HttpStatusCode.NotFound, crossHospital.StatusCode);

        var assetId = searchAssets.GetProperty("items")[0].GetProperty("id").GetGuid();
        var serviceRecordsUrl = hospitalAAssets + $"/{assetId:D}/service-records";
        var invalidDueDate = await assetOperator.PostAsJsonAsync(serviceRecordsUrl, new
        {
            activityType = "Preventive maintenance",
            referenceNumber = "WO-001",
            providerName = "Synthetic Service Partner",
            performedOn = "2026-06-01",
            nextDueOn = "2026-05-31",
            summary = "Synthetic service-history validation record",
            notes = "Next due date must not precede the performed date."
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidDueDate.StatusCode);

        var createServiceRecord = await assetOperator.PostAsJsonAsync(serviceRecordsUrl, new
        {
            activityType = "Preventive maintenance",
            referenceNumber = "WO-002",
            providerName = "Synthetic Service Partner",
            performedOn = "2026-06-01",
            nextDueOn = "2027-06-01",
            summary = "Synthetic scheduled service completed and recorded.",
            notes = "This is a non-clinical inventory record, not a calibration certificate."
        });
        Assert.Equal(HttpStatusCode.Created, createServiceRecord.StatusCode);
        var serviceRecord = await createServiceRecord.Content.ReadFromJsonAsync<JsonElement>();
        var serviceRecordId = serviceRecord.GetProperty("id").GetGuid();
        Assert.Equal(assetId, serviceRecord.GetProperty("assetId").GetGuid());

        var serviceHistory = await assetOperator.GetFromJsonAsync<JsonElement>(
            serviceRecordsUrl + "?page=1&pageSize=10");
        Assert.Equal(1, serviceHistory.GetProperty("totalCount").GetInt32());
        Assert.Equal(serviceRecordId, serviceHistory.GetProperty("items")[0].GetProperty("id").GetGuid());

        var serviceDueUrl = $"/api/v1/hospitals/{hospitalAId:D}/assets/service-due?page=1&pageSize=10";
        using var firstDueResponse = await assetOperator.GetAsync(serviceDueUrl);
        var firstDueContent = await firstDueResponse.Content.ReadAsStringAsync();
        Assert.True(
            firstDueResponse.IsSuccessStatusCode,
            $"Service-due endpoint returned {(int)firstDueResponse.StatusCode}: {firstDueContent}");
        using var firstDueDocument = JsonDocument.Parse(firstDueContent);
        var firstDuePage = firstDueDocument.RootElement;
        Assert.Equal(1, firstDuePage.GetProperty("totalCount").GetInt32());
        Assert.Equal(assetId, firstDuePage.GetProperty("items")[0].GetProperty("assetId").GetGuid());
        Assert.Equal(serviceRecordId, firstDuePage.GetProperty("items")[0].GetProperty("serviceRecordId").GetGuid());
        Assert.Equal("2027-06-01", firstDuePage.GetProperty("items")[0].GetProperty("nextDueOn").GetString());

        // A later service entry without a next-due date must supersede the previous entry.
        var secondAssetResponse = await assetOperator.PostAsJsonAsync(hospitalAAssets, new
        {
            assetTag = "XR-INV-002",
            name = "Portable X-Ray",
            category = "Radiology",
            manufacturer = "Synthetic Vendor",
            model = "XR-2",
            serialNumber = "SYNTH-XR-002",
            acquiredOn = "2026-02-01",
            location = "Emergency",
            isActive = true
        });
        Assert.Equal(HttpStatusCode.Created, secondAssetResponse.StatusCode);
        var secondAsset = await secondAssetResponse.Content.ReadFromJsonAsync<JsonElement>();
        var secondAssetId = secondAsset.GetProperty("id").GetGuid();
        var secondServiceResponse = await assetOperator.PostAsJsonAsync(
            hospitalAAssets + $"/{secondAssetId:D}/service-records",
            new
            {
                activityType = "Inspection",
                referenceNumber = "WO-003",
                providerName = "Synthetic Service Partner",
                performedOn = "2026-06-01",
                nextDueOn = "2027-03-01",
                summary = "Synthetic inspection entry for due-worklist ordering.",
                notes = (string?)null
            });
        Assert.Equal(HttpStatusCode.Created, secondServiceResponse.StatusCode);

        // The worklist is ordered by the recorded next-due date and paginates the
        // hospital-scoped result set before returning the page.
        var orderedDueFirstPage = await assetOperator.GetFromJsonAsync<JsonElement>(
            $"/api/v1/hospitals/{hospitalAId:D}/assets/service-due?page=1&pageSize=1");
        Assert.Equal(2, orderedDueFirstPage.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, orderedDueFirstPage.GetProperty("page").GetInt32());
        Assert.Equal(1, orderedDueFirstPage.GetProperty("pageSize").GetInt32());
        Assert.Equal(2, orderedDueFirstPage.GetProperty("totalPages").GetInt32());
        Assert.Equal(secondAssetId, orderedDueFirstPage.GetProperty("items")[0].GetProperty("assetId").GetGuid());
        Assert.Equal("2027-03-01", orderedDueFirstPage.GetProperty("items")[0].GetProperty("nextDueOn").GetString());

        var orderedDueSecondPage = await assetOperator.GetFromJsonAsync<JsonElement>(
            $"/api/v1/hospitals/{hospitalAId:D}/assets/service-due?page=2&pageSize=1");
        Assert.Equal(2, orderedDueSecondPage.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, orderedDueSecondPage.GetProperty("page").GetInt32());
        Assert.Equal(assetId, orderedDueSecondPage.GetProperty("items")[0].GetProperty("assetId").GetGuid());
        Assert.Equal("2027-06-01", orderedDueSecondPage.GetProperty("items")[0].GetProperty("nextDueOn").GetString());

        var supersedingRecord = await assetOperator.PostAsJsonAsync(serviceRecordsUrl, new
        {
            activityType = "Corrective maintenance",
            referenceNumber = "WO-004",
            providerName = "Synthetic Service Partner",
            performedOn = "2026-07-01",
            nextDueOn = (string?)null,
            summary = "Latest service entry intentionally has no next-due date.",
            notes = (string?)null
        });
        Assert.Equal(HttpStatusCode.Created, supersedingRecord.StatusCode);

        var duePage = await assetOperator.GetFromJsonAsync<JsonElement>(serviceDueUrl);
        Assert.Equal(1, duePage.GetProperty("totalCount").GetInt32());
        Assert.Equal(secondAssetId, duePage.GetProperty("items")[0].GetProperty("assetId").GetGuid());
        Assert.Equal("2027-03-01", duePage.GetProperty("items")[0].GetProperty("nextDueOn").GetString());

        var crossHospitalDue = await assetOperator.GetAsync(
            $"/api/v1/hospitals/{hospitalBId:D}/assets/service-due");
        Assert.Equal(HttpStatusCode.NotFound, crossHospitalDue.StatusCode);

        var crossHospitalHistory = await assetOperator.GetAsync(
            $"/api/v1/hospitals/{hospitalBId:D}/assets/{assetId:D}/service-records");
        Assert.Equal(HttpStatusCode.NotFound, crossHospitalHistory.StatusCode);

        await _factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.TenantAdmin,
            subject: "asset-tenant-admin");
        using var tenantAdmin = CreateClient("asset-tenant-admin", tenantId);
        var tenantAdminPermissions = await tenantAdmin.GetFromJsonAsync<JsonElement[]>("/api/v1/tenant/roles/permissions");
        Assert.DoesNotContain(tenantAdminPermissions!, permission =>
            permission.GetProperty("code").GetString() is
                AssetPermissions.Read or AssetPermissions.Manage or
                AssetPermissions.ServiceRead or AssetPermissions.ServiceRecord);

        var tenantAdminGrantAttempt = await tenantAdmin.PostAsJsonAsync(
            "/api/v1/tenant/roles",
            new
            {
                name = "TenantAdmin Asset Escalation Attempt",
                description = "TenantAdmin must not self-delegate hospital asset privileges.",
                permissionCodes = new[]
                {
                    AssetPermissions.Read, AssetPermissions.Manage,
                    AssetPermissions.ServiceRead, AssetPermissions.ServiceRecord
                },
                reason = "Verify non-hospital administrator cannot delegate asset inventory or service-history permissions."
            });
        Assert.Equal(HttpStatusCode.Forbidden, tenantAdminGrantAttempt.StatusCode);
    }

    private HttpClient CreateClient(string subject, Guid tenantId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtTokenFactory.CreateToken(subject: subject));
        client.DefaultRequestHeaders.Add(TenantContextMiddleware.HeaderName, tenantId.ToString("D"));
        return client;
    }

}
