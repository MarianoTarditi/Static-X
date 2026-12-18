# Invitation overview: API gaps

The `/invitaciones` screen reads the current student roster, trainer memberships, and role-scoped invitation lists. It keeps the student roster and student invitation records separate: the roster exposes a ficha ID but not an account ID, so matching them by email could attribute an invitation to the wrong person. A student can therefore appear twice, once as a ficha and once as an invitation. Missing names and send dates are displayed as `—`.

## Endpoint needed for a complete account overview

Add an authorized, gym-scoped, paged read endpoint such as `GET /api/accounts/invitation-overview?role=student|trainer&page=1&pageSize=20`. Return one row per membership/ficha with a stable account ID, an optional student ficha ID, display name (when available), email, role, account admission/enablement state, latest invitation status, last queued timestamp, expiry, and next allowed resend timestamp. Include active accounts and fichas without accounts. Pagination and filtering must happen on the server before combining rows, with a total count. Do not infer account links from contact email or expose credential fields.

The current write endpoints remain sufficient for inviting trainers, bulk-inviting selected student fichas, resending, and revoking invitation links. `/recordatorios` is a UI placeholder because no gym reminders list or management endpoint exists yet; it needs gym-scoped read/write contracts before real reminders can be displayed or edited.
