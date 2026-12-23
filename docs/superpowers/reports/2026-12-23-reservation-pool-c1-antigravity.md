# Отчёт о выполнении `ER-R1-STOCK-C1` (Antigravity / Gemini)

- **Задача:** `ER-R1-STOCK-C1` (Correction round 1, sequence 423 -> 424 -> 425)
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-reservation-pool.md`
- **Ветка / база:** `feat/application` (`7cb835dc141e337984be54a286227fbf235a1015`, исходный diff `ER-R1-STOCK` и отчёт `docs/superpowers/reports/2026-12-23-reservation-pool-antigravity.md` сохранены без сброса)
- **Дата (UTC):** `2026-12-23`
- **Исполнитель:** Antigravity / Gemini (file mode, session `b24bfe94-668c-4c4c-bdd8-a11fb25c4e53`)

## Что сделано по пунктам `ER-R1-STOCK-C1`

### 1. Исключение просроченных закреплённых резервов и изоляция групп в `InventoryMatching`
- В `IInventoryMatchingRepository.ListActiveReservationsForCanonicalsAsync` и `InventoryMatchingRepository` добавлен параметр `DateOnly asOfDate`, передаваемый из `InventoryMatchingQueries.MatchPackagesAsync` в оба вызова (основной `Canonical` и альтернативы).
- В `InventoryMatchingRepository.ListActiveReservationsForCanonicalsAsync` (единый SQL-запрос с LEFT JOIN, без N+1):
  - В ветке выбора по `canonicalIds` (упаковки вне `packageIds`, т.е. нулевой остаток и просроченные альтернативы) добавлен фильтр `(item.BestBefore == null || item.BestBefore >= asOfDate)`. Просроченные упаковки (`BestBefore < asOfDate`), включая нулевые и просроченные альтернативы, больше не попадают в годный пул. Упаковки с `BestBefore == asOfDate` считаются годными сегодня; при нулевом остатке их активный закреплённый резерв по-прежнему уменьшает свободный пул без выдачи упаковки кандидатом.
  - В ветке выбора по `packageIds` добавлена проверка `item != null && item.ArchivedAt == null`. Для положительных просроченных упаковок основного `Canonical` резерв по-прежнему возвращается для отображения `PinnedReservedAmount` в `ExpiredSameCanonicalPackages` и исключается из годного пула через `expiredPackageIds`.
  - В проекции `InventoryMatchingReservationRecord` для закреплённых резервов (`r.InventoryItemId != null`) канонический ID берётся строго от фактической упаковки (`item.CanonicalIngredientId`), а не из потенциально устаревшего `r.CanonicalIngredientId`.
- В `InventoryPackageMatchEvaluator.EvaluateSubstitutes` построена карта `packageToCanonical` по `otherPackages`: закреплённый резерв известной упаковки относится **исключительно** к её фактическому `CanonicalIngredientId` и не может попасть во вторую группу через `||`.
- Сверена и уточнена карточка `docs/agent-tools/inventory/package-matching.md`.

### 2. Регрессия адаптации (2×40 г), исключение архивных pinned-резервов, аудит покрытия/подтверждения и `plans.adaptation` GET
- В `BrewPlanAdaptationReadRepository.BuildActiveReservationsForCanonicalsQueryable` выбор по `canonicalIds` ограничен незакреплёнными резервами (`r.InventoryItemId == null`), а закреплённые резервы (`r.InventoryItemId != null`) выбираются только при попадании в неархивный `packageIds`.
- В `BrewPlanAdaptationReadRepository.GetStockAvailabilityForCanonicalsAsync` закреплённые резервы дополнительно привязаны строго к `packageToCanonical` (привязки вне неархивного пула исключаются).
- Добавлен сквозной регрессионный тест `BrewPlanAdaptationReadRepositoryTests.PreviewAdaptationAsync_with_real_repository_allocates_two_40g_lines_sequentially_and_excludes_archived_pinned_reservations` через реальный `BrewPlanAdaptationReadRepository` и реальный `BrewPlanAdaptationQueries.PreviewAdaptationAsync`:
  - Пример 1 (A=50 г с pinned 100 г + B=100 г + архивная C=0 г с pinned 75 г с обоими ID): `GetStockAvailabilityForCanonicalsAsync` даёт `Total=150`, `Reserved=100` (архивные 75 г исключены); две строки по 40 г получают `Free=50/Shortfall=0 (Sufficient)` и `Free=10/Shortfall=30 (Shortfall)`.
  - Пример 2 (+30 г незакреплённого резерва): `Total=150`, `Reserved=130`; две строки по 40 г получают `Free=20/Shortfall=20 (Shortfall)` и `Free=0/Shortfall=40 (Shortfall)`.
- В `artifacts/reusable/get-test-scenarios.json` добавлен сценарий `plans.adaptation` с обоими существующими методами `BrewPlanAdaptationReadTests` (`PreviewAdaptationAsync_scales_recipe_and_checks_stock_with_zero_mutations`, `PreviewAdaptationAsync_rejects_cross_owner_recipe_and_equipment_without_leaking_data`), и прогнан в целевом GET-наборе.
- **Зафиксированное расхождение с покрытием и подтверждением (без правки write/coverage, строго по условию C1):**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanReservationReadRepository.cs` (строки 914–917 и 261–284) и `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanLifecycleWriteRepository.cs` (строки 494–502 и 534–549) по-прежнему содержат прежнюю конструкцию `(r.CanonicalIngredientId != null && canonicalIds.Contains(...)) || (r.InventoryItemId != null && packageIds.Contains(...))` и `Guid? poolCanonical = res.CanonicalIngredientId;`.
  - Вследствие этого активный закреплённый резерв на **архивной** упаковке с заполненными обоими ID (`InventoryItemId` и `CanonicalIngredientId`) в покрытии (`BrewPlanReservationReadRepository`) и подтверждении (`BrewPlanLifecycleWriteRepository`) будет учтён в `otherReservedByCanonical` / `thisPlanReservedByCanonical`, тогда как в подборе (`InventoryMatchingRepository`) и адаптации/замене (`BrewPlanAdaptationReadRepository`) он исключается. Файлы покрытия и write path не редактировались.

