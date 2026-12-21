# Physical traditional backend architecture

`Static-X.sln` is the single active solution: four production projects and one existing test project, all targeting `net10.0`. This explicitly authorized migration replaces the previous single-project folder layout; it does not introduce Clean/Onion, CQRS, handlers, or new business behavior.

## Unified identity: approved target and current boundary

**The T1 runtime cutover is implemented; deployment remains gated by independent security review and separately authorized schema operations.** Credentials now identify one global person. Persisted gym memberships supply tenant authority; `IdentityAccount.IsPlatformAdministrator` supplies separate platform authority. Role numbers and API → BLL → DAL → Entity ownership remain unchanged. Historical scoped-credential, null-gym-authority and credential-revocation descriptions below are superseded by this section; unchanged layering, payment and operational protections remain mandatory.

| Boundary | Current implementation |
| --- | --- |
| Global person | A unique required normalized-email index protects one credential globally. Login verifies email/password through Identity, retaining confirmation and lockout. Optional positive legacy HTTP gym selectors cannot choose a credential/context. Legacy person `GymId`, `Role` and `StudentAccessSuspended` remain compatibility metadata only, never authority. Null gym does not imply platform permission. |
| Membership authority | `GymMembership` owns one tenant role per `(AccountId, GymId)`, restrictive FKs, explicit `IsAccepted`, administrative `IsBlocked`, effective `IsEnabled`, Student-derived suspension and concurrency/revocation `Revision`. A usable membership must be accepted, enabled, unblocked and unsuspended in an enabled gym. Missing rows are denied, never inferred from credential metadata or contact email. |
| Person/selected sessions | Zero eligible memberships produce a person-only session without tenant role/gym; one auto-selects; several remain unselected. Own-membership GET and CSRF-protected selection use the authenticated person ID, never a body account/role. Selection revalidates the original person stamp and owned live membership under the tenant mutex/serializable transaction. Every request validates person stamp, platform flag, selected role, gym access and membership revision. Old cookie versions are rejected; periodic principal regeneration cannot reconstruct legacy authority. |
| Lifecycle and invitations | Existing account/activation owners create explicit memberships transactionally. New-person activation commits credential confirmation, claim and expected-role admission together. Established-person invitations are pending requests only: authenticated ownership-bound acceptance is required and never replaces a password. Student acceptance links only the explicitly selected active same-gym ficha, using conditional persistence. Reissue/delivery retain provenance, cooldown, lease and token protections. |
| Independent revocation | Trainer and linked-Student state writers change only the target membership and revision under `TenantAccountLock`; no-op repeats preserve it. Re-enable never restores an old revision. Pending reactivation cannot admit an unaccepted invitation. Person credentials, stamps, platform authority and other memberships are untouched. Routine/video trainer predicates use persisted memberships; live Student coverage uses the explicit same-gym link. |
| Gym access | Persisted `Gym.IsEnabled` gates eligible selection, selected cookies, invitation admission/delivery and routine writes. A suspended gym does not prevent person-only authentication/security or use of another gym membership. No public gym lifecycle/debt/subscription mutation is added; T2 owns those operations. |
| Safe schema boundary | Unapplied `20261127012847_AddUnifiedIdentityMemberships` now includes global uniqueness, persisted platform authority, membership state, ownership-acceptance mode and unique `(GymId, AccountId)` Student linkage. Preflight refuses populated legacy identity/provenance before DDL. No merge, deletion, inferred membership, applied migration or reset is authorized. Down refuses people, memberships, invitations or suspended gyms before discarding state. Current snapshot/designer compatibility is checked offline; historical migrations remain unchanged. |
| Person credential security | Password-change contracts now take only the trusted person ID and passwords, without a gym selector. Anonymous recovery resolves one globally unambiguous normalized email; a duplicate legacy email privately enqueues nothing, including when another matching row is disabled/unconfirmed. A positive optional legacy HTTP recovery selector is accepted but ignored, never used to choose an identity. Recovery coalescing, delivery validity, cleanup and reset bind to the person ID/security stamp, not historical role/gym outbox metadata. Existing claim/lease/freeze/expiry/rollback/lockout protections remain. Neither password action changes memberships or gym state. |
| Remaining delivery gates | Parent-owned independent security/concurrency verification; separately authorized migration/deployment against an explicitly selected database; T2 subscriptions/gym lifecycle and T3 frontend remain separate work. Compatibility person/outbox metadata is retained as non-authority, not a permission fallback. |

The implemented selection contract cannot grant, accept or enable membership. Approved product decision: a platform SuperAdmin never operates inside a gym; it only oversees client gyms and their subscription payments. Login never auto-enters a membership for a platform administrator, own-membership listing returns none, selection is refused (403), a selected cookie whose person is now a platform administrator is rejected, and tenant invitations, acceptance and gym provisioning refuse a platform-administrator recipient. Persisted memberships of platform administrators remain in the database untouched but are ignored for authority. Platform sessions have platform authority, never a tenant role. Password operations revoke the person across every selected and unselected context without changing memberships. Student contact emails never identify or adopt credentials; an invitation recipient is resolved by globally unique login email, but an existing person's membership/ficha is admitted only after authenticated acceptance of that person's bound token.

