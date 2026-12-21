# Operate gym subscriptions manually

Persisted platform administrators can inspect gyms/administrators, enable a gym initially, suspend/resume access, configure its monthly ARS price, and record manually received payments. Debt is informational: it never suspends a gym automatically. Student coverage, tariffs and payments remain separate.

## First operational enablement

1. Provision through the existing protected action. The new gym is disabled/nonbillable, with pending subscription state and no charge.
2. Deliver its first GymAdmin invitation through the existing outbox. Only the exact provisioning-bound first administrator can activate/accept while pending. Existing people authenticate and accept their bound token without password replacement. A platform administrator may also provision a gym for an existing client who already administers another gym (assigned directly as an accepted membership, with no invitation or email), and a GymAdmin may create its own gyms through `POST /api/account/gyms` with an accepted membership; both start disabled and nonbillable and still require platform first enablement and price. See [ActivationOperations.md](ActivationOperations.md).
3. Configure a positive monthly price, then explicitly submit `Enable`. An admitted, enabled, unblocked GymAdmin with confirmed credentials is also required. Billing starts **at the operation's captured UTC instant**, with the first charge and gym enablement committed together.
4. The administrator can now select the membership. Admission alone never enables the gym or starts billing.

There is no onboarding exception for tenant invitations, missing provisioning provenance, or an already started but suspended gym. No scheduler, gateway, bootstrap or terminal interface is added.

## HTTP contract

All routes require persisted platform authority. Existing `GET /api/gyms` lists all gyms and now includes the persisted `isEnabled` operational-access flag alongside the existing ID/name. New routes remain in the existing gym controller:

| Method and route | Result |
| --- | --- |
| `GET /api/gyms/{gymId}/administrators?page=1&pageSize=20` | All explicit GymAdmin memberships, including pending/blocked states; safe account/membership key, email, confirmation, acceptance, enablement and blocking only. |
| `GET /api/gyms/{gymId}/subscription?page=1&pageSize=20` | Pending/Operational/Suspended status, prospective price, accrued debt, effective current end, and persisted ledger page. |
| `POST /api/gyms/{gymId}/subscription/operations` | Manual `Price`, `Enable`, `Suspend`, `Resume` or `Payment`; original receipt on exact replay. |

Pages are 1-based with 1–100 items. BLL independently validates positive gym IDs, bounded opaque authenticated actor IDs, trusted platform authority and business input. DAL rechecks persisted platform eligibility. Missing gyms return 404, invalid input 400, forbidden authority 403, state/key/overpayment conflicts 409, and unexpected failures sanitized 500. Cancellation propagates.

While suspended, `suspendedAt`, `suspensionActorId`, `pausedDays`, and `estimatedResumedPeriodEnd` describe the active pause independently of ledger pagination. The actor is omitted when matching audit facts do not identify one unique actor. The estimate uses the full server-side elapsed duration at read time; confirmation recalculates the boundary at the actual resume instant.

For initial enablement, `hasAdmittedAdministrator` reflects the same admission predicate as the write. For an eligible pending gym, `monthlyPriceCents` is the estimated first charge and `estimatedInitialPeriodStart` and `estimatedInitialPeriodEnd` show the server-calculated period and next charge boundary. The preview is read-only; confirming `Enable` rechecks eligibility and uses the operation's UTC instant and applicable price.

Each concrete action bypasses Student coverage **only for that global operation**. There is no platform tenant-data bypass. Responses are no-store, including administrative short circuits. POST requires the existing CSRF cookie/header pair.

```json
{"action":"Price","key":"194e4cc1-4bce-4d6a-ab21-2977b32a9167","amountCents":250000}
```

Lifecycle actions use zero `amountCents` and no `receivedAt`. A payment requires positive integer cents and an ISO-8601 `receivedAt` no later than the operation instant. Its receipt date is audit metadata and may precede enablement; it cannot create backdated charges. `Price`/`Payment` accept 1–1,000,000,000,000 ARS cents. Partial payments are allowed up to current debt; overpayments cannot create credits. Aggregate payments reduce oldest outstanding charges first when reconstructing allocations; no mutable allocation or Student coverage record is written.

