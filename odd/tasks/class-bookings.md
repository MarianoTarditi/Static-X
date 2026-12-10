# Class bookings — one seat per student

Next backend slice on `feat/backend-operations` above `7401606`. Reuse the class schedule owners and keep QR, logo, and unrelated work intact.

## Specs

- S1 — Prior proposal: “Que el alumno pueda reservar y cancelar su lugar, con controles para que dos personas no se queden con el último cupo.” Selected “Diferir el límite por plan (recomendado)”: “Controlar cobertura vigente, un lugar por alumno y cupo de la clase. Definir los límites por plan en otra entrega.”
- S2 — Selected “Hasta que empiece la clase (recomendado)”: “Cancelar antes del inicio libera el cupo, aunque la cobertura del alumno haya vencido.”
- S3 — Selected “Mantener horario y permitir cancelar”: “No mover el horario ni bajar el cupo por debajo de las reservas activas. Si se cancela la clase, ninguna reserva queda vigente.”
- S4 — Selected “Mostrar sus reservas vigentes (recomendado)”: “Con sesión válida, puede ver y cancelar solo sus propias reservas futuras, aunque haya vencido la cuota. No puede reservar ni ver la agenda general sin cobertura.”
- S5 — Existing roadmap boundary: backend only. Do not include waitlists, notifications, attendance, QR integration, or live migration application or deployment.

## Tasks

- T1 — S1–S3, S5 — Student reserve and cancel actions, atomic capacity/uniqueness, admin protections, additive draft persistence, targeted runtime and offline migration checks — implemented in `9ee70dd`; native review closed approved; independent runtime verification unavailable.
- T2 — S4–S5 — bounded own-upcoming-bookings read and complete public contract documentation; test the narrow coverage exception and tenant/owner separation — implemented in `db3113d`; local full suite passed; native review closed approved; independent source inspection found no defect, but independent runtime verification remains unavailable.

## Design

- Add Student booking writes alongside the existing class schedule controllers and service/repository owners. Derive gym, actor, and membership revision from the selected authenticated Student session. Resolve the ficha through explicit same-gym linkage. Both writes require CSRF; only cancellation and the separate own-bookings read may omit the live payment gate. Agenda reads keep their existing gate. No role, gym, membership, or ficha selector is trusted from input.
- Under the existing gym transaction lock, reload class, actor, and linked ficha and sample server time. Reserve only an active class strictly before its start with an active ficha and current coverage. Treat an existing active booking by the same student as the same seat; other students cannot take the last seat twice. Confirm active count and persist under that same lock, backed by a gym-scoped database uniqueness constraint. Cancel only the caller's own future booking; it releases its seat and does not change payment or membership. Preserve safe same-tenant failure outcomes and do not disclose a foreign class or booking.
- In the existing admin transaction, keep revision and overlap checks. While active bookings exist, reject a change to start or end, and reject any capacity below the active count. Cancelling the class and invalidating its active bookings are one atomic write. Keep audit state without exposing it as an active reservation. Rebooking a released seat is permitted while the class remains bookable and there is capacity.
- T2 lists only the caller's future active reservations for the selected gym. A coverage-lapsed Student may reach that read and their cancellation through their still-valid selected membership, but cannot read the general agenda or create a booking. Return only safe, necessary class and reservation data; use bounded results. Do not change the existing agenda response contract or use its totalCount as a seat count.
- Exercise public HTTP behavior, including eligibility, duplicates/competing requests, own-only reads and cancellation, expiry/start boundaries, and preserved state on rejected admin edits. Check the additive, unapplied migration offline, with a safe forward-only downgrade boundary. Do not infer live SQL Server concurrency from fixture tests.

## Log

L1 — User: “sigamos con lo proximo” after the class agenda delivery.

L2 — The user chose to defer plan limits, allow cancellation until start even with expired coverage, protect scheduled time and minimum capacity while active bookings exist, invalidate bookings with class cancellation, and allow a narrow read of the student's own future active reservations without coverage. The weekly limit, waitlist and messaging from `ClassBookingScreen` are deferred.

L3 — User selected “Confirmar y empezar a programar” on the written design.

L4 — T1 RED: 10 expected HTTP failures on missing routes. First GREEN attempt hit a generated-designer compile error (zero tests); after correction, 14 HTTP tests passed. Focused regressions first exposed two stale MVC inventory assertions (71 vs. 73 actions); final run passed 84. The SQLite fixture exercises last-seat contention, the cancellation start boundary, and rollback on a competing admin write; SQL generation and rollback refusal were verified offline. The cohesive writes/admin/migration slice is above `7401606`: 893 authored changed lines and 1,465 generated EF lines before tracking. No live SQL or migration application.

L5 — Resumed on `feat/backend-operations`. T1 native review `review-10dddfa70fdedc22` for `7401606..9ee70dd` closed approved and acknowledged; candidate-view cleanup deferred. Independent verifier refused linked-worktree isolation before any runtime probes; no retry. Proceeding with the already-approved T2 on the committed write baseline without treating independent verification as passed.

L6 — T2's four public HTTP tests went RED (missing route) then GREEN; 55 focused checks passed. First complete suite failed two stale map inventories; after adding the explicit new map to both inventories, solution build succeeded without warnings or errors and all 1,283 tests passed without skips. T2 is `9ee70dd..db3113d` (434 insertions, 13 deletions); no new migration, frontend, or deployment.

L7 — T2 native review `review-142ae4faf72c22b3` closed approved and acknowledged; candidate-view cleanup deferred. Independent inspection found S4 consistent in committed source and S5 met in scope, but S4 is not independently verified at runtime. No supported linked-worktree isolation route; the known failing preparer was not retried.