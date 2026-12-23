# Отчёт о выполнении `ER-R1-STOCK-C2` (Antigravity / Gemini)

- **Задача:** `ER-R1-STOCK-C2` (Correction round 2, sequence 427 -> 428 -> 429)
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-reservation-pool.md`
- **Ветка / база:** `feat/application` (`7cb835dc141e337984be54a286227fbf235a1015`, исходный diff R0/C1, прежние отчёты и свидетельства `.artifacts/er-r1-stock/` и `.artifacts/er-r1-stock-c1/` сохранены без сброса)
- **Дата (UTC):** `2026-12-23`
- **Исполнитель:** Antigravity / Gemini (file mode, session `b24bfe94-668c-4c4c-bdd8-a11fb25c4e53`)

## Что сделано по пунктам `ER-R1-STOCK-C2`

### 1. Устранение утечки архивных и переназначенных pinned-резервов в покрытии (`BrewPlanReservationReadRepository`)
- В `BuildPoolActiveReservationsQueryable` выбор по `canonicalIds` ограничен незакреплёнными резервами (`r.InventoryItemId == null`), а закреплённые (`r.InventoryItemId != null`) выбираются только по `packageIds` из неархивного пула `poolPackages` (`ArchivedAt == null`, включая неархивные упаковки с нулевым остатком).
- В `GetPlanCoverageAsync` (`allRelevantPackageIds = poolPackages.Select(p => p.PackageId).Distinct().ToArray()`):
  - Закреплённые активные резервы (`res.InventoryItemId.HasValue`) проверяются по фактической неархивной упаковке владельца в `packageById` с совпадением единицы (`pkg.Unit == res.RequiredUnit`) и относятся строго к текущему `pkg.CanonicalIngredientId` упаковки (без дублирования через заполненный `res.CanonicalIngredientId`, без утечки через архивную упаковку и без учёта в старой канонической группе после переназначения).
  - Незакреплённые активные резервы (`res.InventoryItemId == null`) учитываются по `res.CanonicalIngredientId`.
  - Сохранены прямой учёт unmapped-упаковок, `INV-13`, `PackageMissingOrArchived`, политика срока годности и чтение истории резервов (`GetPlanReservationsAsync`).

### 2. Устранение утечки архивных и переназначенных pinned-резервов в подтверждении (`BrewPlanLifecycleWriteRepository.ConfirmPlanAsync`)
- В `ConfirmPlanAsync` `allRelevantPackageIds` формируется строго по неархивному пулу `poolPackages` (`ArchivedAt == null`, включая неархивные нулевые упаковки).
- В запросе `activeReservations` выбор по `canonicalIds` ограничен незакреплёнными резервами (`r.InventoryItemId == null`), а закреплённые выбираются только по `allRelevantPackageIds`.
- В агрегации `otherReservedByPackage` / `otherReservedByCanonical` закреплённые резервы проверяются по `packageById` и `pkg.Unit == res.RequiredUnit` и относятся строго к текущему `pkg.CanonicalIngredientId` фактической неархивной упаковки; незакреплённые — по `res.CanonicalIngredientId`.
- Иные операции записи, схема, транзакции, блокировки, выбор статусов, `INV-13` и обработка `PackageMissingOrArchived` не изменялись.

### 3. Карточка инструментов, сценарий GET и регрессионные тесты
- Обновлена карточка `docs/agent-tools/plans/lifecycle-and-reservations.md` (разделы `brew_plan_get_coverage` и `brew_plan_confirm`) с описанием единого правила канонического пула (2026-12-23) для закреплённых и незакреплённых активных резервов.
- В `artifacts/reusable/get-test-scenarios.json` добавлен сценарий `plans.coverage` с точным методом `BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReservationReadTests.GetPlanCoverageAsync_reads_planned_and_draft_coverage_from_live_postgresql`.
- В `BrewPlanReservationReadRepositoryTests.Coverage_follows_unified_50g_pool_and_20g_with_unbound_for_draft_plan` и `BrewPlanLifecycleWriteReplayTests.ConfirmPlanAsync_follows_unified_50g_and_20g_pool_rule_sequentially_for_two_40g_lines` без ослабления прежних проверок добавлены:
  - архивная упаковка C (`ArchivedAt = now`) с активным pinned-резервом 75 г и обоими ID (`InventoryItemId` + `CanonicalIngredientId`),
  - переназначенная неархивная упаковка D (фактический `otherCanonicalId`) с устаревшим `CanonicalIngredientId = canonicalId` (25 г),
  - проверка, что неархивная упаковка с нулевым остатком (`CurrentAmount = 0m`) и активной привязкой 10 г (только `InventoryItemId`) по-прежнему уменьшает свободный пул (`20 -> 10` в покрытии, `50 -> 40` в подтверждении).

## Изменённые файлы в C2 (в пределах расширенного allowlist C2)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanReservationReadRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanLifecycleWriteRepository.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanReservationReadRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanLifecycleWriteReplayTests.cs`
- `docs/agent-tools/plans/lifecycle-and-reservations.md`
- `artifacts/reusable/get-test-scenarios.json`
- (все ранее изменённые файлы R0 и C1 сохранены без сброса)