Use a new nonempty GUID `key` per intended operation. Keys are unique per gym and fingerprint actor/action/amount/normalized receipt timestamp. Exact replay returns the original ID/timestamp/debt receipt even if more debt has accrued. Changed input or another actor conflicts. A backwards operation clock is rejected instead of rewriting history.

## Logical gym deletion

`DELETE /api/gyms/{gymId}` (platform administrator, CSRF) sets `Gimnasios.DeletedAt` (migration `SoftDeleteGyms`, unapplied) only for a disabled gym with a suspended subscription; any other state returns 409 and an unknown or already deleted gym returns 404. Deleted gyms are excluded from the gym list and its count, from administrator and subscription reads (404) and from every subscription operation, so they can never be resumed. Membership revisions rotate, the gym stays disabled and therefore never live for selection, and all data remains stored.

## Calendar, prices and pauses

- Periods use the original UTC start anchor, not calendar-month boundaries. Each anniversary is computed directly from the anchor and clamped to a valid destination day, retaining time/tick precision. January 31 → February 29 → March 31 in a leap year; a February clamp never changes March's day.
- Charge amounts and original period boundaries are immutable. Before a successful price/payment/lifecycle mutation, BLL materializes legitimately accrued active periods with the previously applicable price. Changed prices affect future periods only.
- Reads derive debt from a serializably consistent repository snapshot without writing. Ledger pages contain **persisted facts only**, ordered newest first before pagination, with stable tie-breakers. `paymentYear`, `annualPaymentCents`, and `annualPaymentCount` summarize all subscription payments recorded in the server's current UTC year, independently of the ledger page. Unmaterialized accrued charges have no invented public ledger IDs; the next successful mutation persists them atomically with its receipt.
- Suspension first accrues periods through its instant, disables the gym and rotates all membership revisions for that gym under `TenantAccountLock`. Acceptance, blocking, eligibility, Student-derived state, person stamps and other gyms remain unchanged. Idle pre-suspend cookies stay rejected after resume.
- Paused time accrues no periods. Resume adds elapsed pause to cumulative ticks and shifts the effective end without rewriting original charge dates or forgiving debt. Repeated suspend/resume does not rotate membership revisions or double-shift; distinct request keys still receive immutable audit receipts.
- Payments while suspended reduce debt but never enable a gym, reactivate accounts/fichas or change Student coverage.

## Ownership and persistence

`IGymService`/`GymService` own validation, business calculations and DTO mapping through existing `GymProfile`. `GymSubscriptionCalendar` is a calculation helper, not another service. `IGymRepository`/`GymRepository` own entity-based snapshots and atomic commits, with no dependency on BLL/calendar/DTOs. A BLL calculation callback executes over a fresh snapshot inside the repository's gym-mutex transaction; DAL does not calculate periods/prices.

Entity owns `GymSubscription`, immutable-fact `GymSubscriptionEntry` and safe `GymAdministratorProjection`. DAL adds restrictive FKs, period/request uniqueness, monetary/period checks and optimistic revision. State, charges, audit receipts and membership revocation commit together; failures roll back and discard stale tracking. Ordinary EF saves reject updates/deletions of subscription facts. Database administration remains separately privileged, not an application editing API.

## Deployment gate — unapplied migration

`20261128170435_AddGymSubscriptions` is additive and follows the immutable T1 draft. It adds only subscription tables/indexes: no inferred memberships, prices, payments or historical charges. **Up refuses any existing gym before DDL**: legacy enabled defaults do not establish reviewed billing/operational starts. A populated database needs a separately authorized, reviewed transition/reset; this implementation does neither. Production creation explicitly uses disabled gyms despite the retained legacy model default used by compatibility fixtures.

Down refuses any subscription facts/lifecycle states before dropping tables. Neither direction was applied. Model/SQL checks are offline only, using a DAL design-time factory without API startup, database connections or email delivery.

Isolated SQLite tests cover simultaneous same-key replay, competing overpayments, stale contexts and commit rollback. They do **not** prove production SQL Server locking/deadlock behavior, deployment safety or deployed permissions. Independent T4 review and separately authorized SQL Server/deployment verification remain required. T3 frontend is not included.
