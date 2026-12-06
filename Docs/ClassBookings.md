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

The class must not have started. A reserve also requires an uncancelled occurrence, an active ficha, and coverage that has already begun and has not expired in the Buenos Aires business calendar. Repeating a valid reserve for the same class uses the existing seat, even at capacity. A successful cancellation frees the seat immediately without changing payment or membership state; the caller may book again if eligible and space remains. Cancellation does not require coverage, but the [general Student agenda](ClassSchedule.md) still does.

- `400`: invalid CSRF or an all-zero class UUID. An identifier not matching the route's UUID format does not match the endpoint.
- `401` / `403`: missing or stale session, insufficient selected authority, or (reserve only) missing current coverage.
- `404`: missing or foreign class; for cancellation this is also the response when the caller has no active seat in that class. The response does not distinguish foreign classes or another student's seat from absence.
- `409`: full class, attempted reserve of a cancelled class, or attempted change at or after the start.
- `500`: unexpected booking failure. `503`: the initial payment lookup for reserve is temporarily unavailable. Error responses do not expose provider details.

Administrator writes still use the existing class revision. While a class has active bookings, its start and end instants cannot change, and its capacity cannot be reduced below the number of active seats. Cancelling the class releases every active seat in the same transaction and keeps booking history.

Seat counts, decisions based on post-lock UTC time and current coverage, and writes are serialized under the existing gym mutex in a read-committed transaction. The booking draft binds both the class and the ficha to the booking gym and enforces a single active booking per gym, class and ficha with a filtered unique index. Released rows are retained as history. The separate [personnel class detail GETs](ClassSchedule.md#read-personnel-details) exclude released bookings; reception roles can read counts, but only the selected GymAdmin can read the paged names.

`20261204000000_AddClassBookings` is additive, forward-only, and unapplied. SQL Server scripts are checked offline; SQLite HTTP tests exercise the application decisions but do not establish SQL Server lock behavior. Deployment, plan-based limits, waitlist operations, notifications, attendance, and QR integration are not part of the booking slice.

## Waitlist storage draft (T3)

`20261205000000_AddClassWaitlist` is additive, forward-only and unapplied. It creates empty storage with no backfill. Each entry binds the class and ficha to the same gym through restrictive composite foreign keys. A filtered unique index allows one active entry per gym, class and ficha. Closing an entry retains its enqueue time and sequence, and records both a closure time and a reason (voluntary leave, class cancellation or manual assignment).

The positive FIFO sequence is unique within each class across both active and closed entries. Later writes must assign the next sequence under the existing gym mutex; closing or rejoining must not reuse an old position. Offline SQL Server checks and isolated SQLite fixtures validate the draft and relational constraints, not SQL Server concurrency.

There are no waitlist endpoints, seat protection, promotion, confirmation deadlines or notifications in this slice. Student operations, enforcement against bypassing the queue, and manual first-eligible assignment remain in T4–T5; the waitlist is not a deployable feature yet.
