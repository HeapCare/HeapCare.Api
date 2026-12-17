using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using HeapCare.Api.Middleware;
using HeapCare.Application.Identity;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HeapCare.IntegrationTests;

[Collection("PostgreSQL integration")]
public sealed class TenantInvitationApiTests(FacilityApiFactory factory)
{
    [Fact]
    public async Task CreateInvitation_StoresOnlySecretHashAndIsIdempotent()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "invitation-create-admin");

        using var admin = CreateClient("invitation-create-admin", tenantId);
        var request = new
        {
            invitedEmail = "new.staff@example.test",
            roleAssignments = new[]
            {
                new
                {
                    roleCode = TenantRoles.FacilityViewer,
                    scopes = new[]
                    {
                        new { scopeType = OrganizationScopeTypes.Tenant }
                    },
                    effectiveFromUtc = (DateTimeOffset?)null,
                    effectiveUntilUtc = (DateTimeOffset?)null
                }
            },
            expiresAtUtc = (DateTimeOffset?)null,
            reason = "Invite a facility viewer for onboarding.",
            idempotencyKey = "invitation-create-idempotency-key"
        };

        using var createdResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/invitations", request);
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<TenantInvitationResponse>();
        Assert.NotNull(created);
        Assert.Equal("new.staff@example.test", created!.InvitedEmail);
        Assert.Equal(TenantInvitationStatuses.Pending, created.Status);
        Assert.Equal("NotConfigured", created.DeliveryStatus);
        Assert.Null(created.LocalSecret);
        Assert.Single(created.RoleAssignments);
        Assert.Equal(TenantRoles.FacilityViewer, created.RoleAssignments[0].RoleCode);

        using var retryResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/invitations", request);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        var retried = await retryResponse.Content.ReadFromJsonAsync<TenantInvitationResponse>();
        Assert.NotNull(retried);
        Assert.Equal(created.Id, retried!.Id);
        Assert.Null(retried.LocalSecret);

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var invitation = await db.TenantInvitations
            .Include(value => value.RoleAssignments)
                .ThenInclude(value => value.Scopes)
            .SingleAsync(value => value.TenantId == tenantId && value.Id == created.Id);

        Assert.Equal(64, invitation.SecretHash.Length);
        Assert.DoesNotContain(invitation.InvitedEmail, invitation.SecretHash, StringComparison.Ordinal);
        Assert.Equal(64, invitation.RequestFingerprint.Length);
        Assert.Equal("invitation-create-idempotency-key", invitation.IdempotencyKey);
        var requestedRole = Assert.Single(invitation.RoleAssignments);
        Assert.Equal(TenantInvitationStatuses.Pending, invitation.Status);
        Assert.NotEqual(Guid.Empty, requestedRole.RoleId);

        var audits = await db.TenantInvitationAudits
            .Where(value => value.TenantId == tenantId && value.InvitationId == invitation.Id)
            .ToArrayAsync();
        var audit = Assert.Single(audits);
        Assert.Equal("Created", audit.Action);
        Assert.Equal(string.Empty, audit.PreviousStatus);
        Assert.Equal(TenantInvitationStatuses.Pending, audit.NewStatus);
        Assert.Equal("invitation-create-admin", audit.ActorSubject);
        Assert.Equal("Invite a facility viewer for onboarding.", audit.Reason);

        var originalHash = invitation.SecretHash;
        using var resendResponse = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/invitations/{created.Id:D}/resend",
            new { reason = "Resend the invitation after confirming the email address." });
        Assert.Equal(HttpStatusCode.OK, resendResponse.StatusCode);
        var resent = await resendResponse.Content.ReadFromJsonAsync<TenantInvitationResponse>();
        Assert.NotNull(resent);
        Assert.Equal(TenantInvitationStatuses.Pending, resent!.Status);
        Assert.Equal("NotConfigured", resent.DeliveryStatus);
        Assert.Null(resent.LocalSecret);

        using var verifyResendScope = factory.Services.CreateScope();
        verifyResendScope.ServiceProvider.GetRequiredService<ITenantContext>().SetTenant(tenantId);
        var verifyResendDb = verifyResendScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var afterResend = await verifyResendDb.TenantInvitations
            .SingleAsync(value => value.TenantId == tenantId && value.Id == created.Id);
        Assert.NotEqual(originalHash, afterResend.SecretHash);
        Assert.Equal("Invite a facility viewer for onboarding.", afterResend.Reason);

        using var revokeResponse = await admin.PostAsJsonAsync(
            $"/api/v1/tenant/invitations/{created.Id:D}/revoke",
            new { reason = "The invitation is no longer required." });
        Assert.Equal(HttpStatusCode.OK, revokeResponse.StatusCode);
        var revoked = await revokeResponse.Content.ReadFromJsonAsync<TenantInvitationResponse>();
        Assert.NotNull(revoked);
        Assert.Equal(TenantInvitationStatuses.Revoked, revoked!.Status);

        var lifecycleHistory = await verifyResendDb.TenantInvitationAudits
            .Where(value => value.TenantId == tenantId && value.InvitationId == created.Id)
            .OrderBy(value => value.CreatedAtUtc)
            .ToArrayAsync();
        Assert.Equal(new[] { "Created", "Resent", "Revoked" }, lifecycleHistory.Select(value => value.Action));
        Assert.Equal("Resend the invitation after confirming the email address.", lifecycleHistory[1].Reason);
        Assert.Equal("The invitation is no longer required.", lifecycleHistory[2].Reason);
        Assert.Equal(new[]
        {
            string.Empty,
            TenantInvitationStatuses.Pending,
            TenantInvitationStatuses.Pending
        }, lifecycleHistory.Select(value => value.PreviousStatus));
        Assert.Equal(new[]
        {
            TenantInvitationStatuses.Pending,
            TenantInvitationStatuses.Pending,
            TenantInvitationStatuses.Revoked
        }, lifecycleHistory.Select(value => value.NewStatus));
    }

    [Fact]
    public async Task AcceptInvitation_RequiresVerifiedMatchingEmailAndCreatesOneMembershipAndAssignment()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.HospitalAdmin,
            subject: "invitation-accept-admin");

        const string invitedEmail = "accepted.staff@example.test";
        const string subject = "invitation-accept-user";
        const string secret = "A1b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q7r8S9t0U1v";
        Guid invitationId;
        Guid requestedRoleId;

        using (var scope = factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var role = await db.TenantRoles.SingleAsync(
                value => value.TenantId == tenantId && value.Code == TenantRoles.FacilityViewer);
            requestedRoleId = role.Id;

            var invitation = new TenantInvitation
            {
                TenantId = tenantId,
                InvitedEmail = invitedEmail,
                SecretHash = Convert.ToHexString(
                    SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant(),
                RequestFingerprint = new string('a', 64),
                Status = TenantInvitationStatuses.Pending,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(2),
                CreatedByIssuer = TestJwtTokenFactory.Issuer,
                CreatedBySubject = "invitation-accept-admin",
                Reason = "Invite the staff member to the tenant."
            };

            var requestedRole = new TenantInvitationRoleAssignment
            {
                TenantId = tenantId,
                InvitationId = invitation.Id,
                RoleId = role.Id,
                PermissionsRevision = role.PermissionsRevision,
                EffectiveFromUtc = DateTimeOffset.UtcNow,
                Reason = "Approved FacilityViewer assignment."
            };
            requestedRole.Scopes.Add(new TenantInvitationRoleAssignmentScope
            {
                TenantId = tenantId,
                InvitationRoleAssignmentId = requestedRole.Id,
                ScopeType = OrganizationScopeTypes.Tenant
            });
            invitation.RoleAssignments.Add(requestedRole);
            db.TenantInvitations.Add(invitation);
            invitationId = invitation.Id;
            await db.SaveChangesAsync();
        }

        using var unverifiedClient = CreateClient(
            subject,
            claims:
            [
                new Claim("email", invitedEmail),
                new Claim("email_verified", "false")
            ]);
        using var unverifiedResponse = await unverifiedClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { secret });
        Assert.Equal(HttpStatusCode.Forbidden, unverifiedResponse.StatusCode);

        using var mismatchedClient = CreateClient(
            subject,
            claims:
            [
                new Claim("email", "somebody-else@example.test"),
                new Claim("email_verified", "true")
            ]);
        using var mismatchedResponse = await mismatchedClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { secret });
        Assert.Equal(HttpStatusCode.Forbidden, mismatchedResponse.StatusCode);

        using var duplicateEmailClaimsClient = CreateClient(
            subject,
            claims:
            [
                new Claim("email", invitedEmail),
                new Claim("email", "another@example.test"),
                new Claim("email_verified", "true")
            ]);
        using var duplicateEmailResponse = await duplicateEmailClaimsClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { secret });
        Assert.Equal(HttpStatusCode.Forbidden, duplicateEmailResponse.StatusCode);

        using var validClient = CreateClient(
            subject,
            claims:
            [
                new Claim("email", invitedEmail),
                new Claim("email_verified", "true")
            ]);
        using var acceptedResponse = await validClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { secret });
        Assert.Equal(HttpStatusCode.Created, acceptedResponse.StatusCode);
        var accepted = await acceptedResponse.Content.ReadFromJsonAsync<TenantInvitationAcceptanceResponse>();
        Assert.NotNull(accepted);
        Assert.Equal(invitationId, accepted!.InvitationId);
        Assert.Equal(tenantId, accepted.TenantId);
        Assert.True(accepted.MembershipCreated);
        Assert.Equal(new[] { TenantRoles.FacilityViewer }, accepted.AssignedRoles);

        using var reusedResponse = await validClient.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { secret });
        Assert.Equal(HttpStatusCode.Conflict, reusedResponse.StatusCode);

        using var verificationScope = factory.Services.CreateScope();
        var verificationTenantContext = verificationScope.ServiceProvider.GetRequiredService<ITenantContext>();
        verificationTenantContext.SetTenant(tenantId);
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();

        var memberships = await verificationDb.TenantMemberships.IgnoreQueryFilters()
            .Where(value => value.TenantId == tenantId &&
                            value.Issuer == TestJwtTokenFactory.Issuer &&
                            value.Subject == subject)
            .ToArrayAsync();
        var membership = Assert.Single(memberships);
        Assert.Equal(TenantRoles.FacilityViewer, membership.Role);
        Assert.True(membership.IsActive);
        var assignments = await verificationDb.MembershipRoleAssignments
            .IgnoreQueryFilters()
            .Include(value => value.Scopes)
            .Where(value => value.TenantId == tenantId && value.MembershipId == membership.Id)
            .ToArrayAsync();
        var assignment = Assert.Single(assignments);
        Assert.Equal(requestedRoleId, assignment.RoleId);
        Assert.Equal(MembershipRoleAssignmentStatuses.Active, assignment.Status);
        Assert.Equal(
            new[] { OrganizationScopeTypes.Tenant },
            assignment.Scopes.Select(value => value.ScopeType));

        var persistedInvitation = await verificationDb.TenantInvitations
            .SingleAsync(value => value.TenantId == tenantId && value.Id == invitationId);
        Assert.Equal(TenantInvitationStatuses.Accepted, persistedInvitation.Status);
        Assert.Equal(TestJwtTokenFactory.Issuer, persistedInvitation.AcceptedByIssuer);
        Assert.Equal(subject, persistedInvitation.AcceptedBySubject);
        Assert.NotNull(persistedInvitation.AcceptedAtUtc);

        var invitationAudit = await verificationDb.TenantInvitationAudits
            .Where(value => value.TenantId == tenantId && value.InvitationId == invitationId)
            .ToArrayAsync();
        var acceptanceAudit = Assert.Single(invitationAudit);
        Assert.Equal("Accepted", acceptanceAudit.Action);
        Assert.Equal(TenantInvitationStatuses.Pending, acceptanceAudit.PreviousStatus);
        Assert.Equal(TenantInvitationStatuses.Accepted, acceptanceAudit.NewStatus);
        Assert.Equal(subject, acceptanceAudit.ActorSubject);

        var assignmentAudit = await verificationDb.MembershipRoleAssignmentAudits
            .Where(value => value.TenantId == tenantId && value.MembershipId == membership.Id)
            .ToArrayAsync();
        Assert.Contains(assignmentAudit, value => value.Action == "Created" && value.ActorSubject == subject);
    }

    [Fact]
    public async Task TenantAdmin_CanInviteAllowlistedNonClinicalRolesWithinHospitalAndDepartmentScopes()
    {
        factory.ResetDatabase();
        var tenantId = Guid.NewGuid();
        await factory.SeedTenantMembershipAsync(
            tenantId,
            TenantRoles.TenantAdmin,
            subject: "tenant-admin-invitation-delegator");

        using var admin = CreateClient("tenant-admin-invitation-delegator", tenantId);
        using var hospitalResponse = await admin.PostAsJsonAsync(
            "/api/v1/hospitals",
            new { name = "TenantAdmin Invitation Hospital", code = "TENANT-INVITE" });
        Assert.Equal(HttpStatusCode.Created, hospitalResponse.StatusCode);
        var hospital = await hospitalResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var hospitalId = hospital.GetProperty("id").GetGuid();

        using var departmentResponse = await admin.PostAsJsonAsync(
            $"/api/v1/hospitals/{hospitalId:D}/departments",
            new { name = "TenantAdmin Invitation Department", code = "TENANT-INVITE-DEPT" });
        Assert.Equal(HttpStatusCode.Created, departmentResponse.StatusCode);
        var department = await departmentResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var departmentId = department.GetProperty("id").GetGuid();

        using var invitationResponse = await admin.PostAsJsonAsync(
            "/api/v1/tenant/invitations",
            new
            {
                invitedEmail = "tenant-admin-invitee@example.test",
                roleAssignments = new object[]
                {
                    new
                    {
                        roleCode = TenantRoles.FacilityViewer,
                        scopes = new[]
                        {
                            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId }
                        },
                        effectiveFromUtc = (DateTimeOffset?)null,
                        effectiveUntilUtc = (DateTimeOffset?)null
                    },
                    new
                    {
                        roleCode = TenantRoles.FacilityManager,
                        scopes = new[]
                        {
                            new { scopeType = OrganizationScopeTypes.Department, departmentId }
                        },
                        effectiveFromUtc = (DateTimeOffset?)null,
                        effectiveUntilUtc = (DateTimeOffset?)null
                    }
                },
                expiresAtUtc = (DateTimeOffset?)null,
                reason = "Invite an operational user with independent Hospital and Department scopes.",
                idempotencyKey = "tenant-admin-multi-scope-invitation"
            });
        var invitationBody = await invitationResponse.Content.ReadAsStringAsync();
        Assert.True(
            invitationResponse.StatusCode == HttpStatusCode.Created,
            $"TenantAdmin operational invitation returned {(int)invitationResponse.StatusCode}: {invitationBody}");
        var invitation = await invitationResponse.Content.ReadFromJsonAsync<TenantInvitationResponse>();
        Assert.NotNull(invitation);
        Assert.Equal(TenantInvitationStatuses.Pending, invitation!.Status);
        Assert.Contains(invitation.RoleAssignments, value => value.RoleCode == TenantRoles.FacilityViewer &&
            value.Scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId == hospitalId));
        Assert.Contains(invitation.RoleAssignments, value => value.RoleCode == TenantRoles.FacilityManager &&
            value.Scopes.Any(scope => scope.ScopeType == OrganizationScopeTypes.Department && scope.DepartmentId == departmentId));

        using var clinicalInvitation = await admin.PostAsJsonAsync(
            "/api/v1/tenant/invitations",
            new
            {
                invitedEmail = "tenant-admin-clinical-invitee@example.test",
                roleAssignments = new[]
                {
                    new
                    {
                        roleCode = TenantRoles.ClinicalUser,
                        scopes = new[]
                        {
                            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId }
                        },
                        effectiveFromUtc = (DateTimeOffset?)null,
                        effectiveUntilUtc = (DateTimeOffset?)null
                    }
                },
                expiresAtUtc = (DateTimeOffset?)null,
                reason = "The operational administrator must not invite a clinical role.",
                idempotencyKey = "tenant-admin-clinical-invitation-denied"
            });
        Assert.Equal(HttpStatusCode.Forbidden, clinicalInvitation.StatusCode);

        using var tenantWideHospitalAdminInvitation = await admin.PostAsJsonAsync(
            "/api/v1/tenant/invitations",
            new
            {
                invitedEmail = "tenant-admin-broad-invitee@example.test",
                roleAssignments = new[]
                {
                    new
                    {
                        roleCode = TenantRoles.HospitalAdmin,
                        scopes = new[]
                        {
                            new { scopeType = OrganizationScopeTypes.Tenant }
                        },
                        effectiveFromUtc = (DateTimeOffset?)null,
                        effectiveUntilUtc = (DateTimeOffset?)null
                    }
                },
                expiresAtUtc = (DateTimeOffset?)null,
                reason = "A new HospitalAdmin cannot receive tenant-wide scope.",
                idempotencyKey = "tenant-admin-tenant-wide-hospital-admin-denied"
            });
        Assert.Equal(HttpStatusCode.Forbidden, tenantWideHospitalAdminInvitation.StatusCode);

        using var hospitalAdminInvitation = await admin.PostAsJsonAsync(
            "/api/v1/tenant/invitations",
            new
            {
                invitedEmail = "tenant-admin-hospital-admin@example.test",
                roleAssignments = new[]
                {
                    new
                    {
                        roleCode = TenantRoles.HospitalAdmin,
                        scopes = new[]
                        {
                            new { scopeType = OrganizationScopeTypes.Hospital, hospitalId }
                        },
                        effectiveFromUtc = (DateTimeOffset?)null,
                        effectiveUntilUtc = (DateTimeOffset?)null
                    }
                },
                expiresAtUtc = (DateTimeOffset?)null,
                reason = "Delegate a HospitalAdmin to one Hospital.",
                idempotencyKey = "tenant-admin-hospital-admin-one-hospital"
            });
        Assert.Equal(HttpStatusCode.Created, hospitalAdminInvitation.StatusCode);
    }

    [Fact]
    public async Task PlatformOperator_CreatesSinglePendingTenantAdminInvitation_WithoutActivatingTenant()
    {
        factory.ResetDatabase();
        await factory.SeedPlatformOperatorAsync();
        using var platform = CreateClient(TestJwtTokenFactory.Subject);

        using var tenantResponse = await platform.PostAsJsonAsync(
            "/api/v1/platform/tenants",
            new { name = "Initial Admin Invitation Tenant", slug = "initial-admin-invitation-tenant" });
        Assert.Equal(HttpStatusCode.Created, tenantResponse.StatusCode);
        using var tenantDocument = System.Text.Json.JsonDocument.Parse(
            await tenantResponse.Content.ReadAsStringAsync());
        var tenantId = tenantDocument.RootElement.GetProperty("id").GetGuid();

        var request = new
        {
            invitedEmail = "first.admin@example.test",
            expiresAtUtc = (DateTimeOffset?)null,
            reason = "Invite the first tenant administrator through the approved single-use onboarding flow.",
            idempotencyKey = "initial-tenant-admin-invitation"
        };
        using var invitationResponse = await platform.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator-invitations",
            request);
        Assert.Equal(HttpStatusCode.Created, invitationResponse.StatusCode);
        using var invitationDocument = System.Text.Json.JsonDocument.Parse(
            await invitationResponse.Content.ReadAsStringAsync());
        var invitation = invitationDocument.RootElement;
        Assert.Equal(TenantInvitationStatuses.Pending, invitation.GetProperty("status").GetString());
        Assert.Equal("NotConfigured", invitation.GetProperty("deliveryStatus").GetString());
        Assert.Null(invitation.GetProperty("localSecret").GetString());
        var requestedRole = Assert.Single(
            invitation.GetProperty("roleAssignments").EnumerateArray().ToArray());
        Assert.Equal(TenantRoles.TenantAdmin, requestedRole.GetProperty("roleCode").GetString());
        var requestedScope = Assert.Single(
            requestedRole.GetProperty("scopes").EnumerateArray().ToArray());
        Assert.Equal(OrganizationScopeTypes.Tenant, requestedScope.GetProperty("scopeType").GetString());

        using var retryResponse = await platform.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator-invitations",
            request);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        using var retryDocument = System.Text.Json.JsonDocument.Parse(
            await retryResponse.Content.ReadAsStringAsync());
        Assert.Equal(invitation.GetProperty("id").GetGuid(), retryDocument.RootElement.GetProperty("id").GetGuid());
        Assert.Null(retryDocument.RootElement.GetProperty("localSecret").GetString());

        using var duplicateResponse = await platform.PostAsJsonAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/initial-administrator-invitations",
            new
            {
                invitedEmail = "second.admin@example.test",
                expiresAtUtc = (DateTimeOffset?)null,
                reason = "A second bootstrap administrator must be denied while one invitation is pending.",
                idempotencyKey = "second-initial-tenant-admin-invitation"
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        using var activationBeforeAcceptance = await platform.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.Conflict, activationBeforeAcceptance.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
        var persistedTenant = await db.Tenants.IgnoreQueryFilters()
            .SingleAsync(value => value.Id == tenantId);
        Assert.Equal(TenantStatuses.Provisioning, persistedTenant.Status);

        var persistedInvitation = await db.TenantInvitations.IgnoreQueryFilters()
            .Include(value => value.RoleAssignments)
                .ThenInclude(value => value.Scopes)
            .SingleAsync(value => value.TenantId == tenantId);
        Assert.Equal(64, persistedInvitation.SecretHash.Length);
        Assert.DoesNotContain(persistedInvitation.InvitedEmail, persistedInvitation.SecretHash, StringComparison.Ordinal);
        var persistedAssignment = Assert.Single(persistedInvitation.RoleAssignments);
        var persistedTenantScope = Assert.Single(persistedAssignment.Scopes);
        Assert.Equal(OrganizationScopeTypes.Tenant, persistedTenantScope.ScopeType);
        Assert.Null(persistedTenantScope.HospitalId);
        Assert.Null(persistedTenantScope.DepartmentId);

        var role = await db.TenantRoles.IgnoreQueryFilters()
            .SingleAsync(value => value.TenantId == tenantId && value.Id == persistedAssignment.RoleId);
        Assert.Equal(TenantRoles.TenantAdmin, role.Code);
        var invitationAudit = await db.TenantInvitationAudits.IgnoreQueryFilters()
            .SingleAsync(value => value.TenantId == tenantId && value.InvitationId == persistedInvitation.Id);
        Assert.Equal("CreatedInitialAdministrator", invitationAudit.Action);
        Assert.Equal(TestJwtTokenFactory.Subject, invitationAudit.ActorSubject);
        Assert.Equal(request.reason, invitationAudit.Reason);
    }

    [Fact]
    public async Task InitialTenantAdminInvitationAcceptance_CreatesOneTenantScopedAdministratorAndAllowsActivation()
    {
        factory.ResetDatabase();
        await factory.SeedPlatformOperatorAsync();
        var tenantId = Guid.NewGuid();
        using (var seedScope = factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "Provisioning Tenant",
                Slug = $"provisioning-{tenantId:N}",
                Status = TenantStatuses.Provisioning
            });
            await db.SaveChangesAsync();
        }
        await factory.SeedSystemRolesAsync(tenantId);

        const string invitedEmail = "first.admin.accept@example.test";
        const string invitedSubject = "initial-tenant-admin-acceptance";
        const string secret = "A1b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q7r8S9t0U1v";
        Guid invitationId;
        using (var seedScope = factory.Services.CreateScope())
        {
            var tenantContext = seedScope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantId);
            var db = seedScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var role = await db.TenantRoles.SingleAsync(
                value => value.TenantId == tenantId && value.Code == TenantRoles.TenantAdmin);
            var invitation = new TenantInvitation
            {
                TenantId = tenantId,
                InvitedEmail = invitedEmail,
                SecretHash = Convert.ToHexString(
                    SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant(),
                RequestFingerprint = new string('b', 64),
                Status = TenantInvitationStatuses.Pending,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(2),
                CreatedByIssuer = TestJwtTokenFactory.Issuer,
                CreatedBySubject = TestJwtTokenFactory.Subject,
                Reason = "Initial TenantAdmin bootstrap invitation."
            };
            var roleAssignment = new TenantInvitationRoleAssignment
            {
                TenantId = tenantId,
                InvitationId = invitation.Id,
                RoleId = role.Id,
                PermissionsRevision = role.PermissionsRevision,
                EffectiveFromUtc = DateTimeOffset.UtcNow,
                Reason = invitation.Reason
            };
            roleAssignment.Scopes.Add(new TenantInvitationRoleAssignmentScope
            {
                TenantId = tenantId,
                InvitationRoleAssignmentId = roleAssignment.Id,
                ScopeType = OrganizationScopeTypes.Tenant
            });
            invitation.RoleAssignments.Add(roleAssignment);
            db.TenantInvitations.Add(invitation);
            invitationId = invitation.Id;
            await db.SaveChangesAsync();
        }

        using var invitee = CreateClient(
            invitedSubject,
            claims:
            [
                new Claim("email", invitedEmail),
                new Claim("email_verified", "true")
            ]);
        using var acceptedResponse = await invitee.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { secret });
        Assert.Equal(HttpStatusCode.Created, acceptedResponse.StatusCode);
        var accepted = await acceptedResponse.Content.ReadFromJsonAsync<TenantInvitationAcceptanceResponse>();
        Assert.NotNull(accepted);
        Assert.Equal(invitationId, accepted!.InvitationId);
        Assert.Equal(tenantId, accepted.TenantId);
        Assert.True(accepted.MembershipCreated);
        Assert.Equal(new[] { TenantRoles.TenantAdmin }, accepted.AssignedRoles);

        using var reusedResponse = await invitee.PostAsJsonAsync(
            "/api/v1/invitations/accept",
            new { secret });
        Assert.Equal(HttpStatusCode.Conflict, reusedResponse.StatusCode);

        using (var verifyScope = factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<HeapCareDbContext>();
            var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(value => value.Id == tenantId);
            Assert.Equal(TenantStatuses.Provisioning, tenant.Status);

            var memberships = await db.TenantMemberships.IgnoreQueryFilters()
                .Include(value => value.Scopes)
                .Where(value => value.TenantId == tenantId)
                .ToArrayAsync();
            var membership = Assert.Single(memberships);
            Assert.Equal(TenantRoles.TenantAdmin, membership.Role);
            Assert.True(membership.IsActive);
            var membershipScope = Assert.Single(membership.Scopes);
            Assert.Equal(OrganizationScopeTypes.Tenant, membershipScope.ScopeType);

            var roleAssignments = await db.MembershipRoleAssignments.IgnoreQueryFilters()
                .Include(value => value.Scopes)
                .Where(value => value.TenantId == tenantId && value.MembershipId == membership.Id)
                .ToArrayAsync();
            var assignment = Assert.Single(roleAssignments);
            Assert.Equal(MembershipRoleAssignmentStatuses.Active, assignment.Status);
            Assert.Equal(OrganizationScopeTypes.Tenant, Assert.Single(assignment.Scopes).ScopeType);

            var acceptedInvitation = await db.TenantInvitations.IgnoreQueryFilters()
                .SingleAsync(value => value.TenantId == tenantId && value.Id == invitationId);
            Assert.Equal(TenantInvitationStatuses.Accepted, acceptedInvitation.Status);
            Assert.Equal(invitedSubject, acceptedInvitation.AcceptedBySubject);
        }

        using var platform = CreateClient(TestJwtTokenFactory.Subject);
        using var activation = await platform.PostAsync(
            $"/api/v1/platform/tenants/{tenantId:D}/activate",
            content: null);
        Assert.Equal(HttpStatusCode.OK, activation.StatusCode);
    }

    private HttpClient CreateClient(
        string subject,
        Guid? tenantId = null,
        IReadOnlyList<Claim>? claims = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                TestJwtTokenFactory.CreateToken(subject: subject, additionalClaims: claims));
        if (tenantId.HasValue)
        {
            client.DefaultRequestHeaders.Add(
                TenantContextMiddleware.HeaderName,
                tenantId.Value.ToString("D"));
        }

        return client;
    }

    private sealed record TenantInvitationRoleAssignmentResponse(
        string RoleCode,
        DateTimeOffset EffectiveFromUtc,
        DateTimeOffset? EffectiveUntilUtc,
        IReadOnlyList<OrganizationScope> Scopes);

    private sealed record TenantInvitationResponse(
        Guid Id,
        string InvitedEmail,
        string Status,
        DateTimeOffset ExpiresAtUtc,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset? AcceptedAtUtc,
        DateTimeOffset? RevokedAtUtc,
        string Reason,
        IReadOnlyList<TenantInvitationRoleAssignmentResponse> RoleAssignments,
        string? LocalSecret,
        string DeliveryStatus);

    private sealed record TenantInvitationAcceptanceResponse(
        Guid InvitationId,
        Guid TenantId,
        Guid MembershipId,
        bool MembershipCreated,
        IReadOnlyList<string> AssignedRoles,
        DateTimeOffset AcceptedAtUtc);
}
