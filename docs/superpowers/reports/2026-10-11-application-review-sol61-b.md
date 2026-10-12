# Independent Application review B

Date: 2026-10-11. Reviewer: gpt-6.1-sol (independent reviewer B).
Assigned immutable commit: `1afdeef011ccaff850f3aa1f5a4c416d517e6fb7`.
Feature alias supplied by Codex: `5eaa2613d94de72bfcaccf8442f9483349dd61e1`.
All source/document references and line numbers below refer to the assigned commit.

## Result

No production correctness or security defects found in the inspected Application scenarios and their implementing Infrastructure queries. One minor, non-blocking current documentation inconsistency is recorded below. No missing future feature is treated as a defect.

The current separation is useful: shared IngredientIdentity, scenario-specific queries/results, interface-based dependencies and QueryResult errors support both ordinary API and future AI clients. Preserve the existing internal persistence boundaries; their IQueryable/generic repository access is an explicitly requested trusted infrastructure mechanism, not an agent tool.

## Defect requiring a small documentation correction

### D1 — P3: Inventory folder guide still directs new identity DTOs into the removed module-local location

- Location: `server/src/BrewBotApp.Application/Inventory/README.md:15`, `:16`, and `:56`. Also `docs/agent-tools/inventory/stock-summaries.md:13`.
- Trigger: a maintainer follows the current folder tree/rule when adding another ingredient-aware contract. The tree lists Inventory/Models/Ingredients/InventoryIngredientReference.cs and the rule still includes Models/Ingredients, while README line 48 correctly says IngredientIdentity and selection validation moved to Common.
- Consequence: contradictory current guidance can lead to a duplicate module-local identity or stale source links. No runtime defect or incorrect tool argument is established.
- Recommendation: remove the obsolete subtree, point explicitly to Common/Models/Ingredients/IngredientIdentity.cs, and qualify the future-contract rule so shared identity models remain in Common. Correct the stock card's folder summary as well. Preserve historical implementation plans/reports.
- Public contract impact: none; documentation correction only.
- Verification: compare the edited guide with `git ls-tree` for the resulting commit and check referenced file targets. No build or database check is justified.

## Optional proposals ranked by benefit/cost

### 1. Canonical failure/cancellation regression cases — high benefit, low cost

- Severity: optional coverage improvement, not an observed implementation failure.
- Locations: `server/tests/BrewBotApp.Application.Tests/Canonical/CanonicalIngredientQueriesTests.cs:330` (COUNT failure case), `:354` (token forwarding); `server/src/BrewBotApp.Application/Canonical/Queries/CanonicalIngredientQueries.cs:107`.
- Scenario: COUNT or LIST throws OperationCanceledException; LIST throws an ordinary repository exception after COUNT succeeds. Existing canonical tests check pre-cancellation, forwarded tokens and ordinary COUNT failure, but do not discriminate all these paths. The fake already has CountException/ListException.
- Consequence: a future catch/normalization change could turn a failed lookup into NoMatch or permit LIST after a cancelled COUNT without these canonical-specific tests detecting it. Current code plainly awaits sequentially without catching, so propagation is correct today.
- Recommendation: add narrowly scoped Application tests asserting the same exception/token, COUNT cancellation preventing LIST, and LIST exception propagation. For stronger canonical coverage, also use an exploding selection collection to prove access denial precedes enumeration.
- Public contract impact: none; enforce already documented behavior.
- Verification: affected Application unit tests only after authorized edits. No database integration or write suite.

### 2. Introduce a narrow bulk calculation-input projection when the first calculator is designed — high future benefit, medium cost

