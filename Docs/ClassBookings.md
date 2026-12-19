# Student class bookings

> **Status: removed (17/12/2026).** Class scheduling, bookings, the trainer agenda and reminders were removed from `thesis/core-use-cases` in commit `d4733db`. The full code lives in the `archive/scheduling-reminders-import` branch. This document describes that archived feature, not the current product.

## Assigned trainer attendance

### Attendance by activity

`GET /api/classes/attendance/report?from=2026-12-01&to=2026-12-31` returns `from`, `to`, `totalPresent`, and `activities` (`activity`, `presentCount`). The selected GymAdmin can request 1–366 inclusive Buenos Aires dates. The report uses the class start date, even when a trainer records or corrects the mark later. Counts include only present marks in noncancelled classes; absent and unmarked students, bookings alone, and reception entries do not contribute. An empty period returns zero and an empty list.

Activity is the current class name, grouped by exact text. Counts represent class attendances, so a student who attended multiple classes contributes once per class. Results are ordered by descending count, then by name. The report exposes no personal data and needs no additional schema change beyond attendance storage.

### Attendance roster and marks

| Endpoint | Behavior |
| --- | --- |
| `GET /api/classes/{classId}/attendance?page=1&pageSize=50` | Lists booked students with `studentId`, `firstName`, `lastName`, and `present` (`null` for unmarked), plus pagination metadata. |
| `PUT /api/classes/{classId}/attendance/{studentId}` | Accepts `{"present":true}` or `{"present":false}` and returns `204`. Marks and corrections are allowed from class start. Requires `X-CSRF-TOKEN`. |

Both actions require the live Trainer membership for the selected gym and assignment to the noncancelled class. Missing, foreign, cancelled or unassigned classes return `404`; writes also return `404` for a student without a current booking. A write before class start returns `409`. Repeating the same mark preserves its timestamp and actor. A correction replaces the previous mark, so the stored actor and timestamp describe the latest change. Reception check-ins do not mark class attendance. `20261208225908_AddClassAttendance` is an unapplied migration with no historical backfill.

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

Administrator writes still use the existing class revision. While a class has active bookings or live offers, its start and end instants cannot change, and its capacity cannot be reduced below confirmed seats plus unexpired unresolved offers. Cancelling the class releases every active seat and closes every active waitlist entry and unresolved offer in the same transaction, retaining their histories.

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

Manual assignment selects the first eligible **unoffered** entry, using only capacity not already reserved by a live offer. Offered entries remain visible in FIFO pages while live, but cannot be selected by `nextEligibleEntryId` or taken by manual assignment. An expired offered entry never regains its old priority, even before history reconciliation. Automatic offer issuance remains disabled by default; T4 adds only the dormant simulated notice lifecycle below. The schema drafts remain unapplied; completing these endpoints does not authorize deployment.

## Waitlist offer storage draft (T1)

`20261206000000_AddClassWaitlistHolds` is additive, forward-only and unapplied. It creates empty hold storage without altering existing queue rows or backfilling offers. Each hold has an opaque ID and links to the exact FIFO entry, with the same gym, class and ficha enforced by a restrictive composite foreign key. Existing restrictive class and ficha links still apply through that entry.

A hold records UTC issue and expiry times with a positive duration. Closing it retains the row and requires both a closure time (not before issue) and a reason: confirmed, declined, expired or class cancelled. Queue history also accepts offer confirmation, decline and expiry, without changing the existing reasons or FIFO sequence. Filtered unique indexes allow only one unresolved hold for an entry or for a gym/class/ficha. Deadline and exact-entry history indexes support bounded lookups.

T2 consumes this storage for the runtime below without changing or applying the draft. SQL Server scripts are checked offline; isolated SQLite tests validate relational constraints, not SQL Server concurrency.

## Own waitlist offers (T2)

