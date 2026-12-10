# Class schedule — gym agenda and configured capacity

First backend-only class delivery on `feat/backend-operations`, off `4cd7d07`. Do not change QR reception, the gym-logo review lineage, or unrelated task files.

## Specs

- S1 — Approved proposal: “Que el administrador del gimnasio pueda programar, reprogramar y cancelar clases, definiendo horario, entrenador y cupo. El alumno puede consultar la agenda de su gimnasio, todavía sin reservar.”
- S2 — Selected “Nombre de sala opcional (recomendado)”: “Mostrar un texto como «Sala 2», sin alta de salas ni control de disponibilidad.”
- S3 — Selected “Rechazar el solapamiento (recomendado)”: “No se permite que un entrenador tenga dos clases activas al mismo tiempo en ese gimnasio. No se consultan agendas de otros gimnasios.”
- S4 — Approved boundary: “Arrancaría por la primera entrega, solo backend.” Out of scope per the proposal: “reservas, listas de espera ni asistencia.”

## Tasks

- T1 — S1–S4 — schedule, reschedule and cancel as selected GymAdmin; trainer eligibility, overlap and draft persistence; focused write and offline migration checks — implemented `ede0cd3`, natively approved, independent execution unavailable.
- T2 — S1–S4 — bounded staff and Student agenda reads, tenant isolation and public contract documentation; focused read and preservation checks — implemented `7401606`, natively approved, independent execution unavailable.

## Design

- Store one scheduled occurrence per row with a class name, start and end, trainer membership, configured capacity, optional room label, and cancellation state. The display label is not a room resource. Use absolute timestamps with explicit offsets at the HTTP boundary and UTC in persistence. The client supplies the day/week interval; no gym time-zone field or recurrence engine in this slice. Capacity is a setting, not an availability or occupancy figure.
- Only a selected, live GymAdmin may schedule, reschedule, or cancel, with CSRF protection and gym from the session. A live selected Student may read their gym's agenda under the existing coverage middleware. No platform bypass or new Trainer write privilege. Preserve existing API → BLL → DAL → Entity layering and the repository language policy.
- Check fresh staff/Trainer membership and same-gym Trainer overlap in the existing tenant transaction lock. Adjacent intervals are allowed; a cancelled occurrence does not block a new one. Guard competing reschedule/cancel writes with an expected revision. Keep cancellation history available in the staff agenda, but omit cancelled occurrences from the student agenda. No cross-gym conflict check.
- Verify writes and read isolation through focused public HTTP tests, including unchanged state on rejected overlap/stale writes; verify migration generation offline. No migration application, frontend, booking, waitlist, attendance, QR integration, or deployment.

## Log

L1 — User: “vamos con ello” in response to the first class agenda delivery proposal.

L2 — User selected “Nombre de sala opcional (recomendado)” and “Rechazar el solapamiento (recomendado)”. ClassesScreen presents a weekly staff agenda; ClassBookingScreen presents a daily student view, though all reservation behavior is deferred. Review prep identified no reusable class or room storage; Trainer assignment uses the current same-gym membership, not legacy account role metadata.

L3 — User selected “Confirmar y empezar a programar” on the written design.

L4 — T1 worker observed 21 public HTTP RED failures on the missing routes, then 21 GREEN passes. An architecture regression first found an out-of-date action inventory (66 vs. 69); the final 62 focused tests passed after correction. T1 spans the coupled protected writes and their persistence and tests: 1,005 authored changed lines and 1,415 generated EF lines, excluding tracking updates. Migration `20261203000000_AddClassSchedule` is additive, unapplied and forward-only. No live SQL Server exercise or deployment.

L5 — Parent reran the 21 write HTTP tests successfully. Commit `ede0cd3` above `4cd7d07` is the T1-only review range. Independent structural readback found no confirmed blockers; executable independent verification remains unavailable (known linked-worktree preparation refusal, zero tests, no retry). Native review `review-3b22d78820187875` approved and was acknowledged. Candidate-view cleanup deferred. Advisories: revision header OpenAPI requiredness, successful trainer reassignment coverage, real SQL Server serialization proof, and recovery after a lost create receipt. They do not reopen T1.

L6 — T2 adds admin `GET /api/classes` and Student `GET /api/student/me/classes` with bounded date ranges and stable ordering. Five public HTTP tests observed expected missing-route failures before implementation (staff 405, Student 404), then five passed. The focused regression set passed 67 tests, including the T1 write flows. No new migration. T2 commit `7401606` is a separate candidate above `ede0cd3` (534 changed lines, including tracking). Parent reran five read HTTP cases successfully. Independent structural review found no confirmed blocker; executable proof remained unavailable and no setup was retried. Native review `review-3c796b59f123cebd` approved and was acknowledged; candidate-view cleanup deferred. Non-blocking advisories cover the Student coverage outage test, consistency between count and page within a response, and diagnostic classification. No full-suite run, live SQL Server, migration application, push, or deployment.