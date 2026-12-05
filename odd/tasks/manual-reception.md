# Manual gym reception — P1

First backend slice in the integration worktree, following P0 at `3ec3968`. No deployment or schema application.

## Specs

- S1 — Approved roadmap: “El personal puede buscar a un alumno de su gimnasio, obtener una decisión con motivo y registrar el ingreso con actor y hora. Un pago nuevo permite reevaluar la cobertura.”
- S2 — Proposed tenant-safe implementation: record admitted and denied attempts for an existing local ficha only. Missing and foreign IDs have the same response and no event. Reuse selected-gym roster and exact lookup; the decision is server-side, based on active ficha and current, begun paid coverage.
- S3 — Approved roadmap boundary: “QR, clases y automatizaciones no forman parte de esa primera entrega.” No frontend, PIN, overrides, messaging, reports, deployment, or migration application.

## Tasks

- T1 — S1–S3 — first manual staff admission decision and persisted attempt, focused checks and docs — in progress — commit pending.

## Log

L1 — User: “nono, sigamos con el plan, dejemos de verificar estas pruebas innecesarias, la idea es programarlo”. P0 independent verification and publication path are stopped.

L2 — Technical proposal: selected administrator or trainer submits a CSRF-protected POST for an exact ID; BLL owns the decision and DAL records one immutable attempt in the same transaction as the fresh snapshot. Capture UTC audit time and Buenos Aires business date; record only trusted actor/gym data. A new payment can be followed by a fresh attempt. No new rules for grace, QR, PIN, or app admission.

L3 — Implemented POST `/api/reception/students/{studentId}/attempts`. RED: two HTTP tests got 404 before implementation. GREEN: 115 targeted tests and 17 existing endpoint regressions passed. The new migration is additive and verified offline; SQL Server concurrency and actual schema application were not exercised. The full solution check for P1 (not a rerun of P0's independent gate) was launched.
