# AI-assisted routine suggestions

## Operating boundary

The assigned Trainer requests a suggestion, reviews its content in the existing routine editor, and explicitly publishes it through the revision-protected `PUT`. Generating or discarding never changes the published routine or its progress. A publication with `aiSuggestionId` commits both the new routine revision and the transition to `Applied` under `TenantAccountLock`. Revisions and video references are checked in the same transaction. A stale revision leaves the suggestion `Generated`.

## Strategies and configuration

When `RoutineAi:Enabled` is absent or `false`, `TemplateRoutineDraftGenerator` produces an offline draft. When enabled, the API uses the official Anthropic C# SDK via `ClaudeRoutineDraftGenerator`. Configure `RoutineAi:ApiKey` outside the repository, for example with `RoutineAi__ApiKey` or .NET user-secrets. The selected default model is `claude-haiku-5-5`; `RoutineAi:Model` can override it. `RoutineAi:TimeoutSeconds` defaults to 75 and accepts 60–90. Enabled but incomplete configuration fails startup naming the setting, not its value. The SDK handles its own bounded retries; the application does not add a retry loop or automatically switch models after a refusal.

The adapter requests a structured JSON draft and the BLL validates it again with the publication rules. Provider unavailability maps to `urn:static-x:routine-ai-unavailable` (503), rejected or invalid output to `urn:static-x:routine-ai-declined` (422), and a closed suggestion to `urn:static-x:routine-ai-suggestion-closed` (409). Generation is limited to ten requests per authenticated Trainer per hour.

Only predefined training options and bounded numeric values reach the generator: goal, level, days, minutes, equipment and functional restrictions. The optional free-text `AdditionalInstructions` field is deliberately dropped by the BLL; the Trainer can add individual notes in the editor after generation. Neither student identifiers nor clinical free text are sent or stored in the brief. Do not log request bodies, drafts or credentials. The student-facing routine contract does not disclose AI provenance.

## Persistence and verification

`20261216022642_AddRoutineAiSuggestions` adds the separate `RoutineAiSuggestions` table. It has not been applied to `Static-Xdb`; review the SQL Server migration and authorize its application separately before a database-backed manual demo. Rollback refuses populated suggestion history. Tests use isolated SQLite and offline SQL Server model/script checks; automated tests never contact Anthropic. Manual verification against the development database and real-provider quality/timing/token observations remain separate operational steps after schema authorization and external key configuration.

The thesis specification and acceptance criteria are in [CU-02](Tesis/CU-02-Armar-rutina-asistida-por-IA.md).
