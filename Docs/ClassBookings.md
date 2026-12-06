# Student class bookings

| Method and path | Required session | Success |
| --- | --- | --- |
| `GET /api/student/me/classes/bookings` | Selected, live Student; current payment coverage is not required | `200`, a page of the caller's upcoming active bookings |
| `POST /api/student/me/classes/{id}/booking` | Selected, live Student with current payment coverage | `204`, one active seat for the caller |
| `DELETE /api/student/me/classes/{id}/booking` | Selected, live Student; current payment coverage is not required | `204`, the caller's seat is released |

## Read your bookings

This separate GET requires no body, CSRF token, date window, or gym, role, or ficha selector. It returns only unreleased bookings for uncancelled classes that start strictly after the server's current UTC instant. The caller must still have a live selected Student session; only the active ficha explicitly linked to that account in the selected gym is considered. No linked active ficha or no matching bookings returns an empty page.

- `page` defaults to 1 (range: 1–100,000); `pageSize` defaults to 50 (range: 1–100). Results are ordered by class start, then class ID. Each page reads live data; class starts and cancellations can affect later pages.
- The no-store response contains `items`, `page`, `pageSize`, and `hasMore`. Each item contains `classId` (used for cancellation), `name`, UTC `startsAt` and `endsAt`, and nullable `room`. It exposes no account or ficha identifiers, seat counts, payment details, or class revisions. An empty page returns `items: []` and `hasMore: false`.
- Invalid pagination returns `400` with a Spanish problem response. Missing or stale authentication returns `401`; a valid session without selected Student authority returns `403`. Unexpected failures return a generic Spanish `500` without provider details.

## Reserve or cancel

Use the class occurrence UUID from the [agenda](ClassSchedule.md) or the booking list above as `id`. Send `X-CSRF-TOKEN` with either write. No request body or gym, student, or role selection is needed. Both actions return `Cache-Control: no-store`. Only the selected Student membership and its explicitly linked same-gym ficha identify whose seat to change.

The class must not have started. A reserve also requires an uncancelled occurrence, an active ficha, and coverage that has already begun and has not expired in the Buenos Aires business calendar. Repeating a valid reserve for the same class uses the existing seat, even at capacity. A successful cancellation frees the seat immediately without changing payment or membership state; the caller may book again if eligible and space remains, unless an eligible waitlist entry protects the seat. Cancellation does not require coverage, but the [general Student agenda](ClassSchedule.md) still does.

- `400`: invalid CSRF or an all-zero class UUID. An identifier not matching the route's UUID format does not match the endpoint.
- `401` / `403`: missing or stale session, insufficient selected authority, or (reserve only) missing current coverage.
- `404`: missing or foreign class; for cancellation this is also the response when the caller has no active seat in that class. The response does not distinguish foreign classes or another student's seat from absence.
- `409`: full class, attempted reserve of a cancelled class, or attempted change at or after the start. A new direct reserve for a free seat returns `409` with the title `La lista de espera tiene prioridad para los cupos disponibles.` if any eligible waitlist entry is active. A valid repeat of an existing reservation still succeeds.
- `500`: unexpected booking failure. `503`: the initial payment lookup for reserve is temporarily unavailable. Error responses do not expose provider details.

Administrator writes still use the existing class revision. While a class has active bookings, its start and end instants cannot change, and its capacity cannot be reduced below the number of active seats. Cancelling the class releases every active seat and closes every active waitlist entry in the same transaction, retaining both histories.

