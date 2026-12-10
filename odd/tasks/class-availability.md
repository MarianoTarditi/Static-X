# Class availability and personnel detail

Backend-only continuation on `feat/backend-operations` above `db3113d`. Preserve existing worktree edits.

## Specs

- S1 — “Agenda del alumno: mostrar cupos disponibles, sin exponer identidades ni datos de pago.”
- S2 — “Detalle para el personal autorizado: mostrar capacidad, reservas activas y el listado de inscriptos de esa clase, limitado al gimnasio seleccionado.
   Antes de implementarlo, definiríamos si recepción puede ver los nombres o solo la ocupación.”
- S3 — “Después seguiría con lista de espera. Dejaría la promoción automática, el plazo de confirmación y WhatsApp para una entrega separada: ahí ya entran
  vencimientos, reintentos y la regla de quién se queda con el próximo cupo.”
- S4 — “El alumno puede anotarse, consultar su posición y salir. Administración puede asignar el cupo al primero elegible de la lista, sin automatización.”
- S5 — “La reserva directa no puede saltar la fila. Administración asigna el cupo al primero elegible; hasta entonces, nadie lo recibe automáticamente.”

## Tasks

- T1 — S1 — Student agenda availability, HTTP tests and docs — implemented in `a2019d1`, full suite and native review passed; independent source inspection only, runtime unavailable.
- T2 — S2 — personnel-only class detail — implemented in `3c9bbc3`, full suite and native review passed; independent source inspection only, runtime unavailable.
- T3 — S3–S5 — additive unapplied waitlist storage and offline schema evidence — implemented in `0f1119a`; local suite/native review passed; independent runtime unavailable.
- T4 — S3–S5 — Student join, own position and leave; protected direct reservation and cancellation cleanup under the gym mutex — implemented in `d698549`; local suite, differential and native review passed; independent runtime unavailable.
- T5 — S3–S5 — admin-only paginated queue and manual first-eligible assignment under the same lock — implemented in `da13d80`; local suite, differential and native review passed; independent runtime unavailable.

## Log

L1 — User:

hagamos eso en ese orden:

 - Agenda del alumno: mostrar cupos disponibles, sin exponer identidades ni datos de pago.
 - Detalle para el personal autorizado: mostrar capacidad, reservas activas y el listado de inscriptos de esa clase, limitado al gimnasio seleccionado.
   Antes de implementarlo, definiríamos si recepción puede ver los nombres o solo la ocupación.

 Después seguiría con lista de espera. Dejaría la promoción automática, el plazo de confirmación y WhatsApp para una entrega separada: ahí ya entran
 vencimientos, reintentos y la regla de quién se queda con el próximo cupo.

L2 — T1 adds `availableSeats` to existing Student agenda rows. It denotes nonnegative capacity minus active reservations at query time, not a promise or an indication that booking is open. Preserve class selection, UTC, tenant, roles, coverage, pagination, and staff agenda. No schema or frontend changes.

L3 — T1 `db3113d..a2019d1` (138 insertions, 23 deletions). RED: six expected failures; GREEN: all 14 focused tests. Clean solution build and 1,287 tests passed, none failed or skipped. Scratch HTTP differential compared four public staff responses against the baseline (status, cache, content type, body with request-specific IDs normalized, and runner exit/stderr); all matched. Native `review-6ae31827f85872bb` approved and acknowledged; candidate-view cleanup deferred. Independent source inspection found no defect but runtime isolation is unavailable. T2 is waiting on reception visibility.

L4 — User selected “Solo ocupación (recomendado)”: “Recepción ve capacidad, reservas activas y cupos libres. El listado con nombres queda reservado a administración.” Reception follows existing selected GymAdmin/Trainer reception roles, not a new role or permission. Use separate class-detail GETs: occupancy for those two roles, and paged names for live selected GymAdmin only. Do not broaden the admin agenda or writes. Derive gym and role from live selected membership; missing and foreign classes return the same 404. Trainer requests must never query or receive names, identifiers of attendees, contact details, or payment fields. Use unreleased same-gym bookings; retain cancelled classes as an authorized detail with zero active reservations and an empty list, distinguish cancelled from bookable. No frontend, waitlist, schema, or deployment changes.

