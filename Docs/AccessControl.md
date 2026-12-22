# Users, groups and permissions

Role-based access control for gym staff, modeled as users, groups and permissions, plus platform user administration.

## Concepts

- **Permission**: a module and an action. Modules (`PermissionModule`): Students 1, Payments 2, Reception 3, Routines 4, Invitations 5, Audit 6 (see [Audit.md](Audit.md); never part of the default group). Actions (`PermissionAction`): View 1, Create 2, Update 3, Delete 4, Full 5. `Full` grants every action of its module. Only the pairs in `BLL.PermissionCatalog` apply (for example, trainers never create student fichas, so Students only has View).
- **Group** (`PermissionGroup`): a named set of permissions owned by one gym. Each gym gets an automatic default group, "Entrenadores", with `Full` on every module (the access trainers had before groups existed). It is created on the first group read and cannot be deleted.
- **Assignment**: a trainer membership can belong to several groups (`PermissionGroupMember`) and receive exceptional direct permissions (`MembershipPermission`). Effective permissions are the union, without repetitions. A trainer without any group or direct permission uses the default group.
- **Administrators** (GymAdmin) always hold every permission; administrator-only endpoints keep their role check. Students are unaffected.

## Enforcement

Every trainer-reachable endpoint declares `[RequirePermission(module, action)]` in addition to its role. `PermissionPolicyProvider` builds the policy and `PermissionAuthorizationHandler` asks `IAccessControlService.HasPermissionAsync`, which reads the persisted assignments on each request, so a change applies on the trainer's next request. The web app hides navigation entries using `GET /api/account/permissions`; hiding is presentation only.

## HTTP

| Operation | Contract |
| --- | --- |
| `GET /api/permission-groups/catalog` | Modules and the actions that apply to each (GymAdmin). |
| `GET/POST /api/permission-groups`, `PUT/DELETE /api/permission-groups/{id}` | Group CRUD with its matrix. Duplicate names and deleting the default group or a group with members return `409`. |
| `GET /api/gym-users` | Gym administrators and trainers with groups, direct permissions and state. |
| `PUT /api/gym-users/{accountId}/permissions` | Replaces a trainer's groups and direct permissions. |
| `PATCH /api/gym-users/{accountId}/block` / `unblock` | Blocks a same-gym administrator or trainer membership. Self-blocking and leaving the gym without an active administrator return `409`. |
| `GET /api/account/permissions` | Effective permissions of the selected membership. |
| `GET /api/platform/users?search=&page=&pageSize=` | SuperAdmin: every person with gyms and roles. |
| `PATCH /api/platform/users/{id}/block` / `unblock` | Platform-wide block (`IsEnabled`); blocking rotates the security stamp and ends every session. |
| `PATCH /api/platform/users/{id}/platform-admin/grant` / `revoke` | Grants need an active confirmed person without accepted gym memberships. Self-revocation, self-blocking and removing the last active platform administrator return `409`. |

All writes require CSRF. The migration `20261221130659_AddAccessControl` only creates the four new tables and is unapplied.
