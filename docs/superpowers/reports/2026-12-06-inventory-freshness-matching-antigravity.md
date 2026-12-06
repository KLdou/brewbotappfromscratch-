# Отчёт о реализации и верификации среза `INV-14`–`INV-15` (сроки свежести и подбор упаковок/замен)

- **Ветка и база:** `feat/application` в `D:\Projects\brewbotappfromscratch` от коммита `6ac8075`
- **Спецификация:** [2026-12-06-inventory-freshness-matching-design.md](../specs/2026-12-06-inventory-freshness-matching-design.md)
- **План:** [2026-12-06-inventory-freshness-matching.md](../plans/2026-12-06-inventory-freshness-matching.md)
- **Дата:** `2026-12-06`

## Область изменений

### Application (`server/src/BrewBotApp.Application/Inventory/`)

- Интерфейсы репозиториев:
  - `IInventoryFreshnessRepository.cs`
  - `IInventoryMatchingRepository.cs`
- Запросы и фильтры:
  - `Models/Queries/InventoryFreshnessQuery.cs`
  - `Models/Queries/InventoryMatchReferenceProperties.cs`
  - `Models/Queries/InventoryPackageMatchQuery.cs`
  - `Models/Filters/InventoryFreshnessFilter.cs`
- Модели результатов и чтения:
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
- Службы запросов и чистые помощники:
  - `Freshness/IInventoryFreshnessQueries.cs`
  - `Freshness/InventoryFreshnessQueries.cs`
  - `Freshness/InventoryOwnerDateResolver.cs`
  - `Matching/IInventoryMatchingQueries.cs`
  - `Matching/InventoryMatchingQueries.cs`
  - `Matching/InventoryPackageMatchEvaluator.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)

- `Repositories/InventoryFreshnessRepository.cs`
- `Repositories/InventoryMatchingRepository.cs`
- `Repositories/InventoryPredicateBuilder.cs` (добавлен `BuildFreshnessBasePredicate`)
- `DependencyInjection.cs` (регистрации `TimeProvider.System` через `TryAddSingleton`, `IInventoryFreshnessQueries`, `IInventoryMatchingQueries`, `IInventoryFreshnessRepository`, `IInventoryMatchingRepository`)

### Тесты и реестр сценариев (`server/tests/` и `artifacts/reusable/`)

- `BrewBotApp.Application.Tests/Inventory/InventoryFreshnessQueriesTests.cs`
- `BrewBotApp.Application.Tests/Inventory/InventoryMatchingQueriesTests.cs`
- `BrewBotApp.Infrastructure.Tests/InventoryFreshnessMatchingRegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/InventoryFreshnessRepositoryTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/InventoryMatchingRepositoryTests.cs`
- `BrewBotApp.Get.IntegrationTests/Queries/InventoryFreshnessReadTests.cs` (`inventory.freshness`)
- `BrewBotApp.Get.IntegrationTests/Queries/InventoryMatchingReadTests.cs` (`inventory.matching`)
- `BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` (`FreshnessQueriesFor`, `MatchingQueriesFor`, DI-регистрации)
- `BrewBotApp.Postgres.IntegrationTests/Commands/*DatabaseTests.cs` (DI-регистрации репозиториев в 5 тестовых классах)
- `artifacts/reusable/get-test-scenarios.json` (`inventory.freshness`, `inventory.matching`)

### Документация и каталог инструментов (`docs/`)

- `docs/superpowers/specs/2026-12-06-inventory-freshness-matching-design.md`
- `docs/superpowers/plans/2026-12-06-inventory-freshness-matching.md`
- `docs/agent-tools/inventory/freshness-alerts.md` (`inventory_list_freshness_alerts`)
- `docs/agent-tools/inventory/package-matching.md` (`inventory_match_packages`)
- `docs/agent-tools/README.md`

Предсуществующие несвязанные локальные правки (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/planning/2026-10-07-roadmap.md`, `docs/planning/plan for updating roadmap.md`, `docs/architecture/2026-10-09-infrastructure-review.md`, `Calculators/`, `external knowledge/`, `transcriber/`) сохранены без изменений. Коммит не выполнялся.

## Зафиксированный этап RED

1. `dotnet build server/BrewBotApp.slnx -c Release -m` — `Build succeeded. 0 Warning(s), 0 Error(s)` (`00:00:27.90`).
2. `BrewBotApp.Application.Tests` (`--filter "FullyQualifiedName~InventoryFreshnessQueriesTests|FullyQualifiedName~InventoryMatchingQueriesTests"`): `Failed: 44, Passed: 2, Skipped: 0, Total: 46` (`285 ms`) — все 44 поведенческих теста упали с `System.NotImplementedException`.
3. `BrewBotApp.Infrastructure.Tests` (`--filter "FullyQualifiedName~InventoryFreshness|FullyQualifiedName~InventoryMatching"`): `Failed: 5, Passed: 1, Skipped: 0, Total: 6` (`336 ms`) — все 5 тестов репозиториев упали с `System.NotImplementedException`.

## Финальная верификация (GREEN)

Доступно логических процессоров: `LogicalProcessors=16`. Настройки xUnit/VSTest: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

### 1. Стиль, форматирование и финальная сборка (`ElapsedSec=63.81`)

| Проверка | Команда | Exit | Результат |
| --- | --- | --- | --- |
| Фикс стиля IDE | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Без ошибок |
| Форматирование CSharpier | `dotnet csharpier format server` | `0` | `Formatted 868 files in 752ms` |
| Проверка CSharpier | `dotnet csharpier check server` | `0` | `Checked 868 files in 2880ms` |
| Проверка стиля IDE | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | `0` | Без нарушений |
| Финальная сборка | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `Build succeeded. 0 Warning(s), 0 Error(s)`, `00:00:10.65` |
| Проверка пробелов | `git diff --check` | `0` | Без замечаний |

### 2. Параллельный прогон тестов (`--no-build --no-restore`, `ConcurrentElapsedSec=110.87`)

1. `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Итог:** `Passed! - Failed: 0, Passed: 610, Skipped: 0, Total: 610, Duration: 301 ms`
2. `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Итог:** `Passed! - Failed: 0, Passed: 2172, Skipped: 0, Total: 2172, Duration: 1 m 44 s`
3. `dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --no-restore --filter "GetScenario=inventory.freshness|GetScenario=inventory.matching" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Итог:** `Passed! - Failed: 0, Passed: 8, Skipped: 0, Total: 8, Duration: 1 s` (живая постоянная БД PostgreSQL `inventory-history-v1`, только `SELECT`, 0 мутаций).

## Выбор интеграционных проверок и ограничения

- По [политике целевых интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md) выбраны только затронутые `GET`-сценарии `inventory.freshness` и `inventory.matching`; схема БД и фикстуры не изменялись, мутирующие тесты `BrewBotApp.Postgres.IntegrationTests` не запускались.
- Текущая роль чтения постоянной БД `inventory-history-v1` имеет `GRANT SELECT` только на таблицы профиля `inventory-history-fixtures.manifest.json` и не включает гранты `SELECT` на `canonical_ingredient_tag`, `ingredient_tag` и `user_settings`. Запросы по этим трём таблицам проверены в модульных (`Application.Tests`) и репозиторных (`Infrastructure.Tests`) тестах, а их живая PostgreSQL `GET`-проверка остаётся отложенной до планового расширения профиля фикстур `GET`-БД.
- Все команды, фоновые задания и записи остановлены перед передачей на приёмку и коммит; временных файлов не оставлено.
