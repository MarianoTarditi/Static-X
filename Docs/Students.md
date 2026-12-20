# Student fichas: search, pagination, and active state

## Visit decline follow-up

> **Removed (19/12/2026):** the dropout risk report below and the retention Excel export (`POST /api/students/retention/report/export`) were removed. `GET /api/students/retention/report` remains and now returns only `recordingStartedAt` and `current` (no `previous` period or `changePercentagePoints`).

`GET /api/students/dropout-risk/report?page=1&pageSize=20` lists active fichas for the live administrator of the selected gym. `from` and `to` cover the last 28 completed Buenos Aires dates. Each item includes `studentId`, `studentName`, `lastVisitDate`, four `weeklyVisits` counts (oldest first), `paymentStatus`, `coverageEndExclusive`, `riskLevel`, and `reason`.

Only admitted reception visits count. At least two are required in the older 14-day window. Zero visits in the newer window produces `high`; a nonzero count at least 50% lower produces `medium`. Today's visits can update `lastVisitDate` without changing completed-window counts. Fee status is context. Results put high alerts first, then order by ficha ID; page size is limited to 100.

## Roster retention

`GET /api/students/retention/report?from=2026-11-15&to=2026-11-30` compares the requested period with the immediately preceding period of the same length. Only the live administrator of the selected gym can read it. Dates are inclusive in Buenos Aires and the range is limited to 366 days.

`current` and `previous` each contain `from`, `to`, `openingActive`, `retainedActive`, and `retentionPercent`. The opening cohort is the set of fichas active just before the first day; retained fichas from that cohort are active at the end of the last day. A cohort member reactivated by the close counts as retained. A ficha outside the opening cohort does not enter either count.

The response includes `recordingStartedAt` and `changePercentagePoints` (current rate minus previous rate). The counts and rate are null when history does not cover the full period or the last day has not ended. When the opening cohort is empty, the counts are zero and the rate is null. The difference is null unless both rates are available.

## Monthly roster movements

`GET /api/students/movements/report?from=2026-11-01&to=2026-12-31` is available to the selected gym administrator. It accepts 1–366 inclusive Buenos Aires dates and returns the requested dates, `recordingStartedAt`, `months`, and `netActiveChange`. Each month contains its covered `from`/`to`, `registrations`, `deactivations`, `reactivations`, and `netActiveChange` (registrations plus reactivations minus deactivations).

The migration records the UTC start of coverage when applied. Months before coverage are omitted; covered months without activity return zero, and the first bucket may be partial. Without a coverage record, `recordingStartedAt` is null and the series is empty. Student creation and effective active-state changes append their movements in the same save. Repeating the current state does not add a movement, and no pre-existing fichas are backfilled.

GymAdmin and Trainer can create, view, edit, deactivate, and reactivate student fichas in their validated selected gym. A ficha remains independent of an account. Deactivation suspends only the explicitly linked same-gym Student membership and rotates its revision, not the global person credential/stamp. Reactivation clears only ficha-derived suspension, never administrative blocking or pending admission. Contact edits never change login email or infer/reassign a link. No operation changes routines, grants platform roles, confirms email, creates passwords or automatically generates invitations.

## HTTP contract

**Unified identity runtime:** a person can have explicitly linked fichas in several gyms; the unique link is `(GymId, AccountId)`, never a global one-ficha limit or contact-email match. Linked-state writers require the explicit same-person/same-gym Student membership under the tenant mutex. Missing/inconsistent membership is an integrity failure, never a reconstruction trigger. Transitions rotate only that revision and repeats preserve it; existing selected cookies fail live validation and never revive after re-enable. An established person's invitation links the staff-selected active unlinked ficha only during authenticated ownership-bound acceptance. Person password/recovery, platform authority, other gyms and immutable payment history remain independent. Historical credential-disable/link descriptions below are superseded by this contract.

