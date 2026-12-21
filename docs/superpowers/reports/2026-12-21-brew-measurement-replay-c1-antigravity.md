# APP-MES-08C-REPLAY-C1 — Отчёт исполнителя (Antigravity/Gemini)

- **Task ID:** `APP-MES-08C-REPLAY-C1` (correction round `1` для `APP-MES-08C-REPLAY`)
- **Session ID:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Branch / HEAD:** `feat/application` / `62a89d5f612bd4d8f1b9ee1527febe7a3402f985` (HEAD, индекс и коммиты не изменялись)
- **План:** [`docs/superpowers/plans/2026-12-21-brew-measurement-replay-c1.md`](../plans/2026-12-21-brew-measurement-replay-c1.md) (основной план: [`2026-12-21-brew-measurement-replay.md`](../plans/2026-12-21-brew-measurement-replay.md))
- **Предыдущий отчёт и evidence:** [`2026-12-21-brew-measurement-replay-antigravity.md`](2026-12-21-brew-measurement-replay-antigravity.md) и `.artifacts/APP-MES-08C-REPLAY/` сохранены без изменений.
- **Evidence C1:** `.artifacts/APP-MES-08C-REPLAY-C1/`
- **CPU / Concurrency:** `16` логических процессоров; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Исправление неточности первого отчёта:** в `BrewMeasurementWriteHistoryTests.cs` фактически **8** методов `[Fact]` (в первом отчёте ошибочно указано `6`).

---

## Выполненные исправления (только тесты; рабочий код не изменялся)

1. **Эталон legacy 8A (`a6ef7a0`) проверяет реальный `ComputeReviseHash`:**
   - Исходные константы `legacyHash` (`ad8aea6cbf56843f98a760d77f92c3b002d7ec70c41e50fc001da3f423278359`), `legacyPreviewHash`, JSON аудита и строки `DomainOperationRow` / `BrewMeasurementRow` / `MeasurementRevisionRow` сохранены без изменений.
   - `computedLegacyHash` вычисляется актуальным `BrewMeasurementRequestHash.ComputeReviseHash(legCmd)`, проверяется на точное равенство `legacyHash`, и именно `computedLegacyHash` передаётся в `PreparedReviseBrewMeasurement` на replay.
   - Проверен весь восстановленный `BrewMeasurementWriteResult` (`BrewSessionId`, `MeasurementId`, `SessionConcurrencyVersion`, `Committed`, `WasReplayed`, `OperationId`, `RevisionId`, `RevisionNumber`, `CommittedAt`, `Preview == null`) и все 19 полей `Observation` включая все `nullable`.

2. **Искажение самого JSON аудита, удаление R2, default-поля `Record`, `void`/`int.MaxValue` и смежный занятый номер:**
   - В `Revise_replay_rejects_missing_revision_tampered_audit_json_and_partial_or_contradictory_confirmation_evidence`:
     - добавлено реальное удаление исторической строки R2 (`uow.Revisions.Remove(r2Rev)`) → `InvalidData(IdempotencyKey)`, `0` записей/commit, чистый rollback (закрывает ложное название теста);
     - добавлена подмена **самого JSON** подтверждённой R2 (без изменения строк БД): иной ненулевой `revisionId`, номер `2 → 3`, `calibrationTemperatureC: null → "20.0"`, `deviceNameSnapshot: null → "Spoofed Hydro"`; проверено, что каждая подмена меняет строку, что чистый replay проходит до подмены и после восстановления в том же scope, а каждая порча возвращает `InvalidData(IdempotencyKey)` с `0` save/commit и чистым rollback;
     - добавлена подмена default-разрешённых полей в JSON `Record` (`rawUnit`, `method`, `observedTimeZone`, опущенных в запросе `BrewObservationInput`) без изменения запроса и строк БД, с проверкой чистого replay до подмены и после восстановления в том же scope.
   - В `ReviseAsync_preserves_ExpectedCurrentRevisionId_priority_void_intMax_and_ignores_other_measurement_revision_numbers`:
     - реально проверены отказы `Conflict(MeasurementId)` для `currentRevision.IsVoid = true` и `currentRevision.RevisionNumber = int.MaxValue` с `0` save/commit и чистым rollback.
   - В `ReviseAsync_rejects_lagging_CurrentRevisionId_pointer_before_preview_and_write_for_unselected_and_selected_including_adjacent_void_and_gap`:
     - отстающий указатель проверен и для **непосредственно занятого следующего номера** (`2`), и для пропуска (`5`), в обоих режимах `selectedAsOg` и `isVoidLater`.

