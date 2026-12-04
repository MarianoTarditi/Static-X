# Static-X operational backend — P0 integration

Approved prototype roadmap starts at P0; further phases wait on P0 and will get their own scoped specs. Integrate in `feat/backend-operations`, not the dirty primary checkout.

## Specs

- S1 — User approval: “perfecto, empecemos a implementar el plan”. Adopted P0 from the preceding roadmap: “Padrón, perfil, fecha del comprobante y transacciones conviven en una rama de integración, sin pisar cambios locales.”
- S2 — Adopted P0 verification: “Pasan build y suite, quedan registrados los controles independientes aplicables y se mantienen los contratos de ficha e historial.” Preserve prior payment authorization and tenant isolation; source specs are `odd/tasks/student-profile.md` and `odd/tasks/gym-payment-transactions.md`.
- S3 — Roadmap sequencing: “Recepción manual: es el primer módulo nuevo recomendado después de P0. QR, clases y automatizaciones no forman parte de esa primera entrega.” No frontend, publication, or schema operation in P0.

## Tasks

- T1 — S1–S3 — combine the committed student and payment slices locally, reconcile overlapping test inventories, verify and record gates — blocked on independent verification — integration `3ec3968`, first-parent slice `c6a69f2..3ec3968`.

## Log

L1 — “perfecto, empecemos a implementar el plan”

L2 — Common base `0aff370`, student `c6a69f2` (including `e01b5f1`), payments `5007a70` (including `b972cec`). Payments branch source, tests and functional docs match primary working-copy equivalents after line-ending normalization; only its task log differs. The shared touched paths are ArchitectureTests, DtoContractTests and MappingTests. Unrelated primary changes remain untouched.

L3 — Merge conflicts were limited to the three shared test files. With prior expectations, RED: 3 assertion failures (56 vs 57 MVC actions, 16 vs 17 maps, and the missing PaymentProfile map). GREEN: 37 architecture, contract and mapping tests. Preservation: 86 roster, profile and payment HTTP tests passed. Both source histories remain unchanged; only their test inventories were reconciled.

L4 — Integration commit `3ec3968710fae6dd82078e2cc66cf22222f97cbf`, with both reviewed source histories preserved as parents. Solution build: 0 warnings and 0 errors. Full suite: 1,180 passed, 0 failed or skipped. Native review of the first-parent slice approved and acknowledged `review-a50b1c64f936e731`. Advisory R3-001: explicitly empty `method` or `paymentId` transaction filters may behave like omitted filters; separate follow-up. Native candidate-view cleanup was deferred.

L5 — The independent verifier in the ordinary Git root cannot select a candidate commit other than the source checkout's HEAD; the checkout is intentionally on `0aff370` with unrelated edits. The preparer exited 1 with `probesRun: 0`. The prior linked-worktree verifier was not retried. The functional checks and native review do not substitute for independent verification. P1 remains pending.
