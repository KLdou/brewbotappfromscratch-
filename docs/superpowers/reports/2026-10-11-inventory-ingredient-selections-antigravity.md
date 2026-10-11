# Implementer Report: APP-INV-SELECT-01 — Inventory Ingredient Selections

## Metadata

- **Task ID:** APP-INV-SELECT-01
- **Correction Round:** 0 (initial)
- **Executor:** Antigravity / Gemini
- **Date:** 2026-10-11
- **Worktree / Root:** `D:\Projects\brewbotappfromscratch` (primary checkout)
- **Branch:** `feat/application`
- **Baseline Commit:** `74ea55f11a5ed1f9fe9d90dc3a875717f27c806c`
- **Plan Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-10-11-inventory-ingredient-selections.md`
- **Report Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\reports\2026-10-11-inventory-ingredient-selections-antigravity.md`

---

## Executive Summary & User Amendment

The task implemented ingredient selection lists across stock balance, package, and reservation queries in `BrewBotApp.Application` and `BrewBotApp.Infrastructure`.
Per the explicit user amendment approved prior to implementation:
1. The neutral value object `InventoryIngredientReference` (`Models/Ingredients/InventoryIngredientReference.cs`) with properties `string? IngredientKind` and `Guid? CanonicalIngredientId` is reused across all inventory request filters (`IReadOnlyList<InventoryIngredientReference>? Ingredients`) **and** all related response models:
   - `InventoryIngredientBalance.Ingredient`
   - `InventoryPackageSummary.Ingredient`
   - `InventoryReservationSnapshot.Ingredient`
   - `InventoryCommonBalance.RootIngredient`
2. Logic semantics:
   - Within each selection element, conjunction (`AND`) applies between `IngredientKind` and `CanonicalIngredientId`.
   - Across elements in `Ingredients`, disjunction (`OR`) applies.
   - `null` or empty `Ingredients` collection imposes no restriction (returns all subjects).
   - Overlapping / duplicate elements are evaluated disjunctively without duplicate rows or inflated aggregation sums.
   - Exact-ID semantics are enforced: specifying a canonical ID matches only packages/reservations directly associated with that exact canonical ID, without inferring descendants or parent hierarchy.
   - Maximum 100 selection elements permitted (`InventoryIngredientSelectionValidation.MaxSelections`).
   - Stricter selection validation applies strictly to inputs: empty selection pairs `(null, null)`, empty GUIDs (`Guid.Empty`), and unknown/mis-cased kind strings are rejected with indexed `QueryError` / `ArgumentException`.
   - Results legitimately preserve unmapped/null values or historical kinds without input validation errors.

---

## Coverage Map of Public Inputs & Outputs to `InventoryIngredientReference`

| Type | Role | Field / Property | Semantic / Notes |
| --- | --- | --- | --- |
| `InventoryIngredientReference` | Shared Value Object | `IngredientKind` (string?), `CanonicalIngredientId` (Guid?) | Neutral representation with null defaults. |
| `InventoryBalanceFilter` | Input Filter | `Ingredients` (`IReadOnlyList<InventoryIngredientReference>?`) | OR across entries; AND within entry. |
| `InventoryPackageFilter` | Input Filter | `Ingredients` (`IReadOnlyList<InventoryIngredientReference>?`) | OR across entries; AND within entry. |
| `InventoryReservationFilter` | Input Filter | `Ingredients` (`IReadOnlyList<InventoryIngredientReference>?`) | OR across entries; AND within entry; combined with `InventoryItemId` via AND. |
| `InventoryDetailedQuery` | Input DTO | `Ingredients` (`IReadOnlyList<InventoryIngredientReference>?`) | Validated and snapshotted defensively before repository calls. |
| `InventoryIngredientBalance` | Output Projection | `Ingredient` (`InventoryIngredientReference`) | Canonical or stored kind; CanonicalIngredientId if mapped. |
| `InventoryPackageSummary` | Output Projection | `Ingredient` (`InventoryIngredientReference`) | Stored package kind; CanonicalIngredientId if mapped. |
| `InventoryPackageDetails` | Output Card | `Package.Ingredient` (`InventoryIngredientReference`) | Reused transitively via nested `InventoryPackageSummary`. |
| `InventoryReservationSnapshot` | Output Snapshot | `Ingredient` (`InventoryIngredientReference`) | Effective kind (`CanonicalIngredient.Kind` if mapped, else `BrewPlanIngredient.IngredientKind`). |
| `InventoryCommonBalance` | Output Projection | `RootIngredient` (`InventoryIngredientReference`) | Top root category canonical ID and kind; unmapped preserved with null ID. |

