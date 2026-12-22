# Users, groups and permissions

Role-based access control for gym staff, modeled as users, groups and permissions, plus platform user administration.

## Concepts

- **Permission**: a module and an action. Modules (`PermissionModule`): Students 1, Payments 2, Reception 3, Routines 4, Invitations 5, Audit 6 (see [Audit.md](Audit.md); never part of the default group). Actions (`PermissionAction`): View 1, Create 2, Update 3, Delete 4, Full 5. `Full` grants every action of its module. Only the pairs in `BLL.PermissionCatalog` apply (see the table below).
- **Implied permissions**: some grants need another one to work, so `PermissionCatalog.ImpliedBy` adds it. Create, Update or Delete in a module implies View of that module, and any Reception, Routines or Invitations grant implies Students View, because those features work on a student. They are computed on every read and never stored; the catalog endpoint returns them so the matrix shows them checked and fixed. Payments and Audit do not imply Students.
- **Group** (`PermissionGroup`): a named set of permissions owned by one gym. Each gym gets an automatic default group, "Entrenadores", with `Full` on every module except Audit. Through Reception `Full` it includes today's entries, hours and the expiry warning rule. It is created on the first group read and cannot be deleted.
- **Assignment**: a trainer membership can belong to several groups (`PermissionGroupMember`) and receive exceptional direct permissions (`MembershipPermission`). Effective permissions are the union, without repetitions. A trainer without any group or direct permission uses the default group.
- **Administrators** (GymAdmin) always hold every permission; administrator-only endpoints keep their role check. Students are unaffected.

## What each action gives a trainer

| Module | View | Create | Update | Delete |
| --- | --- | --- | --- | --- |
| Students | Roster, fichas and profiles | — | — | — |
| Payments | Fees, current tariff, ledger and receipts | Register payments | — | — |
| Reception | Today's summary, history, hours and rules | Manual entry and reception mode | Expiry warning days | — |
| Routines | Routines in the profile | New routine | Edit | Delete |
| Invitations | Student accounts and invitations | Send and resend | — | Revoke |
| Audit | Collections, sessions and events | — | — | — |

Collections, cash closing, tariff changes, voids, `/reportes` and trainer invitations stay administrator-only. With Payments View alone the fee table has no links to the student profile, which needs Students View.

## Enforcement

Every trainer-reachable endpoint declares `[RequirePermission(module, action)]` in addition to its role. `PermissionPolicyProvider` builds the policy and `PermissionAuthorizationHandler` asks `IAccessControlService.HasPermissionAsync`, which reads the persisted assignments on each request, so a change applies on the trainer's next request. The web app reads `GET /api/account/permissions` through one hook (`useCan`), which decides navigation entries, buttons, tabs, links and which requests are sent; `RequirePermission` guards the routes and explains a missing permission. That is presentation only. `PermissionMatrixHttpTests` fails when a catalog action has no endpoint or a protected endpoint is missing from its table; `trainer-permissions.test.tsx` walks every trainer route per group and fails on any request the API would refuse.

In "Invitaciones" a trainer only loads student invitations and invites one existing ficha at a time; trainer accounts and bulk invitations are for administrators.

## HTTP

| Operation | Contract |
| --- | --- |
| `GET /api/permission-groups/catalog` | Modules, the actions that apply to each and what each one implies (GymAdmin). |
| `GET/POST /api/permission-groups`, `PUT/DELETE /api/permission-groups/{id}` | Group CRUD with its matrix. Duplicate names and deleting the default group or a group with members return `409`. |
| `GET /api/gym-users` | Active gym administrators and trainers (accepted, not blocked, enabled person) with groups and direct permissions. |
| `PUT /api/gym-users/{accountId}/permissions` | Replaces an active trainer's groups and direct permissions; an inactive one returns `404`. |
| `PATCH /api/gym-users/{accountId}/block` / `unblock` | Blocks a same-gym administrator or trainer membership. Self-blocking and leaving the gym without an active administrator return `409`. The "Usuarios y permisos" screen does not offer it: trainer access is managed in "Entrenadores". |
| `GET /api/account/permissions` | Effective permissions of the selected membership. |
| `GET /api/platform/users?search=&page=&pageSize=` | SuperAdmin: every person with gyms and roles. |
| `PATCH /api/platform/users/{id}/block` / `unblock` | Platform-wide block (`IsEnabled`); blocking rotates the security stamp and ends every session. |
| `PATCH /api/platform/users/{id}/platform-admin/grant` / `revoke` | Grants need an active confirmed person without accepted gym memberships. Self-revocation, self-blocking and removing the last active platform administrator return `409`. |

All writes require CSRF. The migration `20261221130659_AddAccessControl` only creates the four new tables and is unapplied.