| Request | Behavior |
| --- | --- |
| `POST /api/students` | Creates an active ficha with a required DNI (see «DNI and reception check-in»); returns 201 and Location. |
| `GET /api/students` | Returns page 1 of 20 fichas, including both states, ordered by unique Id. |
| `GET /api/students?activo=true` | Pages active fichas only. |
| `GET /api/students?activo=false` | Pages inactive fichas only. |
| `GET /api/students?page=1&pageSize=20&search=ana&activo=true` | Pages active matches across nombre, apellido, or email in the session gym. |
| `GET /api/students/{id}` | Includes inactive fichas. |
| `PUT /api/students/{id}` | Edits nombre, apellido, email only; preserves active state. |
| `PATCH /api/students/{id}/deactivate` | Sets activo=false; returns 200 with updated ficha. No body. |
| `PATCH /api/students/{id}/reactivate` | Sets activo=true; returns 200 with updated ficha. No body. |
| `PATCH /api/students/{id}/unenroll` | GymAdmin; registered students only (409 `student_not_registered` otherwise). Suspends the same-gym Student membership and sets activo=false atomically. |
| `DELETE /api/students/{id}` | GymAdmin; logical deletion of an account-free ficha (204). 409 `student_account_linked` when any account is linked. |

### Ficha and student lifecycle

- **Ficha without a registered student** (no account, or an account that never accepted): `deactivate` sets it inactive; it keeps its payments, leaves the active lists and rejects payments (`payment-student-inactive`) and reception check-ins (`InactiveStudent`). `reactivate` restores it.
- **Delete** (`DELETE`): only when `AccountId` is null. Under the tenant mutex it sets `DeletedAt` (UTC), forces `activo=false`, records a deactivation movement when it was active and clears `DniLookup`. The row, movements and payments stay in the database. Every list, roster, profile, search/DNI lookup, payment picker, export, trainer assignment, invitation target and dashboard count filters `DeletedAt IS NULL` explicitly (no global query filter), so payment/reception history and reports still render the stored name. A deleted ficha returns 404 for read, edit, deactivate, reactivate, delete and payment preview. The gym/email unique index ignores deleted rows, so a corrected ficha can reuse the email.
- **Registered student** (accepted Student membership or consumed Student invitation): `deactivate` returns 409 `student_registered` with «El alumno ya está registrado: no podés desactivar su ficha. Dalo de baja como alumno.». `unenroll` suspends the membership (new revision) and deactivates the ficha in the same transaction; `reactivate` clears the suspension and reactivates the ficha atomically. Repeats are no-ops that preserve the revision.
- Migration `20261220145512_SoftDeleteStudentFichas` adds nullable `Alumnos.DeletedAt` and recreates `IX_Alumnos_GimnasioId_Email` filtered by `[DeletedAt] IS NULL`. It is not applied automatically; existing unenrolled students whose ficha is still active are not backfilled.

Both PATCH actions are idempotent: requesting the existing state returns 200. Rows are never physically deleted. An inactive (not deleted) ficha still reserves its gym/email unique value; duplicates return 409, including when editing another ficha.

Student responses now contain the additional read-only JSON boolean `activo`, alongside `id`, `nombre`, `apellido`, and `email`. Clients enforcing exact schemas must accept the new field. Create/update requests do not accept active state or trusted gym/target fields; spoofed extra fields do not authorize or change state. Omitted `activo` on lists preserves the previous all-fichas behavior; invalid boolean values return 400. Filtering is performed in DAL before materialization, with no global query filter.

## DNI and reception check-in

Every **new** ficha must carry a DNI so reception can identify and validate the person. Fichas created before this rule may still lack one; staff load it later.

