# Inpatient (IPD) API contract

**Status:** The IPD ADT routes, OPD-linked admission-request lifecycle and read-only bed-occupancy endpoint are present on `main`. The read-only board was added in [API #204](https://github.com/HeapCare/HeapCare.Api/pull/204) after assignment-scope hardening in [API #201](https://github.com/HeapCare/HeapCare.Api/pull/201). This is an implementation status only: IPD access remains fail-closed for baseline roles and no hospital policy or production activation is implied.  
**Runtime scope:** Admission creation and list/detail, OPD-linked admission request and decision workflow, first bed assignment, same-Hospital bed transfer, and a paginated read-only bed-occupancy board.  
**Not implemented:** Inpatient admission cancellation and discharge endpoints/services. Cancelling a pending admission request is separate from cancelling an already-created inpatient admission.

This document describes the current API implementation. It does not approve hospital policy, clinical privileges or role grants. See the [IPD workflow approval worksheet](https://github.com/HeapCare/HeapCare.Doc/blob/main/product/workflows/ipd-hospital-policy-decision-worksheet.md) and [ADR-018](https://github.com/HeapCare/HeapCare.Doc/blob/main/architecture/decisions/ADR-018-inpatient-ADT-bed-management-boundaries.md) for the decision boundary.

## Security and access status

All routes below are tenant-scoped, require authentication and carry a dedicated IPD authorization policy. Requests must include:

- A valid Bearer access token issued by the configured OIDC authority.
- Exactly one valid `X-Tenant-ID` header selecting the active tenant.

The tenant header is context only; it does not grant membership, permission or resource access. The API resolves authorization from the validated issuer/subject and the active persisted tenant membership. Caller-supplied role or permission claims cannot elevate access.

The dedicated permission identifiers are:

| API policy | Permission | Operation |
|---|---|---|
| `InpatientRead` | `inpatient.read` | List/read admissions and view read-only bed occupancy |
| `InpatientAdmit` | `inpatient.admit` | Create an admission |
| `InpatientBedAssign` | `inpatient.bed.assign` | Assign the first bed |
| `InpatientBedTransfer` | `inpatient.bed.transfer` | Transfer an active placement |
| `InpatientAdmissionCancel` | `inpatient.admission.cancel` | Reserved for a future cancellation operation |
| `InpatientDischarge` | `inpatient.admission.discharge` | Reserved for a future discharge operation |

**Current grant state:** none of the six ADT/bed permissions listed above is granted to HospitalAdmin, FacilityManager, FacilityViewer, PatientRegistrar or ClinicalUser. PlatformOperator is a separate global identity and receives no implicit tenant clinical access. These baseline identities therefore receive HTTP 403 from the ADT and bed-board routes. Admission-request routes use the separate `inpatient.admission.request` and `inpatient.admission.approve` permissions; those remain custom-role and verified-clinician/reviewer-governance gated and are not inherited by baseline roles.

Do not reuse OPD, patient-registration, facility or billing permissions to open IPD.

## Endpoints

Base path: `/api/v1/hospitals/{hospitalId}/ipd`

| Method | Route | Policy | Current behavior |
|---|---|---|---|
| POST | `/admissions` | `InpatientAdmit` | Create an inpatient episode |
| GET | `/admissions` | `InpatientRead` | List admissions with paging and optional status |
| GET | `/beds` | `InpatientRead` | Read paginated bed occupancy and facility labels only; no patient/admission identity or bed-readiness state |
| GET | `/admissions/{admissionId}` | `InpatientRead` | Read an admission and visible placement history |
| POST | `/admissions/{admissionId}/bed-placement` | `InpatientBedAssign` | Assign the first bed |
| POST | `/admissions/{admissionId}/bed-transfer` | `InpatientBedTransfer` | Transfer to another bed in the same Hospital |

There are currently no cancellation or discharge routes. The cancellation/discharge permission constants are policy placeholders only; they are not evidence that those workflows exist.

### OPD-linked admission request lifecycle

The admission-request endpoints are an additive workflow; they do not replace direct ADT admission or bed-placement endpoints.

| Method | Route | Policy | Operation |
|---|---|---|---|
| POST | `/admission-requests` | `InpatientAdmissionRequest` | Submit a request from the caller's own signed/closed OPD encounter |
| GET | `/admission-requests` | `InpatientAdmissionRequestRead` | List requests visible to the caller, or only the requester's own |
| GET | `/admission-requests/{requestId}` | `InpatientAdmissionRequestRead` | Read request detail within the same visibility rules |
| POST | `/admission-requests/{requestId}/approve` | `InpatientAdmissionApprove` | Approve and create one linked inpatient episode |
| POST | `/admission-requests/{requestId}/reject` | `InpatientAdmissionApprove` | Reject with reviewer attribution and reason |
| POST | `/admission-requests/{requestId}/cancel` | `InpatientAdmissionRequest` | Cancel the requester's own pending request with reason |

The dedicated permission codes are `inpatient.admission.request` and `inpatient.admission.approve`. They are explicitly assignable through governed custom roles, but are not granted to any of the five baseline system roles. Request submission additionally requires the independent verified-clinician authorization gate: approved active staff identity link, active hospital/department assignment, verified in-date credential, and active approved `ipd.admission.request` clinical capability.

Lifecycle:

1. A verified clinician can submit a request only against the same clinician's signed/closed OPD encounter, for the same tenant, hospital and registered patient.
2. Submission creates a **Pending request only**. It does not create an inpatient episode, reserve a bed or create a bed placement. A second pending request for the same encounter is rejected with HTTP 409.
3. The requester can read its own request. A hospital-scoped coordinator with `inpatient.admission.approve` can list and read requests within the Hospital. Department-scoped visibility is restricted to the request's source department unless the request belongs to the caller.
4. The requester cannot approve or reject its own request. The coordinator cannot submit a request. Approval/rejection requires a reason.
5. Approval atomically changes the request to Approved and creates one linked Active inpatient episode. Replaying a successful approval returns the existing linked episode rather than creating a duplicate.
6. Rejection or requester cancellation changes the request to a terminal state without creating an admission. Request/decision audit history is append-only.

Request statuses are `Pending`, `Approved`, `Rejected` and `Cancelled`. The source OPD encounter, patient, Hospital, department, requester OIDC issuer/subject and decision actor/reason are retained. Admission creation does not assign a bed; bed placement remains a separate operation.

### Implementation status (1 December 2026)

- Clean API branch: `feat/ipd-admission-request-mainline-20261201`, based on the merged API #192 mainline.
- EF migration: `20261201115024_AddIpdAdmissionRequests`.
- Migration workflow [#46640112709](https://github.com/HeapCare/HeapCare.Api/actions/runs/46640112709) passed solution build, EF model/snapshot alignment and the complete test suite: 36 unit tests and 313 integration tests.
- Exact-head API CI and PostgreSQL migration rehearsal must pass on the generated migration commit; Local real-Keycloak acceptance is being rebased to the same clean feature branch.
- No baseline system role receives either request/approval grant. The HospitalAdmin delegation exception is limited to those two explicit custom-role permissions; ordinary mixed-role permissions must still be held on the same active tenant-wide HospitalAdmin assignment, and target scope remains bounded by `membership.manage`.

This is an implementation checkpoint, not clinical/security approval or production enablement. The hospital-approved IPD role matrix and operational rules remain separate governance decisions.

### Mainline update — 5 December 2026

- The endpoint inventory on API `main` includes `GET /api/v1/hospitals/{hospitalId}/ipd/beds`, protected by the dedicated `InpatientRead` policy.
- API [#201](https://github.com/HeapCare/HeapCare.Api/pull/201) merged the canonical same-assignment authorization hardening. API [#204](https://github.com/HeapCare/HeapCare.Api/pull/204) merged the read-only bed occupancy endpoint as `873204e3aa6421f9290f2c564ba927fc60a4dd7b`.
- The bed-board service derives visibility from tenant/hospital/department scope on the same active assignment and returns facility labels plus active/occupied flags only. PostgreSQL integration coverage includes department and hospital scope, split-assignment non-borrowing, inactive-but-occupied state, fail-closed context and identifier-free serialization.
- Local [#97](https://github.com/HeapCare/HeapCare.Local/pull/97) is adding real-Keycloak negative-access acceptance for this endpoint across the five baseline tenant roles and PlatformOperator. Its exact-head full-stack run remains a separate pending acceptance gate.
- No baseline role receives `inpatient.read`, `inpatient.admit`, `inpatient.bed.assign`, `inpatient.bed.transfer`, `inpatient.admission.cancel` or `inpatient.admission.discharge`. The initial bed board is read-only and does not establish readiness/reservation policy.

### Create an admission

`POST /admissions`

Request:

```json
{
  "patientId": "00000000-0000-0000-0000-000000000001"
}
```

The patient must already have a `HospitalPatientRegistration` for the exact Hospital in the selected Tenant. A Patient master record by itself is insufficient. A department-only membership cannot create an admission; the service requires tenant-wide or selected-Hospital scope.

A successful request returns `201 Created` with the admission representation and a Location header. The current technical operation creates an Active admission without a bed placement. This behavior is not a decision that hospitals must permit admission-before-bed; that sequencing remains pending approval.

The database uniqueness constraint is the final safeguard against two active admissions for the same patient at the same Hospital. A concurrent duplicate request returns a conflict.

### List admissions

`GET /admissions?page=1&pageSize=25&status=Active`

Query parameters:

| Parameter | Default | Boundary |
|---|---:|---|
| `page` | 1 | Values below 1 are normalized to 1 |
| `pageSize` | 25 | Values below 1 normalize to 25; maximum 100 |
| `status` | omitted | `Active`, `Cancelled` or `Discharged` (case-insensitive) |

The response is an `InpatientAdmissionPage` with `items`, `page`, `pageSize`, `totalCount` and `totalPages`. Ordering is newest admission first with admission ID as a stable tie-breaker.

A tenant-wide or selected-Hospital scope can list admissions at that Hospital. A department-only scope sees only admissions with a current placement in one of its assigned departments. Unplaced admissions are not exposed to department-only members. Placement history is limited to the caller's visible departments.

### Read an admission

`GET /admissions/{admissionId}`

The response contains the admission and only the placement history visible to the caller's organization scope. A department-only member can read an admission only when its current placement is in an assigned department; an admission without a current placement is not visible through a department-only scope. Historical movements outside the caller's assigned departments are omitted.

Requests for a missing or out-of-scope admission return a non-disclosing `404 Not Found`.

### Read the bed occupancy board

`GET /beds?page=1&pageSize=100`

The endpoint requires `inpatient.read` and returns a paginated, read-only view. The page contains `items`, `page`, `pageSize`, `totalCount` and `totalPages`. Each item contains Department, Ward, Room and Bed identifiers/labels, the bed number, `isActive` and `isOccupied`. It deliberately does not return patient, admission, MRN, encounter or clinical identifiers.

The default and maximum page size are 100. A page below 1 is normalized to 1; a page size below 1 uses the default, and values above 100 are capped at 100. Rows have stable ordering by Department, Ward, Room, Bed number and Bed ID.

Visibility is calculated from the same active persisted role assignment that supplies `inpatient.read`:

- A Tenant- or Hospital-scoped `inpatient.read` assignment can view the requested Hospital's board.
- An exact Department-scoped assignment sees only beds in that Department.
- A parent Hospital context by itself does not grant hospital-wide visibility; a qualifying read assignment is still required.
- An uninitialized or tenant-mismatched role-assignment context fails closed.

Occupancy reflects an unended inpatient bed-placement record at the requested Hospital. Inactive beds remain visible and activity/occupancy are separate flags so an inactive-but-occupied bed is not hidden. `Unoccupied` means only that there is no active placement; it does not mean cleaned, reserved, ready or clinically available. The board has no bed assignment, transfer, reservation, cleaning or readiness controls.

### Assign the first bed

`POST /admissions/{admissionId}/bed-placement`

Request:

```json
{
  "departmentId": "00000000-0000-0000-0000-000000000010",
  "wardId": "00000000-0000-0000-0000-000000000020",
  "roomId": "00000000-0000-0000-0000-000000000030",
  "bedId": "00000000-0000-0000-0000-000000000040"
}
```

The service resolves and validates the complete Department → Ward → Room → Bed chain under the requested Tenant and Hospital. The admission must be Active; the destination bed must exist, be active and be manageable within the caller's department scope. An admission with an active placement must use the transfer operation instead.

The database constraints enforce at most one active placement per admission and at most one active occupant per bed. Duplicate and concurrent occupancy attempts fail with a conflict rather than creating a second occupant.

### Transfer a bed

`POST /admissions/{admissionId}/bed-transfer`

Request:

```json
{
  "destination": {
    "departmentId": "00000000-0000-0000-0000-000000000010",
    "wardId": "00000000-0000-0000-0000-000000000020",
    "roomId": "00000000-0000-0000-0000-000000000030",
    "bedId": "00000000-0000-0000-0000-000000000041"
  },
  "reason": "Transfer to another eligible bed"
}
```

The transfer reason is required and limited to 1–250 characters. The admission must be Active and it must have a current active bed placement. The current and destination departments must both be within the caller's manageable scope. The destination must resolve within the same Hospital, be active and differ from the current bed.

The prior placement is closed and the new placement is opened in one database save/transaction. If a concurrency or destination-occupancy constraint is hit, the operation returns a conflict and no partial movement should persist. Cross-Hospital transfer is not supported.

## Response contract

The admission representation contains:

- `id`, `hospitalId`, `patientId`, `status`, `admittedAtUtc`
- `cancelledAtUtc` and `dischargedAtUtc` (nullable lifecycle fields)
- `currentPlacement` (nullable)
- `placementHistory` (visible placement records)

Each placement representation contains `id`, `admissionId`, `hospitalId`, `location`, `startedAtUtc`, `endedAtUtc` and `endReason`. The location contains `departmentId`, `wardId`, `roomId` and `bedId`.

Admission status values currently represented by the persistence contract are `Active`, `Cancelled` and `Discharged`. No cancellation or discharge transition is exposed by the current API.

## HTTP outcomes

The routes use RFC 9457 Problem Details for errors. Important outcomes include:

- `400 Bad Request`: invalid request values or an unsupported list status.
- `401 Unauthorized`: unauthenticated request or invalid actor context at the service boundary.
- `403 Forbidden`: authenticated principal lacks the dedicated IPD permission.
- `404 Not Found`: missing or out-of-scope Hospital, admission, patient registration or bed hierarchy resource.
- `409 Conflict`: duplicate active admission, existing placement, inactive bed, invalid lifecycle transition or concurrent occupancy/transfer conflict.
- `503 Service Unavailable`: the request transaction cannot be committed because metadata-only audit persistence fails.

Exact conflict details are implementation safeguards, not a substitute for approved hospital workflow rules.

## Tenant, Hospital and department boundaries

- A Tenant represents the customer/hospital organization and may operate multiple physical Hospitals.
- The initial IPD release uses an existing Hospital registration and stays within one Hospital for admission and bed movement.
- Composite tenant/facility relationships constrain admission and placement references.
- A sibling Hospital under the same Tenant is not interchangeable with the requested Hospital.
- Department-only visibility is based on the current placement, with history filtered to visible departments.
- The proposed FacilitySite model in ADR-019 is not implemented. No branch/clinic sharing or cross-Hospital clinical visibility is implied.

## Audit and transaction behavior

IPD routes are included in the metadata-only `AuditEventMiddleware` pipeline. Audit records capture trusted actor issuer/subject, Tenant, action, resource type and resource identifier, HTTP method, route template, outcome/status and correlation ID. Request/response bodies, query strings and patient payloads are not stored in audit records.

Business writes and the corresponding audit event share the request transaction. If audit persistence fails, the transaction is rolled back and the client receives `503 Service Unavailable`; successful admission creation, bed assignment and transfer cannot be acknowledged without the audit record committing.

## Explicitly out of scope

The initial ADT and bed-management increment does not implement medication ordering/administration, nursing notes, observations/vitals, clinical orders, clinical discharge summaries, pharmacy, diagnostics, patient portal, payer/ABDM integration, automatic billing/payment/MRN changes, cross-Hospital transfers, bed reservations or housekeeping/readiness workflows.

Cancellation, discharge, mandatory admission data/reason codes, role grants and bed reservation/readiness rules require hospital operations, clinical and security approval before implementation is enabled.
