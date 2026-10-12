# Independent Application review A — 2026-10-11

Reviewer: gpt-6.1-sol (independent reviewer A).
Immutable reviewed commit: `1afdeef011ccaff850f3aa1f5a4c416d517e6fb7` (assigned feature alias `5eaa2613d94de72bfcaccf8442f9483349dd61e1`). All references below refer to the immutable reviewed commit, not current working files.

## Result

No demonstrated correctness or security defect requiring correction was found in the implemented Application scenarios. This is a static review, not new runtime acceptance. Optional proposals below must not be treated as blockers or authorization to implement them.

The implementation preserves OR between selections and AND within each pair inside owner/archive/status guards. SQL WHERE predicates avoid multiplying stock for overlaps. Balance projection groups mapped packages by canonical identity and unit, keeps unmapped package identities, and uses canonical kind for mapped stock. Package filtering/projection deliberately uses stored kind. Reservations use canonical kind or the plan-row fallback and retain unknown kind. These differences are intentional and should remain.

Common follows the full parent chain to the highest root within kind, separates units and unmapped groups, sums before paging and fails used corrupt chains without partial data. Detailed does not traverse hierarchy. Current physical amount is not reduced by reservations. Reservation reads preserve RequiredAmount, FulfilledAmount and outstanding ReservedAmount independently, include canonical-only reservations and do not expire stored Active rows during a read.

Application reads actor ID once per operation after pre-cancellation, checks the appropriate permission before input enumeration, snapshots mutable selection collections before awaits and forwards owner/token to persistence. No actor assignment appears in query contracts. The read-only actor interface is a trusted-host boundary; it does not itself prove a future host implementation immutable. Registration supplies no guest actor or default permission. Repository predicates independently isolate owners, and missing/foreign/hidden package cards share NotFound semantics.

Canonical lookup reads the global dictionary, applies active/text restrictions outside the selection OR, escapes literal !/%/_, projects parent context and pages in SQL. MatchStatus derives from total before paging rather than the current page. ID-only stock follow-up is documented and tested against a stored/canonical kind mismatch and foreign-owner package. Names/aliases are parameter data, not SQL or model instructions. Live COUNT/LIST disagreement under concurrent administration is explicitly documented; it is not a newly discovered snapshot bug.

The generic persistence interfaces are internal infrastructure-facing contracts despite their Application assembly placement. Their IQueryable/entity operations do not become agent tools. Application handlers depend on scenario repositories, not EF rows or IServiceProvider. Infrastructure resolves IRepository through the explicitly requested GetRepository boundary in the same scoped unit of work. No redesign of that accepted boundary is recommended. Existing scalar/DTO projections do not materialize entities or require lazy-loading; no N+1 path was found.

## Optional proposals, ranked by benefit/cost

### 1. Give callers an explicit ID-only composition helper

Priority: optional medium; benefit high for adapter reuse, cost low.
Location: `server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs:3`; `docs/agent-tools/canonical/ingredient-search.md:95`.
Trigger: an API/AI adapter passes the complete resolved candidate identity directly to package queries when the user requested only an ingredient. A package stored as Adjunct but mapped to canonical Malt is then excluded by the additional kind constraint. Current documentation correctly tells callers to clear kind, so this is a composition hazard rather than a current implementation defect.
Recommendation: when the first adapter is implemented, provide a small explicit helper/factory for a canonical-ID-only selection; require a non-null, nonempty resolved ID. Keep explicit kind-constrained selection available. Do not silently clear kind in the repository and do not introduce descendant expansion.
Public contract impact: an additive C# convenience API if placed in Common; no existing DTO/wire change is necessary. Synchronize affected tool guidance if it becomes a public supported API.
Verification: focused ordinary unit tests for the helper and the future adapter mapping, including rejection of missing ID; preserve the existing mismatch/foreign-owner regression. No new database run is necessary merely to add the helper.

### 2. Correct the stale Inventory folder guide

Priority: optional low; benefit modest, cost very low.
Location: `server/src/BrewBotApp.Application/Inventory/README.md:16` and `:56`.
Trigger: a future implementer follows the tree containing InventoryIngredientReference.cs or the rule directing ingredient DTOs into Inventory/Models/Ingredients. Those instructions contradict the same document's correct Common-model paragraph and the actual IngredientIdentity location.
Consequence: unnecessary duplicate identity models or Inventory coupling in future work.
Recommendation: replace the stale tree entry and state that reusable ingredient identity lives in Common/Models/Ingredients; keep module-specific DTO organization otherwise unchanged.
Public contract impact: none; documentation only.
Verification: compare the tree and normative folder guidance with git tree and the Common model. No build or tests warranted.

### 3. Introduce dimensioned calculation inputs at the calculator boundary

