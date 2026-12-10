# Static-X operational backend — P0 integration

Approved prototype roadmap starts at P0; further phases wait on P0 and will get their own scoped specs. Integrate in `feat/backend-operations`, not the dirty primary checkout.

## Specs

- S1 — User approval: “perfecto, empecemos a implementar el plan”. Adopted P0 from the preceding roadmap: “Padrón, perfil, fecha del comprobante y transacciones conviven en una rama de integración, sin pisar cambios locales.”
- S2 — Adopted P0 verification: “Pasan build y suite, quedan registrados los controles independientes aplicables y se mantienen los contratos de ficha e historial.” Preserve prior payment authorization and tenant isolation; source specs are `odd/tasks/student-profile.md` and `odd/tasks/gym-payment-transactions.md`.
- S3 — Roadmap sequencing: “Recepción manual: es el primer módulo nuevo recomendado después de P0. QR, clases y automatizaciones no forman parte de esa primera entrega.” No frontend, publication, or schema operation in P0.

## Tasks

- T1 — S1–S3 — local integration `3ec3968`, first-parent slice `c6a69f2..3ec3968` — build, full suite and native review verified; independent runtime verification stopped at the user's direction. Do not treat it as passed.

## Log

L1 — “perfecto, empecemos a implementar el plan”

L2 — Common base `0aff370`, student `c6a69f2` (including `e01b5f1`), payments `5007a70` (including `b972cec`). Payments branch source, tests and functional docs match primary working-copy equivalents after line-ending normalization; only its task log differs. The shared touched paths are ArchitectureTests, DtoContractTests and MappingTests. Unrelated primary changes remain untouched.

L3 — Merge conflicts were limited to the three shared test files. With prior expectations, RED: 3 assertion failures (56 vs 57 MVC actions, 16 vs 17 maps, and the missing PaymentProfile map). GREEN: 37 architecture, contract and mapping tests. Preservation: 86 roster, profile and payment HTTP tests passed. Both source histories remain unchanged; only their test inventories were reconciled.

L4 — Integration commit `3ec3968710fae6dd82078e2cc66cf22222f97cbf`, with both reviewed source histories preserved as parents. Solution build: 0 warnings and 0 errors. Full suite: 1,180 passed, 0 failed or skipped. Native review of the first-parent slice approved and acknowledged `review-a50b1c64f936e731`. Advisory R3-001: explicitly empty `method` or `paymentId` transaction filters may behave like omitted filters; separate follow-up. Native candidate-view cleanup was deferred.

L5 — The independent verifier in the ordinary Git root cannot select a candidate commit other than the source checkout's HEAD; the checkout is intentionally on `0aff370` with unrelated edits. The preparer exited 1 with `probesRun: 0`. The prior linked-worktree verifier was not retried. The functional checks and native review do not substitute for independent verification. P1 remains pending.

L6 — A clean ordinary local clone at `.worktrees/backend-operations-verify` has its own `.git` directory and detached HEAD at `3ec3968`. The independent verifier prepared this exact candidate successfully (435 files). Native Windows MSBuild then failed before compilation (`MSB1025`, access denied creating a temp directory under `C:\WINDOWS`). Its continuation found the previous scratch directory absent and could not size the offline package cache within 90 seconds. No second build, restore, or test ran; independent probe count remains zero. P0 still needs an isolated Windows execution environment that can restore its declared dependencies before P1 implementation.

L7 — The user authorized a new, single-lifecycle verification with writable native TEMP/TMP. Candidate preparation and temp setup succeeded. Offline solution restore exited 1 (`Microsoft.VisualStudio.JavaScript.Sdk` resolution and NuGet `path1` null). A backend-test-project-only restore with an explicit offline NuGet config removed the frontend SDK from scope, but still exited 1 in `NuGet.Configuration.ConfigurationDefaults.InitializeInstance`, through `NuGet.Common.NuGetEnvironment.CalculateFolderPath` (`ArgumentNullException: path1`). No missing package was identified, no independent build or test ran, and the detached source remained clean at `3ec3968`. The ordinary 1,180-test result and native approval are unchanged. Do not repeat these runners unchanged; independent verification needs a Windows runner with working NuGet folder resolution under isolation.

L8 — User: “nono, sigamos con el plan, dejemos de verificar estas pruebas innecesarias, la idea es programarlo”. Stop further P0 independent verification and the GitHub Actions path; carry forward the integrated commit and its existing evidence. P1 may proceed as a separate manual reception slice.
