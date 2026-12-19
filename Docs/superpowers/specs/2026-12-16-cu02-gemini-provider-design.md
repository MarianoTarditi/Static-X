# CU-02 Gemini Flash provider replacement

> **Status: deferred (17/12/2026).** The AI integration was removed from `thesis/core-use-cases` in commit `fd7dcc4`; only manual routines ship. The full code lives in the `archive/routine-ai` branch. The `RoutineAiSuggestions` table and migration remain in the schema. Restore with `git revert fd7dcc4`.

**Decision:** Replace the paid Anthropic adapter with the official Google Gen AI .NET SDK and a pinned, configurable `gemini-3.8-flash` default. Keep the offline template strategy. The user approved the Google AI Studio Free tier, including its stated use of prompts and responses to improve Google's products, for this thesis-stage integration.

## Scope and invariants

- Only an assigned Trainer may request a suggestion, edit it, and explicitly publish it. Generation or discard never publishes or changes progress. Existing `PUT` revision checks and the atomic `Generated → Applied` transition under `TenantAccountLock` remain unchanged.
- No new HTTP routes, request/response contracts, database objects, migrations, frontend screens, or architecture layers. Existing suggestions retain their historical `Generator`, `Model`, and token values.
- The provider receives only the BLL-normalized goal, level, days, minutes, equipment and predefined functional restriction codes. Never send student names, identifiers, contact details, free-text instructions, diagnoses, routine history, or credentials. Free-text instructions stay in the editor.
- The free tier is subject to the Google project's actual eligibility, verification, quotas, and availability. Structured output constrains shape; the shared BLL publication validator remains authoritative.

## Architecture and data flow

1. Keep `IRoutineDraftGenerator` in BLL as the strategy consumed by `RoutineAiSuggestionService`. Add `IRoutineAiProvider : IRoutineDraftGenerator` in BLL `Interfaces` to name the external-provider boundary without duplicating generation logic or moving the SDK into BLL.
2. Replace `ClaudeRoutineDraftGenerator` in API `Integrations/Ai` with `GeminiRoutineAiProvider : IRoutineAiProvider`. The adapter translates the normalized brief to the official Google Gen AI SDK, requests `application/json` with an ordered response JSON Schema, parses the result into the existing `PublishRoutineRequest` draft, and returns `RoutineDraftGeneration` with `Generator="gemini"`, the configured model, and available input/output token counts. Do not duplicate the schema in the prompt.
3. `Program.cs` retains conditional strategy registration: `RoutineAi:Enabled=false` or absent uses `TemplateRoutineDraftGenerator`; enabled requires a valid externally configured `RoutineAi:ApiKey` and registers the Gemini adapter as both `IRoutineAiProvider` and `IRoutineDraftGenerator`. A provider error does not silently fall back to a template.
4. Keep `RoutineAiOptions` as a provider-neutral configuration boundary. Default `RoutineAi:Model` to the explicit stable ID `gemini-3.8-flash` rather than the moving `gemini-flash-latest` alias; allow an explicit model override. Keep the bounded timeout configuration and existing per-Trainer 10/hour limiter. Never put a key in tracked configuration or logs.
5. BLL independently validates the output through `RoutinePublicationBuilder`, rechecks live scope before persisting the suggestion, and stores it as `Generated`. The editor continues loading a revisionless draft, retains the `aiSuggestionId`, and uses the existing explicit `PUT` for publication. The student view remains unchanged.

```mermaid
flowchart LR
    C[Trainer editor] --> A[StudentRoutinesController]
    A --> S[RoutineAiSuggestionService]
    S --> G[IRoutineDraftGenerator]
    G --> T[TemplateRoutineDraftGenerator]
    G --> P[IRoutineAiProvider]
    P --> I[GeminiRoutineAiProvider / official SDK]
    S --> V[RoutinePublicationBuilder]
    S --> R[Scoped suggestion repository]
    C -->|Explicit PUT| U[RoutineService / locked repository]
    U -->|Atomic publication + Applied| R
```

## Errors, verification, and operations

- Preserve safe Spanish API errors: provider transport, quota or timeout → `routine-ai-unavailable` (503); refusal, malformed JSON, or failed BLL validation → `routine-ai-declined` (422). Do not log credentials, raw prompts, raw responses, or provider error bodies. Preserve cancellation and avoid unbounded retries.
- Replace adapter tests with a fake SDK transport/client or equivalent isolated seam that proves schema request, minimized brief, successful response and token counts, and failure mapping. Add focused DI/options tests for local and enabled strategies and a frontend parser test accepting `gemini` without changing the manual flow. Keep the existing SQLite publication/rollback tests as regression evidence. Run focused tests for each edit; run the repository-required solution build/test and web build/lint/vitest at the final gate.
- Update `Docs/RoutineAiSuggestions.md`, the CU-02 thesis specification and relevant architecture/DTO checks together. Remove the unused Anthropic package and adapter without altering historical persisted suggestion rows.
- Configure the key only through Development user-secrets or environment variables after implementation. Do one real request against a safe assigned Trainer/student target only when the operator's AI Studio project confirms Free-tier model access. Verify `Generator=gemini`, model, token counts, `Generated` state, and unchanged published revision before Trainer review. Never claim a real request succeeded based on mocked tests.

## Why this approach

Retaining both Claude and Gemini as selectable providers would add a second credential path and extra configuration while the current goal is a single free-tier demonstration. Renaming the existing strategy to `IRoutineAiProvider` would misleadingly describe the deterministic local template as an AI service. The small inherited interface separates the external adapter while preserving the working service and publication boundary.

## Sources and approval

- [Gemini 3.8 Flash model and Free-tier pricing](https://ai.google.dev/gemini-api/docs/models/gemini-3.8-flash)
- [Gemini API rate limits](https://ai.google.dev/gemini-api/docs/rate-limits)
- [Google AI Studio Free-tier data use](https://ai.google.dev/gemini-api/docs/pricing)
- [Official .NET SDK](https://github.com/googleapis/dotnet-genai)
- Approved in chat on 2026-12-16: replace Claude completely and accept Free-tier data-use terms, with an external API key.
