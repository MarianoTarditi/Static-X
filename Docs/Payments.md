# Manual Student payments

## Printable receipts

`GET /api/payments/{paymentId}/receipt` is scoped to the selected gym's live staff. `GET /api/student/me/payments/{paymentId}/receipt` requires an explicitly linked own ficha and works without current coverage. Missing and out-of-scope receipts return `404`.

Both return JSON for printing with the payment ID, current gym and student names, receipt date, UTC registration time, method, ARS cents, coverage dates (`extensionStart` is the first day paid by this payment, `coverageStart` the start of the contiguous coverage it extends, exclusive end), and current void flag. The printable period runs from `extensionStart`. The receipt number is the existing payment ID; internal audit data is omitted. The frontend can render the printable view from these fields.

## Cash preview

`GET /api/payments/cash/preview` returns `businessDate`, `methods`, `expectedCashCents`, and `totalCollectedCents` for the live administrator of the selected gym. It includes all three payment methods even on an empty day. Counts and amounts use the registration instant within today's Buenos Aires day. Each method separates valid payments from voids; expected cash includes only valid cash, and total collected includes only valid payments across methods. All amounts are in ARS cents. The response is a read-only view of the current ledger; the confirmation operation will record the actual close.

## Confirm cash closing

`GET /api/payments/cash/closings?page=1&pageSize=20` lists the selected gym's saved closings for its live administrator, newest business date first. The response contains `items`, `page`, `pageSize`, and `totalCount`. The page size is limited to 100. Each item has the same fields as the confirmation response, drawn from the original snapshot. An out-of-range page returns an empty list with the total count.

`POST /api/payments/cash/close` requires the live selected gym administrator and `X-CSRF-TOKEN`. Send `requestKey` (a nonempty UUID), `businessDate` and `expectedCashCents` from the preview, `countedCashCents`, and `explanation` (required for a discrepancy, up to 500 characters). A discrepancy does not prevent closing if explained. The signed `differenceCents` is counted cash minus expected cash.

Confirmation recalculates the ledger totals within the payment-write mutex and stores an immutable snapshot for the gym and date. A stale day, changed expected cash, already closed day, or conflicting use of a request key returns `409`. An exact retry by the same administrator returns the original `200` snapshot, including operator (`closedBy`), UTC timestamp (`closedAt`), and totals by method, even after midnight. Later registrations and voids still affect the live ledger and preview but never rewrite the closing. The paginated history and adjustment workflow are separate deliveries.

This is a tenant gym pass ledger, **not** SaaS billing or a payment gateway. Deploy the unapplied `20261116000000_AddPayments` migration through the separately approved database process before enabling this host. No existing account is grandfathered and no financial history is fabricated. The live coverage gate is active immediately after deployment.

## Money, dates and coverage

Unified identity does not change this ledger's ownership or grants. Live Student lookup now requires the selected accepted/enabled/unblocked Student membership and explicit same-gym `(GymId, AccountId)` ficha link. One person may have separate fichas/coverage in several gyms; neither email matching, platform authority, invitation acceptance nor membership selection creates coverage or rewrites payment provenance. Only concrete account/security actions (including own membership listing/selection and invitation acceptance) bypass the coverage gate, never authentication, ownership or CSRF.

All money fields are **integer ARS cents** (`amountCents`, `pricePer30DaysCents`): `100099` means ARS 1,000.99. The accepted tariff range is 1 through 10,000,000,000 cents. JSON fractional amounts cannot bind to this integer contract. Currency is fixed to ARS. Clients never submit a payment amount, discount or duration. Methods retain numeric JSON values: Cash=1, Transfer=2, Card=3. Card is retired: new previews/registrations with Card return 400 `urn:static-x:payment-method-not-accepted`; historical Card rows stay immutable and readable (shown as «Tarjeta (histórico)»). Status values: NoPayments=0, Current=1, ExpiringSoon=2, Expired=3.

Business dates use `America/Argentina/Buenos_Aires`, explicitly converted from the injected `TimeProvider` UTC clock. Date-only JSON uses `yyyy-MM-dd`; UTC audit uses ISO 8601 timestamps. Thirty days means fixed calendar days, not a calendar month. A November 15 first payment covers November 15 through December 14 inclusive; its exclusive end is December 15. Full last-day access is allowed until local midnight (03:00 UTC with the current Argentina rules).

First/lapsed coverage starts on `paidOn`. Early renewal extends from the preceding nonvoid exclusive end. Contiguous coverage retains its original aggregate start; a gap starts a new aggregate interval. Paid-on dates cannot be future or earlier than the last nonvoid payment's paid-on date. Same-day repeats are legitimate **only with a fresh preview and a new idempotency key**.

