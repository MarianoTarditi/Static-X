# Gym payment transactions
Backend-only slice after the receipt change. Existing coverage and per-student history endpoints remain unchanged.

## Specs
- S1 — “listado de transacciones del gimnasio”, “separado del listado de cobertura por alumno”.
- S2 — “Solo administrador del gimnasio (recomendado)” — “Mantiene el permiso actual de cobranzas globales. El entrenador conserva el historial por alumno.”
- S3 — “Fecha del pago (recomendado)” — “Coincide con el criterio de cobranzas. La fila también devuelve la fecha y hora de registro.”
- S4 — “Nombre y referencia (recomendado)” — “Buscar por parte del nombre del alumno o por el ID exacto del pago, como pide el flujo del prototipo.”
- S5 — “Sí, identificados como anulados (recomendado)” — “El listado deja visible el historial completo, con filtros para ver solo vigentes o solo anulados.”

## Tasks
- [ ] T1 — S1–S5 — transaction commit `5007a704d1d627f0aa172af85695751bf2f0d5d4`; suite and native review passed; independent runtime verification unavailable.

## Log
- L1 — User: “vamos con ello”.
- L2 — Confirmed S2–S5 through the scope questionnaire. Frontend remains paused.
- L3 — Contract plan: additive `GET /api/payments/transactions`; bounded paid-on date range and pagination, optional method/void state/name/exact payment ID; existing persisted data only; stable newest-paid-date/ID order. No cash closing, write path, schema work, or rollout.
- L4 — RED: 25 new HTTP cases hit 404. GREEN: 51 focused HTTP cases and 1,148 full-suite tests passed; build and diff check passed. Independent verifier did not run the uncommitted overlay and requires a committed candidate. Native assessment could not resolve untracked scope in the shared worktree.
- L5 — Isolated branch `review/gym-payment-transactions`: receipt `b972cec3335ed691e1d791030092037222f7b177` (25 focused passes), then transactions `5007a704d1d627f0aa172af85695751bf2f0d5d4` (1,148 isolated suite passes). Native review `review-e1da112ba7b9e324` closed with approved acknowledgement and two non-blocking findings (R3-001 and R4-001). Independent verifier could not run VSTest (missing local app-data) and then NuGet restore (`path1` null) in its clean environment; zero tests ran in that verifier.
