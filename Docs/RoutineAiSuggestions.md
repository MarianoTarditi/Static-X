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

As of the development database preflight on 2026-12-16, `StudentTrainerAssignments` contains no rows. The existing selected-GymAdmin assignment flow must establish a live Trainer/student assignment before a manual CU-02 request can pass its authorization check. No assignment or published routine was modified during this preflight.
