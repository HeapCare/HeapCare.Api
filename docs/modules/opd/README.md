# OPD encounters

## Responsibility

The OPD module records a clinical interaction after front-desk hand-off. It is separate from appointment scheduling and queue management:

- Appointments reserve a provider slot.
- Queue entries record arrival and operational work.
- OPD encounters record the clinical interaction.

An encounter is created from an `InProgress` queue entry. It retains the tenant, hospital, department, patient registration and queue-entry relationship. One queue entry can have at most one encounter. Appointment-linked and walk-in queue entries use the same encounter workflow. The queue-entry lookup returns the existing encounter to support safe resume after a refresh; it does not expose patient details through the queue listing.

## API

All routes are tenant-scoped and hospital-scoped under `/api/v1/hospitals/{hospitalId}/opd`.

| Method | Route | Permission |
|---|---|---|
| POST | `/queue/{queueEntryId}/encounter` | `encounter.manage` |
| GET | `/queue/{queueEntryId}/encounter` | `encounter.read` |
| GET | `/encounters/{encounterId}` | `encounter.read` |
| GET | `/patients/{patientId}/clinical-history` | `patient.identity.read` + `encounter.read` |
| PUT | `/encounters/{encounterId}/note` | `encounter.manage` |
| POST | `/encounters/{encounterId}/sign` | `encounter.sign` |
| POST | `/encounters/{encounterId}/amendments` | `encounter.amend` |
| POST | `/encounters/{encounterId}/close` | `encounter.manage` |
| POST | `/encounters/{encounterId}/cancel` | `encounter.manage` |

The initial role mapping is the explicitly provisioned `ClinicalUser` membership role. It receives `patient.identity.read` to retrieve hospital-scoped patient identity details by known patient ID for encounter verification (without general patient-search access), read-only `facility.read` to load its assigned hospital's department context, read-only `queue.read` to discover operational queue tokens, and the four encounter permissions. It does not receive `queue.manage`; clinical users cannot call, cancel, mark no-show or otherwise transition queue entries. All access still requires a matching hospital/department scope. This role is an administrative authorization assertion; it does not prove a professional qualification, licence or clinical privilege. Queue permissions do not grant access to clinical notes.

## Clinical Patient Chart — first history slice

The read-only prior-visit timeline is available at:

`GET /api/v1/hospitals/{hospitalId}/opd/patients/{patientId}/clinical-history`

Optional query parameters are `departmentId`, `page` (default 1) and `pageSize` (default 25, maximum 100). Results are ordered newest first with a stable encounter-ID tie-breaker. The response contains encounter ID, department ID/name, status, start/sign/close timestamps and a boolean indicating whether amendments exist.

This endpoint is deliberately not a complete Patient Chart. It returns no patient demographics, MRN/identifiers, encounter note sections, amendment reason/content, author identity, billing data or cross-hospital history. It requires both `patient.identity.read` and `encounter.read` from the **same active role assignment**. A department-scoped caller is limited to that department's encounters and must have an existing queue relationship with the patient in that department; a hospital registration by itself does not disclose a patient to another department. A supplied department filter outside the caller's authorized scope returns the same non-disclosing 404 as an unavailable patient chart.

The tenant-scoped audit middleware records the read using route/resource metadata only; it does not store the patient payload or clinical note text. This slice uses existing permissions only and does not grant new access to reception, billing, or IPD roles. Clinical stakeholder review is still required before adding section-level clinical content, observations, diagnoses, prescriptions or broader history visibility.

## Encounter lifecycle

- `InProgress`: created from a queue entry whose status is `InProgress`; draft note sections can be updated.
- `Signed`: chief complaint and assessment are present; the authenticated signer issuer/subject and signing time are recorded. Normal note updates are rejected.
- `Closed`: a signed encounter is administratively/clinically closed without changing signed content.
- `Cancelled`: an unsigned in-progress encounter is cancelled with a required reason.

The initial note sections are chief complaint (500 characters), history (4,000), examination (4,000), assessment (2,000) and plan (4,000). The first increment does not implement coded vital observations because permitted codes, units, ranges and requiredness need pilot-clinician validation.

Signed notes are immutable through normal APIs. An amendment is an append-only record with reason, content, author issuer/subject and timestamp; it never overwrites the signed note. Encounter reads and mutations are covered by metadata-only request audit middleware. Clinical note text, patient names and other clinical content must not be copied into general logs, traces or metric labels.

## OPD prescriptions — controlled clinical foundation

