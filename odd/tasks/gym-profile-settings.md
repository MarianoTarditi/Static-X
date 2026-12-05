# Gym profile settings — P2

First backend settings slice on `feat/backend-operations`, after `25b475d`. This is distinct from platform administration; no applied schema or publication.

## Specs

- S1 — Prior design: “Consultar y guardar el nombre visible, la dirección, el teléfono y el correo de contacto. Si no hay nombre visible configurado, se muestra el nombre actual del gimnasio.”
- S2 — Prior design: “Limitar la operación al administrador del gimnasio seleccionado. El servidor toma el gimnasio de la sesión y protege la escritura con CSRF. No se toca el nombre registrado en plataforma, la suscripción ni la habilitación.” Preserve memberships and credentials; no platform-only or trainer authority.
- S3 — Prior agreed boundary: “El logo queda para después”. Only backend; no automatic exposure to students, external sends, frontend, platform changes or migration application.

## Tasks

- T1 — S1–S3 — implement selected-gym administrator GET/PUT and persisted nullable settings with focused checks, offline migration and docs — in progress — commit pending.

## Log

L1 — User: “vamos con ello”.

L2 — Technical design: `GET`/`PUT /api/gym/settings/profile`, separated from platform controller. Reuse GymService/IGymService, GymRepository/IGymRepository and the existing BLL GymProfile map owner. Keep platform name intact; return nullable configured `displayName` plus `effectiveDisplayName` fallback. Treat the contact data as optional and admin-only; trim, bound and validate independently. Do not choose gym or actor from the request. Use a draft additive migration and inspect offline; do not touch real databases. New focused P2 checks only, not the stopped P0 verification path.

L3 — HTTP RED: 8 cases failed against absent routes (404). Final GREEN: 10 profile HTTP cases, including live membership recheck under the write lock; 80 targeted subscription, platform, architecture, mapping, DTO and offline migration regressions passed. The platform controller remains untouched. The additive migration has not been applied; no active SQL Server locking or migration execution was observed.
