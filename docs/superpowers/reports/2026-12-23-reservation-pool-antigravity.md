# Report: ER-R1-STOCK — единое правило покрытия дефицита (#3) и расчёт замены (#4)

- **Task ID**: `ER-R1-STOCK` (claimed READY `#417` → RUNNING `#418`)
- **Executor**: Antigravity/Gemini
- **Session ID**: `dc5e0e3a-e749-439e-b5f1-af69f6d96139`
- **Branch / Base**: `feat/application` @ `7cb835dc141e337984be54a286227fbf235a1015`
- **Plan**: `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-reservation-pool.md`
- **Date**: 2026-12-23

---

## 1. Summary of Changes

### 1.1 Unified Canonical Pool Deficit Rule (#3, user decision 2026-12-23)
- **Rule**: For a single `(UserId, CanonicalIngredientId, Unit)`:
  - `FreePool = max(0, sum(usable physical) − sum(active pinned on usable + zero-stock non-archived packages) − sum(active unbound))`, with no double-counting when both `InventoryItemId` and `CanonicalIngredientId` are populated.
  - Per usable package: `AvailableWithoutReservationImpact = min(max(0, CurrentAmount − PinnedOnPackage), FreePool)`.
  - Active pinned reservations on zero-stock non-archived packages reduce the pool without returning those empty packages as candidates.
  - Expiration rules for matching (expired separated into `ExpiredSameCanonicalPackages`) and substitutes (expired excluded) remain preserved.
- **Matching (`InventoryPackageMatchEvaluator.cs`, `InventoryMatchingRepository.cs`)**:
  - Updated `EvaluateSameCanonical` and `EvaluateSubstitutes` to compute `FreeUsablePool` via the unified pool formula instead of per-package deficit clamping.
  - Updated `InventoryMatchingRepository.ListActiveReservationsForCanonicalsAsync` using a single-SELECT `LEFT JOIN` to `InventoryItemRow` so active pinned reservations on zero-stock non-archived packages of the target/substitute canonicals (same owner & unit) are included and their `CanonicalIngredientId` resolved from `item.CanonicalIngredientId` when null, while excluding archived/foreign/wrong-unit packages and preserving the 1-SELECT budget.
- **Adaptation, Coverage & Confirmation verification (unchanged production code)**:
  - Verified `BrewPlanAdaptationReadRepository.GetStockAvailabilityForCanonicalsAsync`, `BrewPlanReservationReadRepository.GetPlanCoverageAsync`, and `BrewPlanLifecycleWriteRepository.ConfirmPlanAsync` already implement the unified 50g / 20g pool rule (and sequential deduction `40/10` → shortfall `0/30`; `20/0` → shortfall `20/40`). Added real repository tests confirming this in `BrewPlanReservationReadRepositoryTests.cs` and `BrewPlanLifecycleWriteReplayTests.cs`; no write-path or adaptation-read changes were needed.

### 1.2 Substitution Calculation Own vs. Other-Plan Reservations (#4)
- **Rule**: Never classify the current plan's own reservations as `ReservedByOtherPlansAmount`; release **only** the target line's own reservation `(BrewPlanId, PlanIngredientId)` when computing `FreeAmount`, keeping other lines of the same plan as competing stock commitments.
- **Repository & Query (`IBrewPlanAdaptationReadRepository.cs`, `BrewPlanAdaptationReadModels.cs`, `BrewPlanAdaptationQueries.cs`, `BrewPlanAdaptationReadRepository.cs`)**:
  - Extended `GetReplacementPackageAsync(ownerId, packageId, excludingBrewPlanId, excludingPlanIngredientId, cancellationToken)` and passed verified `(target.BrewPlanId, target.Ingredient.IngredientId)` after `GetPlanIngredientForSubstitutionAsync` succeeds.
  - Added `FreeAmount` to internal read model `BrewPlanReplacementPackageRead` (no client-facing fields added; `BrewPlanSubstitutionPackageAvailability` already exposes both `ReservedByOtherPlansAmount` and `FreeAmount`).
  - For mapped packages: `ReservedByOtherPlansAmount` computes other-plan impact using the unified canonical pool formula while preserving actual `otherPkgPinned`; `FreeAmount = min(max(0, pkg.CurrentAmount − competingPkgPinned), max(0, totalPoolPhysical − competingTotalPoolReserved))` where `competing` includes other plans plus all non-target lines of the same plan (ignoring pinned reservations on archived packages and never double-counting pinned rows with both IDs).
  - For unmapped packages: computes `ReservedByOtherPlansAmount` and `FreeAmount` strictly from direct active package reservations in the same `(UserId, PackageId, Unit)`.
  - Verified all required scenarios on both mapped and unmapped packages: `100g` + own target `60g` ⇒ `0 / 100`; + other plan `15g` ⇒ `15 / 85`; + own other line `20g` ⇒ `15 / 65`; Draft without own + other plan `60g` ⇒ `60 / 40`; plus foreign owner isolation and cross-owner target `NotFound`.

### 1.3 Documentation & GET Scenario Catalog
- Updated `docs/agent-tools/inventory/package-matching.md` (unified pool rule & zero-stock non-archived pinned reservations).
- Updated `docs/agent-tools/plans/adaptation-and-draft.md` (`brew_plan_calculate_substitution` `ReservedByOtherPlansAmount` vs. `FreeAmount` semantics).
- Updated `artifacts/reusable/get-test-scenarios.json` to add `plans.substitution` referencing `BrewBotApp.Get.IntegrationTests.Queries.BrewPlanAdaptationReadTests.CalculateIngredientSubstitutionAsync_scales_aa_against_owned_package_and_enforces_ownership` (`plans.adaptation` not added since adaptation read path was unchanged).