The first e-prescription API increment is merged to `main` in [API PR #188](https://github.com/HeapCare/HeapCare.Api/pull/188) as commit `8ccef63160d7d9d71965d6cdb1e936f6af6d8c05`. The additive migration `20261201060052_AddOpdPrescriptions` and model snapshot are part of the current mainline. This is a local-first implementation foundation; it is not enabled for production prescribing.

### API

All routes are tenant-scoped and hospital-scoped:

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/v1/hospitals/{hospitalId}/medications/catalogue` | Search the hospital-owned medication catalogue |
| POST | `/api/v1/hospitals/{hospitalId}/medications/catalogue` | Add a catalogue item |
| POST | `/api/v1/hospitals/{hospitalId}/medications/catalogue/{itemId}/deactivate` | Deactivate a catalogue item without deleting its history |
| POST | `/api/v1/hospitals/{hospitalId}/opd/prescriptions` | Create a draft for an OPD encounter, optionally reissuing a cancelled prescription |
| GET | `/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}` | Read a prescription in the caller's hospital/department scope |
| GET | `/api/v1/hospitals/{hospitalId}/opd/encounters/{encounterId}/prescriptions` | List prescriptions for one authorized encounter |
| PUT | `/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}` | Update an unsigned draft |
| POST | `/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}/sign` | Sign an eligible draft |
| POST | `/api/v1/hospitals/{hospitalId}/opd/prescriptions/{prescriptionId}/cancel` | Cancel a signed prescription with a reason |

The medication catalogue is hospital-owned and not a national drug formulary. It stores catalogue identity (code, display/generic/brand names, dosage form, strength and default route); each prescription line snapshots the catalogue values together with clinician-entered dose, route, frequency, duration, quantity and optional instructions. A prescription accepts one to twenty distinct active catalogue items.

### Lifecycle and authorization

- `Draft`: created against the same hospital's registered patient and an `InProgress` or signed OPD encounter. Draft edits are allowed only while unsigned.
- `Signed`: the encounter itself must already be `Signed` or `Closed`. Only the original OIDC prescriber (issuer + subject) may sign, and the service independently verifies the active staff identity link, current hospital/department assignment, in-date professional credential and effective `opd.prescription.sign` privilege.
- `Cancelled`: a signed prescription may be cancelled with a required reason by a clinician who has the effective `opd.prescription.cancel` privilege. Cancellation is attributed and does not delete the original prescription.
- A replacement draft must explicitly reference the cancelled prescription from the same patient and encounter; the original remains available in its cancelled state.

API membership permissions (`prescription.read`, `prescription.manage`, `prescription.sign`, `prescription.cancel`, `medication.catalogue.read`, `medication.catalogue.manage`) are separate from clinical privilege codes. Hospitals must explicitly configure custom role assignments; these permissions are not silently added to the five baseline system roles. Even with API permission, signing/cancellation cannot bypass the independent verified-clinician service.

Signing and cancellation emit idempotency-keyed pharmacy hand-off events in `Pending` state. This is an outbox/audit foundation only: this increment does **not** provide pharmacy inbox acknowledgement/rejection endpoints, dispensing, stock deduction, controlled-drug registers, medication administration records (MAR), refill processing or billing integration.

### Validation and rollout status

**Mainline validation completed on 1 December 2026:** API CI [#46613901390](https://github.com/HeapCare/HeapCare.Api/actions/runs/46613901390), PostgreSQL migration rehearsal [#46613901344](https://github.com/HeapCare/HeapCare.Api/actions/runs/46613901344) and Docker integration [#46613901782](https://github.com/HeapCare/HeapCare.Api/actions/runs/46613901782) passed on the final API PR #188 head. Local real-Keycloak acceptance against the exact merged API main commit passed in [Local run #46625557510](https://github.com/HeapCare/HeapCare.Local/actions/runs/46625557510): synthetic catalogue create/search, verified-clinician draft/sign/cancel/reissue, unverified-clinician signing denial, pending idempotent pharmacy hand-offs, PostgreSQL backup/restore (46 application tables with matching row counts), API tracing/metrics and Chromium/Firefox/WebKit browser baselines. The Web composer is a separate Web PR #157 and requires its own current-head integrated acceptance. Do not treat the API foundation or these synthetic acceptance results as clinical/pharmacy sign-off, regulatory certification or production readiness.

## Explicit exclusions

No diagnosis catalogue/coding, allergy or medication reconciliation, lab/radiology orders, referrals, procedures, triage, clinical decision support, emergency/inpatient workflow, discharge summary, patient portal, document attachments or external interoperability. The prescription foundation records clinician-entered orders; it does not diagnose, recommend treatment or autonomously prescribe. Pharmacy dispensing, stock, MAR, reimbursement and national e-prescription interoperability remain separate planned slices.

## Pilot and production gate

This is a narrow implementation foundation, not a complete EMR or production clinical specification. Before production activation, clinical stakeholders must validate note templates, vital observation policy, signer/author roles, assignment restrictions, amendment/correction and retention policy, privacy notices, audit review and emergency/break-glass access. Qualified privacy/legal stakeholders must validate applicable requirements; implementation alone is not a compliance certification.