- Severity: optional future design proposal; no missing-current-feature defect.
- Locations: `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageSummary.cs:10`, `:13`; `server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageDetails.cs:8`, `:14`, `:16`; `server/src/BrewBotApp.Application/Inventory/IInventoryRepository.cs:15`.
- Scenario: calculate hop additions or water treatment for a concrete brew using several packages. Aggregate balances erase lot-specific AA/form/concentration, whereas current cards provide full properties one package at a time. Repeated card calls would add round trips as package count grows.
- Consequence: reusing aggregate balances as calculator inputs could imply equivalent packages; repeatedly loading cards would be unnecessary work. Neither behavior is currently implemented.
- Recommendation: design an owner-scoped bulk projected read for the actual calculator's required fields, with IngredientIdentity, physical package ID/concurrency version, quantity plus explicit unit, and nullable AA/form/concentration/basis/density. Use small dimension-aware quantity/input records in the calculator boundary; do not replace all current wire DTOs preemptively. Keep current stock separate from frozen plan inputs and recorded actual additions. Formula/version/input provenance belongs in calculation results; optional purchases are separate recommendations, never invented inventory. Missing properties must remain unknown and yield an explicit limitation rather than zero. Style/water-ion ranges and sensory preferences are additional typed inputs, not inferred from stock identity or RAG.
- Public contract impact: additive new approved scenario/tool card when implemented; no current signature change proposed.
- Verification: deterministic calculator cases for g/ml/each dimensional compatibility, nullable properties, distinct AA lots, salt form and concentration, source/target ion ranges, and unchanged planned/actual facts. For a new persistence read, later select only its affected read verification under the then-current user policy; prove bounded query count, owner isolation and projected properties. Revalidate package concurrency within any later actual-usage write command; a read is not a consumption authorization.

### 3. Share only selection snapshot/validation plumbing — medium benefit, low-to-medium cost

- Severity: optional internal maintainability improvement.
- Locations: `server/src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs:225`; `Inventory/Packages/InventoryPackageQueries.cs:120`; `Inventory/Reservations/InventoryReservationQueries.cs:94`; `Canonical/Queries/CanonicalIngredientQueries.cs:67` (all under Application).
- Scenario: later descendant scope or selection rules need synchronized changes in four entry points. Each currently repeats size-before-copy, snapshot, validation and query replacement.
- Consequence: future drift in error precedence or mutable-list handling is possible; no present drift was found.
- Recommendation: if another selector change is approved, consider a small static helper returning the copied collection and QueryError. Preserve null versus empty, original order/duplicates, max 100 before allocation, indexed errors and access-before-enumeration. Leave query-specific validation and permission checks in the handlers. Do not unify the three different kind predicates or create a generic query framework.
- Public contract impact: none if behavior is preserved; any later descendant behavior still needs its own approved contract/tool-card change.
- Verification: existing handler precedence and suspended-COUNT snapshot cases, plus canonical suspended-COUNT case. Targeted unit tests suffice for helper-only changes.

## Code-backed conclusions and constraints preserved

- InventoryQueries CheckAccess reads UserId once, then checks InventoryRead. Package/reservation and canonical handlers follow the same trusted-entry pattern. Inputs have no owner/actor field. DI registers scoped handlers/repositories and no default actor. Runtime actor implementations and transport validation remain host work; readonly interface access alone is not a claim that an unimplemented adapter is secure.
- InventoryPredicateBuilder places every selection OR expression inside owner/archive/empty/status guards. Within each branch kind and ID use AND. Package/reservation COUNT and LIST reuse the same predicate builder. No Union/Concat or join of selections can multiply quantities.
- Balances use canonical kind for linked stock and stored kind otherwise. Packages use stored kind. Reservations use their own canonical kind or plan-line kind, never package kind or a substituted canonical ID. These deliberate differences are tested and documented.
- Common resolves highest parent within kind with cache/cycle checking and reports InvalidData without partial success for a damaged used path. Unmapped grouping remains explicitly unidentified; units stay separate. Detailed retains leaf or unmapped-package identity. Neither subtracts reservations.
- Active reservations mean stored Status=Active; past expiry does not mutate/exclude them. Required/Fulfilled/Reserved remain separate, including package-unbound reservations.
- Canonical search uses escaped literal ILIKE on Name or individual aliases, applies active/text predicates around selections, and projects candidate/actual-parent identities. MatchStatus derives from unpaged total; one returned row can remain Ambiguous. Beyond-end Unique supplies no guessed ID.
- ID-only stock follow-up is essential when no kind restriction was requested. The provider test deliberately gives a Pilsner package stored kind Adjunct and verifies ID-only inclusion, explicit Malt-pair exclusion and foreign-owner exclusion.
- Queries project required fields before materialization; aggregate balances materialize all grouped rows before Application sorting/paging. This is the accepted design, not a measured performance defect. Common fetches projected nodes for relevant kinds in one extra call, not one per node. No latency benchmark or index prescription is justified by this static review.
- COUNT/LIST and stock/hierarchy SELECTs are live reads without a shared snapshot, explicitly disclosed by current tool cards. No extra transaction or speculative isolation change is recommended.
- Application has no EF/provider dependency or LLM calls. IRepository.GetForUpdateAsync explicitly says tracking without an exclusive lock; future actual-usage commands must implement their own transactional/concurrency invariants rather than infer a lock from the method name. IUnitOfWork.GetRepository remains the requested scoped resolution boundary.

