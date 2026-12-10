# QR reception — one-use student pass

Backend-only delivery on `feat/backend-operations`. Baseline `3d7c9fa`; do not modify the gym-logo slice or any pending review authority.

## Specs

- S1 — “El alumno con cobertura vigente obtiene un pase opaco de 30 segundos.”
- S2 — “Recepción lo escanea desde una sesión de personal del mismo gimnasio; el servidor vuelve a comprobar la ficha y la cobertura al momento del ingreso.”
- S3 — “Cada pase puede registrar una sola decisión, incluso con dos escaneos simultáneos.”
- S4 — “Los pases vencidos, inválidos o ya usados no agregan registros al historial. El ingreso manual queda intacto.”
- S5 — “Solo backend y pruebas focalizadas: sin frontend, clases, aplicación de migraciones ni despliegue.”

## Tasks

- T1 — S1–S5 — implement the one-use QR issuance and reception flow, focused tests and contract docs in the existing owners — implemented and natively approved — commits `b5e398c` and `4cd7d07` — independent execution blocked.

## Design

- Issue the pass from the authenticated, live selected Student membership and its explicitly linked active ficha with current coverage. Use server time and protect the pass so the client cannot read or alter its contents. The pass expires 30 seconds after issuance and does not grant staff or cross-gym authority.
- Keep the scanner action in the existing reception owner. The selected staff session and its live role remain the source of authority; the write stays CSRF protected. Validate the pass and same-gym binding, then recheck membership, gym, ficha and coverage at redemption. Reuse the current reception decision and audit history semantics rather than duplicating payment rules.
- Enforce one durable redemption per pass. Claiming the pass and appending the decision must succeed or fail together in the existing locked persistence path. Invalid, expired, or already consumed passes do not create decisions. Do not change manual check-in or history contracts.
- Prove issuance and scan behavior through focused public HTTP tests, including expiry, same-gym isolation, replay with no history append, current coverage after issuance, and preservation of manual reception. Separately distinguish offline or test-provider evidence from live SQL Server concurrency proof; do not apply migrations.

## Log

L1 — “continuemos con el roadmap del backend”

L2 — User selected “Ingreso por QR en recepción (recomendado)”, then “Un solo uso por código (recomendado)”, then “Aprobar el alcance”. The prototypes `StudentQRScreen` and `CheckInScreen` place the pass on the student phone and the scanner at reception. The logo remains paused, with no release or maintenance action authorized by this work.

L3 — User selected “Confirmar y empezar a programar” on the written design.

L4 — Implemented `POST /api/student/me/reception/pass` and `POST /api/reception/qr/attempts`. HTTP RED: 5 missing-route failures; GREEN: 5 passed. The SQLite tests cover the lock-boundary expiry, overlapping requests, and retry after failed append. The new draft migration is forward-only: the prior draft emitted separate destructive operations after a guard. Offline downgrade generation RED: 3 failed; GREEN: 5 migration checks passed. Final reception/architecture regression: 44 passed; DTO/mapping: 16 passed. SQL Server concurrency and deployment were not exercised; migration not applied.

L5 — Parent reran the five QR HTTP tests from the built test project: 5 passed. The review slice is the QR issuance/redemption work unit above `3d7c9fa`, not the feature branch. Staged inventory before this log line: 794 authored changed lines and 1,311 generated migration/snapshot lines. The release remains unverified.

L6 — Independent verifier exited 1 before tests: `unsupported repository: ordinary single-root Git directory required`, `probesRun: 0`. Static readback is not executable independent proof; no retry. Native review `review-d3a7db770a36b9d5` raised R3-001: two gyms could hold read-range locks for separate absent pass IDs on SQL Server. Correction `4cd7d07` scopes a parameterized `READCOMMITTEDLOCK` hint to that lookup, retaining the append transaction, tenant mutex and unique index; 31 diff lines of the 120-line plan. First focused run failed only on the new parameter-name assertion; after correcting it, 45 passed, including offline SQL generation. No live lock-inversion RED or SQL Server concurrency proof.

L7 — Targeted native validation approved the correction; acknowledgement consumed `review-d3a7db770a36b9d5` (`gentle-ai.review-acknowledged/v1`). Candidate-view cleanup deferred. Non-blocking advisories: issuance sampling across a business-date boundary, overlapping SQL Server range-lock analysis, and the rollout dependency on the additive schema. Independent execution, live SQL Server concurrency, deployment and any exact baseline/candidate HTTP differential remain unverified. No migration application, push, or deployment.