NoPayments means no nonvoid ledger entry. Expired means today is at/after the exclusive end. Otherwise, 0 through 7 days remaining until inclusive `paidThrough` is ExpiringSoon; more than 7 is Current. A backdated first payment can already be expired today.

## Tariffs

GymAdmin alone sets prices. The first general tariff requires `initialEffectiveFrom`, which can be today or a past date, never a future date. Subsequent general prices take effect tomorrow in the business timezone. Every ficha, with or without a plan, pays the general tariff chosen by `paidOn`; plans carry no price (see [GymPlans.md](GymPlans.md)). Each payment permanently records its price ID and exact amount.

### Enrollment fee and cash discount (removed)

Removed: new payments no longer apply an enrollment fee or cash discount, and the `/api/gym/settings/student-payments` endpoints no longer exist. Every payment amount is the general gym tariff (`GymPassPrice` with no plan) effective at the payment date.

The `Gimnasios` adjustment columns and the payment `EnrollmentFeeCents`/`CashDiscountCents` columns remain in the schema. Historical payments keep their recorded breakdown, and the printable receipt still shows `baseAmountCents`, `enrollmentFeeCents` and `cashDiscountCents`; previews return only the total. The removed code is preserved in branch `archive/plan-prices-enrollment`.

## HTTP contract

All routes require the validated application cookie. All unsafe methods require the existing `X-CSRF-TOKEN`. Fetch a new request token from `GET /api/account/csrf` after login. Responses are no-store. Client gym/role fields never authorize access.

| Method and route | Authority / result |
| --- | --- |
| GET `/api/payments?page=1&pageSize=20&search=Ana&status=1` | GymAdmin/Trainer same-gym table; optional full-name substring/status filters; page size 1..100. |
| GET `/api/payments/prices` | Same-gym staff tariff history, including pending tomorrow. |
| GET `/api/payments/summary` | GymAdmin/Trainer; active same-gym ficha coverage counts and estimated remaining-month renewals. |
| GET `/api/payments/collections?from=2026-11-01&to=2026-11-30` | GymAdmin only; inclusive paid-on collections and separate void totals, split by method. |
| GET `/api/payments/collections/report?from=2026-09-01&to=2026-11-30` | Live selected GymAdmin only; monthly paid-on series and an equal-length prior-period comparison. |
| GET `/api/payments/transactions?from=2026-11-01&to=2026-11-30` | Selected GymAdmin only; filtered, paged transaction history for the selected gym. |
| GET `/api/payments/recent?page=1&pageSize=5` | Live selected GymAdmin only; payments registered today in Buenos Aires, newest registration first. |
| POST `/api/payments/prices` | GymAdmin; initial `{ "amountCents":100099, "initialEffectiveFrom":"2026-11-01" }`; subsequent `{ "amountCents":120000 }`. |
| POST `/api/payments/students/{studentId}/preview` | Same-gym staff; `{ "paidOn":"2026-11-15", "method":1 }`; trusted amount, extension/aggregate interval, revision and protected `previewToken`. No payment write. |
| POST `/api/payments/students/{studentId}` | Same-gym staff; same date/method plus `previewToken` and a new opaque `idempotencyKey` (1..128 characters). Returns 201 with the confirmed payment (including `registeredAt`) and the history `Location`. |
| GET `/api/payments/students/{studentId}?page=1&pageSize=20` | Same-gym staff full ledger, newest sequence first, including void entries and internal operator audit. |
| POST `/api/payments/students/{studentId}/{paymentId}/void` | GymAdmin; `{ "reason":"Correction of accidental registration" }`, 1..500 characters; 204. A payment that is not this student's in the selected gym (or does not exist) returns 404 without revealing it; an own payment that is not the latest nonvoid one returns 409. |
| GET `/api/student/me/profile` | Student's explicitly linked ficha, not identity `/api/account/me`. |
| GET `/api/student/me/coverage` | Own current tariff, last nonvoid payment, paid-through/exclusive end/business date/status. |
| GET `/api/student/me/payments?page=1&pageSize=20` | Own history including void status, **without** internal audit reason/operator. |

The staff table returns `items`, `page`, `pageSize`, `totalCount`; each row includes the full name, ficha active flag, current price separate from last-payment amount, business reference date and coverage state. Count and bounded items are separate reads, not a snapshot-consistent dashboard. Search follows database collation. Histories are paged, not truncated permanently.

