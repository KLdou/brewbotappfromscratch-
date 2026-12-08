# Отчёт реализации: `EQP-03`–`EQP-09` (Equipment Commands, Occupancy & Plan Matching)

- **Дата:** 2026-12-08
- **Ветка:** `feat/application` (основной checkout `D:\Projects\brewbotappfromscratch`)
- **Исполнитель:** Execution turn под планированием и приёмкой (включая Correction Round 1 после двойного ревью Neon)
- **Спецификация и план:**
  - `docs/superpowers/specs/2026-12-08-equipment-commands-occupancy-matching-design.md`
  - `docs/superpowers/plans/2026-12-08-equipment-commands-occupancy-matching.md`

## 1. Реализованный объём

1. **Application (`EQP-03`–`EQP-09`):**
   - Валидация и хэши: `EquipmentFieldPatch<T>`, `EquipmentVolumeBounds.Validate` (общая для Application и Infrastructure), `EquipmentCommandValidation` (закрытые словари `Kind` и `OperationalStatus`, UTF-8 ключ идемпотентности `<= 256` байт, текстовые ограничения, неотрицательные 6dp числа с сохранением `0m`, уровни мощности `>= 1` до 50 уникальных значений с сортировкой), `EquipmentRequestHashWriter` и классы хэширования запросов (`EquipmentCreateRequestHash`, `EquipmentUpdateRequestHash`, `EquipmentSetPowersRequestHash`, `EquipmentArchiveRequestHash`).
   - Команды (`IEquipmentCommands` / `EquipmentCommands`): `CreateEquipmentAsync` (`EQP-03`), `UpdateEquipmentAsync` (`EQP-04`, `EQP-06`), `SetEquipmentPowersAsync` (`EQP-05`), `ArchiveEquipmentAsync` (`EQP-08`).
   - Запросы (`IEquipmentOccupancyQueries` / `EquipmentOccupancyQueries`, `IEquipmentMatchingQueries` / `EquipmentMatchingQueries`, `EquipmentMatchEvaluator`): открытая занятость `BrewEquipmentUse` (`EQP-07`) и подбор/ранжирование оборудования под план (`EQP-09`) с разделением логики для `Fermenter` vs котлов/прочего оборудования, делегированием положительных лимитов в `IBrewVolumeAndEquipmentCalculator.CheckEquipmentConstraints`, явной проверкой лимитов `0m`, обработкой несогласованных сохранённых границ (`InconsistentEquipmentLimits` + откат на профиль без `RecommendedWorkingMl`), неблокирующими флагами `HasUnknownLimits` / `HasUnknownPower`, мягким предупреждением `KettleRecommendedVolumeExceeded` и детерминированным ранжированием.
2. **Infrastructure & DI:**
   - `EquipmentWriteLocks` (`brewbot:equipment:v1:{ownerId:N}`), `EquipmentAuditSnapshots` (JSONB `schemaVersion: 1` со строгой проверкой словарей), `EquipmentWriteRepository`:
     - Проверка `LookupExistingOperationAsync` под `IdempotencyLock` до `OwnerEquipmentLock`, строгая выборка единственного `DomainAuditRow` по `EntityId`/`Action` с гарантированным `Dispose()` всех `JsonDocument` и сверкой `EquipmentId`/`ConcurrencyVersion` при replay.
     - Корректный расчёт пост-коммитной `ConcurrencyVersion` для реактивированных строк `EquipmentPowerRow` при отслеживании `BrewBotDbContext`, предварительная проверка `long.MaxValue` до мутации строк и маппинг `uq_equipment_power_watts` через `GetBaseException()`.
   - `EquipmentOccupancyRepository` (`AsNoTracking()`, `<= 2 SELECT`, порядок `StartedAt ASC, Id ASC`).
   - `EquipmentMatchingRepository` (`AsNoTracking()`, `<= 2 SELECT`, проекция через `EquipmentPowerItems` + открытые интервалы занятости).
   - Регистрация scoped-сервисов в `DependencyInjection.cs`, `PersistentGetFixture.cs` и 6 файлах `BrewBotApp.Postgres.IntegrationTests/Commands/*DatabaseTests.cs`.
3. **Документация Agent Tools:**
   - `docs/agent-tools/equipment/commands.md` (`equipment_create`, `equipment_update`, `equipment_set_powers`, `equipment_archive`) — полный формат карточки с таблицами ошибок, правилами патчей и примерами.
   - `docs/agent-tools/equipment/occupancy-matching.md` (`equipment_list_occupancy`, `equipment_match_for_plan`) — полный формат карточки с DTO, бюджетами `<= 2 SELECT`, правилами по типам оборудования и примерами.
   - Обновлён каталог `docs/agent-tools/README.md`.