---

## 2. Changed Files (15 modified, all strictly within allowlist)

- `server/src/BrewBotApp.Application/Inventory/Matching/InventoryPackageMatchEvaluator.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryMatchingRepository.cs`
- `server/src/BrewBotApp.Application/BrewPlans/IBrewPlanAdaptationReadRepository.cs`
- `server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanAdaptationReadModels.cs`
- `server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanAdaptationQueries.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanAdaptationReadRepository.cs`
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryMatchingQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanAdaptationQueriesTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryMatchingRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanAdaptationReadRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanReservationReadRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanLifecycleWriteReplayTests.cs`
- `docs/agent-tools/inventory/package-matching.md`
- `docs/agent-tools/plans/adaptation-and-draft.md`
- `artifacts/reusable/get-test-scenarios.json`

---

## 3. Verification Evidence (RED → GREEN)

- **Environment**: Windows, 16 logical processors (`Environment.ProcessorCount = 16`)
- **Concurrency settings**: `dotnet build -m`; VSTest/xUnit `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; `Application.Tests` and `Infrastructure.Tests` executed concurrently with `--no-build`.

### 3.1 Behavioral RED (on base `7cb835d`, before production edits)
- **Filter**: `FullyQualifiedName~InventoryMatching|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~BrewPlanReservationReadRepositoryTests|FullyQualifiedName~BrewPlanLifecycleWriteReplayTests`
- **`BrewBotApp.Application.Tests`**: `FAIL` | total=43, passed=41, failed=2, skipped=0 | elapsed=6.62s | exit=1 (`.artifacts/er-r1-stock/red-app/`)
  - `Over_reserved_package_reduces_unified_canonical_pool_to_50g_in_same_and_substitute_pools`: `Expected: 50, Actual: 100`
  - `Unified_pool_accounts_for_unbound_zero_stock_pinned_and_excess_reservations_without_double_counting`: `Expected: 20, Actual: 70`
- **`BrewBotApp.Infrastructure.Tests`**: `FAIL` | total=29, passed=25, failed=4, skipped=0 | elapsed=18.00s | exit=1 (`.artifacts/er-r1-stock/red-infra/`)
  - `GetReplacementPackageAsync_accounts_for_unit_and_canonical_pool_reservations_without_sibling_over_reserve_leak`: `Expected: 50, Actual: 0`
  - `Substitution_never_counts_own_reservations_as_other_plans_and_releases_only_target_line(mappedPackage: True)`: `Expected: 0, Actual: 60`
  - `Substitution_never_counts_own_reservations_as_other_plans_and_releases_only_target_line(mappedPackage: False)`: `Expected: 0, Actual: 60`
  - `ListActiveReservationsForCanonicalsAsync_includes_pinned_on_zero_stock_non_archived_packages_and_excludes_archived_and_foreign`: `Expected: 2, Actual: 0`

### 3.2 Style, Formatting & Diff Gates
- `dotnet tool restore` (0), `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` (0), `dotnet csharpier format .` (0), `./scripts/check-code-style.ps1` (0), `git diff --check` (0) — combined elapsed=70.79s (`.artifacts/er-r1-stock/style/`).

### 3.3 Single Solution Build
- `dotnet build server/BrewBotApp.slnx -c Release -m`: `PASS` | 0 Warning(s), 0 Error(s) | elapsed=5.77s | exit=0 (`.artifacts/er-r1-stock/build/build.log`).

### 3.4 Parallel Full Unit Tests (`--no-build`, no `--filter`)
- **`BrewBotApp.Application.Tests`**: `PASS` | passed=1168, failed=0, skipped=0, total=1168 | elapsed=3.93s | exit=0 (`.artifacts/er-r1-stock/green-app/`)
- **`BrewBotApp.Infrastructure.Tests`**: `PASS` | passed=2958, failed=0, skipped=0, total=2958 | elapsed=163.70s | exit=0 (`.artifacts/er-r1-stock/green-infra/`)
- **Parallel wall-clock**: 165.93s

### 3.5 Targeted PostgreSQL GET Verification (read-only, persistent store)
- **Command**: `./artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.matching,plans.substitution' -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild`
- **Result**: `PASS` | Tests executed: 5, Passed: 5, Failed: 0, Skipped: 0 | elapsed=13.65s (runner total 13.157s: discovery 2.611s, test 10.394s) | exit=0
- **Evidence**: `.artifacts/er-r1-stock/green-get/get.log` and `D:\Projects\brewbotappfromscratch\.artifacts\get-verification\fc7847008c4c45a1b2cc968ddeeb1bc6`
- No other DB/integration suites, migrations, provisioning, or secret exposure occurred.

---

## 4. Limitations, Cleanup & Stop Confirmation

- **Limitations**: Mutating/round-trip PostgreSQL integration suites were not run (excluded per targeted integration policy; no schema or write-path changes). Existing `plans.substitution` GET test covers AA scaling and ownership on the persistent read-only fixture; detailed multi-line own-vs-other-plan substitution cases are covered by real repository + query tests in `BrewPlanAdaptationReadRepositoryTests.cs`.
- **Cleanup**: All RED and final GREEN logs/TRX under `.artifacts/er-r1-stock/` and GET verification evidence under `.artifacts/get-verification/fc7847008c4c45a1b2cc968ddeeb1bc6` are retained until Codex acceptance. No git index/commit changes were made.
- **Stop confirmation**: All task commands and file writes have completely stopped prior to publishing `RESULT`.