---

## Changes Implemented

### 1. Application Layer

- `server/src/BrewBotApp.Application/Inventory/Models/Ingredients/InventoryIngredientReference.cs`:
  - Created neutral record `(string? IngredientKind = null, Guid? CanonicalIngredientId = null)`.
- `server/src/BrewBotApp.Application/Inventory/Models/Queries/`:
  - Created `InventoryDetailedQuery.cs` with `IReadOnlyList<InventoryIngredientReference>? Ingredients`, `IncludeArchived`, `IncludeEmpty`, `Offset`, `Limit`.
  - Created `InventoryCommonQuery.cs` with `IncludeArchived`, `IncludeEmpty`, `Offset`, `Limit` (no ingredient subject filter).
  - Deleted legacy `InventorySummaryQuery.cs`.
- `server/src/BrewBotApp.Application/Inventory/Models/Filters/`:
  - `InventoryBalanceFilter.cs`: replaced scalar properties with `IReadOnlyList<InventoryIngredientReference>? Ingredients`.
  - `InventoryPackageFilter.cs`: replaced scalar properties with `IReadOnlyList<InventoryIngredientReference>? Ingredients`.
  - `InventoryReservationFilter.cs`: replaced `CanonicalIngredientId` with `IReadOnlyList<InventoryIngredientReference>? Ingredients`, retaining `InventoryItemId` as independent AND filter.
- `server/src/BrewBotApp.Application/Inventory/Models/Results/`:
  - `InventoryIngredientBalance.cs`: replaced `CanonicalIngredientId` and `IngredientKind` with `InventoryIngredientReference Ingredient`.
  - `InventoryPackageSummary.cs`: replaced `CanonicalIngredientId` and `IngredientKind` with `InventoryIngredientReference Ingredient`.
  - `InventoryReservationSnapshot.cs`: replaced `CanonicalIngredientId` with `InventoryIngredientReference Ingredient`.
  - `InventoryCommonBalance.cs`: replaced `IngredientKind` and `RootIngredientId` with `InventoryIngredientReference RootIngredient`.
  - Created `InventoryCommonPage.cs` and `InventoryDetailedPage.cs`.
  - Deleted legacy `InventorySummaryPage.cs`.
- `server/src/BrewBotApp.Application/Inventory/Validation/InventoryIngredientSelectionValidation.cs`:
  - Created validation utility enforcing:
    - Maximum 100 entries (`Ingredients`).
    - Entries checked in sequential index order:
      - Both fields null/whitespace -> `Ingredients[i]`.
      - Invalid kind string or casing -> `Ingredients[i].IngredientKind`.
      - Empty GUID (`Guid.Empty`) -> `Ingredients[i].CanonicalIngredientId`.
    - Exactly 7 valid kinds: `"Malt"`, `"Hop"`, `"Yeast"`, `"WaterAddition"`, `"Adjunct"`, `"FiningOrProcessingAid"`, `"Other"`.
- Handlers & Queries:
  - `IInventoryQueries.cs` & `InventoryQueries.cs`: updated signatures `GetCommonAsync(InventoryCommonQuery)` and `GetDetailedAsync(InventoryDetailedQuery)`. Implemented defensive array snapshotting of `query.Ingredients` and validation before repository invocation.
  - `IInventoryPackageQueries.cs` & `InventoryPackageQueries.cs`: updated `ListPackagesAsync` with validation and snapshotting.
  - `IInventoryReservationQueries.cs` & `InventoryReservationQueries.cs`: updated `ListActiveReservationsAsync` with validation and snapshotting. Precedence: `InventoryItemId == Guid.Empty` checked before `Ingredients` validation.

