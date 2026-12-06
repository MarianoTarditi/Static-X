# Class schedule — write API

T1 ships only writes for single class occurrences. There are no agenda endpoints, room records, bookings, waitlists or attendance in this unit. The configured capacity is not an occupancy or availability count.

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

The no-store receipt returns `id`, the six settings above, `isCancelled`, and an opaque `revision` UUID. Send the `X-Class-Revision` header returned by the previous successful write (a 32-digit hexadecimal UUID without hyphens) unchanged when editing or cancelling. A valid current revision on a no-op update or repeat cancellation is preserved; cancelled occurrences cannot be rescheduled. Cancellation preserves the settings and does not require the previously assigned trainer to remain eligible.

Invalid settings, revision headers, unavailable trainers, and failed CSRF checks return `400`. Authentication and role failures use `401` and `403`. Missing and foreign occurrences both return `404`. A stale revision, attempted reschedule of a cancelled class, or overlap returns `409`. Response errors do not expose provider details or foreign tenant data.

The DAL transaction takes the existing gym-row mutex before rechecking administrator membership/revision, gym enablement, trainer eligibility, expected occurrence revision, and competing occurrences. Overlap is tested only for the same trainer in the selected gym, treating intervals as half-open and ignoring cancelled occurrences. The class FK preserves membership provenance by linking `(TrainerAccountId, GymId)`. Instants are stored as UTC ticks so both SQL Server and the isolated SQLite test fixture compare them without dropping precision.

`20261203000000_AddClassSchedule` is an **unapplied**, additive migration. Its downgrade is intentionally unsupported before SQL generation; there is no destructive fallback. Offline SQL generation and the SQLite HTTP fixture do not prove locking behavior on a deployed SQL Server. Applying the migration and checking SQL Server execution/concurrency require separate authorization.
