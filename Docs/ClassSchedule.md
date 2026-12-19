# Class schedule API

> **Status: removed (17/12/2026).** Class scheduling, bookings, the trainer agenda and reminders were removed from `thesis/core-use-cases` in commit `d4733db`. The full code lives in the `archive/scheduling-reminders-import` branch. This document describes that archived feature, not the current product.

The backend manages single class occurrences and [Student bookings](ClassBookings.md). Students can [join and manage their own waitlist entry](ClassBookings.md#student-waitlist). Selected gym administrators can [read the queue and assign a seat manually](ClassBookings.md#administrator-waitlist). There are no room records or attendance. The configured capacity is not an occupancy or availability count.

## Read the agenda

| Method and path | Required session | Success |
| --- | --- | --- |
| `GET /api/classes` | Selected, live GymAdmin | `200` with active and cancelled occurrences, including their revisions |
| `GET /api/student/me/classes` | Selected, live Student with current payment coverage | `200` with only non-cancelled occurrences |

These reads require no CSRF token. Only the selected membership supplies the gym; neither endpoint accepts a gym, role, or visibility selector. Trainer, platform-only, and unselected sessions cannot read either agenda. A Student with expired coverage can still [view their own upcoming bookings and cancel them](ClassBookings.md), but cannot use the general agenda or reserve new seats.

- Supply `from` and `to` as ISO timestamps with seconds, an explicit `Z` or numeric offset (`±HH:mm`), and up to seven fractional digits. Encode a positive offset's `+` as `%2B`. For example: `?from=2026-12-04T09:00:00-03:00&to=2026-12-11T09:00:00-03:00`.
- After conversion to UTC, the window must be strictly positive and at most 31 elapsed days. An occurrence matches when `startsAt < to` and `endsAt > from`: overlapping occurrences are included, but one that only touches a boundary is not.
- `page` defaults to 1 (range: 1–100,000); `pageSize` defaults to 50 (range: 1–100). Order is ascending by start instant, then by occurrence ID to break ties. Each request reads current data, not a snapshot carried across pages.
- The no-store response fields are `items`, `page`, `pageSize`, and `totalCount`. The count is taken after gym, window, and visibility filtering and before paging. An empty page returns `items: []`. Both item types contain `id`, `name`, UTC `startsAt` and `endsAt`, `capacity`, and nullable `room`. Student items also include `availableSeats`: capacity minus unreleased bookings and unexpired unresolved offers for that occurrence in the selected gym, floored at zero. It is calculated when the page is read and does not mean booking is open or guarantee a seat. Student agenda items include no booking identities or payment details. Staff items instead include `trainerAccountId`, `isCancelled`, and `revision`. To edit or cancel an occurrence, send that item's revision without hyphens in `X-Class-Revision`.
- Invalid intervals or pagination return `400` with a Spanish problem response. No valid session returns `401`; a valid but unauthorized session or missing Student coverage returns `403`. An unavailable Student coverage lookup returns `503`.

## Read personnel details

| Method and path | Required session | Success |
| --- | --- | --- |
| `GET /api/classes/{id}/occupancy` | Selected, live GymAdmin or Trainer (the existing reception roles) | `200` with `capacity`, `activeReservationCount`, `availableSeats`, and `isCancelled` |
| `GET /api/classes/{id}/enrollees` | Selected, live GymAdmin only | `200` with `items`, `page`, `pageSize`, and `hasMore`; each item contains only `firstName` and `lastName` |

These GETs use the class UUID and the live selected gym membership, with no CSRF token, body, gym selector, or platform bypass. They return `Cache-Control: no-store` and do not widen access to the agenda or to class writes. Trainers cannot request names and their occupancy read does not query attendee identities.

- Occupancy counts only unreleased bookings for the class in the selected gym. Available seats are capacity minus that count and unexpired unresolved waitlist offers, floored at zero; they do not indicate whether booking is open. Offers are not enrollees and never appear in the roster. The Student agenda uses the same hold-aware availability. A cancelled class still shows its configured capacity, with zero active reservations, `isCancelled: true`, and an empty roster.
- Roster pagination uses `page` (default 1; range 1–100,000) and `pageSize` (default 50; range 1–100). Items are ordered by ficha ID for stable paging, without returning that ID. An empty page has `items: []` and `hasMore: false`. Reads are live and later pages may change as reservations change. The roster exposes no identifiers, contact details, credentials, or payment data.
- Invalid UUIDs or pagination return a Spanish `400` problem response. Missing or stale authentication returns `401`; insufficient selected authority returns `403`. Missing and foreign classes return the same Spanish `404` problem response. Unexpected errors use a generic Spanish `500` problem response.

## Write occurrences

| Method and path | Request | Success |
| --- | --- | --- |
| `POST /api/classes` | JSON settings | `201` with the saved occurrence |
| `PUT /api/classes/{id}` | JSON settings and `X-Class-Revision` | `200` with the replacement |
| `POST /api/classes/{id}/cancel` | No body; `X-Class-Revision` | `200` with the cancelled occurrence |

All writes require a selected live GymAdmin membership and `X-CSRF-TOKEN`. The selected session supplies the gym and actor; extra JSON fields never grant scope or modify the cancellation state. There is no platform bypass.

- `name`: required, nonblank, up to 120 characters; surrounding whitespace is trimmed.
- `trainerAccountId`: required opaque account ID, up to 450 characters, with no surrounding whitespace. The account must have a live Trainer membership in this gym.
- `startsAt`, `endsAt`: ISO timestamps with seconds, an explicit `Z` or numeric offset (`±HH:mm`), and at most seven fractional digits. For example, `2026-12-04T09:00:00-03:00`. The end must be strictly later than the start, and duration may not exceed 24 hours. Responses use UTC.
- `capacity`: integer from 1 through 10,000.
- `room`: optional display text up to 120 characters, trimmed, with blank treated as null. For example, `Sala 2`. It does not block the room for other classes.

The no-store receipt returns `id`, the six settings above, `isCancelled`, and an opaque `revision` UUID. Send the `X-Class-Revision` header returned by the previous successful write (a 32-digit hexadecimal UUID without hyphens) unchanged when editing or cancelling. A valid current revision on a no-op update or repeat cancellation is preserved; cancelled occurrences cannot be rescheduled. Active bookings prevent changing either scheduled instant or reducing capacity below the number of active seats. Cancellation preserves the settings, releases all active seats and closes active waitlist entries atomically, and does not require the previously assigned trainer to remain eligible.

Invalid settings, revision headers, unavailable trainers, and failed CSRF checks return `400`. Authentication and role failures use `401` and `403`. Missing and foreign occurrences both return `404`. A stale revision, attempted reschedule of a cancelled class, overlap, or change that conflicts with active bookings returns `409`. Response errors do not expose provider details or foreign tenant data.

The DAL transaction takes the existing gym-row mutex before rechecking administrator membership/revision, gym enablement, trainer eligibility, expected occurrence revision, and competing occurrences. Overlap is tested only for the same trainer in the selected gym, treating intervals as half-open and ignoring cancelled occurrences. The class FK preserves membership provenance by linking `(TrainerAccountId, GymId)`. Instants are stored as UTC ticks so both SQL Server and the isolated SQLite test fixture compare them without dropping precision.

Live waitlist offers also prevent changing either scheduled instant, and capacity cannot fall below confirmed bookings plus live offers. Cancellation closes unresolved offers alongside bookings and queue entries atomically, including rollback on a class-write conflict. Offer deadlines and own read/confirm/decline contracts are documented in [ClassBookings.md](ClassBookings.md#own-waitlist-offers-t2). The [bounded T3 reconciler](ClassBookings.md#automatic-reconciliation-t3-inactive-by-default) includes existing future vacancies and post-start expiry closure only for externally opted-in gyms; its allowlist is empty by default and no gym has been activated by this work. Messaging remains unimplemented.

`20261203000000_AddClassSchedule` is an **unapplied**, additive migration. Its downgrade is intentionally unsupported before SQL generation; there is no destructive fallback. Offline SQL generation and the SQLite HTTP fixture do not prove locking behavior on a deployed SQL Server. Applying the migration and checking SQL Server execution/concurrency require separate authorization.
