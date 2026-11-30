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
Planning contract only at creation. Implementation files and tests must be added in subsequent commits. Do not merge or mark complete based on this contract alone.