Expected errors: 400 invalid input; 401 unauthenticated; 403 forbidden; 404 absent/foreign selected ficha or missing own explicit link; 409 stale confirmation, reused key with different request, tariff effective-date collision, inactive ficha or invalid void order; 503 unavailable persistence. No reason, token or database exception detail is returned in error envelopes.

Preview and registration rejections carry a machine-readable ProblemDetails `type` (stable English URN) and a safe Spanish `title`; the web maps each type to a specific message: `urn:static-x:payment-tariff-missing` (409, no general or plan tariff for the period), `urn:static-x:payment-student-inactive` (409), `urn:static-x:payment-date-out-of-range` (400, future date or earlier than the last valid payment), `urn:static-x:payment-preview-stale` (409, invalid/expired token, or changed revision, state or business day; the web re-previews automatically) and `urn:static-x:payment-idempotency-conflict` (409, key reused with a different request). BLL raises `PaymentRejectedException` with a `PaymentRejectionReason`; `PaymentAccessMiddleware` owns the HTTP mapping. Other payment errors keep the generic envelopes above.

## Read-only analytics

Both analytics routes use only the authenticated gym and independently enforced BLL roles. Student and global SuperAdmin have no access; Trainer cannot read collections. They reuse payment no-store/error handling and do not modify the live coverage gate or existing paginated table/history behavior. Neither response contains names, account/student/payment IDs, contact data, operator audit or tokens. Monetary fields use integer ARS cents and `currency: "ARS"`.

### Coverage and estimated renewals

`summary` captures one Buenos Aires `businessDate` for the entire response. `activeStudents` counts only active fichas. The latest **nonvoid sequence** determines each ficha's aggregate exclusive coverage end; voiding the latest restores the preceding nonvoid entry. The four counts are mutually exclusive and sum to `activeStudents`:

| Field | Meaning |
| --- | --- |
| `noValidPayment` | No nonvoid payment exists. |
| `expired` | Exclusive end is on/before the reference date. |
| `dueSoon` | Exclusive end is tomorrow through today+8 inclusive: 0..7 days remaining until the **last included day**, end minus one day. |
| `current` | Exclusive end is after today+6. |

`estimatedRenewalCount` counts one potential renewal per active, currently covered ficha whose latest nonvoid aggregate end is **after today and before the first day of the next local calendar month**. The projected renewal date is that exclusive end, not the last included day. Prepaid extensions move this date forward and can remove a renewal from the month. Expired fichas and fichas without payments do not contribute. An end exactly on next month's first day is excluded.

`estimatedRenewalCents` sums the tariff with the latest effective date **on/before each projected renewal date**, including a scheduled tariff. It is not historical paid revenue, guaranteed income or debt. If any included renewal has no applicable tariff, the amount is `null`, not a partial/fake zero. With no renewals it is zero when a tariff applies today; otherwise it is `null`. The renewal count remains available when the amount is unknown.

### Collections and original-period corrections

`collections` requires both `from` and `to` as `yyyy-MM-dd`, with `from <= to` and **1..366 inclusive days**. Missing, malformed, default, reversed or excessive ranges return 400. Same-day and future date ranges are valid. It captures one `businessDate` and returns the exact requested bounds.

`validCount`/`validCents` include nonvoid entries; `voidCount`/`voidCents` separately show the original amounts of void entries, never negative refunds. `methods` always contains Cash=1, Transfer=2 and Card=3, each with those four fields, including zeros for absent methods. An empty period has zero totals. Inactive fichas remain included in historical collections. Both bounds filter **`PaidOn`**, not creation or void audit timestamps: backdated entries appear in their paid-on period, and a later void changes that same original period's valid/void split rather than creating a refund in the void date's period.

DAL executes latest-nonvoid selection, conditional counts, tariff projection and amount grouping in SQL; it does not load a dashboard page or query each ficha. Summary uses two aggregate reads and, only when there are no projected renewals, one tariff-existence read. Collections uses one grouped read. The captured date does **not** establish cross-query snapshot consistency: concurrent payment, void, ficha or tariff changes can be observed between summary reads. SQLite execution and offline SQL Server query translation are verification, not production SQL Server execution-plan or concurrency guarantees.

## Gym transaction history

`GET /api/payments/transactions` is a read-only, no-store list for the selected GymAdmin. It is separate from the staff coverage table and the Trainer-accessible per-student history. Both `from` and `to` are required date-only bounds (`yyyy-MM-dd`), inclusive on `paidOn`, with a maximum of 366 inclusive days. Backdated entries appear in the period when they were paid, regardless of registration or void date.

Optional filters are combined with AND:

