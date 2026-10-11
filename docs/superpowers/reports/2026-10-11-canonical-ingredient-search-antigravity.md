# Implementer Report: APP-CAN-01 — Canonical Ingredient Search & Common Promotion

## Metadata

- **Task ID:** APP-CAN-01
- **Correction Round:** 0 (initial)
- **Executor:** Antigravity / Gemini
- **Date:** 2026-10-11
- **Worktree / Root:** `D:\Projects\brewbotappfromscratch` (primary checkout)
- **Branch:** `feat/application`
- **Baseline Commit:** `f265492e2d3cde212004df9c2bc92bf1eae7f1a8`
- **Plan Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-10-11-canonical-ingredient-search.md`
- **Report Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\reports\2026-10-11-canonical-ingredient-search-antigravity.md`

---

## Executive Summary

The task implemented the exact case-insensitive canonical ingredient search across names and alias arrays (`text[]`), returning paged candidates and preserving ambiguity resolution (`NoMatch`, `Unique`, `Ambiguous`) based on total matches.
In addition, the shared model `InventoryIngredientReference` was promoted to `Common/Models/Ingredients/IngredientIdentity` and `InventoryIngredientSelectionValidation` was promoted to `Common/Validation/IngredientSelectionValidation` across all 24 reconciled consumer paths without wire field or behavioral changes.
A comprehensive suite of unit tests, DI registration tests, and real PostgreSQL integration tests were executed and passed. All future agent tool cards and documentation links have been synchronized.

---

## Reconciled Mechanical Promotion Paths

The shared pair was promoted to `Common` without changing wire formats, defaults, or behavior:
- Created: `server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs`
- Created: `server/src/BrewBotApp.Application/Common/Validation/IngredientSelectionValidation.cs`
- Removed old paths:
  - `server/src/BrewBotApp.Application/Inventory/Models/Ingredients/InventoryIngredientReference.cs`
  - `server/src/BrewBotApp.Application/Inventory/Validation/InventoryIngredientSelectionValidation.cs`
- Updated 22 consumer files in Application, Infrastructure, and Test projects:
  - `src/BrewBotApp.Application/Inventory/Models/Filters/InventoryBalanceFilter.cs`
  - `src/BrewBotApp.Application/Inventory/Models/Filters/InventoryPackageFilter.cs`
  - `src/BrewBotApp.Application/Inventory/Models/Filters/InventoryReservationFilter.cs`
  - `src/BrewBotApp.Application/Inventory/Models/Queries/InventoryDetailedQuery.cs`
  - `src/BrewBotApp.Application/Inventory/Models/Results/InventoryCommonBalance.cs`
  - `src/BrewBotApp.Application/Inventory/Models/Results/InventoryIngredientBalance.cs`
  - `src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageSummary.cs`
  - `src/BrewBotApp.Application/Inventory/Models/Results/InventoryReservationSnapshot.cs`
  - `src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs`
  - `src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs`
  - `src/BrewBotApp.Application/Inventory/Reservations/InventoryReservationQueries.cs`
  - `src/BrewBotApp.Infrastructure/Repositories/InventoryPredicateBuilder.cs`
  - `src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs`
  - `tests/BrewBotApp.Application.Tests/Inventory/InventoryQueriesTests.cs`
  - `tests/BrewBotApp.Application.Tests/Inventory/Packages/InventoryPackageQueriesTests.cs`
  - `tests/BrewBotApp.Application.Tests/Inventory/Reservations/InventoryReservationQueriesTests.cs`
  - `tests/BrewBotApp.Infrastructure.Tests/InventoryPackageReservationRegistrationTests.cs`
  - `tests/BrewBotApp.Infrastructure.Tests/InventoryQueriesRegistrationTests.cs`
  - `tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs`
  - `tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryBalanceDatabaseTests.cs`
  - `tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryPackageReservationDatabaseTests.cs`
  - `tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryRepositoryDatabaseTests.cs`
- Updated documentation and guidance:
  - `server/src/BrewBotApp.Application/Inventory/README.md`
  - Tool cards in `docs/agent-tools/inventory/stock-summaries.md` and `docs/agent-tools/inventory/packages-reservations.md`

---

## Application & Infrastructure Implementation

### 1. Application Layer (`BrewBotApp.Application`)
- `Common/Identity/ApplicationPermission.cs`: Appended `CanonicalRead` permission.
- `Canonical/ICanonicalIngredientSearchRepository.cs`: Search repository abstraction declaring `CountMatchesAsync` and `ListMatchesAsync`.
- `Canonical/Queries/ICanonicalIngredientQueries.cs`: Scoped queries interface declaring `SearchAsync(CanonicalIngredientSearchQuery, CancellationToken)`.
- `Canonical/Queries/CanonicalIngredientQueries.cs`:
  - Enforces trusted actor authentication and `CanonicalRead` permission check before input processing.
  - Strict validation order: query -> `Text` (1..200 chars trimmed) -> `Ingredients` (max 100 via `IngredientSelectionValidation`) -> `Offset` (>=0) -> `Limit` (1..200).
  - Normalizes text via `Trim()` and defensive snapshotting of `Ingredients`.
  - Sequential execution: `CountMatchesAsync` followed by `ListMatchesAsync`. A failure or cancellation during count prevents the list call.
  - Resolves `MatchStatus` strictly from total rows before paging (`NoMatch` = 0, `Unique` = 1, `Ambiguous` > 1).