Seat counts, decisions based on post-lock UTC time and current coverage, and writes are serialized under the existing gym mutex in a read-committed transaction. The booking draft binds both the class and the ficha to the booking gym and enforces a single active booking per gym, class and ficha with a filtered unique index. Released rows are retained as history. The separate [personnel class detail GETs](ClassSchedule.md#read-personnel-details) exclude released bookings; reception roles can read counts, but only the selected GymAdmin can read the paged names.

`20261204000000_AddClassBookings` is additive, forward-only, and unapplied. SQL Server scripts are checked offline; SQLite HTTP tests exercise the application decisions but do not establish SQL Server lock behavior. Deployment, plan-based limits, notifications, attendance, and QR integration are outside this scope.

## Waitlist storage draft (T3)

`20261205000000_AddClassWaitlist` is additive, forward-only and unapplied. It creates empty storage with no backfill. Each entry binds the class and ficha to the same gym through restrictive composite foreign keys. A filtered unique index allows one active entry per gym, class and ficha. Closing an entry retains its enqueue time and sequence, and records both a closure time and a reason (voluntary leave, class cancellation or manual assignment).

The positive FIFO sequence is unique within each class across both active and closed entries. Joining assigns the next sequence under the existing gym mutex; rejoining never reuses an old sequence. Offline SQL Server checks and isolated SQLite fixtures validate the draft and relational constraints, not SQL Server concurrency.

## Student waitlist

| Method and path | Required session | Success |
| --- | --- | --- |
| `POST /api/student/me/classes/{id}/waitlist` | Selected, live Student with current payment coverage | `204`, enrolled (or already actively enrolled) |
| `GET /api/student/me/classes/{id}/waitlist` | Selected, live Student; coverage is not required | `200`, `{"position":1}` for the first active entry |
| `DELETE /api/student/me/classes/{id}/waitlist` | Selected, live Student; coverage is not required | `204`, own entry closed |

Use the class occurrence UUID. These no-store actions accept no request body or scope selectors; the two writes require `X-CSRF-TOKEN`. Each action uses only the ficha explicitly linked in the selected gym. Position is one-based in active FIFO order, including temporarily ineligible entries, and is not a promise of a seat. No IDs, other participants, times or payment fields are included. Started and cancelled classes have no visible position.

Join requires an active ficha with coverage in the Buenos Aires business calendar, a future uncancelled class and no existing seat. A new entry is permitted only when the class is full or an eligible waitlist entry already protects its free seats. Repeating an eligible join leaves the original position unchanged. Leaving closes the entry before the class starts; rejoining goes to the end. Expired coverage does not remove entries or change their order.

When checking priority for a free seat, the gym-locked transaction skips entries without a live same-gym Student membership, active linked ficha or current coverage from the latest nonvoid payment, and entries that already hold an active seat. Skipped entries are not consumed. A seat release does not assign a seat to anyone.

- `400`: an all-zero class UUID or invalid CSRF on either write. A malformed UUID does not match the route.
- `401` / `403`: missing or stale session, insufficient selected authority, or missing current coverage on join.
- `404`: missing or foreign class; position and leave also return `404` without an active own entry.
- `409`: attempting to join a started or cancelled class, leave after the start, join with an existing reservation, or join a class with seats open for direct booking.
- `500` / `503`: unexpected failure, or a temporarily unavailable initial coverage lookup on join. Error messages are in Spanish and do not expose provider details.

## Administrator waitlist

Both endpoints require a live selected `GymAdmin` membership in the class's gym. They return `Cache-Control: no-store`. Unknown and cross-gym classes both return `404`; Trainer and platform privileges do not grant access.

| Endpoint | Contract |
| --- | --- |
| `GET /api/classes/{id}/waitlist` | `200` with `items`, `page`, `pageSize`, `hasMore` and nullable `nextEligibleEntryId`. Page range: 1–100,000 (default 1); page size: 1–100 (default 50). Each active FIFO entry exposes only `entryId`, `firstName` and `lastName`. |
| `POST /api/classes/{id}/waitlist/assign` | Send `X-CSRF-TOKEN` and JSON `{"expectedEntryId":"<entry UUID>"}`. Returns `204` after reserving the seat and closing exactly that entry in one transaction. |

The advisory ID can be on a later page and can be present even when the class is full. It is null where there is no eligible entry or assignment is closed. A cancelled class has an empty queue. Neither endpoint exposes ficha or account identifiers, coverage details, or payment data. GET never reserves a seat.

Assignment uses the current administrator membership and revision, class state, capacity, and first eligible entry under the gym mutex. It requires a strictly future start and an active same-gym ficha and Student membership with current Buenos Aires business-date coverage and no existing active seat. An ineligible entry stays in the queue. A stale ID, including a retry of an earlier success, returns `409` even if seats remain, rather than assigning someone else. A closed or full class also returns `409`. The queue and booking are unchanged on rejection.

There is no automatic promotion, confirmation deadline or notification in the current endpoints. The schema drafts remain unapplied; completing these endpoints does not authorize deployment.

## Waitlist offer storage draft (T1)

`20261206000000_AddClassWaitlistHolds` is additive, forward-only and unapplied. It creates empty hold storage without altering existing queue rows or backfilling offers. Each hold has an opaque ID and links to the exact FIFO entry, with the same gym, class and ficha enforced by a restrictive composite foreign key. Existing restrictive class and ficha links still apply through that entry.

A hold records UTC issue and expiry times with a positive duration. Closing it retains the row and requires both a closure time (not before issue) and a reason: confirmed, declined, expired or class cancelled. Queue history also accepts offer confirmation, decline and expiry, without changing the existing reasons or FIFO sequence. Filtered unique indexes allow only one unresolved hold for an entry or for a gym/class/ficha. Deadline and exact-entry history indexes support bounded lookups.

This draft does not issue, resolve or count holds as seats. The runtime deadline (the earlier of 30 minutes after issue and class start), capacity protection, and student actions belong to later work. SQL Server scripts are checked offline; isolated SQLite tests validate relational constraints, not SQL Server concurrency.
