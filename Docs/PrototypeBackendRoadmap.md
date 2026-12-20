# Prototype backend roadmap

Work in `feat/backend-operations`. Use this order to pick the next incomplete delivery. The prototype sources are in `Docs/design-system/components` in the main checkout. Existing endpoints and local code are the implementation baseline; their presence does not establish deployment or integration with the UI.

> **Note (17/12/2026):** `thesis/core-use-cases` no longer ships several items checked below. Class scheduling, bookings, booking limits, the trainer agenda, fee reminders and the setup wizard/Excel import were removed in `d4733db` (`archive/scheduling-reminders-import`). Per-plan prices were removed in `6eec06b` (`archive/plan-prices-enrollment`), and the plans settings UI in `8ca27d0`. AI routine suggestions were deferred in `fd7dcc4` (`archive/routine-ai`). The retention comparison, dropout-risk report and notification preferences screens were also removed from the web app. Checked items record historical delivery, not the current product.

> **Note (20/12/2026):** the in-app notifications module (administrator inbox, bell, history, preferences, cash-discrepancy/payment-void notices) and the video library (Videoteca, exercise demonstration videos and `VideoId` on routine exercises) were removed from `thesis/core-use-cases`. The `RemoveNotificationsAndVideos` migration drops their tables. Items in sections 5 and 6 that mention them are historical.

## 1. Cash closing and receipts

Screens: `PaymentsScreen`, `RegisterPaymentScreen`, `FeedbackStatesScreen`. Reuse manual payment preview, registration, history and voiding.

- [x] 1.1 Cash preview: `GET /api/payments/cash/preview` returns today's Buenos Aires registrations by method, expected cash, and separate void totals. Implemented locally; contract in `Payments.md`.
- [x] 1.2 Confirm closing: `POST /api/payments/cash/close` persists one snapshot per gym and day, with counted cash, signed difference, discrepancy explanation, operator and time. Later registrations and voids remain in the live ledger; they do not rewrite the snapshot. Implemented locally; `20261209163007_AddCashClosings` is unapplied.
- [x] 1.3 Close history: `GET /api/payments/cash/closings` pages the selected gym's original closing snapshots. Implemented locally; deployment depends on `AddCashClosings`.
- [x] 1.4 Receipts: authorized printable data for gym staff and the student who owns the payment. Implemented locally; outbound sharing belongs to block 8.

Acceptance: the administrator can preview, close even with an explained discrepancy, and later retrieve the same figures. Receipt-date reports keep their existing semantics.

## 2. Reception and dashboard

- [x] 2.1a Gym-specific grace period: configure 0–3 days and record grace admissions in the manual and QR flows. Implemented locally; `20261209220712_AddReceptionGracePeriod` is unapplied.
- [x] 2.1b Configurable expiry warnings and manual administrator exceptions. Implemented locally; `20261209222125_AddReceptionWarningsAndExceptions` is unapplied. A separate reception PIN flow remains outside this delivery.
- [x] 2.2 Explicit reception payment-to-attempt linkage and daily door collection total. Migration drafted, not applied.
- [x] 2.3 Device registration, revocation and independent heartbeat. Migration drafted, not applied. Unattended QR redemption remains separate.
- [x] 2.4 Manual exits and current occupancy. Migration drafted, not applied.
- [x] 2.5 Offline reconciliation backend: idempotent synchronization and staff review. Tablet-side queue and UI still require frontend integration. Migration drafted, not applied.
- [x] Reception computer check-in by DNI. Staff enter the optional DNI manually in each student record. The computer uses the existing online admission and occupancy rules. The student-facing QR workflow and tablet-side offline queue are not used for this delivery. `AddStudentDniLookup` drafted, not applied. See the [DNI rollout guide](ReceptionDniRollout.md) for schema, key setup, and the on-site acceptance check.

## 3. Gym settings and onboarding

- [x] 3.1 Gym plan catalog and one optional plan per student. Archived plans retain existing assignments. Migration drafted, not applied. See [GymPlans.md](GymPlans.md).
- [x] 3.2 Effective plan prices keyed to the start of the new coverage period. Migration drafted, not applied.
- [x] 3.3 Configurable one-time enrollment fee and automatic cash discount; migration drafted, not applied.
- [x] 3.4 Configurable day pass, printable receipt, manual admission and cash reconciliation. Migration drafted, not applied.
- [x] Require current monthly coverage for protected student app functions and gym admission. Admission grace, administrator overrides and day pass sales are disabled. Historical records remain available.
- Exclude late fees and discounts based on student status, family ties, or similar eligibility categories.
- [x] Resumable gym setup backend, available after platform enablement. See [GymSetup.md](GymSetup.md).
- [x] Web setup wizard and Excel student import with a preview and per-row results.

## 4. Students and trainers

