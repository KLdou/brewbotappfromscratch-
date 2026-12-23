# Отчёт о выполнении `ER-R1-STOCK-C3` (Antigravity / Gemini)

- **Задача:** `ER-R1-STOCK-C3` (Correction round 3, sequence 431 -> 432 -> 433)
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-reservation-pool.md`
- **Ветка / база:** `feat/application` (`7cb835dc141e337984be54a286227fbf235a1015`, предыдущие изменения R0/C1/C2, отчёты и свидетельства `.artifacts/er-r1-stock/`, `.artifacts/er-r1-stock-c1/`, `.artifacts/er-r1-stock-c2/` сохранены без сброса)
- **Дата (UTC):** `2026-12-23`
- **Исполнитель:** Antigravity / Gemini (file mode, session `b24bfe94-668c-4c4c-bdd8-a11fb25c4e53`)

## Что сделано по пунктам `ER-R1-STOCK-C3`

1. **Проверка совпадения единиц для pinned-резервов в адаптации (`BrewPlanAdaptationReadRepository.GetStockAvailabilityForCanonicalsAsync`)**:
   - Вместо словаря `packageToCanonical` без `Unit` используется `packageById = packages.ToDictionary(p => p.PackageId)` (без новых SQL-запросов).
   - Для каждого закреплённого резерва (`res.InventoryItemId.HasValue`) проверяется одновременно наличие неархивного пакета в `packageById` и совпадение единицы `string.Equals(pkg.Unit, res.RequiredUnit, StringComparison.Ordinal)`. Активный резерв с несовпадающей единицей (например, 60 г на упаковке в мл) игнорируется и не уменьшает пул в граммах; корректная привязка в мл учитывается только в мл.
2. **Удаление устаревшего helper и обновление SQL-проверки**:
   - Удалён мёртвый helper `BrewPlanAdaptationReadRepository.BuildPackageReservedAmountQueryable`.
   - В SQL-трансляционном тесте `BrewPlanAdaptationReadRepositoryTests` проверка переведена на используемый в проде `BuildPackageDirectReservationsQueryable`.
3. **Регрессионный тест и документация**:
   - В `BrewPlanAdaptationReadRepositoryTests` добавлен тест `GetStockAvailabilityForCanonicalsAsync_ignores_pinned_reservation_with_mismatched_package_unit` (пакет A 100 г + пакет B 100 мл одного canonical, pinned 60 г на B игнорируется -> 100 г свободны; pinned 25 мл на B учитывается только в мл -> 25 мл зарезервировано).
   - Обновлено описание поля `Availability` в `docs/agent-tools/plans/adaptation-and-draft.md` (единое правило пула от 2026-12-23 с совпадением `InitialUnit == RequiredUnit`, текущим `CanonicalIngredientId`, неархивными нулевыми упаковками и исключением архивных упаковок).

## Изменённые файлы в C3 (строго 3 разрешённых файла)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanAdaptationReadRepository.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewPlanAdaptationReadRepositoryTests.cs`
- `docs/agent-tools/plans/adaptation-and-draft.md`
- (все прежние файлы R0/C1/C2 сохранены без сброса)

## Среда, CPU и параллелизм
- Логических процессоров (`[Environment]::ProcessorCount`): `16`
- Сборка: `dotnet build server/BrewBotApp.slnx -c Release -m` (один раз после финальных правок)
- Параллелизм тестов: `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; `Application.Tests`, `Infrastructure.Tests` и целевой `GET` запущены конкурентно с `--no-build` / `-NoBuild`

## Результаты проверок

### RED до реализации C3
- Команда (фильтрованный прогон, Release):
  - `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~InventoryMatching|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~BrewPlanReservationReadRepositoryTests|FullyQualifiedName~BrewPlanLifecycleWriteReplayTests" --logger trx --results-directory .artifacts/er-r1-stock-c3/red/infra -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `RED-C3-Infra | FAIL | passed=40 failed=1 skipped=0 total=41 | elapsed=27.05s | exit=1`
  - Подтверждённое поведенческое падение RED:
    - `BrewPlanAdaptationReadRepositoryTests.GetStockAvailabilityForCanonicalsAsync_ignores_pinned_reservation_with_mismatched_package_unit`: `Expected: 0, Actual: 60` (pinned 60 г на ml-упаковке B списывался из граммового пула A).

### Форматирование, стиль, diff и сборка
- `dotnet tool restore` -> `exit=0`, `0.45s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `exit=0`, `31.92s`
- `dotnet csharpier format .` -> `exit=0`, `1.50s`
- `./scripts/check-code-style.ps1` -> `exit=0`, `37.68s`
- `git diff --check` -> `exit=0`, `0.11s`
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `29.13s`

### Финальные GREEN тесты (`--no-build`, без `--filter`) и целевой GET
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-stock-c3/green/app -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-C3-App | PASS | passed=1169 failed=0 skipped=0 total=1169 | elapsed=3.67s | exit=0`
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-stock-c3/green/infra -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-C3-Infra | PASS | passed=2968 failed=0 skipped=0 total=2968 | elapsed=151.43s | exit=0`
- `./artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.matching,plans.substitution,plans.adaptation,plans.coverage' -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild`
  - `GREEN-C3-GET | PASS | passed=8 failed=0 skipped=0 total=8 | elapsed=20.43s (wrapper 21.29s) | exit=0`
  - Evidence: `.artifacts/get-verification/f384ecc393af4ed182312b194a2a5698`

## Ограничения и отложенные проверки
- По политике целевых интеграционных тестов (`docs/decisions/2026-10-11-targeted-integration-tests.md`) мутирующие/round-trip PostgreSQL-наборы не запускались; миграции/provisioning БД не выполнялись.

## Очистка и остановка
- Временных лишних файлов вне `.artifacts/er-r1-stock-c3/` не создавалось.
- Сохранены до приёмки Codex: `.artifacts/er-r1-stock-c3/` (RED `red/infra/`, логи `gates/`, финальные GREEN TRX/логи `green/`) и `.artifacts/get-verification/f384ecc393af4ed182312b194a2a5698`, а также прежние свидетельства R0/C1/C2.
- Коммиты не выполнялись.
- **Подтверждение остановки:** все команды сборки, тестов, форматирования и записи в файлы задачи полностью завершены и остановлены до публикации `RESULT`.
