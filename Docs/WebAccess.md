# Sign in, switch gyms and manage platform subscriptions

Use one person email/password to sign in at `/login`. Gym access comes from explicit memberships; platform administration is a separate persisted permission. The frontend does not grant either permission.

## Sign in and choose a workspace

1. Enter your email and password; no gym ID or account-type selector is required.
2. The API determines the available memberships. For a person without platform authority:

   | Available memberships | What happens after login |
   | --- | --- |
   | None | `/memberships` shows **No available gym memberships**. You remain signed in and can refresh availability or contact your gym administrator. |
   | One | The API selects it automatically. Gym administrators enter `/students`; trainers enter their Panel at `/dashboard`; Students enter `/account`. |
   | Several | `/memberships` offers **Gym workspace**, listing gym names and roles. Choose an available membership to enter its workspace. |

3. Use **Switch gym** (`/memberships`) or the selector on **Account** (`/account`) to change workspaces. Selection cannot create or admit a membership. Suspended gyms and unavailable memberships are not usable choices; refresh the list after access changes.

Identity transitions clear identity-bound cached data and acquire fresh CSRF tokens. If login or selection cannot be confirmed, the app shows a reconnect screen instead of assuming a successful switch. Use its retry action to confirm the current session. **Sign out** reports an unconfirmed result if the request fails; do not assume the session has ended.

## Independent platform access

Accounts with persisted platform authority land on `/gyms`, even with no selected gym or while holding a tenant membership. **Gyms** remains available in navigation independently of the selected tenant role. Other accounts cannot open this panel; its API also enforces authority.

Platform permission alone does not grant access to a gym's Students directory. That directory still requires a selected GymAdmin/Trainer membership. **Account** and **Switch gym** remain available to inspect or change tenant context. There is no public SuperAdmin signup, role-grant control or bootstrap in this UI.

## Record a manual subscription operation

On **Gyms**, choose **Manage** for a gym. The panel displays its Pending/Operational/Suspended status, monthly price, accrued debt, effective period end, paginated persisted history and safe administrator membership/confirmation states.

| Action | Operator responsibility |
| --- | --- |
| **Save monthly price** | Enter a positive ARS amount with a decimal point and at most two decimal places, without grouping separators. Prices affect future periods, not historical charges. |
| **Enable gym** | First admit its administrator and configure a positive price. Confirm enablement to start the first charge; the server rechecks prerequisites. Admission alone does not start billing. |
| **Record payment** | Record only money actually received, with a valid nonfuture received date. Partial payments cannot exceed current debt or create credit. |
| **Suspend gym / Resume gym** | Review and confirm the action. Suspension is manual, pauses remaining period time and revokes that gym's selected sessions. Resume preserves debt and paused time; it does not revive old cookies. |

The UI converts ARS amounts to integer cents. Subscription payments are separate from Student payments/coverage. Debt never automatically suspends a gym. History contains persisted entries only; displayed current debt can include accrued periods not yet materialized in that page. The panel is not a payment gateway or a gym-provisioning/invitation UI.

## When an operation's outcome is uncertain

Do not submit a replacement operation after a network or unexpected-response failure. **Retry exact operation** resends the saved action, request key, amount and received timestamp to recover the original receipt. While it is pending, new financial/lifecycle submissions are disabled. A definite validation/permission/state conflict clears that attempt and refreshes data; review the updated state before submitting a new operation.

The saved request is **memory-only**, scoped to the same session identity epoch. It survives leaving and reopening the gym panel, but not a page reload, session restoration, sign-out/sign-in or workspace switch. It is not a durable retry queue and does not retry automatically. If the saved request is lost while its result is unknown, reconcile the persisted history and independently confirm the outcome before creating another operation; do not assume failure means no payment was recorded.

## Deployment boundary

The identity and subscription migrations remain **unapplied**. Local builds/tests and these UI instructions do not authorize database changes, resets, deployment or platform-role grants. Independent SQL Server/security review and separately authorized schema operations are still required. Browser/deployed-cookie behavior is not proved by the automated frontend suite.

See [identity and security boundaries](BackendArchitecture.md#unified-identity-approved-target-and-current-boundary), [subscription rules and deployment gates](GymSubscriptions.md), and [activation operations](ActivationOperations.md).
