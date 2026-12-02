# Standalone inventory write-off design assignment

**Task** — `APP-INV-WASTE-01-DESIGN` on `feat/application` in `D:\Projects\brewbotappfromscratch`. Baseline commit: 023dbe340a8a6b57c0b624b96191ec563e359346. This is a design assignment. Codex owns final contract and implementation approval.

**Goal** — design `INV-08` for one owned physical package, for example “Выбросил 30 г испорченного хмеля”. The first implementation proposal must specify when an explicit write-off can commit, what the user sees when stock or reserves prevent it, and how one signed ledger entry, replay and the physical balance agree.

## Accepted baseline

The accepted stock writers share the owner/key lock followed by the owner stock lock through the new-write path. Correction already separates package-bound and unbound canonical shortages, and its replay reads an immutable audit snapshot. Study these seams before proposing what the write-off can reuse. The correction's alert-only rule applies to a physical recount. The accepted expense rules govern the write-off proposal. [Correction contract](2026-12-02-inventory-balance-correction.md) · [Correction acceptance](../reports/2026-12-02-inventory-balance-correction-acceptance-codex.md)

## Read these committed sources

- Physical inventory, transactions, idempotency and transaction consistency. [Architecture requirements](../../requirements/ai_first_homebrewing_architecture_spec.md)
- New-project direction and first-release scope. [Fresh-start decision](../../decisions/2026-10-07-fresh-start.md) · [First complete brewing workflow](../../planning/2026-10-07-roadmap.md#2-first-complete-brewing-workflow)
- Standalone stock changes, insufficient physical stock, protection of reserves, future plan selection and expiry. [Accepted product clarifications](../../decisions/2026-10-07-product-clarifications.md)
- `INV-08` for standalone write-off, `INV-07` for physical recount, `BRE-04/05` for actual brewing usage, and `BRE-06` for associating previously recorded stock movement. [User command catalog](../../planning/2026-10-09-user-command-catalog.md#4-склад-и-физические-упаковки)
- Ledger constraints, package quantities, reservation scope, operation idempotency and confirmation previews. [Inventory schema](../../architecture/schema/modules/05-inventory.md) · [Identity schema](../../architecture/schema/modules/01-identity.md)
- Observable effects on current stock and on brew-plan coverage, and enforcement of write permissions. [Viewer decision](../../decisions/2026-10-07-reuse-existing-ui.md) · [UI read models](../../architecture/2026-10-07-ui-read-models.md)
- Existing authentication, units, immutable receipt replay, advisory lock and unit of work. Inspect the corresponding committed tests and the accepted correction commit before proposing reuse. [Receipt contract](../../superpowers/plans/2026-12-02-inventory-receipt.md) · [Receipt acceptance](../../superpowers/reports/2026-12-02-inventory-receipt-acceptance-codex.md) · [Correction discovery](../../superpowers/plans/2026-12-02-inventory-balance-correction-discovery.md)
- Database test selection and ownership. [Targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Discovery and proposal

1. Propose the exact minimum Application command, repository port, outcomes and future tool. Start from trusted actor, stable `PackageId`, positive amount, unit, required nonblank reason, key and expected package version. Decide what optional physical event time buys and how it differs from server recording time. Use the existing dimension factors and storage precision. Settle validation precedence, archived/foreign/missing packages, quantity underflow and zero, stale versions and typed physical-shortage feedback. Verify `Waste` and a negative signed amount against the committed schema. Keep `CorrectionOfId` null for a fresh write-off.
2. Analyze protection of package-bound reserves and unbound reservations for the same Canonical ingredient and dimension. Compare shortage before and after a proposed write-off without double counting bound reserves or silently allocating one group deficit to a plan. The accepted product rule for an actual expense that crosses reserves calls for preview and confirmation. Specify a first executable slice that commits write-offs from available stock and returns a distinct noncommitting outcome for new or increased reservation shortage. Explain what the outcome can accurately identify and what would need a later confirmation slice, including latest-plan preference, ties or missing dates, stale preview, owner binding and a recheck on confirmation. Identify whether the user has already physically discarded the stock as a product case to settle before offering an automatic write on that path. An absolute recount has its own accepted behavior.
3. Specify scoped transaction steps and replay. Identify the accepted lock convention and lock order across current stock writers, the existing concurrency token, the key/hash scope across operation kinds, and any required coordination with future reservation writers. Find where to persist an immutable replay result for a relative change so it can return its original before/after balances after more stock mutations. The schema is authoritative for what existing audit metadata or typed ledger rows can represent. Require one fresh `Waste` line with exact reason, owner, package and same transaction as the balance change and operation. Explain atomic rollback, unknown commit outcome, retries and failure when the history needed for replay is damaged. Propose exact files and identify any affected tool cards.
4. Use the acceptance examples below to propose test-first scenarios, with literal expectations independent of implementation arithmetic. For each scenario identify whether a pure unit test, a scoped Application test or real PostgreSQL is needed. Name actual in-repo fixture and cleanup paths. The discovery itself uses read-only local source and documentation. No builds, test execution, real database connections, credentials or schema changes are authorized. Use Context7 first for library questions and document official primary fallback if needed.

## Acceptance examples for the proposal

| Scenario | Expected behavior to account for |
| --- | --- |
| Package holds 100 g, with 60 g pinned to plan A. Write off 30 g. | Commit a 70 g balance and exactly one `Waste` entry of −30 g with the given reason. Reservation still holds 60 g. |
| Package holds 100 g, with 60 g pinned to plan A. Write off 40 g. | Commit a 60 g balance. Equality with reserved demand creates no shortage. |
| Same package, request 50 g. | Physically possible and would leave plan A 10 g short. The first direct-write slice returns a confirmation-needed outcome with the impact, with no deduction or ledger entry. |
| Same package, request 110 g. | Report physical insufficiency of 10 g and preserve balance, reservation and history. Confirmation cannot make the quantity physically available. |
| Two active packages hold 100 g and 70 g of the same Canonical/unit. The first has 40 g pinned, the second has 30 g pinned. Plans B and C reserve an additional 60 g and 30 g with no package link. Request 20 g from the first package. | Pinned quantities are covered. Shared availability falls from 100 g to 80 g. Show a 10 g shared shortage covering B/C, with no fabricated per-plan split. The first direct-write slice leaves stock and history unchanged. |
| Add a foreign-owner 100 g package, an archived 100 g package of the same kind, and an active 100 ml package. | None reduces the shortage in the preceding example. Test genuinely different Canonical IDs and inactive reservations independently. |
| Exact owned package with 30 g free and no reserves. Write off all 30 g. | Balance reaches zero with one −30 g event. An explicit write-off does not archive the package. |
| Same successful key is retried in equivalent normalized units after a later stock correction. | Return the exact original committed result. Append no row and preserve the later balance. A different intent or operation kind using the same owner/key conflicts. |
| Concurrent write-off and other stock mutation with the same expected version. | At most one operation can use the old version. A same-key concurrent retry has one ledger effect. Prove rollback from a failed flush or a failure between flush and commit. |

Cover unrelated package selection, authentication before input validation, malformed identifiers/keys/reasons, exact quantity normalization, reserved quantity after partial fulfillment, increase of a pre-existing deficit, and actor-scoped reads and writes. Where behavior still requires a product decision, present alternatives and the exact tests that would change. A future write check needs its own scope and authorization under the targeted policy. Identify changed persistent GET behavior, if any, separately from new command-internal reads.

## Exact discovery write scope and handoff

- Write only `docs/superpowers/reports/2026-12-02-inventory-waste-discovery-antigravity.md` and file-protocol bookkeeping. Any proposed source and test paths belong in the report.
- Record the pinned accepted base commit, referenced files, actual commands/results, limitations, cleanup and stopped commands/writes. Verify cited paths and `git diff --check`. Preserve source, so no staging or commit from Gemini.
- Publish `RESULT` for this task with `result.outcome`, `result.message`, exact absolute `result.report_path` and `result.commands_stopped=true`. Continue the shared scripted wait through `REVIEWING`.

## Codex review

The [discovery report](../reports/2026-12-02-inventory-waste-discovery-antigravity.md) is accepted as a design proposal. Review confirmed the existing `Waste` ledger kind, the negative delta and owner/package/operation linkage, the shared lock order and typed shortage calculations. A relative write-off's ledger delta alone cannot reconstruct the original before/after amounts, so its replay result needs an immutable snapshot. Each noncommitting outcome needs a fresh operation scope if the caller retries. The final contract must distinguish a successful evaluation from a committed write so that the adapter reports the correct outcome.

For a later confirmation flow, `confirmed_preview_hash` is set with `confirmed_at` and exactly one source/digest when consent is recorded. It cannot be populated on the unconfirmed preview as suggested in the report, per `ck_domain_operation_confirmation_evidence`. Awaiting confirmation holds no database transaction. [Identity schema](../../architecture/schema/modules/01-identity.md#domain_operation)

The product decision before implementation is how an already completed physical disposal affects a reserve. A proposed disposal that creates or worsens a shortage requires advance confirmation. For an already completed disposal, the open choice is to record the actual loss and alert the affected plans, or to wait for explicit acknowledgement before updating stock. The accepted recount rule applies to recounts. Discovery used no builds, tests or database connections. Codex checked all 22 linked paths in the report and whitespace before the documentation commit. No task execution artifacts required cleanup.