| Endpoint | Contract |
| --- | --- |
| `GET /api/student/me/classes/{id}/waitlist/offer` | `200` with only `offerId` and UTC `expiresAt` for the caller's live offer. No coverage requirement. No live own offer returns `404`. |
| `POST /api/student/me/classes/{id}/waitlist/offers/{offerId}/confirm` | Bodyless, CSRF-protected; requires live payment coverage. `204` converts the exact own hold into one confirmed booking and closes its linked FIFO entry atomically. |
| `POST /api/student/me/classes/{id}/waitlist/offers/{offerId}/decline` | Bodyless, CSRF-protected; no coverage requirement. `204` closes the exact own offer and entry without creating a booking. |

All actions require a live selected Student membership and its explicitly linked active same-gym ficha, and return no-store responses. There is no participant, gym or role selector. Wrong/foreign class or offer IDs and another Student's offer return `404`; confirmation's existing coverage gate can reject first with `403`. Empty UUIDs return `400`; unavailable/expired/resolved offers return `409`. Errors use safe Spanish problem titles. Coverage exemptions are action-only on own read and decline, not on confirmation or the controller.

The deadline is exclusive: `now < min(issuedUtc + 30 minutes, class start)`, persisted as `expiresAt` by issuance. Confirmation uses the exact offer ID, not whichever entry the caller currently owns. Valid repeats of confirmation succeed only while its confirmed booking still exists and coverage remains current; they never recreate a released booking. Repeating a successful decline does not change history or a later entry. A decline cannot undo confirmation, nor can confirmation undo decline or expiry.

Pending live offers consume availability but are never counted as enrollees or included in the roster. Agenda availability, occupancy availability, direct reservation, queue joining, manual assignment, capacity reduction and class moves all account for holds. An offer owner must confirm the exact offer rather than reserve an additional free seat through direct booking. Confirmation and all competing writes acquire the same transaction-owned gym mutex and use one injected UTC decision instant for expiry and coverage.

Leaving an actively offered queue entry also declines the offer and closes both sides. Decline or expiry closes that entry permanently; a later eligible join appends a new sequence. Expired unresolved entries are excluded from positions, administrator pages and priority even before T3 reconciliation. An exact expired-offer action or own rejoin closes its expired history under the lock; GET does not mutate history. At expiry, own leave returns `404` after closing the expired entry. No rejection of a stale offer ID changes a newer entry.

SQLite tests use bounded server-side hold predicates over canonical UTC text, retaining fractional ticks without unsupported DateTimeOffset LINQ comparisons. Production SQL Server uses the mapped DateTimeOffset predicate. T2 adds no worker, issuance, per-gym activation, messaging, migration edits or schema application. T3 owns bounded automatic issuance/expiry reconciliation and explicit opt-in; WhatsApp remains separately scoped.

## Automatic reconciliation (T3, inactive by default)

`ClassWaitlistWorker` calls the scoped BLL reconciler and existing class repository. With an empty allowlist it exits without creating a scope, scanning or writing the database. No gym is opted in by shipped configuration or this task. Future activation requires separately authorized external `ClassWaitlist:GymIds` array entries (positive IDs, at most 256); the allowlist is copied and fixed for the host lifetime, so changes require a restart. BLL independently rejects gyms outside this allowlist. This internal worker permission is not an HTTP authority bypass.

Each attempt acquires the existing transaction-owned gym mutex, independently rechecks gym enablement and the exact same-gym class, and obtains a fresh injected UTC instant **after** lock acquisition. It closes up to 32 unresolved due holds and their exact entries atomically, including after class start, then offers up to 16 unheld seats in existing eligible FIFO order for an uncancelled future class. The deadline is the earlier of 30 minutes from issuance and class start. Eligibility retains explicit active ficha linkage, live Student membership and current coverage from the latest nonvoid payment. Ineligible entries are not consumed; previously offered entries cannot regain priority. Holds never auto-confirm a booking or become enrollees. Interactive manual assignment still uses only unheld capacity.

The worker visits one class per turn, rotating configured gyms after every attempt. Per-gym UUID keyset cursors advance before the write even for no-op or failing classes; reaching the end resets that gym's scan. New/existing future vacancies are included without relying on a cancellation event. Every attempt has a fresh async scope; failed contexts are disposed rather than retried. Normal turns wait one second, failures wait 30 seconds with sanitized logs, and host cancellation interrupts both work and delay. Fairness is eventual across finite candidate sets, not an offer-delivery latency guarantee; large allowlists/backlogs increase latency. Restart resets only advisory scan cursors: persisted holds, closures and the shared mutex provide duplicate/capacity safety. No messaging or external operations run.

