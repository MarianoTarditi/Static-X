# Student roster read model
Backend-only StudentsScreen slice. No frontend, assignments, bulk invitations, or imports.

## Specs
- S1 — “datos básicos de la ficha, estado de acceso a la app y cobertura”, con “paginación, búsqueda por nombre y filtros por estado”.
- S2 — “Solo nombre (recomendado)” — “Mantiene el alcance acordado. El listado anterior conserva su búsqueda por correo.”
- S3 — “No, solo invitación pendiente (recomendado)” — “Una invitación vencida o cancelada deja de figurar como pendiente; la ficha muestra «Sin cuenta» o «No disponible», según su vínculo.”

## Tasks
- [ ] T1 — S1–S3 — endpoint, projections, documentation and writer checks complete; independent verification and native review pending.

## Log
- L1 — User: “empeza por eso”.
- L2 — User selected S2 and S3 in the questionnaire. The proposed list excludes assignment, bulk invitation and import.
- L3 — Implementation plan: `GET /api/students/roster` with existing staff authorization, selected gym only, no-store, no schema changes. Include coverage and account-admission state as separate facts; no overall access or delivery promise. Preserve previous student/payment/activation endpoint contracts and their ownership. Include bounded pages, stable sorting (coverage end ascending, no-payment last, ID ties), and independent tests.
- L4 — Writer RED: 15 cases returned 404. GREEN: 20 focused passes, including SQLite query count and offline SQL Server translation; solution build clean and 1,141 suite passes.
