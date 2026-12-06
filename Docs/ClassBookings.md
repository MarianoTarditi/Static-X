# Class booking writes

| Method and path | Required session | Success |
| --- | --- | --- |
| `POST /api/student/me/classes/{id}/booking` | Selected, live Student with current payment coverage | `204`, one active seat for the caller |
| `DELETE /api/student/me/classes/{id}/booking` | Selected, live Student; current payment coverage is not required | `204`, the caller's seat is released |

Use the class occurrence UUID from the [agenda](ClassSchedule.md) as `id`. Send `X-CSRF-TOKEN` with either write. No request body or gym, student, or role selection is needed. Both actions return `Cache-Control: no-store`. Only the selected Student membership and its explicitly linked same-gym ficha identify whose seat to change.

The class must not have started. A reserve also requires an uncancelled occurrence, an active ficha, and coverage that has already begun and has not expired in the Buenos Aires business calendar. Repeating a valid reserve for the same class uses the existing seat, even at capacity. A successful cancellation frees the seat immediately without changing payment or membership state; the caller may book again if eligible and space remains. Cancellation does not require coverage, but the [general Student agenda](ClassSchedule.md) still does.

- `400`: invalid CSRF or an all-zero class UUID. An identifier not matching the route's UUID format does not match the endpoint.
- `401` / `403`: missing or stale session, insufficient selected authority, or (reserve only) missing current coverage.
- `404`: missing or foreign class; for cancellation this is also the response when the caller has no active seat in that class. The response does not distinguish foreign classes or another student's seat from absence.
- `409`: full class, attempted reserve of a cancelled class, or attempted change at or after the start.
- `500`: unexpected booking failure. `503`: the initial payment lookup for reserve is temporarily unavailable. Error responses do not expose provider details.

Administrator writes still use the existing class revision. While a class has active bookings, its start and end instants cannot change, and its capacity cannot be reduced below the number of active seats. Cancelling the class releases every active seat in the same transaction and keeps booking history.

Seat counts, decisions based on post-lock UTC time and current coverage, and writes are serialized under the existing gym mutex in a read-committed transaction. The booking draft binds both the class and the ficha to the booking gym and enforces a single active booking per gym, class and ficha with a filtered unique index. Released rows are retained as history.

`20261204000000_AddClassBookings` is additive, forward-only, and unapplied. SQL Server scripts are checked offline; SQLite HTTP tests exercise the application decisions but do not establish SQL Server lock behavior. Deployment, a booking list, plan-based limits, waitlists, notifications, attendance, and QR integration are not part of this slice.
