# Inventory Freshness Alerts & Package Matching Implementation Plan (`INV-14`–`INV-15`)

> **For agentic workers:** Follow strict TDD (compiling scaffolds -> verified RED -> minimal implementation -> GREEN), respect Domain/Application/Infrastructure boundaries, keep existing code intact, and follow CSharpier + IDE0011/IDE0009/IDE1006 code style rules.

- **Goal:** Implement `INV-14` (`IInventoryFreshnessQueries`) and `INV-15` (`IInventoryMatchingQueries`), their Infrastructure repositories, DI registrations, unit/repository tests, persistent PostgreSQL `GET` integration tests, and agent tool catalog cards.
- **Architecture:** Add owner-scoped `InventoryFreshnessQueries` / `InventoryFreshnessRepository` and `InventoryMatchingQueries` / `InventoryMatchingRepository`, reusing `IQueryAccessService`, `IQueryRequestValidator`, `ICanonicalHierarchyRepository`, `IBrewRecipeAndBatchCalculator`, and `InventoryPredicateBuilder`.
- **Tech Stack:** .NET 10, C#, EF Core 10, Npgsql, xUnit.
- **Spec:** [docs/superpowers/specs/2026-12-06-inventory-freshness-matching-design.md](../specs/2026-12-06-inventory-freshness-matching-design.md)

## Global Constraints

- Work only in `D:\Projects\brewbotappfromscratch` on `feat/application`; do not commit or stage, and preserve unrelated working-tree edits.
- Four-space C# indentation, file-scoped namespaces, one main responsibility per file, braces on every control-flow body (`IDE0011`), `this.` on instance fields (`IDE0009`), lower camelCase private fields without `_` (`IDE1006`), `Nullable` enabled, `TreatWarningsAsErrors` enabled.
- All behavioral classes use interfaces and constructor DI; `IQueryAccessService.CheckAccess` is the sole owner authority.
- Do not modify database schema, migrations, or persistent GET fixtures; run only affected `GET` scenarios (`inventory.freshness`, `inventory.matching`) against the persistent read database per `docs/decisions/2026-10-11-targeted-integration-tests.md`.

## File Map

### Application (`server/src/BrewBotApp.Application/Inventory/`)
- `IInventoryFreshnessRepository.cs`
- `IInventoryMatchingRepository.cs`
- `Models/Queries/InventoryFreshnessQuery.cs`
- `Models/Queries/InventoryMatchReferenceProperties.cs`
- `Models/Queries/InventoryPackageMatchQuery.cs`
- `Models/Filters/InventoryFreshnessFilter.cs`
- `Models/Results/InventoryFreshnessAlertItem.cs`
- `Models/Results/InventoryFreshnessPage.cs`
- `Models/Results/InventoryMatchSelectionOutcome.cs`
- `Models/Results/InventorySubstitutionAdjustmentStatus.cs`
- `Models/Results/InventorySubstitutionAdjustment.cs`
- `Models/Results/InventoryPropertyDifference.cs`
- `Models/Results/InventoryPackageMatchCandidate.cs`
- `Models/Results/InventorySubstituteMatchBasis.cs`
- `Models/Results/InventorySubstituteMatchGroup.cs`
- `Models/Results/InventoryPackageMatchResult.cs`
- `Matching/InventoryMatchingCanonicalInfo.cs`
- `Matching/InventoryMatchingPackageRecord.cs`
- `Matching/InventoryMatchingReservationRecord.cs`
- `Matching/InventoryCanonicalTagLink.cs`
- `Freshness/IInventoryFreshnessQueries.cs`
- `Freshness/InventoryFreshnessQueries.cs`
- `Freshness/InventoryOwnerDateResolver.cs`
- `Matching/IInventoryMatchingQueries.cs`
- `Matching/InventoryMatchingQueries.cs`
- `Matching/InventoryPackageMatchEvaluator.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `Repositories/InventoryFreshnessRepository.cs`
- `Repositories/InventoryMatchingRepository.cs`
- Modify `Repositories/InventoryPredicateBuilder.cs` (add `BuildFreshnessPredicate`)
- Modify `DependencyInjection.cs` (register `IInventoryFreshnessQueries`, `IInventoryMatchingQueries`, `IInventoryFreshnessRepository`, `IInventoryMatchingRepository`)

### Tests & Fixtures (`server/tests/` & `artifacts/reusable/`)
- `BrewBotApp.Application.Tests/Inventory/InventoryFreshnessQueriesTests.cs`
- `BrewBotApp.Application.Tests/Inventory/InventoryMatchingQueriesTests.cs`
- `BrewBotApp.Infrastructure.Tests/InventoryFreshnessMatchingRegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/InventoryFreshnessRepositoryTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/InventoryMatchingRepositoryTests.cs`
- `BrewBotApp.Get.IntegrationTests/Queries/InventoryFreshnessReadTests.cs`
- `BrewBotApp.Get.IntegrationTests/Queries/InventoryMatchingReadTests.cs`
- Modify `BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- Modify `BrewBotApp.Postgres.IntegrationTests/Commands/*DatabaseTests.cs` (DI registration)
- Modify `artifacts/reusable/get-test-scenarios.json` (`inventory.freshness`, `inventory.matching`)

### Agent Tool Catalog (`docs/agent-tools/`)
- `docs/agent-tools/inventory/freshness-alerts.md` (`inventory_list_freshness_alerts`)
- `docs/agent-tools/inventory/package-matching.md` (`inventory_match_packages`)
- Modify `docs/agent-tools/README.md`

## Execution Steps (TDD)

1. **Task 1 (RED):** Create all Application interfaces, query/filter/result models, DI wiring, and `NotImplementedException` scaffolds + comprehensive unit, repository, and persistent GET tests; build once and confirm real `NotImplementedException` RED failures.
2. **Task 2 (GREEN):** Implement `InventoryFreshnessQueries`, `InventoryOwnerDateResolver`, `InventoryMatchingQueries`, `InventoryPackageMatchEvaluator`, `InventoryFreshnessRepository`, `InventoryMatchingRepository`, `InventoryPredicateBuilder.BuildFreshnessPredicate`, tool cards, and `get-test-scenarios.json`.
3. **Task 3 (Verification):** Run formatting (`dotnet format style` + `dotnet csharpier format/check`), single Release build (`-m`), concurrent `Application.Tests`, `Infrastructure.Tests`, and targeted `Get.IntegrationTests` (`GetScenario=inventory.freshness|GetScenario=inventory.matching`), `git diff --check`, write the full report at `docs/superpowers/reports/2026-12-06-inventory-freshness-matching-antigravity.md`, and hand back via `enter_plan_mode` for independent review before committing.