- **Input:** 7–8 digits, or the dotted form `12.345.678`; dots are removed before hashing. The plain DNI is never stored, logged, exported or returned. `StudentDniLookup` derives a gym-bound HMAC-SHA256 lookup (`Student.DniLookup`, unique filtered index `(GymId, DniLookup)`), keyed by `StudentDni:LookupKey` (external configuration only).
- **Creation:** `POST /api/students` (GymAdmin) and `POST /api/accounts/invitations` when it creates a new Student ficha (GymAdmin only; trainers invite existing fichas only) require `dni`. The lookup is written in the same gym-mutex transaction as the ficha (and, for invitations, the pending membership, request snapshot and outbox). Missing → 400 «Ingresá el DNI.»; malformed → 400 «Ingresá un DNI válido de 7 u 8 dígitos.»; same-gym duplicate → 409 `urn:static-x:student-dni-conflict` «Ya hay una ficha con ese DNI en el gimnasio.»; unconfigured key → 503. Invitations for an existing ficha reject a `dni` field (400). Idempotent invitation replays return the original result without re-checking the DNI.
- **Editing:** `GET /api/students/{id}/dni` returns only presence (`true`/`false`); `PUT /api/students/{id}/dni` loads, replaces or clears it (GymAdmin, 409 on duplicate). «Editar ficha» shows «DNI cargado» / «Sin DNI» with «Cargar DNI» / «Reemplazar DNI».
- **Roster:** each row exposes only `hasDni`. The web app shows a compact «Sin DNI» flag to GymAdmins in Fichas/Alumnos (in the flags row under the email, next to «Inactiva» and «Sin rutina») and in the ficha header.
- **Reception:** `POST /api/reception/dni/attempts` (selected GymAdmin or Trainer) returns `{ admitted, reason, message, firstName }`. `reason` is an English code: `InvalidDni`, `DniNotFound`, `InactiveStudent`, `NoPayment`, `CoverageExpired`, `CoverageNotStarted`, `PaidCoverage`, `CoverageExpiringSoon`. `message` is the Spanish desk copy («DNI no encontrado», «Ficha inactiva», «Sin pagos registrados», «Cuota vencida», «La cuota todavía no empezó», «Ingreso registrado», «Cuota por vencer»); the web app renders its own copy from `reason`. `firstName` is returned only on admission («Bienvenido/a, Nombre»); rejections never reveal the owner. Invalid or unknown DNIs are **not** recorded (attempts reference a ficha and the DNI is never persisted); every other outcome is recorded under the existing locked admission transaction. Lookups are bound to the selected gym, so another gym's DNI resolves as `DniNotFound`. No lockout/rate limit exists for this endpoint beyond staff authentication.

## List response and query rules

**Intentional breaking contract change:** the list endpoint returns an object instead of the previous top-level array. Clients must read `items` and page through the results; omission of `activo` still includes both states, not an unbounded list. Single-student responses and write routes are unchanged.