### 3. Устранение противоречия в тесте замены, проверка `LastExcluding*`, `FreeAmount` и незакреплённого резерва целевой строки
- В `BrewPlanAdaptationReadRepositoryTests.cs` переименован тест `:785` (`GetReplacementPackageAsync_accounts_for_unit_and_canonical_pool_reservations_under_unified_pool_rule`) и исправлен противоречивший решению 2026-12-23 комментарий `:919`.
- Добавлен тест `BrewPlanAdaptationReadRepositoryTests.Substitution_releases_unbound_target_line_reservation_without_counting_own_plan_as_other_plans`: проверяет освобождение незакреплённого резерва целевой строки (60 г -> `0/100`), добавление чужого незакреплённого резерва 15 г (`15/85`) и незакреплённого резерва другой строки того же плана 20 г (`15/65`).
- В `BrewPlanAdaptationQueriesTests.cs` добавлен тест `CalculateIngredientSubstitutionAsync_passes_verified_plan_and_line_ids_and_preserves_independent_free_amount`: проверяет `LastExcludingBrewPlanId == planId`, `LastExcludingPlanIngredientId == planHopIngredientId`, сохранение независимого `FreeAmount` (`100 / 15 / 65`, не `100 - 15 = 85`), а также отсутствие вызова `GetReplacementPackageAsync` (`LastExcluding* == null`) при ошибке `NotFound` на `GetPlanIngredientForSubstitutionAsync`.

## Изменённые файлы (все в пределах allowlist)
- `server/src/BrewBotApp.Application/Inventory/IInventoryMatchingRepository.cs`
- `server/src/BrewBotApp.Application/Inventory/Matching/InventoryMatchingQueries.cs`
- `server/src/BrewBotApp.Application/Inventory/Matching/InventoryPackageMatchEvaluator.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryMatchingRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanAdaptationReadRepository.cs`
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryMatchingQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanAdaptationQueriesTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryMatchingRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanAdaptationReadRepositoryTests.cs`
- `docs/agent-tools/inventory/package-matching.md`
- `artifacts/reusable/get-test-scenarios.json`
- (плюс прежние файлы diff `ER-R1-STOCK`: `IBrewPlanAdaptationReadRepository.cs`, `BrewPlanAdaptationReadModels.cs`, `BrewPlanAdaptationQueries.cs`, `docs/agent-tools/plans/adaptation-and-draft.md`, `BrewPlanReservationReadRepositoryTests.cs`, `BrewPlanLifecycleWriteReplayTests.cs`)

## Среда, CPU и параллелизм
- Логических процессоров (`[Environment]::ProcessorCount`): `16`
- Сборка: `dotnet build server/BrewBotApp.slnx -c Release -m` (один раз после финальных правок)
- Параллелизм тестов: `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `Application.Tests`, `Infrastructure.Tests` и целевой `GET` запущены конкурентно с `--no-build` / `-NoBuild`