- `method`: Cash (1), Transfer (2) or historical Card (3) rows.
- `voidState`: `all` (default), `valid` (not voided), or `voided`.
- `studentName`: a trimmed substring of the current full name, up to 320 characters before trimming; blank is ignored and matching follows the database provider.
- `paymentId`: an exact positive payment ID. A missing or foreign match returns an empty page, not a lookup error.

The response has `items`, `page` (default 1), `pageSize` (default 20, range 1–100), `totalCount`, and filter-wide totals `validCount`/`validCents`/`voidCount`/`voidCents` (all pages, same filters). Offsets greater than the signed 32-bit maximum and invalid filters or dates return 400. Count and page use the same filters but are separate reads, not a transaction snapshot. Optional `sort` (whitelist: `paidOn` default, `registered`, `receipt`, `student`, `method`, `amount`) and `direction` (`desc` default, `asc`); `registered` and `receipt` order by the identity `id` (registration order), and `id` always breaks ties in the same direction. Other values return 400. Inactive fichas and same-day payments remain in the ledger. Each item contains only `id`, `studentId`, current `studentName`, `paidOn`, `registeredAt` (persisted registration instant in UTC), `method`, `amountCents` (integer ARS cents), and `isVoid`. Audit actors, contact details, and confirmation secrets are never returned by this list.

## Monthly collections report

`GET /api/payments/collections/report?from=2026-09-01&to=2026-11-30` returns `current` and `previous` using the collections summary shape, plus `collectedCentsChange` (current valid cents minus previous valid cents). The comparison uses the immediately preceding period with the same number of days. Dates are inclusive; the current range is limited to 366 days and both periods must fit within the supported receipt calendar.

`months` returns ascending calendar-month buckets clipped to the requested dates, including empty months. Each bucket exposes `from`, `to`, `totalCents` (nonvoid payments), and `methods` with valid and voided counts and ARS cents for every method. Use the bucket's exact bounds and `voidState=valid` with `/api/payments/transactions` to drill into collected amounts. The report groups by receipt date (`PaidOn`); a later void is reflected separately in the payment's original period. Both periods use one tenant-scoped aggregate query and contain no personal details.

## Recent registrations for the administrator panel

`GET /api/payments/recent` supplies the DashboardScreen prototype's **Últimos pagos / Registrados hoy** section. The prototype was inspected in the local design-system `components/DashboardScreen/preview.html`; its sample operator names and claims about reception or payment links are not persisted facts and are not fabricated by this API. No frontend is changed.

The BLL captures one Buenos Aires `businessDate` from the injected UTC clock and converts that date's midnight and the next date's midnight independently to UTC using `America/Argentina/Buenos_Aires`. DAL filters **`Payment.CreatedAt >= startUtc && Payment.CreatedAt < nextStartUtc`**, not `PaidOn` or the void timestamp. A backdated payment registered today appears here; one paid today but registered on another day does not. The existing transactions and collections APIs retain their paid-on semantics unchanged.

The query accepts only pagination: `page` defaults to 1, `pageSize` to 5 (1..100); offsets above the signed 32-bit maximum return 400. Client dates, gym IDs, actor IDs, and roles cannot select another period or tenant. The response contains `businessDate`, `items`, `page`, `pageSize`, and `totalCount`. Each item contains `id`, `studentId`, current same-gym `studentName`, integer ARS `amountCents`, numeric `method`, `paidOn`, UTC `registeredAt`, `isVoid`, and nullable `operatorDisplay`. Voided entries and inactive fichas remain included. Ordering is `CreatedAt` descending, then unique payment `Id` descending, with count, filtering, projection and paging executed in SQL before materialization.

Authorization requires a live selected GymAdmin, an opaque actor identifier, and a nonempty selected membership revision. DAL's own-gym authority query checks the persisted enabled gym and exact accepted/enabled/unblocked/unsuspended GymAdmin membership/revision. An outer authority row distinguishes an authorized empty day from revoked authority. The page query repeats the authority predicate and a final check rejects revoked authority even for empty/out-of-range pages; authorization failure returns 403, never a fabricated empty success. The repository contract's default rejects unsupported adapters rather than silently deriving recent payments from legacy paid-on queries. The concrete PaymentRepository implements the authorized query.

`operatorDisplay` is the current persisted Identity `UserName` (the login display, not a fabricated personal name), resolved **only from the payment's real `ActorId`**. It is exposed only when that person is email-confirmed and has a currently accepted/enabled/unblocked/unsuspended GymAdmin or Trainer membership in the payment's own gym. Missing persons, absent names, missing/foreign/pending/disabled/blocked/suspended/nonstaff memberships resolve to `null`. Neither legacy person GymId/Role metadata nor platform authority grants display entitlement. Raw actor identifiers, credentials, contact-email matching, other-gym membership details, void audit/reasons, idempotency keys, request fingerprints, registration channels and link/reception attribution are not returned. Operator display is current metadata, not a historical identity snapshot or proof of the actor's permissions at registration time.