## Inspection record

Only read-only Git content/listing operations were executed: `git show 1afdeef011ccaff850f3aa1f5a4c416d517e6fb7:<path>` and `git ls-tree -r --name-only 1afdeef011ccaff850f3aa1f5a4c416d517e6fb7 [paths]`. PowerShell foreach, line numbering, Select-Object and Select-String were used to inspect chunks/targeted assertions. No working-tree task source was read.

Inspected:
- AGENTS.md and the complete assigned independent-review plan.
- Requirements relevant to global/owned data, units, canonical aliases, package properties, inventory/reservations, plan/session/actuals, hop AA, water treatment/ranges/styles, tool boundaries, idempotency/transactions and behavioral invariants.
- Fresh-start/UI reuse decisions and UI read-model rules.
- Selector implementation plan and C1 correction; canonical-search design; inventory summary/package design sections; current tool catalog and all three card files.
- Final Codex reports for APP-INV-01, APP-INV-02, APP-INV-SELECT-01-C1 and APP-CAN-01.
- All Application C# files, Application project and Inventory README; all Infrastructure Repositories files and DependencyInjection; generic Repository, relevant EfUnitOfWork/GetTable session behavior and reservation EF owner/FK constraints.
- Canonical/Inventory Application test files and test doubles; scope-registration tests; InventoryRepository tests; relevant PostgreSQL canonical search/balance/package/reservation test source and discriminating assertions. Some large files were inspected through selected assertion/fixture excerpts rather than every unrelated harness line.
- Root global.json and Directory.Packages.props: SDK 10.0.401, EF 10.0.12 and Npgsql/provider 10.0.3.

Two lookup attempts had missing paths: the selector design was sought under specs but is defined in its plans file; package versions were first sought under server before reading root Directory.Packages.props. Neither absence is a product defect.

No Context7/web lookup was needed or performed: this review raises no new library-documentation question and does not independently assert unexecuted provider behavior. PostgreSQL translation evidence is existing test source plus historical acceptance reports, not a new run. The canonical provider test has real discriminating literal/ambiguity/selection cases; some parent-context and follow-up reads lack per-operation metric resets/assertions, so blanket “metrics after every read” claims are stronger than that file's evidence. This is a proof limitation, not an observed extra-query/write defect.

## Verification limits, cleanup and stopped state

No build, test, formatter, SQL, database connection, credential/.env inspection, source/config/plan/mailbox/Git mutation, commit, push, merge or subagent launch occurred. Historical passing counts/CPU/timing in acceptance reports were read as prior evidence, not re-executed or independently validated raw TRX. No new processor/concurrency/runtime-test measurement is claimed. Existing unit/provider assertions were evaluated for discriminating behavior rather than relying on counts/checklists.

No additional database check is needed to resolve a production defect from this review. If Codex elects to improve evidence later, the narrow choices above should govern; review completion alone does not authorize integration or write suites.

Only this assigned report was written. No execution artifacts were created and no cleanup was needed. A single direct write was used because an atomic replacement would require an additional temporary-file path outside the sole permitted write target. Reviewer A's report was not read and no findings were exchanged with that reviewer.

All reviewer commands and writes have stopped.
