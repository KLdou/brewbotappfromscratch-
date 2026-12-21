# APP-MES-08C-REPLAY — Отчёт исполнителя (Antigravity/Gemini)

- **Task ID:** `APP-MES-08C-REPLAY`
- **Session ID:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Branch / HEAD:** `feat/application` / `62a89d5f612bd4d8f1b9ee1527febe7a3402f985` (HEAD, индекс и коммиты не изменялись)
- **План:** [`docs/superpowers/plans/2026-12-21-brew-measurement-replay.md`](../plans/2026-12-21-brew-measurement-replay.md)
- **Evidence:** `.artifacts/APP-MES-08C-REPLAY/`
- **CPU / Concurrency:** `16` логических процессоров; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

---

## Выполненные изменения (§1–2 плана)

### §1. Проверка replay `Record` и `Revise` по неизменяемой истории и свидетельству подтверждения
- В `BrewMeasurementWriteRepository.Projections.cs` добавлена узкая `AsNoTracking()` проекция `BuildCommittedOperationHistoryQueryable` (общего `BuildExistingOperationQueryable` / `ExistingMeasurementOperationProjection` для всех четырёх путей не изменялась; `SelectionReplay.cs` не затрагивался):
  - `MeasurementRevisionRow` JOIN `DomainOperationRow` по `(UserId, OperationId)`;
  - `LEFT JOIN` с `BrewMeasurementRow` по `(UserId, BrewSessionId, MeasurementId)` — чтобы дубликат ревизии с чужой/отсутствующей ссылкой на замер всё равно попадал в выборку `.Take(2)` и отвергался как неоднозначный;
  - проецируются только нужные поля (`MeasurementKind`, все поля `BrewObservationSnapshot`, `Id`, `BrewSessionId`, `MeasurementId`, `RevisionNumber`, `OperationId`, `CreatedAt`, `IsVoid`, `ConfirmedPreviewHash`, `ConfirmedAt`, `op.ConfirmationSourceMessageId != null`, `op.ConfirmationSourceMessageId == Guid.Empty`, `op.ConfirmationCallbackDigest != null`, `op.ConfirmationCallbackDigest != null && op.ConfirmationCallbackDigest.Length == 32`).
  - Не читаются `CurrentRevisionId`, `BrewSessionRow`, `BrewMeasurementSelectionRow`, `MeasurementDeviceRow`, `UserSettingsRow`, `IBrewMeasurementConfirmationContext` и `DomainOperationRow.SourceMessageId` (не путается с `ConfirmationSourceMessageId`).
- В новом файле `BrewMeasurementWriteRepository.History.cs` реализована `ValidateReplayHistoryAndConfirmationAsync` (вызывается из `LoadAndParseMeasurementAuditAsync` в `BrewMeasurementWriteRepository.cs` внутри той же чистой транзакции с `RollbackCleanAsync`):
  - уникальность `.Take(2)` → `rows.Count == 1`;
  - наличие owned `BrewMeasurementRow` в той же сессии, совпадение `OperationId`, `BrewSessionId`, `MeasurementId`, `RevisionId`, `RevisionNumber`, `CreatedAt.ToUniversalTime() == committedAt.ToUniversalTime()`, `!IsVoid`;
  - полное сравнение `BrewObservationSnapshot` (включая `MeasurementKind` из `BrewMeasurementRow`, а не из JSON) через существующий `AreSnapshotsEqual`;
  - проверка согласованности свидетельства подтверждения:
    - неподтверждённая операция: все 4 поля (`ConfirmedPreviewHash`, `ConfirmedAt`, `ConfirmationSourceMessageId`, `ConfirmationCallbackDigest`) обязаны быть `null` (обычный `SourceMessageId` не мешает);
    - подтверждённая `Revise`: либо все 4 поля пусты (совместимость legacy 8A до `563514c` при обязательном совпадающем `confirmedPreviewHash` в аудите без достраивания свидетельства), либо полное согласованное свидетельство (`ConfirmedPreviewHash` совпадает с командой, `ConfirmedAt <= committedAt`, ровно один источник: непустой `ConfirmationSourceMessageId` либо `ConfirmationCallbackDigest` длиной `32` байта).
  - Любое нарушение → `InvalidData(IdempotencyKey)` без записей, flush и commit.
