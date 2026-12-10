# Gym profile settings — P2

First backend settings slice on `feat/backend-operations`, after `25b475d`. This is distinct from platform administration; no applied schema or publication.

## Specs

- S1 — Prior design: “Consultar y guardar el nombre visible, la dirección, el teléfono y el correo de contacto. Si no hay nombre visible configurado, se muestra el nombre actual del gimnasio.”
- S2 — Prior design: “Limitar la operación al administrador del gimnasio seleccionado. El servidor toma el gimnasio de la sesión y protege la escritura con CSRF. No se toca el nombre registrado en plataforma, la suscripción ni la habilitación.” Preserve memberships and credentials; no platform-only or trainer authority.
- S3 — Prior agreed boundary: “El logo queda para después”. Only backend; no automatic exposure to students, external sends, frontend, platform changes or migration application.

- S4 — User: “vamos con el primer paso, cuando terminemos seguimos con el segundo”. Prior first step: “si el gimnasio ya guardó datos de contacto, la reversión debe detenerse sin borrar nada, incluso si la herramienta que ejecuta el script intenta continuar tras un error. Lo comprobaría sobre el SQL generado, sin tocar una base real.”

## Tasks

- T1 — S1–S3 — implement selected-gym administrator GET/PUT and persisted nullable settings with focused checks, offline migration and docs — implemented in `c65e4f3` — focused checks and native review passed; independent and live SQL Server verification not established.
- T2 — S4 — guarded downgrade implemented in `71d3d77` and proven offline; native review approved. Independent/live SQL Server verification not established.

## Log

L1 — User: “vamos con ello”.

L2 — Technical design: `GET`/`PUT /api/gym/settings/profile`, separated from platform controller. Reuse GymService/IGymService, GymRepository/IGymRepository and the existing BLL GymProfile map owner. Keep platform name intact; return nullable configured `displayName` plus `effectiveDisplayName` fallback. Treat the contact data as optional and admin-only; trim, bound and validate independently. Do not choose gym or actor from the request. Use a draft additive migration and inspect offline; do not touch real databases. New focused P2 checks only, not the stopped P0 verification path.

L3 — HTTP RED: 8 cases failed against absent routes (404). Final GREEN: 10 profile HTTP cases, including live membership recheck under the write lock; 80 targeted subscription, platform, architecture, mapping, DTO and offline migration regressions passed. The platform controller remains untouched. The additive migration has not been applied; no active SQL Server locking or migration execution was observed.

L4 — First-parent slice `25b475d..c65e4f3`; native review approved and acknowledged `review-d2061382e5db47cd` (deferred view cleanup). Non-blocking advisories identify a rollback batch boundary that needs hardening before deployment, phone validation coverage, and safe provider error classification. Full suite not rerun; known unavailable independent runner was not retried. No migration execution or publication.

L5 — User request in S4. Scope only the draft `AddGymProfileSettings` rollback, its offline test, and its operator doc. Keep migration ID, `Up`, snapshot, runtime paths, and other migration history unchanged. Put the configured-data guard and all four column drops in one protected SQL batch under the migration transaction; document a fail-fast, transactional script runner for EF migration history and subsequent batches. No logo implementation before T2 closes.

L6 — RED: generated SQL placed the rejection and four drops in five separate `GO` batches. GREEN: the offline test now proves all four drops appear only in the guarded `ELSE`, in the same transaction-participating batch. A committable transaction is required. The snapshot/history and reception migration regression tests also passed. No migration SQL was sent to a database.

L7 — Slice `c65e4f3..71d3d77`; 1 dedicated and 2 related offline checks passed. Native review approved and acknowledged `review-84e589b900d7143a`, no advisories; candidate-view cleanup deferred. No new full-suite or independent execution. Logo work has not begun.