## Результаты проверок

### RED до реализации C1
- Команда (фильтрованный прогон, Release):
  - `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~InventoryMatching|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~BrewPlanReservationReadRepositoryTests|FullyQualifiedName~BrewPlanLifecycleWriteReplayTests" --logger trx --results-directory .artifacts/er-r1-stock-c1/red/app -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
    - `RED-App | PASS | passed=44 failed=0 skipped=0 total=44 | elapsed=13.88s | exit=0`
  - `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~InventoryMatching|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~BrewPlanReservationReadRepositoryTests|FullyQualifiedName~BrewPlanLifecycleWriteReplayTests" --logger trx --results-directory .artifacts/er-r1-stock-c1/red/infra-run2 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
    - `RED-Infra | FAIL | passed=33 failed=7 skipped=0 total=40 | elapsed=29.72s | exit=1`
    - Подтверждённые поведенческие падения RED:
      1. `MatchPackagesAsync_excludes_expired_pinned_reservations_from_usable_pool_for_same_and_substitute_groups` (4 кейса: `(50,true)`, `(50,false)`, `(0,true)`, `(0,false)`): `Expected: 0, Actual: 60` — просроченные закреплённые резервы списывались из годного пула.
      2. `MatchPackagesAsync_attributes_pinned_reservation_exclusively_to_actual_package_canonical_without_cross_group_or_leak`: `Expected: 0, Actual: 60` — закреплённый резерв попадал во вторую альтернативную группу через `||`.
      3. `PreviewAdaptationAsync_with_real_repository_allocates_two_40g_lines_sequentially_and_excludes_archived_pinned_reservations`: `Expected: 100, Actual: 175` — архивный pinned с обоими ID попадал в `ReservedAmount`.
      4. `Substitution_releases_unbound_target_line_reservation_without_counting_own_plan_as_other_plans`: `Expected: 15, Actual: 0` (исправлено обновление snapshot-таблицы в тесте через повторный `uow.RegisterTable(reservations)`).

### Форматирование, стиль, diff и сборка
- `dotnet tool restore` -> `exit=0`, `0.48s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `exit=0`, `32.93s`
- `dotnet csharpier format .` -> `exit=0`, `1.57s`
- `./scripts/check-code-style.ps1` -> `exit=0`, `39.67s`
- `git diff --check` -> `exit=0`, `0.10s`
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `34.17s`

### Финальные GREEN тесты (`--no-build`, без `--filter`) и целевой GET
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-stock-c1/green/app -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-App | PASS | passed=1169 failed=0 skipped=0 total=1169 | elapsed=4.09s | exit=0`
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-stock-c1/green/infra -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-Infra | PASS | passed=2967 failed=0 skipped=0 total=2967 | elapsed=165.38s | exit=0`
- `./artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.matching,plans.substitution,plans.adaptation' -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild`
  - `GREEN-GET | PASS | passed=7 failed=0 skipped=0 total=7 | elapsed=32.33s (wrapper 33.55s) | exit=0`
  - Evidence: `.artifacts/get-verification/5b503885a3a34314b87677fd7a15aac0`

## Ограничения и отложенные проверки
- По политике целевых интеграционных тестов (`docs/decisions/2026-10-11-targeted-integration-tests.md`) мутирующие/round-trip PostgreSQL-наборы не запускались; миграции/provisioning БД не выполнялись.
- Расхождение с `BrewPlanReservationReadRepository` и `BrewPlanLifecycleWriteRepository` по архивному pinned-резерву с обоими ID зафиксировано выше; эти файлы не изменялись по ограничению allowlist и C1.

## Очистка и остановка
- Удалена промежуточная директория неудачной компиляции RED `.artifacts/er-r1-stock-c1/red/infra/`.
- Сохранены до приёмки Codex: `.artifacts/er-r1-stock-c1/` (RED `red/app`, `red/infra-run2`, логи `gates/`, финальные GREEN TRX/логи `green/`) и `.artifacts/get-verification/5b503885a3a34314b87677fd7a15aac0`. Исходные свидетельства `.artifacts/er-r1-stock/` не трогались.
- Коммиты не выполнялись.
- **Подтверждение остановки:** все команды сборки, тестов, форматирования и записи в файлы задачи полностью завершены и остановлены до публикации `RESULT`.
