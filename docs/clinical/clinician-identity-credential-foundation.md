# Clinician identity and credential foundation — implementation contract

## Context
Tracks HeapCare.Doc#245 / HeapCare.Api#179. Existing StaffProfile and StaffAssignment are operational directory records; UserIdentity is keyed by validated OIDC issuer + subject; TenantMembership and independently scoped MembershipRoleAssignment provide authorization context.

## Safe first increment
This branch is intentionally limited to identity linkage and credential/clinical-privilege metadata foundations. It must not enable clinical signing, diagnosis or prescribing, and must not alter existing role grants.

### Invariants
- Never match or bind accounts by email, display name, staff code, or ProviderDesignation.
- Every link must explicitly reference one existing StaffProfile and one existing UserIdentity and prove tenant ownership through an active TenantMembership.
- A staff profile may not be silently linked to a different identity. Reassignment requires a separately approved, audited workflow; this increment must reject conflicting links.
- OIDC issuer + subject remains the identity key. Email is not stored as a linkage key.
- Linkage does not confer a role, membership, scope, clinical privilege, or authorization permission.
- Credential evidence stores a restricted reference and non-sensitive verification metadata only. Never store document bytes, credential numbers, raw PII, or free-text clinical details in audit logs.
- Clinical privileges are tenant/hospital/department scoped and effective-dated. Pending, expired, suspended, revoked, and not-yet-effective privileges never authorize privileged actions.
- No permissions are added to any existing role. Existing OPD access remains unchanged. IPD stays fail-closed.
- Do not add prescription models, medication catalogues, diagnosis catalogue, pharmacy hand-off, or doctor sign workflows until the clinical owner has approved the policy and data contracts in Doc#245.

## Proposed deliverables
1. A persistence model for staff-to-identity linkage with unique constraints preventing one active staff link from mapping to multiple identities and one identity from mapping to multiple provider profiles within the same tenant.
2. Explicit service contracts for proposing, approving, and revoking the link. Approval must verify the caller has the required staff-management authority on the exact same role assignment and target scope; a separate approval policy is required and stays ungranted by default.
3. Credential evidence metadata references with status, issuer/type, verified-at, valid-from/until, reviewer identity (issuer + subject), and audit attribution. Evidence locator must be a restricted opaque reference, not a URL or document content.
4. Clinical privilege records scoped to Tenant + Hospital + optional Department, explicit capability codes, effective interval, state, reason code, grantor/revoker identity. No implicit inheritance from staff assignment or designation.
5. Read-only administrative APIs behind new dedicated policies; all mutation policies remain ungranted in the system-role catalog until an approved decision.
6. PostgreSQL migrations, model snapshot, audit rules, service tests, API authorization tests, cross-tenant/cross-hospital/scope-borrowing tests, temporal-boundary tests, and migration rehearsal.
7. Documentation of the contract, state transitions, privacy boundaries, and explicit non-goals.

## Required decisions before any runtime capability is enabled
- Which hospital authority can verify professional credentials and grant/revoke clinical privileges.
- Which evidence types and verification sources are accepted; evidence retention and access rules.
- Whether privilege is hospital-wide or department/service-specific for each approved clinical capability.
- Exact clinical capability catalogue and separation between OPD note signing, IPD clinical actions, diagnosis and prescribing.
- Expiry, suspension, emergency override, revocation and historical record access policy.
- Required reviewer separation / dual-control rules and audit retention.

## Validation
- OIDC issuer/subject exact-match; identical email with different subject must not link.
- A staff profile cannot be linked to a user in another tenant.
- One identity with multiple legitimate memberships is handled explicitly, without creating cross-tenant links.
- Inactive membership, inactive staff, expired assignment, scope mismatch, and pending/unverified link all deny.
- Existing non-clinical and clinical role access remains byte-for-byte policy-equivalent; no role grants change.
- Evidence references are opaque and redacted from logs/traces.
- PostgreSQL fresh install, populated upgrade, migration idempotence, model drift, concurrency conflicts and rollback pass.
- Real-Keycloak Local end-to-end coverage uses synthetic identities only.

## Branch status
Implemented as a draft API increment in HeapCare.Api#184. The persistence model, service layer, fail-closed endpoints, generated migrations, and security regression tests are present. This is not a clinical-authority release: no existing roles receive the new permission codes, no clinical-signing action is enabled, and no OPD/IPD authorization path consumes these metadata records.

## API surface delivered in the first increment

All routes are tenant scoped under `/api/v1/staff/{staffId}/clinical`:

| Operation | Route | Dedicated permission |
|---|---|---|
| List identity links | `GET /identity-links` | `clinician.identity.read` |
| Request identity link | `POST /identity-links` | `clinician.identity.link.request` |
| Approve / reject / revoke link | `POST /identity-links/{linkId}/{action}` | `clinician.identity.link.approve` |
| List credential evidence | `GET /credentials` | `clinician.credential.read` |
| Register / review / revoke evidence | `POST /credentials`, `POST /credentials/{evidenceId}/review`, `POST /credentials/{evidenceId}/revoke` | `clinician.credential.manage` |
| List clinical privileges | `GET /privileges` | `clinician.privilege.read` |
| Request / review privilege | `POST /privileges`, `POST /privileges/{privilegeId}/review` | `clinician.privilege.manage` |