- [x] 4.1 Administrator-managed trainer assignment (one trainer per student ficha). Migration drafted, not applied.
- [x] 4.2 Assignment-based trainer access to fichas and routines, with payment registration available to administrators and trainers.
- [x] 4.3 Export selected fichas to Excel from the roster.
- [x] 4.4 Bulk invitations to the app with per-ficha results.
- [x] 4.5 Student ficha summary with current trainer and plan assignments and the recorded registration date.
- [x] 4.6 Read-only invitation preview with explicit confirmation from the roster.
- [x] 4.7 Personal display name in Account. Migration drafted, not applied.
- [x] 4.8 Verified personal sign-in email changes.
- [x] Individual session revocation in Account. Migration drafted, not applied.

## 5. Training and classes

- [x] Trainer agenda for assigned classes in the selected gym. See [TrainerAgenda.md](TrainerAgenda.md).

## 5. Training and classes

- [x] Optional private demonstration videos on routine exercises. See `RoutineExerciseVideos.md` (removed).
- [x] Optional routine review date (`reviewOn`, `YYYY-MM-DD`; omit or send `null` to clear) and trainer roster filter (`routineReviewDue=true`), which includes assigned students whose date is today or earlier in Buenos Aires. The published routine stays available to the student. Migration drafted, not applied.
- [x] Student exercise marks persist by Buenos Aires business date and routine revision. Today’s marks are restored across sessions; earlier marks remain stored. See [StudentRoutineProgress.md](StudentRoutineProgress.md).
- [x] Optional weekly class booking limits by plan. The limit follows the class start in Buenos Aires (Monday through Sunday). Only confirmed, unreleased bookings for non-cancelled classes count. Migration drafted, not applied.

## 6. Reports and notifications

- [x] Income summary Excel by month and payment method for the selected date range; drill-down links open valid payments by month and method.
- [x] Attendance summary Excel by activity for the selected date range, with a complete monthly breakdown on screen.
- [x] Roster movements: paginated historical registrations, deactivations and reactivations for the selected month, plus monthly aggregate Excel for the selected period.
- [x] Peak hours: complete hourly breakdown for the selected weekday and aggregate Excel by weekday and hour, with prior-period comparison.
- [x] (Removed 19/12/2026: period comparison, retention Excel, dropout risk and notification preferences; only the selected-period retention KPI remains.) Retention: side-by-side period comparison and aggregate Excel; dropout risk: explicit evaluation dates and historical admitted day passes included. WhatsApp follow-up belongs to block 8.
- [x] Initial administrator inbox: bell, unread count, filters, personal read state and alerts for confirmed cash discrepancies. `AddNotificationInbox` drafted, not applied.
- [x] (Removed 19/12/2026: the `GET/PUT /api/notifications/preferences` API; notices use the default all-enabled behavior.) Personal notification preferences in My Account for cash discrepancies and confirmed payment voids, enabled by default and effective for future events. `AddNotificationPreferencesAndPaymentVoids` drafted, not applied.
- [x] Confirmed class cancellations notify administrators with the scheduled time and exact released-booking count, subject to personal preferences. `AddClassCancellationNotifications` drafted, not applied.
- [x] Notification history: the bell links to a dedicated page grouped by business date, reusing cursor pagination, filters and personal read actions.

## 7. Platform gym management

- [x] Show the current suspension independently of ledger pagination, with the server-calculated elapsed pause and estimated next charge after resuming.
- [x] Refresh the initial enablement confirmation with server-calculated billing dates, the current monthly price, and readiness independent of the administrators page.
- [x] Page subscription operations newest first and show annual registered payments independently of ledger pagination.
- [x] Persist public trial requests with validation and rate limiting, and provide a platform-only paginated list for manual follow-up.

## 8. Online payments and reminders

- [x] Select Mercado Pago as the first provider for students' gym dues.
- [ ] Connect gym accounts to Mercado Pago. Deferred at the user's request: for now, student dues are recorded only through manual payment registration. Mercado Pago screens in the design-system prototypes are not part of the current scope.
- [x] Preview fee reminders for the selected gym using active students' latest valid coverage and the Buenos Aires business date. No delivery or scheduling is triggered.
- [x] Students can grant or withdraw fee reminder consent in My Payments without current coverage. The authorization is scoped to their selected gym and separate from waiting-list notices. `AddFeeReminderConsent` drafted, not applied.
- [x] Verify the reminder-specific WhatsApp number using a prefixed, short-lived one-use code and the existing authenticated Meta webhook. `AddFeeReminderVerification` drafted, not applied.
- [x] Simulate reminder eligibility in the preview and show missing current consent or unverified WhatsApp. Renewals replace the previous due date. No delivery or scheduling is triggered.
- [x] Save manual reminder simulation outcomes and list their history. The first result is retained per gym, student, stage and Buenos Aires business date, including an exclusion when newer coverage superseded the matching due date. `AddFeeReminderSimulations` drafted, not applied.
- [x] Configure enabled reminder stages and local times per gym. Simulations use saved settings and retain the scheduled time; existing outcomes keep their original data. `AddFeeReminderSchedule` drafted, not applied.
- [x] Run automatic simulations for opted-in gyms with a saved calendar. Set `FeeReminderSimulations:GymIds` at startup (for example, `FeeReminderSimulations__GymIds__0=7`); an empty list keeps the worker idle. The worker checks the current Buenos Aires day on startup and once per minute after each sweep. It can catch up after the configured time on the same day; it does not backfill previous days. Manual and automatic simulations share deduplication and history. No messages are delivered.

