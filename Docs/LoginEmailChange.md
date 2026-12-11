# Verified sign-in email changes

From **Cuenta → Correo de inicio de sesión**, request a code with the new address and current password. Paste the code from the new mailbox while signed in to the same account. The current address remains usable until confirmation; after confirmation, sign in again with the new address.

Both `POST /api/account/login-email/request` (`newEmail`, `currentPassword`) and `POST /api/account/login-email/confirm` (`code`) require an authenticated session and `X-CSRF-TOKEN`. The code expires after 30 minutes. The request route is limited to five attempts per account per 15 minutes.

A live, unaccepted invitation blocks both steps. Accept it or ask the gym to cancel it. Expired and revoked invitations do not block the change. An address already in use cannot be assigned to another account. Confirmation revokes all previous sessions without changing gym memberships or student contact information.

Delivery uses the configured Resend transport and persistent Data Protection key ring. Provider failure is reported as a temporary error so the user can request another code. No schema change is required.