The API routes are intentionally **fail-closed**. These new permission codes are not added to the system-role catalogue and no existing role is granted them. In addition, the underlying service requires the existing scoped `staff.read` permission for listing and `staff.manage` for mutations. The caller must cover every assignment attached to the profile; a manager scoped to one department cannot read or change a profile that also has assignments outside that scope.

Credential evidence references are opaque identifiers only: 16–200 ASCII letters, digits, hyphens or underscores. URLs, paths, document content, credential numbers, and raw identity data are not accepted or returned by these APIs. The reviewer timestamp and issuer/subject are recorded for every review. The verifier timestamp/issuer/subject are populated only when the evidence is verified; rejected or revoked evidence is not represented as verified. Only verified evidence can be revoked; revocation clears verification attribution and prevents the evidence from satisfying the verified-and-in-date prerequisite for future privilege activation. The person registering evidence cannot review, verify or revoke it. The person requesting a clinical privilege cannot activate it; activation must be performed by a different validated issuer/subject.

Every review endpoint requires the child record to belong to the staffId in the parent route. A link, credential, or privilege ID from another staff profile returns not found. Denied API attempts and successful changes continue through the existing metadata-only audit middleware. Request/response bodies and credential evidence references are not written to audit records.

## Governed custom-role delegation (API follow-up)

The clinician governance permission codes are now registered in the canonical permission metadata catalogue and are marked assignable through tenant custom roles:

- `clinician.identity.read`
- `clinician.identity.link.request`
- `clinician.identity.link.approve`
- `clinician.credential.read`
- `clinician.credential.manage`
- `clinician.privilege.read`
- `clinician.privilege.manage`

This does **not** grant any of these permissions to an existing system role. The five baseline role grant sets remain unchanged. In particular, a Hospital Administrator does not receive clinician identity, credential verification or clinical privilege permissions merely by holding the HospitalAdmin role.

Delegation is limited to an explicitly created custom role configured by a validated HospitalAdmin whose active assignment includes tenant-wide `membership.manage`. If the custom role also contains ordinary permissions such as `staff.read` or `staff.manage`, the same active tenant-wide HospitalAdmin assignment must hold those ordinary permissions. The new allow-list is limited to the seven clinician governance codes; it does not create a general bypass of the custom-role delegation checks.

The custom role must then be separately assigned to an appropriate user and organization scope. The clinician APIs still enforce the underlying scoped `staff.read` permission for reads and `staff.manage` for mutations, plus the existing tenant and target-profile checks. Role configuration alone does not create an identity link, verify a credential, activate a clinical privilege, or authorize signing.

Dual-control remains enforced by the domain service: the identity-link requester cannot approve their own link; the credential registrant cannot review, verify or revoke their own evidence; and the clinical-privilege requester cannot activate their own privilege. The actual signing authorization continues to require a uniquely linked active clinician, active staff assignment, in-date verified credential, and effective hospital/department-scoped clinical capability. Pending or unreviewed records remain non-authorizing.

Regression tests now assert that every clinician governance permission is present and assignable in the metadata catalogue, absent from all five baseline system-role grant sets, and can be persisted and audited in a custom role created by a tenant-wide HospitalAdmin. The API CI run for this follow-up branch remains the acceptance gate.

## Persistence and integrity guarantees

- EF Core 10 generated the clinician identity foundation migration, the dual-control attribution migration, the null-safe reviewer-constraint migration, and the final reviewer-separation migration, with designer files and model snapshot. The historical `BuildModelForMigration` helper is preserved for earlier migration classes.
- The dual-control migration backfills pre-existing preview credential rows with explicit `system:migration` attribution before adding reviewer constraints.
- The final migration returns any legacy self-approved active identity link or self-reviewed credential evidence to Pending. It preserves the original requester/registrant and requires an independent review rather than fabricating a reviewer identity.
- PostgreSQL check constraints require non-null, non-empty reviewer issuer/subject and timestamps for approved/verified/revoked states. Active identity links and reviewed credential evidence must have a reviewer distinct from the requester/registrant. An active clinical privilege must have an independent approver distinct from its grantor.
- The API/service require the child record to match the route's parent staff profile, and require the target identity to retain an active membership in the current tenant at link request and approval.
- New identity-link requests return a conflict when the staff profile or identity already has an active link.

## Regression coverage

- API-level fail-closed regression verifies an existing Hospital Admin gets HTTP 403 across all 12 clinician identity, credential and privilege routes, including credential revocation, and creates no business records.
- Service-level dual-control regression verifies that a requester cannot approve their own identity link, verify or revoke their own evidence, or activate their own privilege; an independent reviewer can complete those transitions. It also verifies that revoking verified evidence blocks later privilege activation.
- Parent/child route regression verifies that a valid child ID combined with a different staffId returns 404 for link, credential and privilege reviews.

## Validation evidence

At commit `bdc7f2d` the latest clinician implementation, including independent credential evidence revocation, passed `dotnet build HeapCare.Api.slnx`, `dotnet ef migrations has-pending-model-changes`, all 36 unit tests and all 297 integration tests. The PR-triggered CI, Docker integration verification and PostgreSQL migration rehearsal all passed on that same head, including fresh-install and upgrade paths.
