# Отчёт исполнителя: APP-MES-08A-C1 (Correction Round 1)

- **Задача:** `APP-MES-08A-C1`, correction round `1` из `3`
- **Исполнитель:** Antigravity / Gemini (file mode)
- **Рабочая сессия:** `064e2849-37e0-443e-913e-7e0d36159558`
- **Корень и ветка:** `D:\Projects\brewbotappfromscratch`, ветка `feat/application`, базовый `HEAD = 9177f6df36edef088fcdaa4a1688f868c4579b71`
- **План корректировки:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-14-brew-measurements-slice8a-c1.md`
- **Исходный отчёт round 0:** `D:\Projects\brewbotappfromscratch\docs\superpowers\reports\2026-12-14-brew-measurements-slice8a-antigravity.md` (сохранён без изменений)
- **Среда:** Windows, логических процессоров: `16`, .NET SDK `10.0.401`, конфигурация `Release`, TFM `net10.0`

## Выполненные исправления по 4 группам замечаний

- [x] **1. Обработка ошибок транзакции (`EfUnitOfWork` lifecycle):**
  - В `BrewMeasurementWriteRepository.RecordAsync` и `ReviseAsync` удалены внешние `catch`-блоки, вызывавшие `RollbackCleanAsync`, а в `CommitTwoPhaseMeasurementRevisionAsync` удалены вызовы `RollbackCleanAsync` из `catch (DbUpdateConcurrencyException)` и `catch (DbUpdateException)`.
  - При сбое записи/flush используется штатный lifecycle `EfUnitOfWork` и `await using`: `EfUnitOfWork.SaveCoreAsync` сам выполняет единственный rollback и не маскирует исходное исключение.
  - `RollbackCleanAsync` сохранён только для чистых read-only отказов до каких-либо записей и для шага preview (подтверждено, что тот же scope `EfUnitOfWork` после preview остаётся пригодным для последующего подтверждения).
  - В `BrewMeasurementWriteReplayTests.RecordAsync_maps_concurrency_exception_and_rolls_back_on_phase2_failure` убрано ошибочное ожидание `RolledBackCleanly == true` после падения второго `SaveChangesAsync` (по контракту `IUnitOfWorkTransaction` после flush допустим только обычный rollback/dispose, а не clean rollback).
  - Добавлен `BrewMeasurementWriteTransactionTests.cs` с настоящим `EfUnitOfWork` и offline `IUnitOfWorkSession`: проверены `DbUpdateConcurrencyException` на flush → `Conflict(ExpectedSessionConcurrencyVersion)`, `IOException` на втором flush (исходный экземпляр исключения, 1 rollback, 0 commits), `OperationCanceledException` на flush (1 rollback, 0 commits), а также preview → confirm в одном scope.
- [x] **2. PostgreSQL-тесты (`BrewMeasurementSlice8ADatabaseTests.cs`):**
  - Исправлен порядок сидирования плана в `SeedSessionAsync`: сначала создаётся `BrewPlanRow` в статусе `Draft` с отложенной ссылкой `CurrentRevisionId = planRevisionId` и `FrozenRevisionId = null, FrozenAt = null`, затем вставляется `BrewPlanRevisionRow`, и только после неё выставляются `FrozenRevisionId`, `FrozenAt` и `Status = "Started"`, соблюдая немедленный `fk_brew_plan_user_id_id_frozen_revision_id`.
  - Исправлен `EquipmentRow.Kind` с `"MeasurementDevice"` на `"MeasuringDevice"` (по `ck_equipment_value_kind`).
  - Удалено ненужное создание `CanonicalIngredientRow`.
  - На успешном пути добавлены проверки `BrewMeasurementRow.ConcurrencyVersion` (`1L` после Record, `2L` после Revise), версий сессии (`1 → 2 → 3`) и неизменности версий/счётчиков при replay.
  - Добавлен тест `Slice8A_phase2_failure_rolls_back_entire_two_phase_transaction_without_partial_rows`, прерывающий второе сохранение (`UPDATE brew.brew_measurement ... current_revision_id`) через `DbCommandInterceptor` в `CreateCommandTestSession` и проверяющий из нового контекста отсутствие строк в `domain_operation`, `brew_measurement`, `measurement_revision`, `brew_event`, `domain_audit` и неизменность `brew_session.concurrency_version`.
  - Тесты скомпилированы в Release-сборке; живой запуск против PostgreSQL не выполнялся согласно политике 8A.
- [x] **3. Контроль целостности replay:**
  - `LoadAndParseMeasurementAuditAsync` теперь читает `(a.EntityId, a.Details)` и строго проверяет: `EntityId == MeasurementId`, `BrewSessionId == expectedSessionId`, `SessionConcurrencyVersion == expected + 1`, `RevisionNumber == 1` (Record) / `> 1` (Revise), точное совпадение `wasConfirmed` и `confirmedPreviewHash`, консистентность `TimePrecision`/`ObservedAt`, совместимость `Kind`/`RawUnit`/`RawValue` и совпадение всех явно заданных полей намерения. При любом нарушении возвращается `InvalidData(IdempotencyKey)` без записей.
  - Добавлены регрессионные тесты на мутацию каждого признака, успешный replay подтверждённого исправления R2 после последующего R3 и stale preview при изменённом значении с возможностью повторного preview.
- [x] **4. Граница MES-02 (`PH → Mash`), владение, SQL-фильтры и карточка tool:**
  - `BrewMeasurementWriteValidation` отклоняет `Kind == "PH"` со стадией, отличной от `Mash` (включая `Packaging`, `Fermentation`, `Unknown`), с ошибкой `InvalidRequest("Stage")` без обращения к репозиторию и без молчаливой подстановки `Mash`.
  - В `BrewMeasurementWriteRepositoryTests` добавлены проверки запрета `ReviseAsync` в `Cancelled`, поддержки позднего `ReviseAsync` в `Completed`, чужого/другой-сессии `StepId`, чужого `DeviceId` и архивного родительского `EquipmentRow`.
  - В `BrewMeasurementWriteSqlTranslationTests` добавлены проверки фильтров `user_id`, `brew_session_id`, `measurement_id`, `idempotency_key`.
  - В `docs/agent-tools/measurements/record-and-revise.md` сделаны обычные заголовки `## brew_measurement_record` и `## brew_measurement_revise`, указано ограничение `PH → Mash`, диапазон UTC-времени `ObservedAt` (`1970-01-01T00:00:00Z` … `2999-12-31T23:59:59Z`) и добавлен пошаговый пример preview + подтверждения.