4. **Тесты:**
   - `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentCommandsTests.cs`
   - `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentOccupancyQueriesTests.cs`
   - `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentMatchingQueriesTests.cs`
   - `server/tests/BrewBotApp.Infrastructure.Tests/EquipmentSliceRegistrationTests.cs`
   - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/EquipmentWriteReplayTests.cs` (включая tracked `BrewBotDbContext`, негативные кейсы replay и `uq_equipment_power_watts`)
   - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/EquipmentOccupancyAndMatchingRepositoryTests.cs` (включая `ToQueryString()` EF Core/Npgsql SQL-трансляцию)
   - Скомпилированный PostgreSQL-тест (не запускался): `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/EquipmentAndDeviceDatabaseTests.cs` (исправлены `SchedulePrecision = "Unscheduled"`, `FrozenRevisionId`/`FrozenAt`, `BrewSessionRow.Status = "Brewing"`, транзакция сидирования и отдельные `CreateScopedSession` для каждой команды).

## 2. Доказательства проверок (TDD RED -> GREEN -> Correction Round 1)

### 2.1. Зафиксированное состояние RED (до реализации)

- Сборка: `dotnet build server/BrewBotApp.slnx -c Release -m` — `Build succeeded. 0 Warning(s), 0 Error(s)` (`00:00:10.31`).
- Параллельный фильтрованный запуск `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:
  - `BrewBotApp.Application.Tests` (`EquipmentCommandsTests|EquipmentOccupancyQueriesTests|EquipmentMatchingQueriesTests`): `Failed: 88, Passed: 3, Skipped: 0, Total: 91, Duration: 396 ms` (ожидаемые `System.NotImplementedException`).
  - `BrewBotApp.Infrastructure.Tests` (`EquipmentSliceRegistrationTests|EquipmentWriteReplayTests|EquipmentOccupancyAndMatchingRepositoryTests`): `Failed: 8, Passed: 1, Skipped: 0, Total: 9, Duration: 1 s` (ожидаемые `System.NotImplementedException`).

### 2.2. Финальные проверки после Correction Round 1 (GREEN)

- **Аппаратная среда:** `LogicalProcessors=16`.
- **Форматирование и стиль кода:**
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` — код `0`.
  - `dotnet csharpier check server` — `Checked 951 files in 2820ms`, код `0`.
  - `git diff --check` — код `0`.
- **Сборка:**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — `Build succeeded. 0 Warning(s), 0 Error(s)`, время `00:00:19.85` (включает `BrewBotApp.Postgres.IntegrationTests` и `BrewBotApp.Get.IntegrationTests`).
- **Параллельный запуск полных наборов тестов (`Start-Job`, `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, настенное время `112.25 s`):**
  - `BrewBotApp.Application.Tests`: `Passed! - Failed: 0, Passed: 749, Skipped: 0, Total: 749, Duration: 374 ms` (`APP_ELAPSED_SEC=3.15`).
  - `BrewBotApp.Infrastructure.Tests`: `Passed! - Failed: 0, Passed: 2200, Skipped: 0, Total: 2200, Duration: 1 m 46 s` (`INFRA_ELAPSED_SEC=110.2`).

## 3. Отложенные проверки и ограничения

- По [политике целевых интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md):
  - Мутирующий тест `EquipmentAndDeviceDatabaseTests` в `BrewBotApp.Postgres.IntegrationTests` только скомпилирован и **не запускался** (отложен до отдельного явного запуска на owned PostgreSQL).
  - Целевые GET-проверки в `BrewBotApp.Get.IntegrationTests` для `IEquipmentOccupancyQueries` и `IEquipmentMatchingQueries` **не запускались / отложены** (таблицы `brew_equipment_use` для сценариев занятости не входят в текущий GET-профиль).
- Модульные и replay-тесты в `BrewBotApp.Infrastructure.Tests` используют `RepositoryTestUnitOfWork`, `BrewBotDbContext` с `TrackedAuditInterceptor` и `ToQueryString()` проверку генерации Npgsql SQL; реальное выполнение SQL, транзакционные advisory locks и уникальные ограничения `uq_equipment_power_watts` на живом PostgreSQL проверены только компиляцией `EquipmentAndDeviceDatabaseTests`.

## 4. Очистка и подтверждение остановки

- Временные файлы и артефакты вне целевых файлов не создавались; все фоновые задачи и команды завершены.
- Запись файлов и выполнение команд по задаче полностью остановлены перед передачей на приёмку и коммит.