3. **Разделение зафиксированного и рабочего состояния в `TransactionalEfSession`:**
   - `FakeEfSession` заменён на `TransactionalEfSession`, хранящий отдельные клонируемые по значению `committed*` снимки и `working*` коллекции (без общих изменяемых ссылок; `DomainAuditRow.Details` пересоздаётся через `JsonDocument.Parse`).
   - Учитываются `BeginCount`, `FlushCount`, `CommitCount`, `RollbackCount`.
   - При `UniqueViolation("uq_measurement_revision_revision")` на выбранной `OG` с ненулевым `CurrentCalculationId` на **обеих** фазах (`FlushCount == 1` и `FlushCount == 2`) через реальный `EfUnitOfWork`: `InvalidData(CurrentRevisionId)`, `BeginCount == 1`, `RollbackCount == 1`, `CommitCount == 0`, `0` новых зафиксированных `Operations`/`Events`/`Audits`/`Corrections`/`Revisions`, прежний указатель `R1`, прежняя версия сессии `5` и прежний `CurrentCalculationId`.
   - На контрольном успешном пути (подтверждённый `Revise` выбранной `OG`): `BeginCount == 1`, `FlushCount == 3` (Phase 1 + Phase 2 + `EfUnitOfWork` commit flush), `CommitCount == 1`, `RollbackCount == 0`, зафиксированы новые `Operation`/`Event`/`Audit`/`Correction`/`Revision` (`R2`), указатель `R2`, одно продвижение версии `5 → 6`, сброшенный `CurrentCalculationId == null`.
   - Проверен чужой индекс `uq_some_other_index` → исходный `DbUpdateException`, `FlushCount == 1`, `RollbackCount == 1`, `CommitCount == 0`, зафиксированное состояние не изменено.
   - **Ограничение:** это in-memory модель транзакции `EfUnitOfWork`, она не доказывает реальное исполнение блокировок/индексов в PostgreSQL.

4. **Усиленные проверки SQL-предикатов `JOIN` / `WHERE` и проекции `SELECT`:**
   - В `BrewMeasurementWriteSqlTranslationTests.cs` с динамическим извлечением алиасов проверены точные предикаты:
     - `FROM brew.measurement_revision AS <rev>`
     - `INNER JOIN brew.domain_operation AS <op> ON <rev>.user_id = <op>.user_id AND <rev>.operation_id = <op>.id`
     - `LEFT JOIN brew.brew_measurement AS <meas> ON <rev>.user_id = <meas>.user_id AND <rev>.brew_session_id = <meas>.brew_session_id AND <rev>.measurement_id = <meas>.id`
     - `WHERE <rev>.user_id = @ownerId AND <rev>.operation_id = @operationId`
     - для `BuildHasLaterMeasurementRevisionQueryable`: `WHERE <rev>.user_id = @ownerId AND <rev>.brew_session_id = @sessionId AND <rev>.measurement_id = @measurementId AND <rev>.revision_number > @currentRevisionNumber` и отсутствие фильтра `is_void`.
   - В списке `SELECT` подтверждено отсутствие прямой проекции `confirmation_callback_digest` и `confirmation_source_message_id` (только предикаты `IS NOT NULL`, `= '00000000-0000-0000-0000-000000000000'` и `length(...) = 32`).

---

## Изменённые файлы в рамках C1

