# APP-MES-08C-AUDIT — Отчёт исполнителя (Antigravity/Gemini)

- **Task ID:** `APP-MES-08C-AUDIT`
- **Session ID:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Branch / HEAD:** `feat/application` / `a8c535b529425fa46150146fc8fd5aaeee6e7dba` (HEAD, индекс и коммиты не изменялись)
- **План:** [`docs/superpowers/plans/2026-12-21-brew-measurement-selection-audit.md`](../plans/2026-12-21-brew-measurement-selection-audit.md)
- **Evidence:** `.artifacts/APP-MES-08C-AUDIT/`
- **CPU / Concurrency:** `16` логических процессоров; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

---

## Выполненные изменения (§1–2 плана)

### §1. Независимая привязка поправок и аудит `schemaVersion = 2`
- Создан `BrewMeasurementCorrectionAuditLinks.cs`: формирует по одной неизменяемой записи `DomainAuditRow` на каждую **фактически вставляемую** строку `MeasurementCorrectionRow` (`UserId`, `OperationId`, `CreatedAt`, `EntityKind = "MeasurementCorrection"`, `EntityId = corrRow.Id`, `Action = "Created"`, `Details = null`). При нуле поправок пустая связь не создаётся. `BrewEvent.Metadata` не используется.
- Обновлён `BrewMeasurementSelectionAuditSnapshots.cs`:
  - новые `ChangeSelection` и `Correct` пишут основной аудит `BrewMeasurement` со `schemaVersion = 2` и обязательным целым `createdCorrectionCount` (`0..2`, передаётся из `correctionRows.Count`, проверяется на точное совпадение с `result.Corrections.Count`);
  - парсеры `TryParseSelectionAudit` и `TryParseCorrectionAudit` принимают `schemaVersion = 1` (без `createdCorrectionCount`) и `schemaVersion = 2` (с обязательным `createdCorrectionCount == corrections.Count`). `v1` со связями/новым счётчиком и неизвестные версии отклоняются.
- Обновлены `BrewMeasurementWriteRepository.Selections.cs` и `.Corrections.cs`: передают фактический `correctionRows.Count` (и `1` для `Correct`) и вставляют связи `MeasurementCorrection` в той же транзакции (один event, прежний порядок блокировок, одно продвижение версии).

### §2. Сопоставление исторических фактов для `v1` и `v2` (без чтения live-состояния)
- В `BrewMeasurementWriteRepository.Projections.cs` добавлены 4 новые узкие `AsNoTracking()` проекции (прежние проекции `Record`/`Revise` и legacy 8A не изменялись):
  1. `BuildOperationAuditsQueryable` — все записи `DomainAuditRow` по `(ownerId, operationId)` **без** фильтрации по `EntityKind`/`Action`/`EntityId` до сверки (все `JsonDocument` освобождаются в `finally`).
  2. `BuildOperationConfirmationEvidenceQueryable` — признаки и значения подтверждения на `DomainOperationRow` (`ConfirmedPreviewHash`, `ConfirmedAt`, `HasConfirmationSourceMessageId`, `HasEmptyConfirmationSourceMessageId`, `HasConfirmationCallbackDigest`, `HasValidConfirmationCallbackDigestLength`) без проекции GUID сообщения, байтов digest или обычного `SourceMessageId`.
  3. `BuildHistoricalRevisionsBatchQueryable` — пакетный `LEFT JOIN` `MeasurementRevisionRow` и `BrewMeasurementRow` по `(ownerId, sessionId, revisionIds)` без `CurrentRevisionId`.
  4. `BuildHistoricalCorrectionsBatchQueryable` — пакетная выборка `MeasurementCorrectionRow` по `(ownerId, sessionId, correctionIds)` без сортировки по дате/ID.
- Создан `BrewMeasurementWriteRepository.SelectionHistory.cs`, к которому делегирует `BrewMeasurementWriteRepository.SelectionReplay.cs`:
  - точная партиция аудита (ровно 1 главный `BrewMeasurement` + точная биекция связей `MeasurementCorrection`/`Created`/`Details=null`/`CreatedAt == CommittedAt` для `v2`, либо строго `0` связей для `v1`);
  - строгая проверка свидетельства подтверждения на `domain_operation` **без** исключения старой `Revise` (для подтверждённой замены/снятия: совпадающий `ConfirmedPreviewHash`, `ConfirmedAt <= CommittedAt`, ровно один источник — непустой `ConfirmationSourceMessageId` либо 32-байтовый `ConfirmationCallbackDigest`; для первого `Set` и `Correct`: все 4 поля пусты; обычный `SourceMessageId` независим);
  - пакетная проверка всех исторических ревизий (включая `OriginalExtractRevisionId`, владельца/сессию/замер, `RevisionNumber > 0`, `!IsVoid`, полное совпадение снимков `PreviousSelection`/`CurrentSelection` и `MeasurementKind`);
  - пакетная проверка всех `MeasurementCorrectionRow` без пропусков `nullable`, точные десятичные значения, UTC `CreatedAt == CommittedAt`;
  - семантические инварианты даже при одинаковом искажении JSON и строки (`Volume → ml`, `Hydrometer → SG`, `Refractometer BeforeAlcohol → Brix`, `AlcoholPresent → SG` с обязательными OG ID/Brix, отсутствие OG-зависимости у прочих, `Unavailable` с причиной и без значения/единицы; для `Set OG` с 2 поправками — точный порядок и совместимая зависимая FG; для `Clear OG` с 1 поправкой — зависимая FG строго `Unavailable` без OG ID/Brix).
  - При любом нарушении → `InvalidData(IdempotencyKey)` без записи, flush, commit и блокировки сессии; при ином намерении → `Conflict(IdempotencyKey)`.