## Изменённые/созданные файлы в C1

- Изменён `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementWriteValidation.cs`
- Изменён `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.cs`
- Изменён `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- Изменён `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementAuditSnapshots.cs`
- Изменён `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementCommandsTests.cs`
- Изменён `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementValidationTests.cs`
- Изменён `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteReplayTests.cs`
- Изменён `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRepositoryTests.cs`
- Изменён `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- Создан `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteTransactionTests.cs`
- Изменён `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8ADatabaseTests.cs`
- Изменён `docs/agent-tools/measurements/record-and-revise.md`

## Доказательства TDD C1 (RED против round 0 → GREEN)

### 1. Application (`FullyQualifiedName~BrewMeasurement`)
- **RED против round 0:** Exit code `1`, **Failed: 5, Passed: 90, Skipped: 0, Total: 95**
  - `RecordAsync_and_ReviseAsync_reject_ph_outside_mash_without_calling_repository` (`Packaging`, `Unknown`): Expected `InvalidRequest`, Actual `null`.
  - `TryValidateRecord_and_TryValidateRevise_reject_non_mash_stage_for_ph` (`Fermentation`, `Packaging`, `Unknown`): Expected `False`, Actual `True`.
- **GREEN после исправления:** Exit code `0`, **Failed: 0, Passed: 95, Skipped: 0, Total: 95**, Duration `88 ms`.

