# Inpatient (IPD) API contract

**Status:** Initial ADT and bed-placement API is implemented. The OPD-linked admission request/approval slice is implemented on a stacked feature branch and is not yet merged or enabled for production use. Positive access remains gated by the hospital-approved IPD permission matrix.  
**Runtime scope:** Direct admission foundation, OPD-linked admission request and decision workflow, admission list/detail, first bed assignment and same-Hospital bed transfer.  
**Not implemented:** Inpatient admission cancellation and discharge endpoints/services. Cancelling a pending *request* is separate from cancelling an already-created inpatient admission.

This document describes the current API implementation. It does not approve hospital policy, clinical privileges or role grants. See the [IPD workflow approval worksheet](https://github.com/HeapCare/HeapCare.Doc/blob/main/product/workflows/ipd-hospital-policy-decision-worksheet.md) and [ADR-018](https://github.com/HeapCare/HeapCare.Doc/blob/main/architecture/decisions/ADR-018-inpatient-ADT-bed-management-boundaries.md) for the decision boundary.

## Security and access status

All routes below are tenant-scoped, require authentication and carry a dedicated IPD authorization policy. Requests must include:

- A valid Bearer access token issued by the configured OIDC authority.
- Exactly one valid `X-Tenant-ID` header selecting the active tenant.

The tenant header is context only; it does not grant membership, permission or resource access. The API resolves authorization from the validated issuer/subject and the active persisted tenant membership. Caller-supplied role or permission claims cannot elevate access.

The dedicated permission identifiers are:

| API policy | Permission | Operation |
|---|---|---|
| `InpatientRead` | `inpatient.read` | List and read admissions |
| `InpatientAdmit` | `inpatient.admit` | Create an admission |
| `InpatientBedAssign` | `inpatient.bed.assign` | Assign the first bed |
| `InpatientBedTransfer` | `inpatient.bed.transfer` | Transfer an active placement |
| `InpatientAdmissionCancel` | `inpatient.admission.cancel` | Reserved for a future inpatient-admission cancellation operation |
| `InpatientDischarge` | `inpatient.admission.discharge` | Reserved for a future discharge operation |
| `InpatientAdmissionRequest` | `inpatient.admission.request` | Submit or cancel the caller's own pending OPD-linked admission request |
| `InpatientAdmissionApprove` | `inpatient.admission.approve` | Hospital-scoped admission-request review, approval and rejection |
| `InpatientAdmissionRequestRead` | `inpatient.read`, `inpatient.admission.approve` or `inpatient.admission.request` | Read requests within the caller's read/approval scope, or only the requester's own requests |

**Current grant state:** none of these permissions is granted to HospitalAdmin, FacilityManager, FacilityViewer, PatientRegistrar or ClinicalUser. PlatformOperator is a separate global identity and receives no implicit tenant clinical access. Consequently, existing roles receive HTTP 403 from the implemented IPD routes until a hospital-approved role/operation/scope matrix is accepted and implemented through a separate reviewed change.

Do not reuse OPD, patient-registration, facility or billing permissions to open IPD.

## Endpoints

Base path: `/api/v1/hospitals/{hospitalId}/ipd`

| Method | Route | Policy | Current behavior |
|---|---|---|---|
| POST | `/admissions` | `InpatientAdmit` | Create an inpatient episode |
| GET | `/admissions` | `InpatientRead` | List admissions with paging and optional status |
| GET | `/admissions/{admissionId}` | `InpatientRead` | Read an admission and visible placement history |
| POST | `/admissions/{admissionId}/bed-placement` | `InpatientBedAssign` | Assign the first bed |
| POST | `/admissions/{admissionId}/bed-transfer` | `InpatientBedTransfer` | Transfer to another bed in the same Hospital |
| POST | `/admission-requests` | `InpatientAdmissionRequest` | Submit an admission recommendation from the caller's own signed/closed OPD encounter |
| GET | `/admission-requests` | `InpatientAdmissionRequestRead` | List authorized requests or only the requester's own requests |
| GET | `/admission-requests/{requestId}` | `InpatientAdmissionRequestRead` | Read a request within the same scope rules |
| POST | `/admission-requests/{requestId}/approve` | `InpatientAdmissionApprove` | Approve a pending request and atomically create one IPD episode |
| POST | `/admission-requests/{requestId}/reject` | `InpatientAdmissionApprove` | Reject a pending request with reviewer attribution and reason |
| POST | `/admission-requests/{requestId}/cancel` | `InpatientAdmissionRequest` | Cancel the requester's own pending request with reason |

There are currently no inpatient-admission cancellation or discharge routes. The cancellation/discharge permission constants are policy placeholders only; they are not evidence that those workflows exist. The admission-request cancellation route above only closes a pending recommendation; it does not cancel an admission that has already been created.

### OPD-linked admission request lifecycle

This first request/approval increment is an additive workflow and does not replace the existing ADT and bed-placement APIs:

1. A verified clinician opens a patient encounter and signs the OPD record.
2. Only the same validated OIDC issuer + subject that signed that encounter can submit its admission request. The request must be for the same tenant, hospital and registered patient, and the encounter must be Signed or Closed.
3. Request submission needs both the separate hospital/department-scoped `inpatient.admission.request` permission and the shared clinician verification gate: one approved active staff identity link, active assignment, verified in-date credential, and active approved `ipd.admission.request` capability.
4. Submission creates a **Pending request only**. It does not create an IPD admission, reserve a bed, or create a bed placement. A second pending request for the same OPD encounter is rejected.
5. A hospital-scoped admission coordinator with the separate `inpatient.admission.approve` permission reviews the request. The requester cannot approve or reject their own request. Approval and rejection require a reason.
6. Approval changes the request to Approved and creates one distinct Active inpatient episode in the same database transaction. A unique source-request link and database concurrency safeguards prevent duplicate admissions. Repeating an already-successful approval returns the existing linked episode.
7. Rejection changes the request to Rejected without creating an admission. The requesting clinician may cancel a still-pending request; the cancellation reason and actor are retained.

Request statuses are `Pending`, `Approved`, `Rejected` and `Cancelled`. Request and decision history is append-only and stores actor, reason, source patient/encounter references and correlation ID. The normal metadata-only HTTP audit is also committed in the same request transaction.

**Implementation status (1 December 2026):** The EF migration `20261201063745_AddIpdAdmissionRequests` and updated model snapshot are committed on the feature branch. The migration-generation workflow passed solution build, snapshot alignment and the full integration/unit suite on the migration commit. A subsequent code-only cleanup removed duplicate route-policy registrations; fresh exact-head CI and PostgreSQL migration rehearsal are running, and Docker integration has been enabled for stacked PRs based on the shared clinician-authorization branch. The two API permissions remain available only through explicit custom-role assignment and are absent from all five baseline system roles; the independent verified-clinician capability check remains mandatory. Do not enable or merge until exact-head CI, migration rehearsal, Docker integration and real-Keycloak acceptance pass, and clinical/security review accepts the hospital role matrix.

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
