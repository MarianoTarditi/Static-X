# Manual gym reception — P1

First backend slice in the integration worktree, following P0 at `3ec3968`. No deployment or schema application.

## Specs

- S1 — Approved roadmap: “El personal puede buscar a un alumno de su gimnasio, obtener una decisión con motivo y registrar el ingreso con actor y hora. Un pago nuevo permite reevaluar la cobertura.”
- S2 — Proposed tenant-safe implementation: record admitted and denied attempts for an existing local ficha only. Missing and foreign IDs have the same response and no event. Reuse selected-gym roster and exact lookup; the decision is server-side, based on active ficha and current, begun paid coverage.
- S3 — Approved roadmap boundary: “QR, clases y automatizaciones no forman parte de esa primera entrega.” No frontend, PIN, overrides, messaging, reports, deployment, or migration application.

- S4 — Technical proposal for the roadmap continuation: paginated current-day history for the administrator of the selected gym. Read existing attempts only; no schema, QR, PIN, or reports.

## Tasks

- T1 — S1–S3 — manual staff admission decision and persisted attempt implemented in `f57915a`; build, full suite and native review passed. Additional independent and differential verification not established. First-parent review slice `14f91b8..f57915a`.
- T2 — S4 — current-day history implemented in `25b475d`; focused checks and native review approved. Independent/full-solution verification not completed for this slice.

## Log

L1 — User: “nono, sigamos con el plan, dejemos de verificar estas pruebas innecesarias, la idea es programarlo”. P0 independent verification and publication path are stopped.

L2 — Technical proposal: selected administrator or trainer submits a CSRF-protected POST for an exact ID; BLL owns the decision and DAL records one immutable attempt in the same transaction as the fresh snapshot. Capture UTC audit time and Buenos Aires business date; record only trusted actor/gym data. A new payment can be followed by a fresh attempt. No new rules for grace, QR, PIN, or app admission.

L3 — Implemented POST `/api/reception/students/{studentId}/attempts`. RED: two HTTP tests got 404 before implementation. GREEN: 115 targeted tests and 17 existing endpoint regressions passed. The new migration is additive and verified offline; SQL Server concurrency and actual schema application were not exercised. The full P1 solution build passed with zero warnings or errors and 1,186 tests passed, none failed or skipped. Native review `review-697d3376d5527433` approved and acknowledged the candidate; candidate-view cleanup deferred. Advisories: opaque receipt ID, live SQL Server lock coordination, rollback assertion completeness, idempotent retries and downgrade batch guard. The additional differential was denied by the environment and not executed. The prior unavailable independent verifier setup was not retried. Actual migration application and live SQL Server remain unverified.

L4 — Human prompt: “vamos con lo siguiente!” Proposed technical boundaries: selected GymAdmin lists the already-recorded local attempts on the Buenos Aires business date in stable newest-recorded-first order. Return local ficha identity and name, UTC occurrence time, actor ID and persisted reason/outcome, not the global sequential audit ID. No client gym/date selectors, changes to the POST, new roles, or aggregates.

L5 — S4 implemented as `GET /api/reception/attempts`. RED: 7 HTTP cases hit 404 before the route existed. GREEN: all 7 passed for live permissions, tenant and business-date isolation, stable pagination, exact response fields, Spanish validation and no writes. Separately, 32 POST, architecture and DTO regression tests passed. Native review of `f57915a..25b475d` approved and acknowledged `review-bc3efc1d3a0c4cc8`; candidate-view cleanup deferred. Non-blocking R3-001 notes that concurrent appends can make count and page inconsistent because they are separate reads. The full solution suite was not rerun for T2 (permission boundary); the unavailable independent environment was not retried. No schema operation or publication.
