# AI-assisted routine suggestions

## Operating boundary

The assigned Trainer requests a suggestion, reviews its content in the existing routine editor, and explicitly publishes it through the revision-protected `PUT`. Generating or discarding never changes the published routine or its progress. A publication with `aiSuggestionId` commits both the new routine revision and the transition to `Applied` under `TenantAccountLock`. Revisions and video references are checked in the same transaction. A stale revision leaves the suggestion `Generated`.

## Strategies and configuration

When `RoutineAi:Enabled` is absent or `false`, `TemplateRoutineDraftGenerator` produces an offline draft. When enabled, the API uses the official Anthropic C# SDK via `ClaudeRoutineDraftGenerator`. Configure `RoutineAi:ApiKey` outside the repository, for example with `RoutineAi__ApiKey` or .NET user-secrets. The selected default model is `claude-haiku-5-5`; `RoutineAi:Model` can override it. `RoutineAi:TimeoutSeconds` defaults to 75 and accepts 60–90. Enabled but incomplete configuration fails startup naming the setting, not its value. The SDK handles its own bounded retries; the application does not add a retry loop or automatically switch models after a refusal.

The adapter requests a structured JSON draft and the BLL validates it again with the publication rules. Provider unavailability maps to `urn:static-x:routine-ai-unavailable` (503), rejected or invalid output to `urn:static-x:routine-ai-declined` (422), and a closed suggestion to `urn:static-x:routine-ai-suggestion-closed` (409). Generation is limited to ten requests per authenticated Trainer per hour.

Only predefined training options and bounded numeric values reach the generator: goal, level, days, minutes, equipment and functional restrictions. The optional free-text `AdditionalInstructions` field is deliberately dropped by the BLL; the Trainer can add individual notes in the editor after generation. Neither student identifiers nor clinical free text are sent or stored in the brief. Do not log request bodies, drafts or credentials. The student-facing routine contract does not disclose AI provenance.

## Persistence and verification

`20261216022642_AddRoutineAiSuggestions` adds the separate `RoutineAiSuggestions` table. It was applied to the authorized Development database `Static-Xdb` on server `Gojira` on 2026-12-16; a subsequent `dotnet ef migrations list` showed no pending migrations. Rollback refuses populated suggestion history. Tests use isolated SQLite and offline SQL Server model/script checks; automated tests never contact Anthropic. The browser flow against the development database and real-provider quality/timing/token observations remain to be verified with an assigned Trainer and external key configuration.

The thesis specification and acceptance criteria are in [CU-02](Tesis/CU-02-Armar-rutina-asistida-por-IA.md).

## Review of the implementation boundary

- **Risk:** the BLL sends only validated option codes and bounded numbers to the provider. User-entered additional instructions stay in the editor. The DAL binds suggestion access to the requesting Trainer, selected gym and live assignment. The API key is loaded from external configuration and never returned or logged.
- **Reliability:** generation cannot call publication; the explicit `PUT` applies a suggestion and publishes the Trainer's edited content in one locked transaction. Tests cover stale revisions, invalid content, closed suggestions and competing transitions.
- **Resilience:** the local strategy works without network access. Provider errors and timeouts return safe Spanish problem responses. The SDK's own retry policy is retained without a second application retry loop; no fallback model is attempted after refusals.
- **Readability:** the BLL shares `RoutinePublicationBuilder` between manual and generated paths, keeps DTOs separate from entities and uses the existing editor. The hand-authored JSON schema is checked for structure in a test; the BLL remains the authority for business validation.

SQL Server concurrency and real-provider response quality require the manual verification described above; SQLite tests and fake HTTP responses do not establish those operational results.

The development database initially had no Trainer/student assignments. With explicit operator authorization on 2026-12-16, a single test assignment was inserted for gym 1, student 1 and its existing enabled Trainer under a transaction and the gym-row lock after verifying a live GymAdmin, Trainer membership, active student and absence of any prior assignment or published routine. This database setup did not exercise the GymAdmin HTTP authorization path.

A focused SQL Server smoke run used `RoutineAiSuggestionService` with `TemplateRoutineDraftGenerator` and the persisted Trainer membership revision. It generated a two-day suggestion, verified requester/gym/student binding, discarded it, and confirmed the published routine remained absent. Final read-only counts for the test student: one assignment, zero open suggestions, one discarded suggestion and zero published routines. The smoke did not create a student session, exercise the browser, or publish a routine; those remain separate manual checks with an authenticated Trainer and an appropriate linked Student account.