Offline SQL Server translation tests render candidate, bounded due-closure and FIFO queries without a connection. Isolated relational tests exercise transaction-boundary competing writes, post-lock clock freshness, rollback after persisted replacement changes, bounded batching and restart-safe replay. These checks do **not** establish live SQL Server lock contention, execution plans, or deployment readiness. No model/migration change or schema application is part of T3.

## Durable simulated notices (T4, no runtime dispatch)

T4 stages exactly one pending notice alongside each newly issued reconciliation hold, in the same existing gym-mutex transaction and save boundary. It does not change FIFO, offer deadlines, confirmation or opt-in. Existing holds are not backfilled. The queue stores only the gym/offer identity, UTC processing timestamps, bounded attempt count, state and lease fence; it neither stores nor queries phone numbers, email addresses or recipients.

`20261207121804_AddClassWaitlistNotices` is additive, forward-only and **unapplied**. It adds an alternate gym/offer key to holds and empty notice storage with a restrictive tenant-bound FK, unique primary key `(GymId, OfferId)`, polling index and processing-state constraints. Prior migrations are unchanged. Snapshot/model parity and SQL generation are checked offline; relational fixtures use isolated SQLite `EnsureCreated`, not migration application.

### Simulation lifecycle

`ClassWaitlistNoticeProcessor.ProcessAsync` is an internal manually constructed entrypoint: one explicit positive gym ID, batch size 1–16. There is no DI registration, hosted dispatcher, production transport implementation, HTTP endpoint or UI. The only transport implementation lives in tests and receives opaque gym/offer IDs. Normal runtime can stage pending notices if reconciliation is separately enabled, but cannot mark them simulated/notified or send anything.

| State | Behavior |
| --- | --- |
| Pending | Claim only when `NextAttemptAt <= now`, ordered by due time then offer ID. |
| Processing | Increment the persisted attempt count and install a fresh opaque fence with a one-minute lease. An abandoned lease is recoverable at its exact deadline. |
| Simulated | A successful fake invocation completed while its claim and offer were still live; this is **not** evidence of real delivery. |
| Suppressed | The offer/entry is closed, expiry or class start has been reached, the class is cancelled, or the gym is disabled. No simulation is invoked after a failed pre-send recheck. |
| Exhausted | Three failed/abandoned attempts have consumed the retry budget. No automatic reset or further attempt occurs. |

Claim, pre-transport recheck and completion each use a separate transaction under the same gym mutex, with fresh post-lock UTC time. Polling materializes at most one candidate per iteration; suppressed/exhausted work also consumes the batch budget. Every pre-transport recheck requires the exact unexpired current fence, enabled gym, open same-gym offer and queue entry, uncancelled class and strict `now < expiresAt` / `now < startsAt`. Completion is fenced too and rechecks live state. Failure schedules a one-minute retry; cancellation or persistence failure leaves the durable lease available for bounded restart recovery. Simulation has a ten-second cancellation timeout. Terminal states clear the lease and retain history.

### Boundary for any future real transport

No write transaction or gym mutex is held during simulation. Consequently, there is an unavoidable **check-to-send gap**: a cooperative writer may close the offer or disable the gym after the final check. Completion can suppress state recording, but cannot undo an external side effect. A stalled/ignoring-cancellation transport could also outlive its lease; a crash after a provider accepts a request but before completion may lead to another attempt. Database uniqueness and fenced completion do **not** provide provider exactly-once delivery. Real integration needs separately approved recipient authorization, provider idempotency/reconciliation, timeout/cancellation guarantees and delivery semantics; do not attach a real adapter to this simulation seam.

SQLite tests check persisted rollback, uniqueness/tenant FK, overlapping processing, bounded retry/restart, stale-worker fences and strict suppression. Offline SQL Server translation/schema checks are not live SQL Server contention, execution-plan or deployment proof. No external service, contact data, backfill, live activation or schema application is included.

## Meta inbound consent verification (T6/S8, disabled by default)