Строго в рамках allowlist (рабочий код, предыдущий diff `APP-MES-08C-REPLAY`, планы и отчёт первого прогона не изменялись):
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- `docs/superpowers/reports/2026-12-21-brew-measurement-replay-c1-antigravity.md`

---

## Команды и результаты проверок

- `git rev-parse HEAD` → `62a89d5f612bd4d8f1b9ee1527febe7a3402f985` (`feat/application`)
- `[Environment]::ProcessorCount` → `16`
- `dotnet restore server/BrewBotApp.slnx --locked-mode` → `exit=0` (`restore.log`)
- **Узкие GREEN-тесты (искусственный RED не создавался — это усиление тестов по уже полученному RED):**
  - `GREEN_INFRA` (`--filter "FullyQualifiedName~BrewMeasurementWrite" --logger "trx;LogFileName=green.trx" --results-directory .artifacts/APP-MES-08C-REPLAY-C1`):
    - Первая попытка (`61/63`): в `TransactionalEfSession` ожидалось `FlushCount == 2`, фактически `3` (Phase 1 + Phase 2 + `EfUnitOfWork` commit flush); в SQL regex не учитывался префикс схемы `brew.`.
    - После уточнения ожиданий (`FlushCount == 3` и `brew\.` в regex):
    - `GREEN_INFRA status=PASS passed=63/63 failed=0 skipped=0 elapsed=15.02s exit=0` (`.artifacts/APP-MES-08C-REPLAY-C1/green.trx`)
  - `GREEN_APP` (`--filter "FullyQualifiedName~BrewMeasurementRequestHash" --logger "trx;LogFileName=green-app.trx" --results-directory .artifacts/APP-MES-08C-REPLAY-C1`):
    - `passed=4/4 failed=0 skipped=0 elapsed=1.21s` (`.artifacts/APP-MES-08C-REPLAY-C1/green-app.trx`) — выполнено до выхода `task-241` по `GREEN_INFRA`, `green-app.log` подтверждает `Passed!`.
- **Форматирование, стиль и diff:**
  - `dotnet tool restore` → `exit=0` (`tool-restore.log`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`format-style.log`)
  - `dotnet csharpier format .` → `exit=0` (`csharpier.log`)
  - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → `exit=0` (`check-style.log`)
  - `git diff --check` → `exit=0` (`diff-check.log`)
- **Сборка Release:**
  - `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` → `exit=0`, `elapsed=4.24s` (`build.log`)
- **Параллельные полные unit-прогоны (`--no-build`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `System.Diagnostics.Process`):**
  - `UNIT_INFRA status=PASS passed=2799/2799 failed=0 skipped=0 elapsed=156.03s exit=0` (`.artifacts/APP-MES-08C-REPLAY-C1/infra.trx`)
  - `UNIT_APP status=PASS passed=1103/1103 failed=0 skipped=0 elapsed=2.03s exit=0` (`.artifacts/APP-MES-08C-REPLAY-C1/app.trx`)
  - Общее wall-clock время параллельного прогона: `158.17s`.

---

## Ограничения и заметки

- Интеграционные тесты и живая PostgreSQL не запускались; клиентские GET read-paths не изменялись.
- SQL-проверки используют Npgsql `ToQueryString()` без подключения к серверу; `TransactionalEfSession` моделирует транзакционную границу `EfUnitOfWork` в памяти.
- Внешние вызовы Context7/веб-документации в C1 не требовались.
- Черновик Codex под `.artifacts/codex-8c-audit/` не затрагивался.

---

## Очистка и остановка

- Удалены заменённые файлы промежуточных попыток GREEN: `green-attempt1.trx`/`green-attempt1.log` и `green-prev.trx`/`green-prev.log`.
- Сохранены все финальные логи и TRX под `.artifacts/APP-MES-08C-REPLAY-C1/`, а также без изменений `.artifacts/APP-MES-08C-REPLAY/` и отчёт первого прогона.
- Ошибок очистки нет.
- **Подтверждаю:** все команды и записи по задаче `APP-MES-08C-REPLAY-C1` полностью остановлены перед публикацией `RESULT`.