- **Граница исторической совместимости `v1`:** без связей `MeasurementCorrection` невозможно доказать отсутствие потери необязательной второй поправки или подмены на идентичную строку с той же датой; история не переписывается.
- Обновлена карточка [`docs/agent-tools/measurements/selection-and-corrections.md`](../../agent-tools/measurements/selection-and-corrections.md).

---

## Изменённые и добавленные файлы

Строго в рамках allowlist (`Application`, DTO, preview, request hash, формулы, DI, UoW, схема, GET, API и `Record`/`Revise` не изменялись):
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementCorrectionAuditLinks.cs` (новый)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementSelectionAuditSnapshots.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Projections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.SelectionHistory.cs` (новый)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.SelectionReplay.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Selections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Corrections.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionHistoryTests.cs` (новый, **5** `[Fact]`)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- `docs/agent-tools/measurements/selection-and-corrections.md`
- `docs/superpowers/reports/2026-12-21-brew-measurement-selection-audit-antigravity.md`

Черновик Codex под `.artifacts/codex-8c-roles/` не затрагивался.

---

## Команды и результаты проверок

- `git rev-parse HEAD` → `a8c535b529425fa46150146fc8fd5aaeee6e7dba` (`feat/application`)
- `[Environment]::ProcessorCount` → `16`
- `dotnet restore server/BrewBotApp.slnx --locked-mode` → `exit=0` (`restore.log`)
- **RED (до правки рабочего кода):**
  - `RED_INFRA status=FAIL passed=63/68 failed=5 skipped=0 elapsed=23.77s exit=1` (`.artifacts/APP-MES-08C-AUDIT/red.trx`)
  - Все 5 новых `[Fact]` в `BrewMeasurementWriteSelectionHistoryTests.cs` упали поведенчески (старая `schemaVersion=1`, отсутствие связей, пропуск порчи `v1`/семантики/пустого подтверждения).
  - Независимые старые `v1` эталоны (`ChangeSelection` `21.45 L → 21450 ml` и `Correct`) используют Python SHA-256 хеши (`7043d776abd3c37d2ec7c8b9d8fbed446eb996d594131b457bd7466c8bd461f8` и `aecd35f7e355d7a323e2a908a67327f60995ebcac26b3a3fd9433cbd3270b827`), сверенные с `BrewMeasurementSelectionHash`.
- **GREEN (после реализации):**
  - Первая попытка `GREEN_INFRA` (`66/68`): в 2 тестах забыт `uow.ResetCounters();` перед проверками `SaveCalls == 0`. После добавления `ResetCounters();`:
  - `GREEN_INFRA status=PASS passed=68/68 failed=0 skipped=0 elapsed=23.33s exit=0` (`.artifacts/APP-MES-08C-AUDIT/green.trx`)
- **Форматирование, стиль и diff:**
  - `dotnet tool restore` → `exit=0` (`tool-restore.log`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`format-style.log`)
  - `dotnet csharpier format .` → `exit=0` (`csharpier.log`)
  - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → `exit=0` (`check-style.log`)
  - `git diff --check` → `exit=0` (`diff-check.log`)
- **Сборка Release:**
  - `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` → `exit=0`, `elapsed=7.21s` (`build.log`)
- **Параллельные полные unit-прогоны (`--no-build`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `System.Diagnostics.Process` с явным перехватом exit code и stdout/stderr):**
  - `UNIT_INFRA status=PASS passed=2804/2804 failed=0 skipped=0 elapsed=152.62s exit=0` (`.artifacts/APP-MES-08C-AUDIT/infra.trx`)
  - `UNIT_APP status=PASS passed=1103/1103 failed=0 skipped=0 elapsed=2.49s exit=0` (`.artifacts/APP-MES-08C-AUDIT/app.trx`)
  - Общее wall-clock время параллельного прогона: `154.52s`.

---

## Ограничения и доказательная база

- Интеграционные тесты и живая PostgreSQL не запускались (клиентские GET read-paths не изменялись).
- Тесты `BrewMeasurementWriteSqlTranslationTests` подтверждают трансляцию LINQ в PostgreSQL SQL через Npgsql `ToQueryString()` без подключения к серверу; `TransactionalEfSession` моделирует атомарность и rollback `EfUnitOfWork` в памяти без исполнения SQL на PostgreSQL.
- Внешние запросы к Context7/документации библиотек в этом шаге не требовались.

---

## Очистка и остановка

- Удалены промежуточные файлы `green-prev.trx`, `green-prev.log`, `red-format.log`.
- Сохранены все финальные логи и TRX под `.artifacts/APP-MES-08C-AUDIT/`.
- Ошибок очистки нет.
- **Подтверждаю:** все команды и записи по задаче `APP-MES-08C-AUDIT` полностью остановлены перед публикацией `RESULT`.