The read uses the existing payment no-store and safe Spanish error handling. It performs three sequential SQL reads (authorized count, authorized bounded page with operator subquery, final authority check); no per-payment query or entity tracking is required. It does **not** promise snapshot consistency between reads/pages under concurrent inserts, voids, renames or membership changes. No schema/index/migration change is included. Provider translation, production query plans, day-boundary/security/runtime behavior and regression tests remain unverified in this slice: the user explicitly limited verification to `dotnet build "Static-X.sln"` and deferred tests/extended verification. Existing DTO/profile inventories are aligned mechanically only.

## Confirmation, concurrency and corrections

The preview token is protected with Data Protection purpose `Static-X.PaymentPreview.v1`. Preserve the existing durable shared Data Protection key ring/application name. The token binds gym, ficha, actor, business date, monotonic ficha revision and all calculated terms. It is not a client-editable price. Confirmation after a changed revision or business day returns 409 rather than silently accepting a new amount or interval. A void increments revision too, preventing an ABA reuse of an old preview.

Registration is serialized with the existing transaction-owned gym-row mutex; final persistence checks gym, active ficha, applicable tariff, predecessor and revision. The ledger has a unique `(GymId, IdempotencyKey)` plus immutable actor/target/request fingerprint. Exact retries reproduce the original payment ID/terms and **current truthful void state**, even if the ficha is now inactive or the payment was voided; no second extension is made. Changing actor, target, date, method or token with that key returns 409. Retain the exact original confirmation request for retries; requesting a replacement token is not an identical retry.

The staff confirmation body uses the existing `id` as the receipt reference and adds top-level `registeredAt`: the persisted registration instant (`Payment.CreatedAt`) as an ISO 8601 UTC timestamp, distinct from the business date `paidOn`. An exact retry returns the same `id` and `registeredAt`. No separate receipt number or operator identity is returned by confirmation. Preview, staff history (including its existing audit), the staff table, and Student responses are unchanged.

Only the last nonvoid payment in monotonic sequence can be voided. Voiding retains original terms, actor and UTC audit; it reveals the preceding nonvoid snapshot instead of subtracting thirty days across a gap. All void means NoPayments. Voiding never deletes the ledger. Down migration is guarded against dropping nonempty tariff/payment tables; archival/destructive rollback requires separate authorization.

## Access and boundaries

GymAdmin and Trainer can register/backdate and read same-gym data; only GymAdmin sets tariffs or voids. Global SuperAdmin has no tenant privileges. Fichas without an account can receive payments. New payments require an existing active same-gym ficha; history and administrative void remain available for inactive fichas. Payments never reactivate ficha/login, alter passwords/stamps, or bypass administrative blocking. Existing ficha disable/login synchronization is unchanged.

Student self resolution uses only persisted `(gym, AccountId)`, never contact email. A missing/incorrect-gym link cannot adopt a ficha. The live middleware checks persisted coverage on each authenticated Student operation, not a coverage cookie claim or `IdentityAccount.IsEnabled`. Staff are not coverage-gated. Only concrete actions may carry `AllowWithoutPaymentAttribute`: own profile/coverage/history and existing CSRF/login/logout/password/security/identity actions. No controller-wide or path-based exemption exists. Any future Student action defaults to coverage-required, including alternate routes. There is no routines controller added here. Coverage infrastructure failure yields 503, does not fake NoPayments and does not sign out the cookie; existing authentication failures retain their independent behavior.

## Ownership and verification limits

Entity owns `Payment`, `GymPassPrice`, payment enums and `Student.PaymentRevision`. BLL owns `DTOs/Payments`, `IPaymentService`/`PaymentService`, date arithmetic, validation, protected previews and `PaymentProfile`. DAL owns entity-based `IPaymentRepository`/`PaymentRepository`, transactional integrity, projections and migration metadata. API owns controllers, concrete-action gate metadata, transport errors and middleware. No new layer or package is introduced.

The current snapshot delegates to **frozen migration target metadata**, not the live runtime configuration, so subsequent model changes are still detected offline. Existing migration IDs and bodies remain intact. SQLite tests and SQL Server offline model/script checks do not establish deployed SQL Server concurrency behavior or database rollout readiness. No deployed database migration, production data writes, gateway call or email delivery is part of this change.
