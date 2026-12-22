# Audit

The audit answers two questions the rest of the system does not: how a student's fee reached its current state, and who signed in, when and from where. Both records are append-only and read only from the "Auditoría" reports.

## What is recorded

- **Fee collection** (`PaymentAuditEntries`, catalog `PaymentAuditEvent`): payment registered (1), payment voided (2), general tariff set or changed (3) and cash closed (4). Each row keeps the actor (id and frozen name), the student (id and frozen name), the payment, amount and method, the exclusive coverage end of the student's latest valid payment before and after the event, the void reason or cash explanation, JSON snapshots of the row before and after, and the client IP, User-Agent and device label.
- **Sessions** (`SessionAuditEntries`, catalog `SessionAuditEvent`): sign-in succeeded (1) and failed (2), logout (3), another own session closed (4), "close every other session" (5, one row per closed session), session replaced by a new sign-in in the same browser (6), password changed (7) and reset (8), which end every session, and platform block by an administrator (9, with the administrator). Failed sign-ins store a `LoginFailureReason` (unknown email, blocked, wrong password, locked out, not activated, unenrolled, no access) and the typed email; the reason is never returned to the caller, who always gets the same 401.

Records are written by the repositories in the same transaction as the change (`PaymentRepository`, `AccountRepository`, `PlatformUserRepository`); if the record cannot be written, the change rolls back. Neither table declares foreign keys, so records outlive the payment, session or person, and `StaticXDbContext` refuses updates and deletes of audit rows. `AuditHttpTests.EveryCollectionAndSessionWrite_LeavesAnAuditRecordInTheSameMethod` fails if a repository method writes payments, tariffs, cash closings or sessions without staging an audit record. Natural session expiration is not written; the sessions report deduces it from the session deadline.

## Reports

| Operation | Contract |
| --- | --- |
| `GET /api/audit/payments?from=&to=&student=&user=&event=&page=&pageSize=` | Fee collection records, newest first, with field changes. |
| `GET /api/audit/students/{id}/trace` | Original state (flagged when it predates the audit), ordered payments and voids, current state. |
| `GET /api/audit/sessions?from=&to=&user=` | One row per session started in the period: state, duration, IP and device. |
| `GET /api/audit/events?from=&to=&user=&event=` | Session event log, including failed sign-ins. |
| `GET /api/platform/audit/sessions` and `/events` | SuperAdmin: the same for the whole platform, including emails that match no person. |

Without dates the period is the last thirty days up to today; dates are inclusive Argentine calendar days, at most 366. Gym reports show session records of people with a membership in the gym. Gym endpoints require the `Audit` permission module (6, View only), which administrators always hold and the default "Entrenadores" group never receives; an administrator may grant it to a trainer.

The migration `20261221141355_AddAudit` creates both tables and widens the permission module check constraints to 1–6. It is unapplied.