### 2. Infrastructure Layer

- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryPredicateBuilder.cs`:
  - Implemented expression tree generation for balance, package, and reservation predicates:
    - Root guards: `UserId == ownerId`, `ArchivedAt` filters, and reservation `Status == "Active"` enclose all queries.
    - Selections combined via `Expression.OrElse`.
    - Pairs combined via `Expression.AndAlso`.
    - Parameterization: constants wrapped in `ValueHolder<T>` closure objects (`Expression.Property(Expression.Constant(holder), nameof(ValueHolder<T>.Value))`), ensuring EF Core extracts parameters (`@__p_0`) rather than inlining literals.
    - Reservations resolve effective kind expression:
      `r.CanonicalIngredientId != null ? (r.CanonicalIngredient != null ? r.CanonicalIngredient.Kind : null) : (r.BrewPlanIngredient != null ? r.BrewPlanIngredient.IngredientKind : null)`.
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs`:
  - Updated all read methods to build predicates via `InventoryPredicateBuilder`.
  - Added repository-boundary validation: calls `InventoryIngredientSelectionValidation.Validate`, throwing `ArgumentException` on invalid collections.
  - Updated projections to construct `new InventoryIngredientReference(...)` with null-safe navigation checks.

### 3. Documentation

- `server/src/BrewBotApp.Application/Inventory/README.md`: updated subsystem layout, directory trees, `Models/Ingredients/`, and validation rules.
- `docs/agent-tools/README.md`: updated scenario table and sync rules.
- `docs/agent-tools/inventory/stock-summaries.md`: updated `inventory_get_common` and `inventory_get_detailed` cards with `InventoryIngredientReference`, `ingredients` array, error field paths, and examples.
- `docs/agent-tools/inventory/packages-reservations.md`: updated `inventory_list_packages` and `inventory_list_active_reservations` cards with `ingredients` array, error field paths, and examples.

---

## Verification Gates & Evidence

1. `dotnet tool restore`: Exit 0.
2. `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: Exit 0 (13,788ms).
3. `dotnet csharpier format .`: Exit 0 (287 files formatted in 820ms).
4. `scripts/check-code-style.ps1`: Exit 0 (checked 287 files in 1,155ms).
5. `powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env`:
   - Exit: 0.
   - Concurrency / Environment: 16 logical processors, MaxCpuCount=0, xUnit.MaxParallelThreads=0.
   - Elapsed Time: 81.193s.
   - Test Results: 281 total tests passed, 0 failed.
     - `BrewBotApp.Application.Tests`: 115 passed, 0 failed.
     - `BrewBotApp.Infrastructure.Tests`: 160 passed, 0 failed.
     - `BrewBotApp.Postgres.IntegrationTests`: 6 passed, 0 failed.
   - Database Cleanup: Exit 0 (owned test databases cleaned up independently).
   - Evidence Directory: `.artifacts/application-inventory/c595a6672397436a9e0b1e9bf6003577` (build log, style log, 3 TRX logs, DB verification logs).
6. `git diff --check`: Exit 0 (clean, no trailing whitespace or merge artifacts).

---

## Preserved Excluded Files & Cleanup

- Excluded files preserved untouched:
  - `AGENTS.md` (unrelated working diff)
  - `docs/architecture/2026-10-09-infrastructure-review.md`
  - `docs/superpowers/plans/2026-10-11-canonical-ingredient-search.md`
  - `docs/superpowers/specs/2026-10-11-canonical-ingredient-search-design.md`
- Step-owned temporary files in `.artifacts/inventory-selections/` and scratch scripts cleaned.
- Confirmation: All background commands, builds, and test runs have terminated. All file writes stopped.