This inbound-only adapter reuses `IWaitlistWhatsAppVerifier` and the existing atomic one-use consent storage. It does not confirm a class offer, infer authorization from a ficha's phone, or grant consent to another gym. The Student first explicitly authorizes a number for the selected gym and obtains a ten-minute challenge through the existing own-consent actions. Only an authenticated incoming text containing that exact 64-character uppercase hexadecimal challenge can verify it. Meta's digits-only `messages[].from` becomes the canonical `+` sender; contacts, profile fields, query parameters and payload gym identifiers never establish authority.

No shipped configuration enables ingress. External `MetaWhatsApp` configuration is snapshotted for the host lifetime; changes require a restart:

| Key | Requirement |
| --- | --- |
| `Enabled` | Explicit `true`; absent/false leaves ingress disabled. |
| `AppSecret` | Nonblank external Meta application secret, at most 1,024 characters; never commit or log it. |
| `VerifyToken` | Separate nonblank external subscription token, at most 1,024 characters. |
| `Recipients` | 1–256 entries, each with digits-only `WabaId` and `PhoneNumberId` (1–32 characters), and a positive integer `GymId`. Duplicate recipient pairs or any invalid entry disable the entire adapter. |

The exact configured `(entry[].id, value.metadata.phone_number_id)` pair determines the trusted gym. An authentic event for an unknown pair is acknowledged without a consent lookup. Configuration alone never enables notices or transport. The existing transport and notice processor remain unregistered; no provider client, send, hosted dispatch, registration or migration is introduced.

| Endpoint | Behavior |
| --- | --- |
| `GET /api/webhooks/meta/whatsapp` | Require single `hub.mode=subscribe`, exact `hub.verify_token`, and a single digits-only `hub.challenge` of 1–256 characters. Compare token digests in fixed time; return only the unchanged challenge as plain text (`200`), otherwise `403`. |
| `POST /api/webhooks/meta/whatsapp` | Require one `X-Hub-Signature-256: sha256=<64 hex digits>`. Verify HMAC-SHA256 over bounded **exact raw bytes before JSON parsing**, comparing digests in fixed time. Missing/invalid signatures return `401`. |

Both actions return `Cache-Control: no-store`; disabled or invalid configuration returns a safe Spanish `503` without querying consent storage. Only the POST action bypasses global CSRF validation, using the provider signature instead of cookie authority. Sibling authentication and CSRF checks are unchanged.

POST reads at most 65,537 bytes to enforce a 65,536-byte limit even without Content-Length (`413` on excess), with a ten-second cancellation budget for reading and verification. JSON depth is limited to 16, with at most 256 combined entries, changes and messages. Duplicate JSON properties, malformed JSON and invalid required envelope shapes return `400`. The full envelope is parsed and validated before any verification call, preventing malformed later items from consuming earlier challenges. Status notifications, other event types, nonchallenge texts and unknown configured recipients are acknowledged without opening a persistence scope. Ordinary authentic acknowledgments contain no body or verification result, including replay, sender mismatch and exact-deadline expiry.

Each challenge consumption retains the existing repository transaction, gym mutex and strict expiry checks. A verifier/infrastructure failure or internal timeout returns a retryable `503`, not a false acknowledgment. A batch is not one cross-gym transaction: earlier successful consumptions can remain committed if a later verifier call fails; retry safely revisits them through the existing one-use check. Host/client cancellation propagates. No inbound payload, sender, challenge, signature, token, query or exception detail is included in adapter logs; failures use a fixed diagnostic message. The API filters `Microsoft.AspNetCore.Hosting.Diagnostics` below Warning because its request-start/finish events expose the full query **before** endpoint middleware can redact it; this also removes those routine URL logs for sibling endpoints, without changing their authentication. Before any separately authorized deployment, configure custom logging providers/proxy/access logging to exclude webhook query strings and request/response bodies, since the GET query carries the subscription token and POST carries personal data. Do not override this filter or enable verbose provider/body capture.

Local synthetic HTTP fixtures exercise the production MVC pipeline and existing relational SQLite consent storage. They do not contact Meta, register a webhook, send messages, apply migrations, or establish live-provider/deployment readiness. Existing consent/revocation and notice-authorization tests remain applicable; revocation cannot undo an already-started future external invocation.