HTTP additions remain in existing owners: `GET /api/account/memberships`, `POST /api/account/memberships/select` with `{"gymId":2}`, and `POST /api/account/activation/accept` with only the invitation token. `AccountResponse.role` and `gymId` are nullable for person-only state; `isPlatformAdministrator` is independent, and `membershipRevision` identifies a selected context. These concrete self/security actions bypass payment coverage, not ownership, authentication, CSRF or live membership validation. Unknown/unavailable selections return generic 404; invalid ownership acceptance returns generic 400; infrastructure errors are sanitized 503. No automatic sign-in follows activation/acceptance.

**Do not apply the migration or reset a database as part of T1 verification.** Obtain independent review and explicit deployment authorization first; populated databases require a separately authorized reset or reviewed transition. Offline SQL tests prove refusal guards/model compatibility and operation ordering, not execution against SQL Server. No live host or external transport is used for verification. See [the deployment boundary](ActivationOperations.md#unified-identity-preparation-not-a-deployment-release).

## Gym lifecycle and subscriptions (T2)

T2 now extends existing gym controller/service/repository owners with platform-only safe administrator queries and manual subscriptions. Follow [GymSubscriptions.md](GymSubscriptions.md) for HTTP, ARS-cent accounting, UTC anniversaries, prospective snapshots, partial payments/idempotency, pauses and deployment gates. This supersedes the earlier table's statement that T2 has no implementation; T3 frontend and independent T4 review remain separate.

Entity owns `GymSubscription`, `GymSubscriptionEntry` and `GymAdministratorProjection`; BLL owns necessary gym DTOs, `GymSubscriptionCalendar` and existing `GymProfile` response maps; DAL owns entity-based snapshots/commit results and `GymSubscriptionConfiguration`. `GymService` calculates over fresh snapshots inside `GymRepository`'s gym-mutex transaction. No additional service/repository owner, layer or DAL-to-BLL dependency is introduced. Charges/payments/state/audit commit atomically; consistent reads may derive debt without inventing public ledger IDs. Student accounting is unchanged.

Provisioning creates disabled nonbillable gyms. Only exact provisioning-bound first GymAdmin onboarding bypasses pending gym denial. First enablement requires admitted administrator/price and starts billing now. Suspend revokes only the gym's membership revisions; resume conserves time without reviving cookies, altering eligibility/person stamps or forgiving debt. No automatic debt suspension. New concrete global actions retain action-scoped coverage exemptions and CSRF/no-store protections.

Unapplied `20261128170435_AddGymSubscriptions` refuses existing gyms before DDL instead of grandfathering enabled defaults/fabricating history; Down refuses subscription state/history. T1 draft and historical migrations remain unchanged. Offline checks do not prove SQL Server concurrency or authorize schema application/reset.

## Quick verification

```powershell
dotnet sln "Static-X.sln" list
dotnet build "Static-X.sln"
dotnet test "Static-X.sln" --no-build
```

The suite includes HTTP/login/CSRF, gym isolation, global SuperAdmin authorization, activation, delivery concurrency and hosted-worker lifecycle, project boundaries, API content-root discovery, and offline SQL Server snapshot/history compatibility. It does not apply migrations, connect to a deployed database, or send email.

## Source ownership

The approved manual payment extension additionally owns Entity `Payment`/`GymPassPrice`, payment catalog classes and `Student.PaymentRevision`; DAL `IPaymentRepository`/`PaymentRepository`, entity-based payment snapshots/pages, payment model configuration and unapplied `20261116000000_AddPayments`; BLL `DTOs/Payments`, `IPaymentService`/`PaymentService` and `PaymentProfile`; API `PaymentsController`/`StudentPaymentsController`, action-only coverage metadata and `PaymentAccessMiddleware`. These extend the inventories below, not the reference graph. See [Payments](Payments.md) for calendar, tariff, ledger, live access and rollout contracts. The current snapshot reflects the renamed CLR model with legacy relational mappings; all historical migrations and designers remain unchanged.

```text
Static-X.sln
src/
  Static_X.Entity/
    Static_X.Entity.csproj
    Entities/    persisted business entities only (22): AccountSession, ActivationInvitation, CashClosing, CashClosingMethod, Gym, GymLogo,
                 GymMembership, GymPassPrice, GymProvisioningRecord, GymSubscription, GymSubscriptionEntry, IdentityAccount, Payment,
                 ReceptionAttempt, Student, StudentExerciseCompletion, StudentMovement, StudentRoutine, StudentRoutineDay,
                 StudentRoutineExercise, StudentTrainerAssignment, TenantInvitationRequest
    Projections/ read models returned by repositories (…Projection, …Row, …Item, MembershipOption, UnavailableMembershipOption,
                 ReceptionReport*, ReceptionSummary, PaymentCollectionDay, StudentMovementMonth, TrainerStudentScope)
    Pages/       paged repository results (…Page)
    Queries/     StudentRosterQuery, StudentRosterSort
    Models/      Account (pure domain account), ActivationDelivery (non-persisted delivery payload)
    Exceptions/  StudentRegistrationStateException
    Catalogs/    SmartEnum<T> base, JSON converters and every catalog class (AccountRole, PaymentMethod, ReceptionReason, …)
  Static_X.DAL/
    Static_X.DAL.csproj
    Persistence/
      StaticXDbContext.cs
      Configurations/ .gitkeep
      Migrations/ preserved history plus AddStudentActiveState, AddGlobalSuperAdmin, AddPasswordRecoveryOutbox and AddTenantAccountInvitations, designers, StaticXDbContextModelSnapshot.cs
      Models/ ActivationOutbox.cs, PasswordRecoveryOutbox.cs
      PasswordResetTokenProvider.cs
      TenantAccountLock.cs
    Repositories/
      Interfaces/ IAccountRepository.cs, IActivationRepository.cs,
                  IActivationDeliveryRepository.cs, IGymRepository.cs, IStudentRepository.cs
      Implementations/ five matching implementations
  Static_X.BLL/
    Static_X.BLL.csproj
    Interfaces/ IAccountService.cs, IActivationService.cs, IActivationDispatcher.cs,
                IActivationEmailSender.cs, IPasswordRecoveryDispatcher.cs,
                IPasswordRecoveryEmailSender.cs, IGymService.cs, IStudentService.cs
     Services/ AccountService.cs, ActivationService.cs, ActivationDispatcher.cs, PasswordRecoveryDispatcher.cs,
                GymService.cs, StudentService.cs
     Mappings/ AccountProfile.cs, StudentProfile.cs, GymProfile.cs
    DTOs/
       Accounts/ LoginRequest.cs, CreateAccountRequest.cs, ChangePasswordRequest.cs, AccountResponse.cs, CsrfResponse.cs,
                  ForgotPasswordRequest.cs, ForgotPasswordResponse.cs, ResetPasswordRequest.cs,
                  TrainerListRequest.cs, TrainerListResponse.cs, TrainerResponse.cs
       Activations/ ActivateAccountRequest.cs, ActivationResponse.cs, ProvisionGymRequest.cs,
                    InviteAccountRequest.cs, AccountInvitationResponse.cs
       Gyms/ CreateGymRequest.cs, GymResponse.cs, GymListRequest.cs, GymListResponse.cs,
             PendingAdministratorResponse.cs, PendingAdministratorListResponse.cs
       Students/ CreateStudentRequest.cs, UpdateStudentRequest.cs, StudentResponse.cs,
                 StudentListRequest.cs, StudentListResponse.cs
  Static_X.API/
    Static_X.API.csproj
    Auth/ GymClaimsPrincipalFactory.cs
    Controllers/ AuthenticationController.cs, ActivationController.cs, AccountInvitationsController.cs,
                 GymRegistrationController.cs, StudentsController.cs, TrainersController.cs
    Integrations/ ActivationOutboxWorker.cs, PasswordRecoveryOutboxWorker.cs
    Integrations/Email/ ResendActivationEmailSender.cs, ResendPasswordRecoveryEmailSender.cs
    Program.cs, appsettings.json, appsettings.Development.json
    Properties/ launchSettings.json
    Account.http, Static-X.http, Invitations.http
tests/
  Static_X.Tests/
    Static_X.Tests.csproj
    AccountHttpTests.cs, ActivationOutboxWorkerTests.cs, ActivationTests.cs,
    ArchitectureTests.cs, DtoContractTests.cs, TenantAccountTests.cs, TenantStudentTests.cs
```

## References and dependencies

| Project | Direct project references | Direct package/framework dependencies |
| --- | --- | --- |
| Entity | None | `Microsoft.AspNetCore.App` framework, solely for the explicitly authorized `IdentityAccount : IdentityUser` adapter |
| DAL | Entity | Identity.EntityFrameworkCore, EF.SqlServer, EF.Design, EF.Tools, and System.Security.Cryptography.Pkcs, all existing version `10.0.13` |
| BLL | DAL, Entity | AutoMapper `16.2.0`; `Microsoft.AspNetCore.App` framework for existing Data Protection/configuration use; explicit IConfiguration using |
| API | BLL, DAL, Entity | AspNetCore.OpenApi and EF.Design `10.0.13`; Resend `0.24.0`; Web SDK framework |
| Tests | API, BLL, DAL, Entity | Existing Test.Sdk `17.14.1`, xunit `2.9.3`, runner `3.1.4`, EF.Sqlite and Mvc.Testing `10.0.13` |

The student API additionally uses `Microsoft.Data.Sqlite.Core` `10.0.13` in DAL for typed recognition of the test provider's unique-constraint errors (no SQLite EF provider or native runtime is added to production). `StudentRepository` translates only the existing gym/email unique index into a DAL conflict, BLL translates it into `StudentEmailConflictException`, and the student-only HTTP branch returns a safe 409. Other persistence failures remain unexpected errors (generic 500); no schema or layer ownership changes are involved. See `src/Static_X.API/Students.http` for authenticated request samples.

DAL never references BLL/API; BLL never references API. API's DAL reference supports composition, not controller bypasses. BLL depends only on repository interfaces, not implementations or DbContext. `IActivationEmailSender` belongs to BLL and its Resend implementation belongs to API. Framework references add no new NuGet version; no existing framework or package was upgraded. AutoMapper is a separately authorized new BLL dependency. The existing Pkcs pin lives in DAL so the EF tooling graph does not resolve the older vulnerable transitive version for DAL/BLL. EF.Design is private in DAL and API because tools need both the target and startup projects.

Entity is **not entirely framework-free**: IdentityAccount's Identity inheritance is a deliberate user-selected exception. `Account` remains the pure domain account. No Entity → DAL project reference exists, even where a legacy namespace is named DAL. `ActivationDelivery` is a payload, not an EF-mapped entity. `ActivationOutbox` remains DAL-only. Configurations is reserved; the existing model builder was not decomposed.

## Compatibility choices

### Authorized CLR entity names

| Current CLR surface | Preserved runtime contract |
| --- | --- |
| `Student.GymId`, `FirstName`, `LastName`, `IsActive` | `Alumnos` table; `GimnasioId`, `Nombre`, `Apellido`, `Activo` columns |
| `Gym.Name` | `Gimnasios.Nombre` |
| `IdentityAccount` | `DAL` namespace, Entity assembly, Identity inheritance, `AspNetUsers` mappings and role values |
| `GymProvisioningRecord.IdempotencyKey`, `InitialAdminAccountId` | `ProvisioningRequests.Key`, `AccountId` |
| `ActivationDelivery.OutboxEntryId`, `LeaseId`, `RecipientEmail` | Non-persisted payload; outbox ID, compare-bound lease and recipient values remain identical |

Legacy DbSet names `Alumnos`, `Gimnasios`, and `ProvisioningRequests` remain unchanged. DTO properties, JSON/query names and explicit DTO constructor parameter names are not renamed. `Account`, `ActivationInvitation`, `ActivationDelivery`, and `AccountRole` retain their class names (`AccountRole` is now a catalog class with the same names and values); obsolete entity aliases are not retained. Persisted outbox `LeaseOwner` is distinct from payload `LeaseId` and remains unchanged. Historical migrations/designers, including `20261125013528_AddVideoLibrary`, are frozen. The unapplied unified-identity draft adds memberships/revisions, gym enablement, persisted platform authority and invitation ownership-acceptance mode; it replaces scoped email uniqueness with global uniqueness, removes legacy credential authority constraints and makes explicit Student linkage unique per `(GymId, AccountId)`. Architecture and migration tests pin those differences, and `HasPendingModelChanges()` must remain false. The draft neither infers memberships nor rewrites existing people. No rename migration is required or authorized.

Activation provider idempotency remains `activation/` plus the outbox ID in `N` format. Application cookie schemes, claims, security/concurrency stamps, Data Protection application/purposes and the dedicated reset-provider name/lifetime remain unchanged. Identity Data Protection token purposes are option-name based, not generic-user-type based; compatibility tests validate tokens across generic user types with matching persisted IDs/stamps.

- BLL owns every specific HTTP/business request and response DTO in `DTOs/{Accounts,Activations,Gyms,Students}`, alongside `Interfaces` and `Services`. Each DTO is a separate conventional class with explicit properties and constructors in `BLL.DTOs.<Category>`. All applicable public business service contracts consume DTOs for input field groups and return DTOs rather than entities, including nested collections/results. BLL owns Entity-to-DTO conversion and business validation independently of MVC. API retains HTTP validation, status mapping, controllers, and framework `ProblemDetails`/validation envelopes, but never maps business entities. DataAnnotations on BLL DTOs do not move HTTP execution into BLL. DAL repositories remain entity-based and must never depend on BLL DTOs.
- Keep trusted gym/target identifiers, authorized roles, and cancellation separate from untrusted request DTOs; client gym/role fields never prove authorization. Login's optional legacy positive `GymId` is ignored: global credentials identify the person, and only an owned live persisted membership supplies tenant authority. `SignInAsync` retains the separate optional argument for compatibility, not credential or context selection. Creation receives the authorized role separately from its credential DTO. Simple identifiers, catalog classes, scalar outcomes, and cancellation-only operations need no artificial DTO: activation reissue retains gym/account identifiers, and dispatcher retains cancellation only. API Identity/auth/composition legitimately retains `IdentityAccount` and domain role enums; this exception does not permit controller business entity mapping.
- Service CLR contracts intentionally change: student add/update consume existing requests and every student result is `StudentResponse`; all account results are `AccountResponse`, create consumes `CreateAccountRequest`, and sign-in consumes existing `LoginRequest`; gym add consumes `CreateGymRequest` and returns `GymResponse`; activation provision consumes `ProvisionGymRequest` and activate consumes existing `ActivateAccountRequest`. `ProvisionGymRequest` is not Entity's persisted `GymProvisioningRecord`. The original DTO migration preserved HTTP and cookie behavior; the independently authorized global administration extension below now permits a null login/response gym and removes terminal commands. `CsrfResponse` is still created by API from framework-generated transport data, not mapped by BLL.
- Moving the five named DTOs from API to BLL changes their CLR namespace/assembly, not their JSON shapes. Record DTOs become classes; no repository caller uses their generated value equality, deconstruction, or `with` support. Preserve property types, `required`/`init`, validation attributes, constructor argument names, and defaults except for independently authorized extensions below. `CsrfResponse` replaces the anonymous public token response and explicitly retains lowercase `token`, including null. Domain entities (including `Account`) and the Entity-owned `ActivationDelivery` repository payload remain where they are. DAL must not reference BLL DTOs. Anonymous route values and DAL query projections are not public DTOs.
- Preserve existing CLR namespaces (`Entity`, `BLL`, `BLL.Services.Interfaces`, `BLL.Interfaces`, `DAL`, repository namespaces, and API namespaces). The separately authorized entity-name cleanup changes CLR names and the current snapshot identities, not assembly ownership or historical migration metadata. Project names do not guarantee boundaries; regression checks inspect project references, assembly references, type ownership, and constructor dependencies.
- Rename only `dbcontext` to `DAL.StaticXDbContext`; update every options/store binding and designer/snapshot DbContext attribute. Rename the snapshot class/file accordingly. The physical reorganization preserved the five historical migration IDs and Up/Down bodies, model names, table/column/index mappings, and Identity adapter inheritance without adding a schema migration. The subsequent authorized [student state feature](Students.md) adds one migration and updates the snapshot. API explicitly selects the DAL migrations assembly; tools use DAL as target and API as startup.
- Preserve connection-string key `Static-X`, Data Protection application `Static-X.Activation`, protector purpose `Static-X.ActivationDelivery.v1`, per-invitation purpose, and existing tenant routes and anti-CSRF behavior. Global administration deliberately extends claims and account scope, adds protected routes and removes all activation CLI flags and exit behavior. Back up the same durable shared key ring; moving projects or replacing the CLI does not authorize rotating keys.
- WebApplicationFactory targets `Program` in `Static_X.API`; the existing Mvc.Testing build integration generates content-root metadata for its new project location. A regression check verifies both application assembly and `src/Static_X.API` content root. No hardcoded machine path is used.
- Existing uncommitted service/repository interface changes and failed-delivery-after-reissue protection are preserved. No service splitting or novel patterns are introduced.
- The independently approved activation success contract is `200 OK` with only `{"gymId":2}` (the actual positive persisted gym), replacing 204. DAL returns an Entity `Account` only after committing activation; BLL maps it directly to `ActivationResponse`, with no activation AutoMapper profile. Expected invalid/replayed/expired/revoked requests return null internally and retain generic HTTP 400 without context. Token/password input, anonymous CSRF, no-store/no-referrer, and no automatic sign-in remain unchanged. Subsequent explicit login uses the returned gym ID; no recovery/context endpoint or schema change is introduced. See [activation operations](ActivationOperations.md#administrator-chooses-a-password).

### Authorized global administration and automatic delivery

This explicitly approved change supersedes historical CLI-preservation statements: all activation terminal routing, local pickup adapters, helper scripts and their exclusive tests are removed. ASP.NET Core continues to receive normal host options unchanged. API owns `GymRegistrationController` and `ActivationOutboxWorker`; BLL retains provisioning/activation and dispatcher services, DTOs, validation and mapping; DAL retains transactional persistence and the outbox. No new layer or package is introduced.

`SuperAdmin = 4` is the sole global-account exception: `IdentityAccount`, pure `Account` and `AccountResponse` have nullable `GymId`. The database check constraint permits only SuperAdmin with no gym or the existing tenant roles with a valid gym FK. A unique filtered `GlobalEmailIndex` protects global normalized email; the existing unique gym/email index continues to permit the same email in different gyms. Existing role values 1–3 and Identity adapter ownership remain unchanged. Migration `20261028230341_AddGlobalSuperAdmin` changes only this account scope/index invariant; old migration IDs and bodies are preserved. Its rollback fails rather than fabricating gym membership for existing global accounts.

Global login omits/nulls the gym selector; a positive gym selector never searches outside that gym. Cookie validation checks the persisted confirmed identity, exact role and scope on each request, including rejection of forged global claims. `/me` supports global identities, but the existing student role allowlist does not admit SuperAdmin. No public registration, startup seed, migration data seed or terminal account-management interface exists. First SuperAdmin creation is a separately authorized direct operation against an explicitly confirmed Development database, not shipped application behavior.

Only SuperAdmin may call CSRF-protected `POST /api/gyms/provision` and `POST /api/gyms/{gymId}/administrators/{accountId}/invitation`. The former consumes BLL `ProvisionGymRequest`, returns the scalar gym ID for an idempotent request, and queues the pending GymAdmin atomically; the latter only replaces a pending administrator's invitation. No response exposes a raw token. API translates BLL conflicts and validation into safe HTTP responses; DAL exceptions are translated in BLL. The separately approved read-only administrative queries below support target selection; no frontend is added.

The API-hosted worker creates and disposes an async DI scope per attempt, propagates cancellation, and delays after processed/idle/error outcomes (1/10/30 seconds). BLL keeps mandatory Resend, durable key-ring and HTTPS destination guards, with no bypass or pickup fallback. Pending outbox entries, leases/retries/provider idempotency, protected tokens, Data Protection names and purposes are retained. Starting an approved host can dispatch prior pending mail; see [activation operations](ActivationOperations.md) before deployment.

### Own-password change contract extension

The own-password action remains in `AuthenticationController` → `IAccountService`/`AccountService` → `IAccountRepository`/`AccountRepository`. BLL owns `ChangePasswordRequest`, independent input/opaque-person-ID validation and a Boolean result. The trusted person ID comes only from the validated principal; no gym selector is accepted by the business/persistence password contracts. Identity updates hash/stamp under concurrency control without a second stamp write. Every selected/unselected request explicitly checks the person stamp, including equal issuance timestamps. Cookie renewal must preserve the selected membership claims; periodic factory regeneration is not used to reconstruct legacy scope. Password changes never alter membership state/revisions or gym state. See the [password workflow](ActivationOperations.md#change-your-own-password-and-invalidate-all-sessions).

### Administrative query contract extension

`GymRegistrationController` exposes SuperAdmin-only `GET /api/gyms` (the pending-administrator list endpoint was removed as it had no client). It uses the validated cookie and return no-store, bounded pages without requiring CSRF on safe GET requests. The existing POST routes remain CSRF-protected. Invalid pagination/gym selectors return safe 400, a positive missing gym returns 404, and unexpected query failures return generic 500; cancellation propagates. No tenant or student access is added.

The existing `IGymService`/`GymService` own independent pagination validation, response mapping and page metadata. Their `GymListRequest` contains only page bounds; the selected administrative gym ID remains separate. DAL `IGymRepository`/`GymRepository` execute no-tracking, async database counts and ordered bounded item queries, returning materialized `Repositories/Models/GymPage` (Entity `Gym`) or `PendingAdministratorPage` (pure Entity `Account`), never BLL DTOs or full Identity entities. A missing gym returns null internally; an existing empty gym returns an empty page. Count/items are separate reads without a snapshot guarantee.

All gyms are ordered by ID. Pending administrators are ordered by account ID and use the exact reissue predicate: matching gym, GymAdmin, enabled account, unconfirmed email, exactly-null password hash, and a matching gym/account provisioning request using `EXISTS`, without invitation or delivery filters. Enablement is the separately approved tenant-lifecycle addition below; historical accounts default enabled. Existing schema uniqueness permits at most one provisioning request per gym; `EXISTS` also avoids duplicate accounts if that invariant changes later. `GymProfile` maps gym items; `AccountProfile` additionally maps `Account` to `PendingAdministratorResponse` with only `accountId` and `email` through explicit constructor parameters. BLL creates both page envelopes directly. The original query extension introduced no generic pagination framework, new layer/profile, migration, model/configuration change, write operation, invitation generation, or email delivery. See [operational query examples and limits](ActivationOperations.md#select-a-gym-and-pending-administrator).

### Student listing contract extension

The unified runtime additionally requires a matching unaccepted, disabled, unblocked, unsuspended GymAdmin membership and the recorded new-person/ownership-acceptance mode in pending administrator selection/reissue/delivery. Trainer transitions update only membership blocking/effective enablement/revision atomically. Missing, mismatched or inconsistent membership fails closed without inference/backfill; repeats preserve revision and every person credential/stamp. Pending reactivation leaves membership disabled until explicit admission. Legacy credential fields do not participate in these permission decisions.

The authorized [student search and pagination](Students.md#list-response-and-query-rules) deliberately replaces the list's top-level array with `StudentListResponse` (`items`, `page`, `pageSize`, `totalCount`). `IStudentService.ListAsync` receives a BLL `StudentListRequest` plus a separate trusted gym identifier and cancellation. DAL retains scalar filters/bounds and returns its own `Repositories/Models/StudentPage`, containing Entity students and a filtered count; it does not depend on BLL DTOs. BLL maps the bounded items through `StudentProfile` and constructs page metadata directly. No additional layer, generic paging framework, mapping profile, schema change, or migration is introduced. Earlier JSON-preservation statements describe the physical migration, not this separately authorized HTTP contract change.

## Catalog classes (no C# enums)

The solution declares no C# `enum`. Every fixed set of values is a sealed catalog class deriving from `Entity.SmartEnum<T>` (`Static_X.Entity/Catalogs`): `public static readonly` instances, a private constructor, `Name` (exactly the former member name), `Value` (exactly the former number), `All`, `FromName`, `FromValue`, `TryFromName`, `TryFromValue`, `IsDefined`, `IParsable<T>` (`TryParse` accepts a case-insensitive name or a number, like enum model binding), value equality and `ToString()` returning `Name`. Explicit `(int)` and `(T)int` casts mirror enum casts; undefined numbers are unrepresentable and throw. Switches use `var item when item == T.Member` arms or equality checks instead of constant patterns.

Catalogs: Entity `AccountRole` (1–4), `GymAvailabilityStatus`, `GymListSort`, `LoginEmailChangeStatus`, `PaymentMethod`, `PaymentStatus`, `PaymentTransactionSort`, `ReceptionReason`, `StudentMovementKind`, `StudentRosterAppAccessState`, `StudentRosterSort`; BLL `PaymentRejectionReason`; DAL `GymDeletionOutcome`, `RoutineWriteOutcome`, `RoutineProgressWriteOutcome`.

Compatibility contracts:

- Persistence: `StaticXDbContext.ConfigureConventions` maps `AccountRole` and `ReceptionReason` by name (`SmartEnumNameConverter<T>`, same `nvarchar` columns, check constraints and `'GymAdmin'` default) and the other persisted catalogs by number (`SmartEnumValueConverter<T>`, same `int` columns). The model snapshot is unchanged and `migrations add` produces an empty migration; historical migrations are untouched.
- JSON: each catalog carries `SmartEnumValueJsonConverter<T>` (numbers, as default enum JSON); properties that used `JsonStringEnumConverter` now use `SmartEnumNameJsonConverter<T>` (names). Payloads are byte-identical; role claims keep the role names.
- `IdentityAccount.Role` (legacy, non-authority metadata) defaults to `Student` because a catalog cannot hold the former undefined `0`.

## AutoMapper response mapping

### Approved tenant invitations and linked Student access

The bounded tenant lifecycle extension retains the existing layers and recovery ownership. API owns `AccountInvitationsController` at `POST /api/accounts/invitations`, CSRF/role authorization, generic status mapping and no-store response handling. BLL adds explicit `InviteAccountRequest`/`AccountInvitationResponse` in `DTOs/Activations` and independent actor/grant validation in the existing `IActivationService`/`ActivationService`. Trusted gym and actor role are separate from the request. No mapper/profile or new business service is introduced. DAL extends the existing activation repository with entity-based results and stores immutable tenant request snapshots separately from gym provisioning requests.

GymAdmin can invite Trainer or Student; Trainer can invite Student only. Student and global SuperAdmin cannot use this tenant route. Student invitations require a selected active same-gym ficha and create pending Identity, explicit unique link, invitation and protected outbox atomically; Trainer invitations have no ficha. Idempotency uses `(GymId, Key)` and normalized email/role/student snapshots, with provenance-constrained pending reissue, never account adoption or role elevation. Activation/delivery check the persisted expected role and Student linkage. Historical administrator invitations default to GymAdmin and retain their separate SuperAdmin-controlled workflow.

Entity adds `TenantInvitationRequest`, optional `Student.AccountId`, invitation `ExpectedRole`, and Identity enablement/derived suspension flags. `Account` stays separate from `IdentityAccount`; auth DTOs do not expose these controls. DAL owns the unique restrictive FK, checks, guarded migration `20261111012132_AddTenantAccountInvitations` and transaction-owned gym mutex (`Persistence/TenantAccountLock`). See [Student lifecycle/rollout](Students.md#explicit-account-linkage-and-access-synchronization) for the explicitly approved exception to historical ficha-only state behavior, rollback guards and contention tradeoff. The migration is **UNAPPLIED** here. Existing recovery migration IDs/bodies and global SuperAdmin scope/index remain unchanged. The separately approved Trainer list/state extension below is bounded; login-email, role and profile editing remain deferred.

### Approved Trainer account listing and access state

`TrainersController` exposes only GymAdmin-authorized `GET /api/trainers` and bodyless CSRF-protected `PATCH /api/trainers/{accountId}/deactivate` and `/reactivate`. Validated actor role/gym claims are passed separately to existing `IAccountService`/`AccountService`, which independently validate authority, positive gym, pagination and bounded opaque identifiers. BLL owns `TrainerListRequest`, `TrainerListResponse` and read-only `TrainerResponse`; API does not map entities. All three actions reuse existing administrative no-store metadata, including authorization and validation short circuits, without changing existing filters.

Existing `IAccountRepository`/`AccountRepository` return DAL `TrainerAccountPage` containing only Entity-owned non-persisted `TrainerAccountProjection` items (ID, email, enabled and email-confirmed flags), not full Identity entities or credentials. `AccountProfile` explicitly maps that safe projection to `TrainerResponse`. The no-tracking query filters same gym and Trainer role, counts all states, orders by account ID and applies database bounds. Count/items remain separate reads without snapshot consistency. No new profile, layer, dependency, model mapping, table, column or migration is introduced.

State writers acquire the existing transaction-owned gym-row mutex before the target update; the actual SQL predicate checks gym, Trainer role, ID and changed enablement. Disabling rotates security/concurrency stamps atomically; enabling preserves the rotated security stamp and refreshes concurrency only. Repeats return success without stamp writes. Identity's optimistic concurrency rejects stale password writes rather than resurrecting enablement. These controls serialize with invitation/activation, leave all other account fields/fichas unchanged, and never use `StudentAccessSuspended` for Trainers. Isolated SQLite tests prove representative interleavings and rollback, not production SQL Server concurrency. See [operational contract](ActivationOperations.md#manage-trainer-account-access).

BLL owns `Mappings/StudentProfile`, `AccountProfile`, and `GymProfile`. They map domain entities to public item responses using explicit constructor parameters. `AccountProfile` maps pure `Account` to `AccountResponse` and the separately approved minimal `PendingAdministratorResponse`, plus safe `TrainerAccountProjection` to `TrainerResponse`, never the Identity adapter `IdentityAccount`. No reverse maps or request-to-entity maps are registered. Business validation, trimming, email normalization, authorization, and trusted gym/role selection stay in services. Student writes still construct entities explicitly with trusted gym context.

API `Program` calls `AddAutoMapper` once with the BLL `StudentProfile` marker, scanning only that assembly. Configuration is shared, not built per request; business services retain their scoped registrations. Only `StudentService`, `AccountService`, and `GymService` receive `IMapper`, and map repository-returned entities. Activation services and controllers do not receive it; DAL and Entity have no AutoMapper dependency. Tests validate configuration, constructor fields, null/collection behavior, persisted results, and the mapping boundary using real production profiles.

### Package and operator license setup

AutoMapper is pinned to `16.2.0` in BLL. The [NuGet manifest](https://api.nuget.org/v3-flatcontainer/automapper/16.2.0/automapper.nuspec) provides a native `net10.0` target and requires license acceptance; installation under the applicable terms was explicitly authorized. DI support is included in AutoMapper itself; do not add the obsolete DI extension package.

Installation authorization and passing tests are **not proof of production license compliance**. No license key is supplied by the repository, and no free/commercial eligibility is assumed.

1. The authorized operator must review the [applicable license](https://github.com/LuckyPennySoftware/AutoMapper/blob/dfa6dd587c5854b4beee5934beb39ba6e9569b84/LICENSE.md) and [official license configuration instructions](https://docs.automapper.io/en/stable/License-configuration.html), confirm the project's applicable licensing route, and obtain a valid key when required before production use. This implementation performs no purchase, signup, or license acquisition.
2. Supply the real key through the deployment secret store as configuration `AutoMapper:LicenseKey`; for environment-based configuration, use **`AutoMapper__LicenseKey`**. `Program` binds that setting to `configuration.LicenseKey`. Do not put the key in tracked files, local appsettings changes, tests, logs, or command history.
3. Restart the API process after configuring the environment-owned secret. Retain the `LuckyPennySoftware.AutoMapper.License` logger and review startup diagnostics in the restricted operator environment; never print the key to verify binding.

The official documentation states that missing keys produce warnings and invalid/expired keys produce errors, without disabling mapping or making outbound licensing calls. Tests use real mapper configurations without fabricated keys and do not suppress license diagnostics. Successful runtime mapping with a warning does not establish compliance. AutoMapper also documents fallback variables `AUTOMAPPER_LICENSE_KEY` and `LUCKYPENNY_LICENSE_KEY`; the explicit application setting takes precedence when supplied.

## Operational limits

### Password recovery extension

Anonymous, CSRF-protected `POST /api/account/forgot-password` and `POST /api/account/reset-password` belong to the existing `AuthenticationController`, BLL `IAccountService`/`AccountService` and DAL `IAccountRepository`/`AccountRepository`. Recovery business validation and all recovery persistence, including dispatcher maintenance and delivery leases, are consolidated into those account contracts; no separate recovery controller, business service or repository remains. The three public DTO classes belong to `DTOs/Accounts`. Reset returns only an internal scalar account ID so API can expire a matching caller's cookie without signing out a different account. No Identity entity or token is returned by HTTP, and no mapping profile is added.

DAL owns `Persistence/Models/PasswordRecoveryOutbox`, the unchanged historical recovery migration, dedicated 30-minute `PasswordResetTokenProvider` and request-bound protected envelope. Data Protection application/key ring and purposes `Static-X.PasswordRecovery.v1`, `Static-X.PasswordRecoveryDelivery.v1`, `Static-X.PasswordRecoveryMessage.v1` and `Static-X.PasswordReset.Identity.v1` are unchanged and separate from activation. Only person eligibility/ID/stamp constrain reset and delivery; role/nullable-gym snapshot columns are non-authority historical metadata. No password hash or plaintext bearer token is copied into the outbox. Before first send, BLL protects the exact sender/recipient/final-link snapshot and DAL conditionally freezes it under the current lease in `ProtectedPayload`; `snapshot.v1:` distinguishes it from the initial protected token. Frozen retries cannot replace the original sender/recipient/link even if later configuration/email changes.

Serializable enqueue keeps global email resolution, token generation and the account snapshot consistent and coalesces unexpired, unsent requests for the same person/stamp. It examines at most two matching normalized-email rows and privately refuses ambiguity without filtering out ineligible duplicates. Sent links are not revoked by another forgot request. Reset conditionally claims the persisted request before loading Identity, verifies its person/stamp and Identity token, and commits consumption plus Identity's concurrency-checked hash/stamp update in one database transaction. Failed password policy or persistence rolls back the claim and writes. Successful reset clears protected delivery secrets and revokes other requests for that person, without resetting lockout or modifying memberships/gym state. Every existing application cookie for that identity fails its next security-stamp validation; in-flight requests are not cancelled.

BLL `IPasswordRecoveryDispatcher`/`PasswordRecoveryDispatcher` and `IPasswordRecoveryEmailSender` are independent of activation. API owns `PasswordRecoveryOutboxWorker` and `ResendPasswordRecoveryEmailSender`. The worker uses isolated scopes and 1/10/30-second delays; five-minute leases, stable provider keys and frozen-message retries survive scope/host replacement. Each iteration first invokes BLL's cancellation-only cleanup operation and the dedicated DAL maintenance method, inspecting at most 100 oldest-expiring payloads and clearing expired/terminal/stale secrets without mail configuration or decryption. Database/host availability and backlog determine eventual cleanup timing. Configuration is then checked before any leasing/sending; cleanup does not participate in anonymous forgot requests. A send can race a reset after the final validity check; this is not an exactly-once delivery guarantee and a delivered stale link cannot reset credentials. The ASP.NET fixed-window limiter applies only to forgot: five attempts per remote IP per 15 minutes, no queue, bounded `Retry-After`, per-process memory (not distributed). The built-in limiter uses its framework clock; persisted expiry and worker tests use `TimeProvider`.

See [password recovery operations](ActivationOperations.md#recover-a-forgotten-password) for deployment prerequisites and HTTP contracts.

Offline snapshot comparison and SQL generation validate model/history compatibility, not the state of any deployed database. Validate actual SQL Server deployment, persistent keys, service permissions, and Resend delivery separately under the approved operational process. See [activation operations](ActivationOperations.md).

Old ignored build outputs or local IDE files may remain in the former directories; they are not active source projects. Moves use new parent paths and canonical casing without staging. On case-insensitive Windows, Git may still display original indexed casing until the eventual authorized staging step; do not stage merely to normalize the display.

The two existing machine-specific `appsettings*.json` files are moved intact and remain ignored at their new API paths. Do not stage them or expose their local configuration; deployment configuration remains environment-owned.