## Среда, CPU и параллелизм
- Логических процессоров (`[Environment]::ProcessorCount`): `16`
- Сборка: `dotnet build server/BrewBotApp.slnx -c Release -m` (один раз после финальных правок)
- Параллелизм тестов: `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; `Application.Tests`, `Infrastructure.Tests` и целевой `GET` запущены конкурентно с `--no-build` / `-NoBuild`

## Результаты проверок

### RED до реализации C2
- Команда (фильтрованный прогон, Release):
  - `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~InventoryMatching|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~BrewPlanReservationReadRepositoryTests|FullyQualifiedName~BrewPlanLifecycleWriteReplayTests" --logger trx --results-directory .artifacts/er-r1-stock-c2/red/infra -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `RED-C2-Infra | FAIL | passed=38 failed=2 skipped=0 total=40 | elapsed=24.68s | exit=1`
  - Подтверждённые поведенческие падения RED:
    1. `BrewPlanReservationReadRepositoryTests.Coverage_follows_unified_50g_pool_and_20g_with_unbound_for_draft_plan`: `Expected: 50, Actual: 0` (архивный pinned 75 г и устаревший canonical 25 г утекли в пул покрытия).
    2. `BrewPlanLifecycleWriteReplayTests.ConfirmPlanAsync_follows_unified_50g_and_20g_pool_rule_sequentially_for_two_40g_lines`: `Expected: 40, Actual: 0` (архивный pinned 75 г и устаревший canonical 25 г утекли в пул подтверждения).

### Форматирование, стиль, diff и сборка
- `dotnet tool restore` -> `exit=0`, `0.45s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `exit=0`, `31.90s`
- `dotnet csharpier format .` -> `exit=0`, `1.63s`
- `./scripts/check-code-style.ps1` -> `exit=0`, `38.02s`
- `git diff --check` -> `exit=0`, `0.08s`
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `28.42s`

### Финальные GREEN тесты (`--no-build`, без `--filter`) и целевой GET
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-stock-c2/green/app -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-C2-App | PASS | passed=1169 failed=0 skipped=0 total=1169 | elapsed=3.41s | exit=0`
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-stock-c2/green/infra -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-C2-Infra | PASS | passed=2967 failed=0 skipped=0 total=2967 | elapsed=160.39s | exit=0`
- `./artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.matching,plans.substitution,plans.adaptation,plans.coverage' -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild`
  - `GREEN-C2-GET | PASS | passed=8 failed=0 skipped=0 total=8 | elapsed=20.14s (wrapper 20.81s) | exit=0`
  - Evidence: `.artifacts/get-verification/7e87826ee9a6428fbe25468babce7c4a`

## Ограничения и отложенные проверки
- По политике целевых интеграционных тестов (`docs/decisions/2026-10-11-targeted-integration-tests.md`) мутирующие/round-trip PostgreSQL-наборы не запускались; миграции/provisioning БД не выполнялись.

## Очистка и остановка
- Временных лишних файлов вне `.artifacts/er-r1-stock-c2/` не создавалось.
- Сохранены до приёмки Codex: `.artifacts/er-r1-stock-c2/` (RED `red/infra/`, логи `gates/`, финальные GREEN TRX/логи `green/`) и `.artifacts/get-verification/7e87826ee9a6428fbe25468babce7c4a`. Свидетельства R0 (`.artifacts/er-r1-stock/`) и C1 (`.artifacts/er-r1-stock-c1/`) сохранены нетронутыми.
- Коммиты не выполнялись.
- **Подтверждение остановки:** все команды сборки, тестов, форматирования и записи в файлы задачи полностью завершены и остановлены до публикации `RESULT`.