## Isolated Meta template client (T7/S9, not registered)

`MetaWhatsAppOutboundClient` is an API-layer provider client exercised only with synthetic responses. It is **not registered**, does not implement the simulation transport port, and has no connection to the notice processor, queue, consent persistence, inbound adapter, hosted workers or delivery-state writes. Existing T6 behavior is unchanged. No application configuration, credentials/contact storage, migration or external send is introduced.

Construction requires an explicit Graph version (`vN.0`, syntactically validated, not a claim of provider support), digits-only sender phone-number ID, lowercase template name and Spanish language code (`es` or `es_XX`). The externally approved template must be static, in that Spanish locale and require no parameters; template creation, approval and live availability are not verified here. Requests use only `POST https://graph.facebook.com/{version}/{phone-id}/messages`, per-request bearer authentication, `messaging_product=whatsapp`, a validated canonical international recipient, `type=template`, `template.name` and `template.language.code`. There is no free-text fallback or configurable destination origin.

The client takes ownership of a fresh `HttpClientHandler`, explicitly disabling redirects, cookies, proxy use and ambient credentials before constructing its dedicated `HttpClient`. Callers must not reuse or mutate that handler after transfer. Handler subclasses are supported only as nonforwarding local test fakes, not custom network transports. Tests never call the base handler or open sockets; they check the disabled-redirect transport contract and return a synthetic redirect to an untrusted origin without following it. No live-network redirect test is claimed.

| Outcome | Meaning and handling |
| --- | --- |
| `Accepted` | A usable 2xx envelope contains exactly one nonempty bounded `messages[0].id`. Only that message ID is returned. This is provider acceptance, **never delivery**. |
| `Rejected` | HTTP 4xx other than 408. Includes authentication, template and rate-limit rejection; provider bodies/details are not returned. No automatic retry, including for 429. |
| `Ambiguous` | 408, 5xx, redirects/other non-2xx, transport/read failure, internal timeout, oversized response, or unusable 2xx (including missing ID, malformed/deep JSON, duplicate properties or conflicting error). The provider may have accepted the request; do not blindly retry. |

The cooperative cancellation budget defaults to ten seconds and must be positive and at most 30 seconds; it covers response headers **and** body. Caller cancellation propagates: cancellation before sending performs no invocation, but cancellation during a send cannot establish rejection or undo acceptance. Response headers are limited to 16 KiB by the handler; streamed success bodies are limited to 16,384 bytes (at most one extra byte read to detect overflow), JSON depth to 16 and message IDs to 512 printable ASCII characters. No raw provider payload, exception details, token or recipient is logged or included in failure results. Credentials and recipient are passed per invocation, not retained in client fields or default headers. This does not guarantee erasure of managed memory.

All outcomes are transport observations only. No delivery flag or persisted state is changed and the client performs no application-level retry. A future real integration requires separate approval for activation, current per-gym consent/eligibility, approved templates and external secrets, redacted infrastructure logging, provider reconciliation/idempotency and delivery semantics. Do not connect this client to the simulation seam or treat local fake tests as deployment/provider verification.

## Guarded queue dispatch (T8/S10, synthetic tests only)

`ClassWaitlistDispatchProcessor` is a separate, manually constructed BLL coordinator. Its resolver, transport, processor and the T7 client are **not registered** in production DI and have no hosted worker or HTTP activation. The only recipient resolver is a test implementation with an explicit synthetic binding; there is no production number lookup, number recovery from a digest/ficha, credential configuration or live transport activation. `MetaWhatsAppDispatchTransport` wraps the unchanged T7 client only in tests with a nonforwarding fake HTTP handler. Do not attach it to the retryable simulation transport.

### Review path and attempt boundary