```json
{
  "items": [
    { "id": 23, "nombre": "Ana", "apellido": "Smith", "email": "ANA@EXAMPLE.COM", "activo": true }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

| Parameter | Default and validation |
| --- | --- |
| `page` | 1; positive 32-bit integer. `(page - 1) * pageSize` must fit a nonnegative 32-bit offset, checked safely in BLL. |
| `pageSize` | 20; integer from 1 through 100. Invalid values return 400, never clamp. |
| `search` | Optional; at most 320 characters **before trimming**. Trimmed blank means no search filter. Oversize returns 400. |
| `activo` | Optional strict boolean; omitted includes active and inactive fichas. Malformed boolean or numeric binding returns 400. |

Search matches a literal substring in `Nombre OR Apellido OR Email`, combined with `AND` gym and optional state predicates **before** counting or paging. `%`, `_`, and quotes are literal input, not user-provided SQL patterns or SQL. Values are parameterized. BLL trims and uppercases the term invariantly; DAL translates `ToUpper().Contains()` for each column. This provides case-insensitive matching for ordinary Latin text on SQL Server and SQLite without a provider-specific collation. Unicode case conversion and accent matching remain provider/collation-dependent (SQLite's built-in `upper` is ASCII-oriented); accent-insensitivity is not promised.

DAL awaits `CountAsync`, then `AsNoTracking().OrderBy(Id).Skip(offset).Take(pageSize).ToListAsync` on the same filtered query, forwarding cancellation to both. A page beyond the result set returns empty `items` with the requested page/size and the correct filtered count, including zero for no matches. No full-list materialization or in-memory filtering/counting occurs. BLL maps only the returned entities through the existing student AutoMapper profile and constructs the envelope manually.

### Consistency and performance limits

The two sequential queries are not snapshot-consistent under concurrent writes: totals and items may reflect different instants, and offset pages can shift between requests. No expensive read transaction is added. Uppercasing columns and unanchored substring searches can inhibit ordinary text-index seeks; deep offsets and exact counts also have costs. No performance improvement or deployed query plan is claimed, and this feature adds no schema/index/migration. SQLite execution tests and intercepted SQL Server commands verify SQL filtering, count, ordering, and bounds without connecting to SQL Server.

## Listado de alumnos con cobertura y admisión

`GET /api/students/roster` es una consulta adicional para GymAdmin y Trainer con un gimnasio seleccionado y validado. No cambia `GET /api/students`, que conserva la búsqueda por correo electrónico. La respuesta utiliza `Cache-Control: no-store` y contiene `items`, `page`, `pageSize`, `totalCount` y `businessDate` (fecha de Buenos Aires en formato ISO).

| Parámetro | Comportamiento |
| --- | --- |
| `page`, `pageSize` | Por defecto 1 y 20. La página debe ser positiva, el tamaño debe estar entre 1 y 100 y el desplazamiento debe caber en un entero de 32 bits. |
| `search` | Subcadena literal en el nombre completo (`nombre + " " + apellido`), nunca en el correo. Máximo 320 caracteres antes de recortar espacios; un valor en blanco no filtra. La base aplica la misma conversión de mayúsculas al nombre y a la búsqueda; las equivalencias Unicode dependen del proveedor. |
| `activo` | Booleano opcional. Si se omite, incluye fichas activas e inactivas. |
| `paymentStatus` | `NoPayments`, `Current`, `ExpiringSoon` o `Expired`. |
| `appAccessState` | `NoAccount`, `PendingInvitation`, `Active` o `Unavailable`. |

Los filtros se combinan entre sí con **Y** antes de contar y paginar. Cada filtro de estado admite un solo valor. Repetirlo o enviar varios valores separados por comas devuelve 400, al igual que un valor inválido. Una página fuera de rango devuelve `items` vacío y conserva el total filtrado.

Cada fila devuelve `id`, `nombre`, `apellido`, `email` de contacto, `activo`, `paymentStatus`, `paidThrough`, `lastPaidOn`, `lastPaymentMethod` y `appAccessState`. La cobertura usa el último pago no anulado por secuencia, no el último movimiento ni la fecha de registro. `paidThrough` es el último día cubierto inclusive; el estado es `ExpiringSoon` cuando quedan hasta siete días después de la fecha de referencia, o `Expired` a partir del primer día sin cobertura. Sin un pago válido, los tres campos de fecha y método son nulos. El orden es por vencimiento ascendente, con las fichas sin pago válido al final y desempate ascendente por `id`.

`Active` indica admisión de una ficha activa con un vínculo explícito a una membresía Student vigente en ese gimnasio. `PendingInvitation` requiere una invitación vigente, no revocada ni consumida, vinculada explícitamente con esa ficha y una membresía pendiente elegible. En una invitación a una persona existente, la ficha puede seguir sin vincular hasta la aceptación. Una emisión más reciente revocada, vencida o consumida no deja que una anterior vuelva a figurar como pendiente. Para los demás casos, `NoAccount` indica que no hay vínculo explícito y `Unavailable`, que sí lo hay pero no reúne las condiciones. No se infieren vínculos por correo, no se garantiza la entrega de una invitación y el estado de admisión no indica si la cobertura permite el acceso en ese momento.

La consulta hace un conteo y una lectura paginada del mismo conjunto filtrado en la base de datos. No carga cuentas, invitaciones ni historiales por fila, ni expone datos de entrega. El conteo y la página no tienen garantía de instantánea ante escrituras concurrentes. No se agrega ningún cambio de esquema.

## Perfil de un alumno

`GET /api/students/{id:int}/profile` devuelve `student`, `businessDate`, `trainerAccountId`, `planId`, `planName` y `registeredOn`. `student` conserva los campos del padrón según el rol; el entrenador solo puede consultar sus fichas asignadas. `businessDate` y `registeredOn` usan fechas de Buenos Aires en formato ISO. La fecha de alta se toma del movimiento de registro y es `null` si no existe ese movimiento. Las asignaciones ausentes también se informan como `null`. Se consulta la ficha exacta dentro del gimnasio de la sesión, incluso si está inactiva.

La respuesta usa `Cache-Control: no-store`. Un identificador no positivo devuelve 400; un identificador inexistente o de otro gimnasio devuelve el mismo 404. El perfil no incluye el historial: se sigue consultando por separado con `GET /api/payments/students/{studentId}` y su paginación existente. No cambia el contrato de la ficha básica (`GET /api/students/{id}`).

## Session security

- All operations require login (401) and GymAdmin or Trainer (Student receives 403).
- Every write, including bodyless PATCH, requires `X-CSRF-TOKEN` bound to the current authenticated cookie session. Fetch a fresh token after login.
- Resource scope comes only from the trusted session gym. Missing and cross-gym fichas return indistinguishable 404 responses; nonpositive integer ids return 400.
- Successes and errors use `Cache-Control: no-store`. Unexpected persistence failures remain generic 500 responses, not fabricated 404/success responses.

See [Students.http](../src/Static_X.API/Students.http) for requests.

## Schema rollout

### Explicit account linkage and access synchronization

Deploy the separately reviewed **`20261111012132_AddTenantAccountInvitations` (UNAPPLIED by this implementation)** after the existing recovery migration. `Alumnos.AccountId` is optional, uniquely indexed when non-null and restrictively references Identity. There is no email-based backfill. Existing unlinked fichas retain their previous behavior, even when their contact email matches an account. Contact email remains bounded at 320; the separately chosen invitation/login recipient is bounded at 256. Response JSON remains unchanged and does not expose the link or Identity fields.

`POST /api/accounts/invitations` selects an existing active ficha explicitly; see [tenant invitations](ActivationOperations.md#invite-a-trainer-or-an-explicitly-selected-student). Same-gym Student-role link validity is checked in DAL operations, not fabricated as a cross-table SQL CHECK or nullable-gym alternate key. Corrupt/wrong-role/wrong-gym links fail closed without modifying the other identity.

The existing PATCH routes atomically change ficha state and the linked account. `IsEnabled` defaults true for historical accounts. A separate `StudentAccessSuspended` marker records whether the ficha actually disabled an enabled Student login, so reactivation cannot undo an independently disabled account. Deactivation rotates security and concurrency stamps; repeated deactivation does not restore them. Reactivation does not restore the old stamp, unlock the account, confirm email, create credentials or consume/replace an invitation. Old cookies remain invalid after reactivation; explicit login is required. Already authenticated in-flight requests are not cancelled.

Inactive linked pending identities cannot activate or receive activation delivery. Their unchanged, unexpired invitation can become eligible again after reactivation; expiry still applies. Password recovery/reset/change cannot enable a disabled account. An old recovery link remains invalid after reactivation because the stamp changed.

Invitation, activation and **linked** ficha-state writers acquire a transaction-owned no-op write to the gym row before changing mutable targets. This deliberately coarse mutex trades a gym's write throughput for a consistent lock order without nullable alternate keys or provider-specific advisory locks. Unlinked state writes preserve their historical save/refresh and post-save cancellation semantics: `AccountId` is an EF concurrency token, so a newly bound link invalidates a stale unlinked write. Invitation binding conditionally requires the ficha still be active and unlinked in the actual UPDATE. This pairing prevents adoption of a newly inactive ficha or an unsynchronized stale state write. The token needs no extra column. SQLite execution and offline model checks are not SQL Server production load/concurrency certification. The restrictive FK and unique link index independently protect reference integrity.

Rollback is guarded: it refuses while any tenant invitation audit, explicit link, non-admin invitation, or disabled/suspended account exists. Preserve business accounts/history and obtain a separately authorized preservation/remediation plan before rollback; never delete accounts, links or audit rows, or silently re-enable accounts merely to bypass the guard.

### Historical active-state migration

`20261027023459_AddStudentActiveState` is the sixth migration. It adds `Alumnos.Activo bit NOT NULL DEFAULT 1`, making existing rows active without dropping/recreating the table. New `Student` entities and repository-created fichas also start active through `Student.IsActive`. The CLR properties `GymId`, `FirstName`, `LastName`, and `IsActive` retain the physical columns `GimnasioId`, `Nombre`, `Apellido`, and `Activo`; public DTO/JSON names remain unchanged. Down removes only the new column (and loses state history); it does not delete fichas.

The five historical Up/Down bodies remain unchanged. The SQL Server model and snapshot are checked offline; SQLite tests check actual persistence/defaults and concurrency behavior. Unlinked ficha-state writes mark only Activo modified; linked writes additionally synchronize the account as described above. Repeated calls still issue a write so deletion after retrieval produces a concurrency failure rather than false success. No RowVersion is introduced.

The active-state migration was generated in the preceding feature; the operator reports applying it, but that deployed state has not been independently verified. Search and pagination require **no new migration**. Deployment remains subject to the normal operator-reviewed process. Verification does not connect to SQL Server, inspect deployed migration status, or contact Resend.