- **Граница исторической совместимости (ограничение):** без отдельного маркера схемы нельзя отличить неизменённую историческую подтверждённую строку `Revise` 8A (до `563514c`) от строки, в которой все четыре колонки подтверждения были обнулены позднее.
- **Неизменяемый синтетический эталон 8A (`a6ef7a0`):** в `BrewMeasurementWriteHistoryTests.cs` зафиксирован буквальный `ReviseBrewMeasurementCommand`, буквальный JSON аудита, `DomainOperationRow` (все 4 колонки подтверждения `null`), `BrewMeasurementRow` (с `CurrentRevisionId`, указывающим на другую ревизию) и `MeasurementRevisionRow` R2; `requestHash` `ad8aea6cbf56843f98a760d77f92c3b002d7ec70c41e50fc001da3f423278359` вычислен независимо на Python напрямую по бинарному формату `BrewMeasurementRevise:v1` из коммита `a6ef7a0`. В `HistoryTestUnitOfWork` `DomainAuditRow.Details` пересоздаётся (`JsonDocument.Parse`) на каждое чтение, чтобы `Dispose()` в `finally` не влиял на повторные чтения.

### §2. Целостность следующего номера ревизии и обработка `uq_measurement_revision_revision`
- В `BrewMeasurementWriteRepository.Projections.cs` добавлена `BuildHasLaterMeasurementRevisionQueryable` (`AsNoTracking()`, `UserId == ownerId && BrewSessionId == sessionId && MeasurementId == measurementId && RevisionNumber > currentRevisionNumber`, без исключения `IsVoid`, включая пропуски номеров).
- В `BrewMeasurementWriteRepository.Revisions.cs` проверка выполняется под lock после прямых проверок цели (приоритет `Conflict(ExpectedCurrentRevisionId)`, `void` и `int.MaxValue` сохранены), до preview и записи → `InvalidData(CurrentRevisionId)` с чистым rollback, без перескока на `max + 1`.
- В `BrewMeasurementWriteRepository.cs` (`CommitTwoPhaseMeasurementRevisionAsync`) добавлена обработка `DbUpdateException` с `PostgresException` (`SqlState == PostgresErrorCodes.UniqueViolation`, `ConstraintName == "uq_measurement_revision_revision"`) → `InvalidData(CurrentRevisionId)` без чистого rollback после flush (откат выполняет `await using var transaction`). `uq_domain_operation_idempotency`, `DbUpdateConcurrencyException`, отмена и прочие ошибки не маскируются.

### Карточка и SQL-тесты
- Обновлена карточка [`docs/agent-tools/measurements/record-and-revise.md`](../../agent-tools/measurements/record-and-revise.md).
- В `BrewMeasurementWriteSqlTranslationTests.cs` добавлены проверки Npgsql `ToQueryString()` (без подключения к БД) для `BuildCommittedOperationHistoryQueryable` (`measurement_revision`, `brew_measurement`, `domain_operation`, `LEFT JOIN`, ключи, колонки `confirmation_*`, `length(`, `= 32`, `00000000-0000-0000-0000-000000000000`, отсутствие `current_revision_id`, не-префиксированного `source_message_id`, `brew_measurement_selection`, `user_settings`, `measurement_device`) и `BuildHasLaterMeasurementRevisionQueryable` (включая `revision_number >` и отсутствие фильтра `is_void`).

---

## Изменённые и добавленные файлы

Строго в рамках allowlist:
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Projections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.History.cs` (новый)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoryTests.cs` (новый)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- `docs/agent-tools/measurements/record-and-revise.md`
- `docs/superpowers/reports/2026-12-21-brew-measurement-replay-antigravity.md`

Принятые в `CONFIRM-C1` тесты `BrewMeasurementWriteDependencyTests.cs`, формат preview v3 и черновик Codex под `.artifacts/codex-8c-audit/` не изменялись.

---

## Команды и результаты проверок