1. Poll at most one pristine due `Pending` notice per iteration, for an explicit positive gym and limit 1–16. Simulation retries/leases are not dispatch candidates.
2. Resolve a transient synthetic recipient and independently compare the canonical number's `sender:` digest to the exact consent evidence. No number or secret is persisted or echoed in an error.
3. Under `TenantAccountLock`, reload the notice, require pristine pending state, and recheck the enabled tenant, live offer/entry/class, explicit active ficha, accepted/enabled/unblocked Student membership/revision and verified consent. Match the original gym/offer/ficha/account/revision/digest binding, not merely any verified grant. Missing, changed or mismatched authorization suppresses the notice without attempting transport.
4. Commit `DispatchStarted` with one attempt, an opaque attempt ID in `LeaseId`, `DispatchStartedAt` and **no lease expiry** before invoking transport. Release the transaction/mutex before HTTP. Any possibly invoked attempt is permanently excluded from simulation and dispatch polling.
5. Complete only the exact `(GymId, OfferId, attempt ID)` while still `DispatchStarted`. Persist the observed outcome even if consent/offer/tenant state changed after the boundary. Later revocation cannot undo an invocation or erase its outcome.

| Dispatch state | Meaning |
| --- | --- |
| `DispatchStarted` (5) | Durable possible invocation; crash, caller cancellation or outcome-save failure can leave it here. Never reclaim or automatically resend. |
| `ProviderAccepted` (6) | Provider acceptance observation, with a bounded provider message ID; **not delivered**. |
| `ProviderRejected` (7) | Explicit rejection observation, without a provider message ID; no automatic retry, including rate limits. |
| `DispatchAmbiguous` (8) | Uncertain response, transport failure or internal timeout; no provider message ID and no blind retry. |

The coordinator imposes a cooperative ten-second wait budget. Caller cancellation propagates with the durable marker intact. Failure before the pre-attempt commit never invokes transport; if that transaction did not commit, a later manual call can safely inspect the still-pending notice. Failure around outcome saving cannot make the already-committed attempt eligible again. Dispose failed contexts instead of reusing their tracked state. A transport ignoring cancellation may continue after the coordinator stops waiting; the marker still prevents a second invocation.

`20261208000000_AddClassWaitlistDispatch` is a schema-only, additive **unapplied**, forward-only draft. It adds nullable dispatch-start/provider-ID evidence and expands state constraints; no defaults, backfill, prior migration edits or schema application. Its target model extends the frozen T5 `BuildTargetModel` method, not runtime configuration or a mutable snapshot. Legacy simulation states must have null dispatch evidence; dispatch states retain the attempt fence, have no lease deadline, and only acceptance can carry a provider ID. Existing simulation retry/reclaim behavior remains unchanged for its own states.

### Verification limits and deferred activation

Relational SQLite tests cover persisted attempt boundaries, failures before/after outcome saving, fresh-processor no replay, competing processors, exact recipient binding, authorization/lifecycle suppression, completion fences and outcome retention. Offline SQL Server model/migration and bounded-query checks neither apply migrations nor establish SQL Server contention or provider delivery. The check-to-invocation gap remains unavoidable: revocation after the durable boundary may race transport. Conservative marking can leave a never-sent notice uncertain after a crash. This intentionally prefers no blind duplicate over automatic liveness.

Separate authorization and design are required for production recipient resolution, external credentials, DI/host activation, migration deployment, reconciliation of uncertain attempts, provider-status delivery handling and any retry policy. T8 implements none of those operations.

## Exact-attempt delivery evidence (T9/S11, synthetic composition only)

**Delivery evidence never authorizes a resend.** T9 adds local status reconciliation through the existing signed webhook, not another endpoint. The status service and correlated transport are not registered in production; no outbound wiring, application configuration activation, provider HTTP, or migration application is included.

`IClassWaitlistDispatchCorrelatedTransport` supplies immutable WABA/phone sending identifiers. The dispatch processor persists that exact pair with its irreversible attempt fence before invocation. `MetaWhatsAppCorrelatedDispatchTransport` sends only the random attempt GUID in canonical 32-character hexadecimal form as `biz_opaque_callback_data`. It contains no gym, offer, student, recipient or credential information. The legacy T7/T8 transport remains supported without callback fencing; historical unfenced attempts cannot acquire identity from a callback or be resurrected.