- [x] Store the verified WhatsApp recipient encrypted for the exact reminder consent scope. Revocation and replacement clear the saved destination; earlier digest-only verifications require a new challenge. `AddProtectedFeeReminderRecipient` drafted, not applied.
- [x] Record local delivery attempts separately from eligibility, without contact data in the attempt ledger or the eligibility history. Enable processing with `FeeReminderSimulations__SimulateDelivery=true` for the worker's opted-in gyms with a saved calendar (default: off). Before starting, recheck the original payment, verified consent and local schedule. An interrupted start remains uncertain and is not retried. The simulator has no network transport; historical eligibility rows are not backfilled. `AddFeeReminderAttempts` drafted, not applied.
- [x] Review local reminder attempts in the selected gym's reminders panel. The read-only activity endpoint pages and filters pending, simulated, omitted and uncertain attempts. Omitted attempts include a public reason; phone numbers and verification evidence are excluded.
- [x] Real WhatsApp reminder delivery through Meta, disabled by default (`FeeReminderDelivery:Enabled`). When enabled with a valid per-gym sender, each attempt is committed before one template request and never resent; outcomes are accepted, rejected or ambiguous. Signed status callbacks record delivery evidence without authorizing a resend. Tested only with fake HTTP. `AddFeeReminderDelivery` drafted, not applied. Activation, credentials, template approval and any retry or reconciliation policy require separate authorization. See [ClassBookings.md](ClassBookings.md#fee-reminder-delivery-through-meta-disabled-by-default).

## Subsequent blocks

| Block and screens | Implement in this order |
| --- | --- |
| 2. `CheckInScreen`, `AccessControlScreen`, `StudentQRScreen`, `DashboardScreen` | Reuse manual/QR admission, history and counts. Add configurable access decisions and recorded reasons, explicit payment-to-attempt linkage, device identity and last contact. Follow with exit tracking for occupancy and a separate offline reconciliation flow. |
| 3. `SettingsScreen`, `OnboardingScreen`, `OnboardingStepsScreen` | Uses platform-provisioned gyms, plan pricing, resumable setup and Excel preview/import with per-row results. |
| 4. `StudentsScreen`, `StudentProfileScreen`, `TrainersScreen`, `LoginScreen`, `ActivationScreen`, `PasswordRecovery`, `AccountScreen` | Reuse roster, invitations, login, recovery and trainer enablement. Add explicit trainer assignments and gym permissions, then bulk actions/export, missing ficha detail and a minimal invitation preview. Handle personal profile, verified email changes and individual session revocation as identity operations. |
| 5. `RoutineBuilderScreen`, `VideoLibraryScreen`, `TrainerAppScreen`, `StudentAppScreen`, `ClassesScreen`, `ClassBookingScreen` | Reuse published routines, private videos, schedule, bookings, waitlist and manual attendance. Add trainer roster/agenda using block 4, exercise-video links, renewal and progress. Add plan booking limits using block 3. Any attendance automation needs class-specific evidence. |
| 6. `ReportsScreen`, `NotificationsScreen` | Reuse existing collections, peak hours, attendance, movements, retention and visit-decline reports. Add drill-down/export, then scoped inbox, unread count, read actions and preferences. Generate notifications from confirmed domain events. External delivery depends on block 8. |
| 7. `PlatformGymsScreen`, `PlatformGymDetailScreen`, `PlatformGymLifecycleScreen`, `LandingScreen` | Extend existing platform provisioning and subscriptions with missing history and confirmation facts. Persist public trial requests with validation and abuse controls; gym provisioning remains platform-only. Trial requests can progress independently. |
| 8. `RemindersScreen`, `RemindersActivityScreen`, and external actions on other screens | Build gym payment-provider connection and intents, authenticated confirmation and idempotent posting. Then build reminder scheduling, purpose-specific consent, suppression and delivery history. Reuse the Meta waitlist foundations where appropriate; use verified attribution and keep activation separate. |
| Cross-cutting: `EmptyStatesScreen`, `ErrorStatesScreen`, `LoadingStatesScreen`, `NotFoundScreen` | Keep empty, unavailable, conflict and error contracts consistent. Loading and presentation are frontend concerns; reuse the domain operations that the states link to. |

## Delivery rules

- Follow `BackendArchitecture.md` and the backend guide: API handles HTTP and external adapters; BLL owns rules and DTOs; DAL owns bounded queries, transactions and integrity; Entity owns domain facts. Reuse established owners.
- Keep each operation scoped to the selected gym and live membership. Use ARS cents, the Buenos Aires business calendar, compatible contracts, and no inferred historical facts. Technical artifacts use English; application-authored user-facing text uses professional Spanish.
- Use the project backend skill and the relevant API, EF query, and testing skills. Build and verify changed behavior; use the solution suite at block boundaries and isolated SQL Server checks for engine-specific behavior, contention, and migration readiness.
- Track implementation and deployment separately. Applying migrations, publishing changes and activating providers are separate operations.