L5 — T2 `a2019d1..3c9bbc3` (645 additions, 7 deletions; two role-specific reads and their integration tests in one risk slice). Nine expected RED failures, 15 final focused passes, clean build, full suite 1,297 passed (0 failed/skipped). Native `review-9fdde5cdf701b6b6` approved and acknowledged; candidate-view cleanup deferred. Independent source inspection found no defect, with zero independent runtime probes. T3 needs the manual-assignment scope clarified before implementation.

L6 — User selected “Permitir asignación manual (recomendado)”: “El alumno puede anotarse, consultar su posición y salir. Administración puede asignar el cupo al primero elegible de la lista, sin automatización.” Automatic promotion, confirmation deadlines and WhatsApp remain out. The product decision still open is whether a released seat is protected from direct booking while an eligible queue entry is waiting.

L7 — User selected “Dar prioridad a la lista (recomendado)”: “La reserva directa no puede saltar la fila. Administración asigna el cupo al primero elegible; hasta entonces, nadie lo recibe automáticamente.” Use gym/class FIFO order with a persisted per-class sequence assigned under the existing lock; one active entry per gym/class/ficha. Recheck pre-start, class state, available capacity and the candidate's live same-gym Student/ficha and payment coverage under the lock. New direct reserves may not take a seat while any eligible entry is active; preserve successful repeats for existing seats. Existing waiters keep FIFO order if coverage temporarily lapses, but are skipped for assignment while ineligible. Own position and leave mirror own bookings (selected live Student with explicit own ficha including after coverage lapse; leave is CSRF-protected); no other Student identities. Join when the class is full or eligible waiters already protect free seats, with current coverage and no existing active seat. Cancelled classes close active entries under the existing write lock. Use a caller-supplied expected head entry ID only to reject stale/repeated manual assignment, never to choose a later entry. No automation, deadlines, WhatsApp, schema application, or frontend. T3–T5 are dependent slices and are not a deployable feature until T5 is complete.

L8 — T3 storage design: a tenant-bound queue entry retains ID, gym/class/ficha, monotonic per-class FIFO sequence, enqueue timestamp, and nullable closure timestamp and reason for voluntary leave, class cancellation, or manual assignment. Use the restrictive composite principals already used by ClassBooking, a filtered unique active entry per gym/class/ficha, unique gym/class/sequence, and an active-queue lookup index if needed by that query. Preserve all existing migration identities; add an unapplied forward-only draft following ClassBookings; verify offline and with isolated relational fixtures.

L9 — T3 `3c9bbc3..0f1119a`: 341 authored additions plus 1,479 migration designer lines; 10 expected RED failures, 10 focused GREEN passes, clean solution build and 1,307 full-suite passes. SQL Server verification offline only. `review-1dcb2724cd06bf4e` approved and acknowledged; candidate-view cleanup deferred. Independent source inspection found no defect; no independent runtime probes. T4 starts from this committed draft, no deployment or migration application.

L10 — T4 `0f1119a..d698549` (638 additions, 27 deletions). Three intended route RED failures, 60 focused passes after correcting a test compile issue; clean build and 1,315 full-suite passes. Eleven sibling HTTP responses matched the baseline in a throwaway differential. Native `review-5f4e307396f77143` closed approved and acknowledged; candidate-view cleanup deferred. Independent source inspection found no confirmed blocker; no independent runtime probes. T5 is now authorized on this committed baseline. Use an administrator-only, bounded name-and-entry-ID FIFO page (plus next eligible entry ID without coverage/payment details) and a CSRF-protected assignment request with the expected entry ID. Recompute authority, class/start/capacity and the eligible head under the mutex. Never pick a later entry on mismatch; close the queue entry and reserve its seat atomically.

L11 — T5 `d698549..da13d80` (800 additions, 11 deletions; manual assignment and role/atomicity tests in one risk slice). Eleven intended route RED failures after fixture correction; 11 final focused passes. After updating two stale action/map inventories, clean build and 1,326 full-suite passes, no failures/skips. Thirteen direct-reservation responses matched the baseline in an isolated differential. Native `review-c8e1685718a70ee2` closed approved and acknowledged; candidate-view cleanup deferred. Independent source inspection found no confirmed blocker; zero isolated runtime probes, no live SQL Server. No frontend, automatic promotion/deadlines/WhatsApp, migration application, or publication. Backend implementation is complete for the approved scope; deployment is not authorized or verified.