The existing raw-byte signature, body/depth/work budgets, duplicate-property rejection and whole-envelope structural prevalidation also cover `entry[].changes[].value.statuses[]`. Signed text challenges retain their T6 verifier. The configured `(entry.id, metadata.phone_number_id)` determines the trusted gym; the callback must also match the stored attempt GUID and exact frozen WABA/phone pair. Recipient addresses, timestamps and payload gym fields never participate in correlation. Uncorrelated/unsupported events are acknowledged without granting proof. No registered status service means no status persistence.

| Stored fact | Rule |
| --- | --- |
| HTTP observation | Existing dispatch state, completion time and `ProviderMessageId`; callbacks never rewrite these. A callback may precede HTTP completion. |
| Delivery evidence | Independent `StatusMessageId` and additive flags: sent, delivered (implies sent), read (implies delivered/sent), failed. Duplicates and older statuses cannot remove facts. Failure can coexist with positive evidence rather than erasing it. |
| Identifier conflict | Preserve the existing identifiers and facts, latch `StatusConflict`, and reject the conflicting callback's facts. A later matching callback cannot clear the conflict. A conflicting later HTTP acceptance preserves its own identifier and latches conflict without erasing callback evidence. Rejection plus callback evidence is also marked conflicting. |
| Missing proof | No reference, unknown attempt, wrong tenant/sending pair, unsupported status, invalid message ID or historical unfenced attempt leaves delivery unresolved. No timeout, address match or elapsed time proves rejection or permits resend. |

Callback and HTTP completion writers share `TenantAccountLock`; reload tracked notices under the lock. This records evidence even after subsequent consent revocation, offer expiry or gym disablement, without changing consent, bookings, holds or eligibility. A provider message ID already bound to another fenced attempt cannot be adopted. Filtered unique indexes protect callback IDs within a sending identity and fenced attempt IDs. Failure before commit rolls back status evidence; exact replay is safe.

`20261208010000_AddClassWaitlistDispatchStatus` is an additive, **unapplied**, forward-only draft. It adds nullable frozen identity/callback ID fields, zero/false defaults only for the absence of evidence/conflict, paired-state checks and filtered unique indexes. It does not backfill sending identities, adopt old attempts, edit prior migrations or infer historical delivery. Its frozen target model extends T5 with the exact T8 additions and T9 schema, not runtime configuration.

Synthetic TestServer/fake outbound HTTP and relational SQLite tests cover correlation, monotonicity, races, identifier conflicts, rollback/replay, tenant isolation and no-resend preservation. Offline SQL Server migration/model checks do not prove live SQL Server contention, collation/index execution, Meta delivery or deployment readiness. Native review, migration deployment and every production integration remain separately gated.

## Fee reminder delivery through Meta (disabled by default)

Real WhatsApp delivery of student fee reminders reuses the T7 template client and the T9 exact-attempt evidence model, but stays under the existing payment owners (`IPaymentService`/`PaymentService`, `IPaymentRepository`/`PaymentRepository`). It is **not active** unless explicitly configured; without it, the local simulator keeps producing `Simulated` attempts.

| Key | Requirement |
| --- | --- |
| `FeeReminderDelivery:Enabled` | Explicit `true`. Absent or `false` keeps the simulator. Any other value fails startup. |
| `GraphVersion` | `vN.0`, for example `v21.0`. |
| `TemplateName`, `TemplateLanguage` | Approved static template without parameters; lowercase name and `es` or `es_XX`. |
| `AccessToken` | External secret only (user secrets or `FeeReminderDelivery__AccessToken`); never in source or `appsettings`. |
| `Senders` | 1–256 entries with positive `GymId` and digits-only `WabaId`/`PhoneNumberId`; distinct gyms and pairs. Each triple must also appear in `MetaWhatsApp:Recipients`, so status callbacks resolve to the same gym. |

When enabled, every value is validated at startup; incomplete or invalid configuration stops the host with a message that names only the key. Enabled delivery also requires the signed webhook (`MetaWhatsApp:Enabled = true` plus non-empty `MetaWhatsApp:AppSecret` and `MetaWhatsApp:VerifyToken`) and every sender `GymId` listed in `FeeReminderSimulations:GymIds`; otherwise startup fails naming only the missing key. Only then is `MetaWhatsAppFeeReminderTransport` registered as `IFeeReminderDeliveryTransport`. The worker processes attempts for gyms listed in `FeeReminderSimulations:GymIds`; a gym without a configured sender keeps its attempts pending.

