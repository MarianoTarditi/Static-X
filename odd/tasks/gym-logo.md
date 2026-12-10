# Gym logo — private administrator operations

Second P2 backend slice on `feat/backend-operations`, after `71d3d77`. No external storage or deployment changes.

## Specs

- S1 — Prior proposal: “Consultar, subir, reemplazar y quitar el logo. Solo puede administrarlo quien tenga una membresía activa de administrador en el gimnasio seleccionado.”
- S2 — Prior proposal: “Aceptar PNG, JPEG y WebP, con límites de tamaño y dimensiones. El servidor valida el contenido real del archivo, no solo su extensión.”
- S3 — Prior proposal: “Mantener el logo anterior si falla el reemplazo. Si nunca se configuró uno, la API indica que no hay imagen para que el frontend pueda mostrar un marcador.”
- S4 — Prior boundary: “sin publicar todavía el logo en la app de alumnos ni generar enlaces públicos”. No frontend, migration application or deployment.

## Tasks

- T1 — S1–S4 — private write/read/delete, binary validation, persistence, focused HTTP/SQL tests and docs — blocked on native review — implementation `8d30392`, correction `3d7c9fa`; review range starts at `71d3d77`.

## Log

L1 — User: “vamos con ello”.

L2 — Technical proposal: `GET`, `PUT` and `DELETE` at `/api/gym/settings/profile/logo`. Private response with MIME established by bytes, no-store and nosniff; no logo => 404. Use bounded raw upload (max 1 MiB, max 1024 px per axis; dimensions from actual format), no client authority or path. Validate before any replacement; writes recheck membership/revision and gym under the existing tenant lock. Store one bounded binary logo per gym in its own EF table so ordinary gym queries do not fetch the bytes. Add a draft additive migration; down may drop only an empty logo table in a single guarded, fail-fast transactional batch. No new package or object-storage integration for this initial slice.

L3 — T1 RED: 7 public HTTP cases failed against the missing private logo contract. Final GREEN: 11 HTTP cases passed. Regression: 51 tests passed for the existing profile, OpenAPI and EF model, including draft migration checks. Validation inspects bounded format framing and dimensions; it does not perform pixel decoding or re-encoding. The initial slice is cohesive but larger than the usual review target: 1,246 authored insertions and 9 deletions, plus 1,330 generated migration/snapshot insertions before tracking updates. No migration application, external storage, or student/public delivery.

L4 — User selected “Sí, solo avance y corregir formatos (recomendado)”. Correction `3d7c9fa` preserves migration Up and rejects downgrade before SQL generation, accepts leading flagged WebP metadata, and rejects JPEG scans referencing undefined required tables. RED: 7 expected failures; GREEN: 18 passed; regression: 53 passed. Correction size: 152 of 200 diff lines.

L5 — Native review `review-85f908009d1db9b3` escalated (`native_stop_required`, `targeted_validator_rejected`). The validator passed the original correction criteria but reported `REG-001`: forward-only removes the prior empty-table downgrade. The candidate is not approved. No second correction cycle, migration application, push, or deployment.
