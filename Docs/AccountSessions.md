# Individual account sessions

In **Cuenta → Sesiones activas**, the current session is marked **Actual**. Sessions show their sign-in time and expiration. Closing a row invalidates its cookie on the next request; the other sessions remain active.

| Operation | Contract |
| --- | --- |
| `GET /api/account/sessions?page=1` | Lists 20 active sessions at a time, newest first, for the signed-in account. |
| `DELETE /api/account/sessions/{id}` | Requires CSRF. Returns `204` when revoked, or `404` for an unavailable session or one owned by another account. |

Sessions belong to a person, not a gym. Selecting a membership retains the session ID and its expiration. Cookies issued before this change must sign in again after deployment. Password and verified email changes continue to invalidate all earlier sessions. The migration `20261211161022_AddAccountSessions` is prepared and unapplied.