Priority: optional medium, future task; benefit high when calculators arrive, cost medium.
Location: `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryIngredientBalance.cs:9`; `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageDetails.cs:3`.
Trigger: future hop/salt/water calculations compose current decimal-plus-string inventory quantities and nullable package properties. An accidental g/ml/each mix or treating unknown alpha acid/density/concentration as zero would produce invalid calculations.
Recommendation: define small validated mass/volume/count and ppm/percentage inputs in the bounded calculator design, with explicit unknown/error outcomes and calculation provenance. Adapt existing stock facts into those inputs; use concrete package properties rather than treating a canonical aggregate as one homogeneous lot. Actual additions must remain separate commands with recorded actual quantity and provenance; optional purchase recommendations must remain separate from available stock facts.
Public contract impact: future calculator contracts only initially. Do not break current inventory DTOs or add duplicated unit columns now. New scenarios require tool cards.
Verification: deterministic unit examples for compatible dimensions, incompatible dimensions and unknown required properties; no routine database test is justified for pure calculation behavior.

### 4. Measure aggregate materialization before changing paging

Priority: optional low pending measurement; benefit uncertain, cost medium/high for an implementation change.
Location: `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs:75`; `server/src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs:160` (also common grouping at :108).
Trigger: a very large owner inventory with many distinct canonical/unit groups or unmapped packages. Detailed materializes every matching aggregate and sorts/pages in Application; common additionally loads hierarchy for the represented kinds. Limit=1 does not bound this work.
Consequence: potentially increased allocations/latency, not a measured regression. The current design intentionally aggregates before paging and is reasonable for small home inventories.
Recommendation: first measure rows, allocations and elapsed time on a representative large owned dataset. If justified, move detailed ordering/paging/count into a projection repository while preserving ordinal string ordering, null placement, complete totals and current unit/identity semantics. Do not naively apply LIMIT before GROUP BY or copy database collation ordering as equivalent to ordinal Application ordering. Common needs separate design because root aggregation is required first.
Public contract impact: potentially none; repository internals/contracts may change. Any observable ordering/count change requires tool-card synchronization and explicit review.
Verification: propose only a targeted read benchmark against a separately prepared owned large fixture after authorization; compare complete results and boundary pages with the existing algorithm. No benchmark or SQL was run in this review.

## Evidence actually inspected

All source/document reads used `git show <assigned-commit>:<path>`, `git grep ... <assigned-commit> -- <paths>` or `git ls-tree -r --name-only <assigned-commit>`. PowerShell foreach, Select-Object, Select-String and line-number formatting limited output; no working-tree source was read. Some initial large outputs were truncated; focused follow-up reads covered the relevant handlers, projections, cards and discriminating tests. This is not a claim to have read every line of every test or migration.

Inspected source scope:

- All Application source contracts and behavioral classes under Canonical, Common, Inventory and Persistence, including filters/results, selection validation, actor/result/error types and the Inventory README.
- Infrastructure InventoryRepository, InventoryPredicateBuilder, CanonicalHierarchyRepository, CanonicalIngredientSearchRepository, DependencyInjection and generic Repository; relevant GetTable/GetRepository/scoped-session portions of EfUnitOfWork/EfUnitOfWorkSession.
- Application test inventories plus actual assertions in CanonicalIngredientQueriesTests, QueryResultTests, InventoryPackageQueriesTests and InventoryReservationQueriesTests; Infrastructure CanonicalIngredientQueriesRegistrationTests and repository test inventories.
- Actual PostgreSQL assertions/fixture portions in CanonicalIngredientSearchDatabaseTests, InventoryBalanceDatabaseTests and InventoryPackageReservationDatabaseTests. Discriminating cases include exact-not-prefix and literal special characters, name/alias collisions, one-item ambiguous page, duplicate aliases, parent context, exact parent exclusion, mixed selections and foreign branches, overlapping sums, units, empty/archive rules, package NotFound parity, reservation canonical/plan/stored-kind differences and outstanding amounts. Canonical-to-package composition is covered; it should not be described as equivalent end-to-end evidence for every stock handler.

Inspected documents at the assigned commit:

- AGENTS.md; `docs/superpowers/plans/2026-10-11-application-independent-review.md`.
- Requirements specification (relevant product/ownership/units/canonical/inventory/calculation boundaries; initial broad output was truncated), fresh-start decision, UI reuse decision and UI read-model matrix.
- Canonical search design and selection implementation plan; initial common/detailed design context.
- Agent-tool README and all three current cards: canonical search, stock summaries, packages/reservations.
- Final Codex reports for inventory queries, packages/reservations, ingredient selections and canonical search, plus the predecessor selection correction review. Runtime statements above are source conclusions; recorded historical pass counts were not substituted for code inspection or rerun.

No library documentation question required an external lookup: no Context7 or web lookup was performed, and no such lookup is claimed. Provider behavior is supported here by inspecting the pinned implementation and historical PostgreSQL test source/evidence summaries, not by fresh execution.

## Limits, cleanup and stopped confirmation

No builds, tests, formatting, SQL, database operations, credentials/.env reads, source/config/plan/mailbox edits, Git mutations, commits, merges, pushes or agent spawning were performed. No other independent review report was read and no findings were shared with reviewer B. New TEST-GET-01 work was not inspected.

The only filesystem write was this assigned durable report. It was written directly to its allowed path in one synchronous write; a temporary sibling was avoided because the assignment permits only this report path. No temporary artifacts were created and no cleanup was needed. All review commands and writes have stopped. Future adapters, descendant lookup, actual additions and calculators remain future work, not defects.