### 2. Infrastructure (`FullyQualifiedName~BrewMeasurementWrite`)
- **RED против round 0:** Exit code `1`, **Failed: 6, Passed: 12, Skipped: 0, Total: 18**, Duration `5 s`
  - `BrewMeasurementWriteTransactionTests` (4 теста с реальным `EfUnitOfWork`): `RollbackCleanAsync` в `catch` выбрасывал `InvalidOperationException("The Unit of Work has failed and cannot be reused.")`, маскируя `DbUpdateConcurrencyException`, `IOException` и `OperationCanceledException`.
  - `Replay_rejects_corrupted_entity_id_session_version_revision_number_confirmation_precision_and_tampered_value`: падал на проверках `EntityId`, `SessionConcurrencyVersion`, `RevisionNumber`, `wasConfirmed`, `TimePrecision`, `RawValue`.
  - `Confirmed_revise_replays_after_subsequent_revision_and_stale_preview_allows_fresh_preview`: падал на невалидированном `confirmedPreviewHash` (и на повторном чтении disposed `JsonDocument` в in-memory fake, исправлено чтением JSON до replay).
- **GREEN после исправления:** Exit code `0`, **Failed: 0, Passed: 18, Skipped: 0, Total: 18**, Duration `5 s`.

## Финальные проверки C1 (16 CPU, `MaxCpuCount=0`, `MaxParallelThreads=0`)

| Проверка / команда | Код | Результат и время |
| --- | --- | --- |
| `dotnet tool restore` | `0` | `dotnet-ef 10.0.12`, `csharpier 1.3.0`. |
| `dotnet csharpier check Calculators` | `1` | Внешний сбой в чужой неотслеживаемой папке `Calculators/` (сохраняется; чужие файлы не изменялись). |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Успешно. |
| `dotnet csharpier format .` (в `server/`) | `0` | `Formatted 1403 files in 874ms`. |
| `dotnet csharpier check .` / `./scripts/check-code-style.ps1` | `1` | Завершился с кодом `1` исключительно из-за файлов в `.\Calculators\...` (0 ошибок вне `Calculators/`). Общий gate не заявляется пройденным. |
| `dotnet csharpier check server` | `0` | `Checked 1403 files in 4457ms` — 0 нарушений. |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | `0` | 0 нарушений `IDE0011`, `IDE0009`, `IDE1006`. |
| `git diff --check` | `0` | 0 проблем. |
| `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` | `0` | **0 Warning(s), 0 Error(s)**, `9.75 s` (включая `BrewBotApp.Postgres.IntegrationTests`). |
| Параллельный `--no-build` запуск 3 проектов | `0` | Общее время `114.56 s`: |
| ↳ `BrewBotApp.Application.Tests` | `0` | **988 / 988 passed**, 0 failed, 0 skipped, `3.45 s` (xUnit `572 ms`). |
| ↳ `BrewBotApp.Infrastructure.Tests` | `0` | **2349 / 2349 passed**, 0 failed, 0 skipped, `111.94 s` (xUnit `1 m 47 s`). |
| ↳ `BrewBotApp.BrewingCalculations.Tests` | `0` | **188 / 188 passed**, 0 failed, 0 skipped, `2.59 s` (xUnit `238 ms`). |

## Ограничения, очистка и остановка

- Живые тесты PostgreSQL и GET-проверки не запускались (политика 8A; тесты PostgreSQL только скомпилированы).
- Временные артефакты в `.artifacts/APP-MES-08A-C1/` не создавались (`Test-Path` = `False`). Ошибок очистки нет.
- Staging, commit и push не выполнялись.
- **Подтверждение:** все команды и записи задачи полностью остановлены до публикации `RESULT`.