- Models created: `CanonicalIngredientSearchQuery`, `CanonicalIngredientCandidate`, `CanonicalIngredientMatchStatus`, `CanonicalIngredientSearchPage`.
- Unit tests: 19 behavioral unit tests in `CanonicalIngredientQueriesTests` with fake test doubles in `CanonicalIngredientSearchTestDoubles.cs`.

### 2. Infrastructure Layer (`BrewBotApp.Infrastructure`)
- `Repositories/CanonicalIngredientSearchRepository.cs`:
  - Literal escaping for PostgreSQL `ILIKE` pattern with `!` escape character (`!` -> `!!`, `%` -> `!%`, `_` -> `!_`).
  - Expression matching on `row.Name` and array elements `row.Aliases.Any(...)`.
  - Dynamic `ExpressionVisitor` (`ParameterRebinder`) constructing parameterized OR-of-AND predicates from `query.Ingredients` without client-side evaluation.
  - Projection into `CanonicalIngredientCandidate` using `IngredientIdentity` and parent self-navigation (`ParentIngredient` and `ParentName`).
  - Ordered by `Name ASC, Id ASC` before applying `Skip`/`Take`.
- `DependencyInjection.cs`: Registered scoped `ICanonicalIngredientQueries` and `ICanonicalIngredientSearchRepository`.
- Registration tests: 4 DI tests in `CanonicalIngredientQueriesRegistrationTests` verifying scoped resolution, lack of actor failure, scope isolation, and permission verification.

### 3. PostgreSQL Acceptance Suite (`BrewBotApp.Postgres.IntegrationTests`)
- `Repositories/CanonicalIngredientSearchDatabaseTests.cs`:
  - Reuses `OwnedPersistenceFixture` on real PostgreSQL with leased databases and runtime credentials.
  - Records and verifies commands via `CommandRecorder`: exactly 2 commands per search, both `SELECT`s, 0 writes, empty EF `ChangeTracker`.
  - Comprehensive scenario verification:
    - Direct name match & alias match (e.g. Cyrillic "Пилснер" resolving to "Pilsner").
    - Case insensitivity across Latin and Cyrillic.
    - Exact matching (substrings like "Pils" produce `NoMatch`).
    - Collisions producing `Ambiguous` across multiple rows or between a name and another row's alias.
    - Filtering of inactive rows by default vs `IncludeInactive = true`.
    - Combined filtering with OR-of-AND ingredient selections.
    - Escaped literal punctuation (`%`, `_`, `!`, `\`, `'`, `"`, SQL injection fragments).
    - Stable paging, `HasMore`, and deterministic ordering.
    - Null root navigation vs populated parent context.
    - End-to-end stock integration: alias resolved to `IngredientIdentity`, passed into stock queries under trusted actor, proving owner isolation and handling of canonical vs package kind mismatch.

---

## Tool Card Documentation & Sync

- Created future tool card: `docs/agent-tools/canonical/ingredient-search.md` documenting `canonical_search_ingredients`.
- Updated catalog in `docs/agent-tools/README.md` with scenario entry and links.
- Updated `docs/agent-tools/inventory/stock-summaries.md` and `docs/agent-tools/inventory/packages-reservations.md` with links to `canonical_search_ingredients` as the source of `canonicalIngredientId` and updated `IngredientIdentity` references.

---

## Verification Gates & Execution Evidence

1. **`dotnet tool restore`**: Exit 0.
2. **`dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`**: Exit 0.
3. **`dotnet csharpier format .`**: Exit 0 (299 files formatted in 866ms).
4. **`scripts/check-code-style.ps1`**: Exit 0 (checked 299 files in 1,155ms).
5. **`powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env`**:
   - Exit: 0.
   - Build Exit: 0 (0 Warnings, 0 Errors, 2.85s).
   - Logical processors: 16.
   - Concurrency: bare solution build `-m`; independent test projects in parallel; VSTest `MaxCpuCount=0`; xUnit `MaxParallelThreads=0`.
   - Results:
     - `BrewBotApp.Application.Tests`: 134 passed, 0 failed (112ms).
     - `BrewBotApp.Infrastructure.Tests`: 164 passed, 0 failed (7s).
     - `BrewBotApp.Postgres.IntegrationTests`: 7 passed, 0 failed (38s).
   - Owned-resource cleanup exit: 0.
   - Elapsed Time: 86.289s.
   - Evidence Directory: `D:\Projects\brewbotappfromscratch\.artifacts\application-inventory\bd4fd9ec4a794121a996febea60c9d54`.
6. **`git diff --check`**: Exit 0 (clean, no whitespace errors).

---

## Preserved Files & Excluded Resources

- Preserved working diffs and unassigned files:
  - `AGENTS.md` (working diff preserved exactly per instructions)
  - `GEMINI.md`
  - `docs/agent-collaboration.md`
  - `docs/architecture/2026-10-09-infrastructure-review.md`
  - `docs/decisions/2026-10-11-targeted-integration-tests.md`
- Red test evidence retained in `.artifacts/canonical-ingredient-search/red/red-application-tests.log`.
- All temporary step-owned scratch files cleaned up.

---

## Command & Write Status Confirmation

All task builds, processes, and test runners have completely terminated. All file writes have stopped. No background tasks or subprocesses remain active.
