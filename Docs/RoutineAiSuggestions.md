# AI-assisted routine suggestions

> **Status: deferred (17/12/2026); the unused `RoutineAiSuggestions` table is dropped by migration `DropUnusedTables` (20/12/2026).** The AI integration was removed from `thesis/core-use-cases` in commit `fd7dcc4`; only manual routines ship. The full code lives in the `archive/routine-ai` branch. The `RoutineAiSuggestions` table and migration remain in the schema. Restore with `git revert fd7dcc4`.

> **Staff authority (20/12/2026, user-approved).** Routine authoring and approval now belong to routine staff: a live selected same-gym GymAdmin **or** Trainer membership. `StudentRoutinesController` accepts both roles, `RoutineService` requires either one and `RoutineRepository` scopes through `TrainerCoachingScope.LiveStaffStudents`. References to "Trainer" below describe the original design; when the AI path is restored it must apply the same staff rule. Legacy names such as `trainerId` parameters (and the suggestion requester column, if restored) keep their names for compatibility and may hold a GymAdmin person ID. Platform authority alone still grants no access.

## Operating boundary

The assigned Trainer requests a suggestion, reviews its content in the existing routine editor, and explicitly publishes it through the revision-protected `PUT`. Generating or discarding never changes the published routine or its progress. A publication with `aiSuggestionId` commits both the new routine revision and the transition to `Applied` under `TenantAccountLock`. Revisions are checked in the same transaction. A stale revision leaves the suggestion `Generated`.

## Strategies and configuration

When `RoutineAi:Enabled` is absent or `false`, `TemplateRoutineDraftGenerator` produces an offline draft. When enabled, the API uses the official Google Gen AI .NET SDK via `IRoutineAiProvider` and `GeminiRoutineAiProvider`. Configure `RoutineAi:ApiKey` outside the repository, for example with `RoutineAi__ApiKey` or Development user-secrets. The pinned default model is `gemini-3.8-flash`; `RoutineAi:Model` can override it. `RoutineAi:TimeoutSeconds` defaults to 75 and accepts 60–90. Enabled but incomplete configuration fails startup naming the setting, not its value. Provider errors never silently switch to the template or another model.

The adapter requests `application/json` with a response JSON Schema and the BLL validates it again with the publication rules. Provider unavailability or exhausted Google quota maps to `urn:static-x:routine-ai-unavailable` (503), blocked/truncated/invalid output to `urn:static-x:routine-ai-declined` (422), and a closed suggestion to `urn:static-x:routine-ai-suggestion-closed` (409). Generation is limited to ten requests per authenticated Trainer per hour; the Google project's Free-tier limits also apply. Gemini 3.8 Flash currently lists free input/output tokens, subject to model/project availability and Google AI Studio's live rate-limit dashboard.

Only predefined training options and bounded numeric values reach the generator: goal, level, days, minutes, equipment and functional restrictions. The optional free-text `AdditionalInstructions` field is deliberately dropped by the BLL; the Trainer can add individual notes in the editor after generation. Neither student identifiers nor clinical free text are sent or stored in the brief. Do not log request bodies, drafts or credentials. The student-facing routine contract does not disclose AI provenance.

## Persistence and verification

`20261216022642_AddRoutineAiSuggestions` adds the separate `RoutineAiSuggestions` table. It was applied to the authorized Development database `Static-Xdb` on server `Gojira` on 2026-12-16; a subsequent `dotnet ef migrations list` showed no pending migrations. Rollback refuses populated suggestion history. Existing records marked `template` remain untouched; historical `claude` records, if present, retain their original generator metadata. Tests use isolated SQLite and fake SDK transport; automated tests never contact Gemini. Real-provider quality/timing/token observations remain to be verified with an assigned Trainer and an external key.

The user approved Google AI Studio's Free-tier data policy for the thesis-stage trial. Google says Free-tier prompts and responses may be used to improve its products. Check the selected project's Free-tier eligibility and active limits in AI Studio before enabling the provider; use only the minimized training brief described above.

### Development key setup

Create a Gemini API key for an eligible Free-tier project in Google AI Studio. Keep it out of the repository and terminal history: store `RoutineAi:ApiKey` in the API project's Development user-secrets or supply `RoutineAi__ApiKey` as a private environment variable. Set `RoutineAi:Enabled=true` only after the key is present and restart the API process. The current app configuration does not read `.env.local` as an API secret source; that file configures the Vite proxy only. To check the provider, generate a draft as an assigned Trainer and inspect the suggestion's `Generator=gemini`, `Model`, and token counts; leave the routine unchanged until the Trainer explicitly publishes. A running API process must restart to load the new configuration and assembly. Never print the key, write it to source, or commit user-secrets.

The thesis specification and acceptance criteria are in [CU-02](Tesis/CU-02-Armar-rutina-asistida-por-IA.md).

## Review of the implementation boundary

- **Risk:** the BLL sends only validated option codes and bounded numbers to the provider. User-entered additional instructions stay in the editor. The DAL binds suggestion access to the requesting Trainer, selected gym and live assignment. The API key is loaded from external configuration and never returned or logged.
- **Reliability:** generation cannot call publication; the explicit `PUT` applies a suggestion and publishes the Trainer's edited content in one locked transaction. Tests cover stale revisions, invalid content, closed suggestions and competing transitions.
- **Resilience:** the local strategy works without network access. Provider errors and timeouts return safe Spanish problem responses. No application retry loop or fallback model is attempted after failures.
- **Readability:** the BLL shares `RoutinePublicationBuilder` between manual and generated paths, keeps DTOs separate from entities and uses the existing editor. The hand-authored JSON schema is checked for structure in a test; the BLL remains the authority for business validation.

SQL Server concurrency and real-provider response quality require the manual verification described above; SQLite tests and fake HTTP responses do not establish those operational results.

The development database initially had no Trainer/student assignments. With explicit operator authorization on 2026-12-16, a single test assignment was inserted for gym 1, student 1 and its existing enabled Trainer under a transaction and the gym-row lock after verifying a live GymAdmin, Trainer membership, active student and absence of any prior assignment or published routine. This database setup did not exercise the GymAdmin HTTP authorization path.

A focused SQL Server smoke run used `RoutineAiSuggestionService` with `TemplateRoutineDraftGenerator` and the persisted Trainer membership revision. It generated a two-day suggestion, verified requester/gym/student binding, discarded it, and confirmed the published routine remained absent. Final read-only counts for the test student: one assignment, zero open suggestions, one discarded suggestion and zero published routines. The smoke did not create a student session, exercise the browser, or publish a routine; those remain separate manual checks with an authenticated Trainer and an appropriate linked Student account.