Flow per attempt: under `TenantAccountLock`, revalidate the payment, verified consent and schedule, then commit `Uncertain` with the frozen sending pair. After the commit, decrypt the recipient outside the lock and call the transport once with the attempt's random `DeliveryReference`, sent as `biz_opaque_callback_data = "fr-" + 32 hex`. Then record exactly one outcome:

| State | Meaning |
| --- | --- |
| `Uncertain` (1) with a sender | Possible invocation: crash, caller cancellation or failure before the outcome was saved. Never reclaimed or resent. |
| `ProviderAccepted` (8) | Provider acceptance with a bounded message ID; **not delivery**. |
| `ProviderRejected` (9) | Explicit 4xx rejection other than 401, 403 and 429; no retry. |
| `Pending` (0), released | Provider unavailable: 401, 403 (token/permission) or 429 (throttling). Meta accepted nothing, so the attempt returns to `Pending` with no sender, start time or message ID (only when no provider message ID or status evidence exists; otherwise it closes as `DispatchAmbiguous`) and that gym's batch stops for the current sweep; the next sweep retries it with the same reference. A warning logs only the gym ID and the status category (`unauthorized` or `throttled`). The waiting-list client keeps mapping these codes to rejection. |
| `DispatchAmbiguous` (10) | 408, 5xx, timeout, malformed response or unexpected transport failure; no blind retry. |

Caller cancellation propagates and is never recorded as rejection. A recipient that becomes unreadable after the claim closes the attempt as `RecipientUnavailable` without invoking the transport.

The signed webhook routes `fr-` references to `IPaymentService.RecordReminderDeliveryStatusAsync`; unprefixed references keep the waiting-list path. Evidence is matched to the authenticated gym, the exact reference and the frozen WABA/phone pair. Sent/delivered/read/failed flags accumulate idempotently, and conflicting message IDs or evidence after a rejection latch `StatusConflict`. Callbacks never change the HTTP outcome and never authorize a resend. The activity endpoint adds `accepted`, `rejected` and `ambiguous` filters and a nullable `deliveryEvidence` code (`sent`, `delivered`, `read`, `failed`, `conflict`); it exposes no phone numbers, provider IDs or references.

`20261215022151_AddFeeReminderDelivery` is a drafted, **unapplied** migration. It adds the reference (existing rows receive distinct `NEWID()` values before the column becomes required), frozen sending pair, provider/status message IDs, evidence flags and conflict marker. It also adds state and delivery check constraints, a unique reference index and a filtered unique status-message index. Rollback is refused once any real dispatch exists. Tests use only fake HTTP handlers and SQLite; no Meta call was made. Activation, credentials, template approval, migration application and any retry or reconciliation policy require separate authorization.

### Rollout decisions

- **Template.** Proposed name `recordatorio_cuota`, language `es_AR`, Utility category, static body with no parameters, valid for all three stages: "Te recordamos que tu cuota del gimnasio vence pronto o ya está vencida. Podés revisar tu estado de pago en la aplicación. Si ya pagaste, podés ignorar este mensaje." The body uses voseo, consistent with the rest of the reminder copy. It must be submitted and approved in Meta Business Manager before activation.
- **Retries.** No automatic retry or reconciliation. `Uncertain` and `ambiguous` attempts stay visible in the activity panel as "Sin confirmar" for manual follow-up by staff; `rejected` is final. Delivery evidence never triggers a resend.
- **Activation and migration.** Activation stays off until the template is approved and the WhatsApp access token and per-gym sender pairs exist as external secrets. `AddFeeReminderDelivery` ships with the release and is applied with a reviewed script against a backed-up database; do not apply it ad hoc.
- **Frontend.** The reminders activity panel shows "Aceptado por WhatsApp", "Rechazado por WhatsApp" and "Sin confirmar", plus a delivery column: Enviado, Entregado, Leído, Falló la entrega, Datos de entrega inconsistentes.
