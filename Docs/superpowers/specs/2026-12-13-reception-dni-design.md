# Reception check-in by DNI

At the reception computer, a student enters their DNI and presses Enter. Authorized staff enter or correct each DNI from the student record. Existing records can remain without a DNI while staff complete them gradually.

## Student record

- Add a dedicated DNI field to the existing student record screen for staff who are already authorized to edit that record. Saving a DNI is explicit; an ordinary edit to the record does not change it. Authorized staff can replace or remove it without changing the student's account or coverage.
- Accept Argentine DNI values of seven or eight ASCII digits, optionally formatted with standard thousands separators. Normalize the value consistently at assignment and check-in. Reject duplicate assignments within the selected gym; gyms may independently record the same DNI.
- Use a keyed lookup digest scoped to the gym with a unique filtered index. Return only whether a DNI is configured in the staff editor. Keep the full number out of responses, search results, logs, browser storage and check-in history. The lookup key is supplied outside source control and must be stable across application instances and restarts.

## Reception computer

1. An authorized staff member opens reception mode in the selected gym on a supervised computer. The input is ready for keyboard entry.
2. On Enter, send the DNI in the request body. Reuse the existing admission rules and persisted attempt flow. Resolve the exact DNI match, check live reception authority and evaluate the active record and paid coverage inside the same locked operation.
3. Show **«Ingreso registrado»** for an admitted check-in or **«Consulte en recepción»** when admission cannot be confirmed. The student-facing response contains no name, payment details or identifier. Clear the input and return keyboard focus for the next student. If a request is still pending, prevent another submission from the same form.
4. If the student has no DNI on file or needs help, staff use the existing staff-facing reception and student record screens. A disconnected computer cannot confirm admission.

The student-facing flow uses only DNI; QR entry, tablets and the proposed offline queue are outside this delivery. A DNI identifies a record within the selected gym; it is not a login credential or proof of the student's identity.

## Implementation and acceptance

Extend the existing Students and Reception owners across API, BLL and DAL. Prepare an additive migration for optional lookup data without backfilling existing records. Verify:

- A staff member can assign, correct and remove a DNI, with same-gym duplicate rejection and no cross-gym data access.
- A matched active student with current coverage creates the same admission and occupancy records as the existing reception flow. Missing DNI, inactive records and non-current coverage do not admit. Check-in remains scoped to the currently authorized gym.
- The reception form supports a keyboard-only check-in, clears the number, shows the agreed messages, and never presents a network failure as a confirmed entry.