- `git rev-parse HEAD` → `62a89d5f612bd4d8f1b9ee1527febe7a3402f985` (`feat/application`)
- `[Environment]::ProcessorCount` → `16`
- `dotnet restore server/BrewBotApp.slnx --locked-mode` → `exit=0` (`restore.log`)
- **RED (до правки рабочего кода):**
  - `RED_INFRA status=FAIL passed=58/63 failed=5 skipped=0 elapsed=22.65s exit=1` (`.artifacts/APP-MES-08C-REPLAY/red.trx`)
  - Все 5 ожидаемых поведенческих отказов:
    1. `Record_replay_rejects_missing_duplicate_foreign_session_wrong_operation_and_void_revision`
    2. `Record_replay_rejects_tampered_revision_fields_and_measurement_kind`
    3. `Revise_replay_rejects_missing_revision_and_partial_or_contradictory_confirmation_evidence`
    4. `ReviseAsync_rejects_lagging_CurrentRevisionId_pointer_before_preview_and_write_for_unselected_and_selected_including_void_and_gap`
    5. `ReviseAsync_maps_uq_measurement_revision_revision_UniqueViolation_with_real_EfUnitOfWork_rollback_for_both_phases_without_masking_other_errors`
  - Положительный `Replay_allows_unconfirmed_Record_with_regular_SourceMessageId_and_legacy_8A_confirmed_Revise_witness` прошёл уже на RED (независимо вычисленный Python SHA-256 совпал с `BrewMeasurementRevise:v1`).
- **GREEN (после реализации):**
  - Первая попытка `GREEN_INFRA` (`62/63`): все 6 новых тестов `BrewMeasurementWriteHistoryTests` прошли; в `BrewMeasurementWriteSqlTranslationTests` ожидание строки `octet_length` не совпало с генерацией Npgsql (`length(bytea)`). По официальной документации Npgsql `byte[].Length` транслируется в PostgreSQL `length(bytea)` (эквивалентно `octet_length` для `bytea`). Ожидание уточнено до `length(` + `= 32` + `00000000-0000-0000-0000-000000000000`.
  - `GREEN_INFRA status=PASS passed=63/63 failed=0 skipped=0 elapsed=24.21s exit=0` (`.artifacts/APP-MES-08C-REPLAY/green.trx`)
  - `GREEN_APP status=PASS passed=4/4 failed=0 skipped=0 elapsed=7.79s exit=0` (`.artifacts/APP-MES-08C-REPLAY/green-app.trx`)
- **Форматирование, стиль и diff:**
  - `dotnet tool restore` → `exit=0` (`tool-restore.log`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`format-style.log`)
  - `dotnet csharpier format .` → `exit=0` (`csharpier.log`)
  - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → `exit=0` (`check-style.log`)
  - `git diff --check` → `exit=0` (`diff-check.log`)
- **Сборка Release:**
  - `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` → `exit=0`, `elapsed=22.68s` (`build.log`)
- **Параллельные полные unit-прогоны (`--no-build`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `System.Diagnostics.Process` с явным перехватом exit code и stdout/stderr):**
  - `UNIT_INFRA status=PASS passed=2799/2799 failed=0 skipped=0 elapsed=148.85s exit=0` (`.artifacts/APP-MES-08C-REPLAY/infra.trx`)
  - `UNIT_APP status=PASS passed=1103/1103 failed=0 skipped=0 elapsed=2s exit=0` (`.artifacts/APP-MES-08C-REPLAY/app.trx`)
  - Общее wall-clock время параллельного прогона: `150.91s`.

---

## Ограничения и доказательства

- Интеграционные тесты и живая PostgreSQL не запускались (клиентские GET read-paths не затронуты).
- Тесты `BrewMeasurementWriteSqlTranslationTests` подтверждают трансляцию LINQ в PostgreSQL SQL через Npgsql `ToQueryString` без подключения и исполнения на сервере; тест `uq_measurement_revision_revision` с реальным `EfUnitOfWork` и `FakeEfSession` проверяет ветку обработки `PostgresException` и откат транзакции без реальной записи в PostgreSQL.
- **Context7 MCP:** недоступен в текущей IDE-среде; для уточнения трансляции `byte[].Length` в Npgsql EF Core использован fallback к официальной документации Npgsql через веб-поиск (`npgsql.org`).

---

## Очистка и остановка

- Удалены заменённые файлы первой попытки GREEN: `.artifacts/APP-MES-08C-REPLAY/green-attempt1.log` и `.artifacts/APP-MES-08C-REPLAY/green-attempt1.trx`.
- Все финальные логи и TRX под `.artifacts/APP-MES-08C-REPLAY/` сохранены до приёмки Codex.
- Ошибок очистки нет.
- **Подтверждаю:** все команды и записи по задаче `APP-MES-08C-REPLAY` полностью остановлены перед публикацией `RESULT`.
