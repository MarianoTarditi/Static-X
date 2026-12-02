# Video library web integration
Connect the private video API to the existing web workspace. Branch: `feat/invitation-lifecycle`; delivery: `ask-on-risk`; runner: Vitest.

## Specs
- S1 — Add the video library route, category filter, pagination and same-origin playback. Only selected Trainer and Student memberships see the feature; the API remains authoritative for live coverage.
- S2 — Trainer-only upload, replacement and deletion through the existing API. Preserve CSRF, session boundaries and optimistic revisions; surface actionable errors.
- S3 — Verify locally and document the remaining environment smoke checks. No database migration or live AWS operation is authorized.

## Tasks
- [x] T1 (S1–S2) — delegated direct; RED 22 failing, GREEN 32 passing. Risk: item 2 (the shared session helper handles authenticated video mutations).
- [x] T2 (S3) — 125 web tests passed, including 32 focused tests independently rerun; lint and build passed. Independent session-boundary verification found no blockers. Deployment smoke checks documented.

## Log
- L1: “hagamos eso” — approval to execute the preceding Video Library integration proposal locally.
- Engram mirror pending: the workspace project resolver is unavailable.
- Solution build passed without restore (0 warnings, 0 errors); .NET tests: 1113 passed, 0 failed, 0 skipped.
- Formal review remains pending: the workspace preflight includes pre-existing unrelated tracked edits. No changes staged or committed.
- Live browser playback, database schema, reverse proxy limits and private AWS storage were not exercised. No migration or deployment was performed.
