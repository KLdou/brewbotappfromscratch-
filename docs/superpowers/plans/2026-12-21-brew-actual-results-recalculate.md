# APP-MES-08C-RECALC · Явная команда расчёта и сохранения ActualResult

База `c91b31df6618de7ac76fe6e1b7dd6be5cc22b177`, `feat/application`, первичная рабочая копия.
[План 8C §§2–3](2026-12-15-brew-actual-results.md),
[спецификация 8A–8C](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[WRITE](2026-12-21-brew-actual-results-write.md),
[схема](../../architecture/schema/modules/06-brewing.md),
`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md` и
[политика целевых интеграций](../../decisions/2026-10-11-targeted-integration-tests.md).
Исполнитель Antigravity, без коммита.

Цель: дать владельцу явную идемпотентную команду расчёта и атомарного сохранения нового фактического результата `ActualResult` с переиспользованием существующего `IBrewActualResultWriter.StageAsync`, аудитом связей созданных поправок и расчёта, верифицируемым replay по неизменяемым историческим фактам, атомарным обновлением `BrewSession.CurrentCalculationId` и единственным продвижением `BrewSession.ConcurrencyVersion`.
Не подключать автоматические триггеры в существующих репозиториях записи (это следующий шаг) и не добавлять клиентские GET-запросы MES-09 (это финальный шаг 8C).

## 1. Разрешённые файлы

Под `server/src/BrewBotApp.Application/BrewMeasurements/`:
- `Commands/IBrewActualResultCommands.cs`
- `Commands/BrewActualResultCommands.cs`
- `Commands/BrewActualResultHash.cs`
- `BrewActualResultValidation.cs`
- `IBrewActualResultWriteRepository.cs`
- `Models/Commands/RecalculateBrewActualResultCommand.cs`
- `Models/Commands/PreparedRecalculateBrewActualResult.cs`
- `Models/Results/BrewActualResultCommandResult.cs`

Под `server/src/BrewBotApp.Infrastructure/`:
- `DependencyInjection.cs`
- `Repositories/BrewActualResultWriteRepository.cs`
- `Repositories/BrewActualResultWriteRepository.Projections.cs`
- `Repositories/BrewActualResultWriteRepository.Replay.cs`
- `Repositories/BrewActualResultAuditSnapshots.cs`

Тесты:
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/`:
  - `BrewActualResultCommandsTests.cs`
  - `BrewActualResultHashTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/`:
  - `BrewActualResultCommandWriteTests.cs`
  - `BrewActualResultCommandReplayTests.cs`
  - `BrewActualResultCommandSqlTests.cs`
  - `BrewActualResultCommandTransactionTests.cs`
  - `BrewActualResultCommandRegistrationTests.cs`
  - `BrewActualResultCommandTestData.cs`
  - `BrewActualResultCommandTestSession.cs`

Документация и отчёт:
- `docs/agent-tools/README.md`
- `docs/agent-tools/measurements/actual-results.md`
- `docs/superpowers/reports/2026-12-21-brew-actual-results-recalculate-antigravity.md`
- Временные свидетельства строго в `.artifacts/APP-MES-08C-RECALC/`.

**Исключения:** не изменять `BrewActualResultWriter*.cs`, `BrewActualResultCalculator*.cs`, `BrewMeasurementWriteRepository*.cs`, `BrewSession*WriteRepository*.cs`, схему/миграции, GET-запросы, существующие тесты, `EfUnitOfWork`, `BrewBotDbContext`, `.agent-exchange/mailbox.json`, `ExternalReview/` и любые несвязанные файлы.

## 2. Наблюдаемый контракт

- `IBrewActualResultCommands.RecalculateAsync(RecalculateBrewActualResultCommand command, CancellationToken cancellationToken = default)` → `Task<CommandResult<BrewActualResultCommandResult>>`.
- Отмена (`ThrowIfCancellationRequested`) и `ICommandAccessService.CheckMutationAccess` выполняются **до** валидации и replay (`viewer` → `PermissionDenied`, `Field = null`). `UserId` берётся строго из доверенного контекста; команда не принимает результаты, поправки, границы кипячения или `UserId` от клиента.
- `RecalculateBrewActualResultCommand(string IdempotencyKey, Guid BrewSessionId, long ExpectedSessionConcurrencyVersion)`:
  - `IdempotencyKey`: `Trim()`, `1..256` байт UTF-8, без `\0` (переиспользовать `BrewMeasurementWriteValidation` / `BrewSessionValidation`).
  - `BrewSessionId`: не пустой GUID (`InvalidRequest`, `"BrewSessionId"`).
  - `ExpectedSessionConcurrencyVersion`: `>= 1` (`InvalidRequest`, `"ExpectedSessionConcurrencyVersion"`).
- Request hash (`BrewActualResultHash.ComputeRecalculateHash`):
  - Бинарная big-endian кодировка: строки с `Int32` длиной UTF-8, GUID в нижнем регистре `"D"`, `Int64` big-endian; без `IdempotencyKey`.
  - Префикс `"brew-actual-result-recalculate:v1"`, `BrewSessionId`, `ExpectedSessionConcurrencyVersion`.
  - Независимый контрольный вектор: `BrewSessionId = 00000000-0000-0000-0000-000000000001`, `ExpectedSessionConcurrencyVersion = 7L` → **85 байт**, SHA-256 `c92ca27ae8293a0945bc69ff2334433aa771333cf75402acb9779622ecc836b4`.
- `BrewActualResultCommandResult`:
  - `Guid BrewSessionId`
  - `long SessionConcurrencyVersion`
  - `Guid OperationId`
  - `DateTimeOffset CommittedAt`
  - `bool WasReplayed`
  - `Guid CalculationId`
  - `Guid? PreviousCalculationId`
  - `BrewActualResultSnapshot Snapshot`
  - `IReadOnlyList<Guid> CreatedCorrectionIds`
- 30-минутное подтверждение не требуется (аддитивный пересчёт с полным сохранением истории).

## 3. Транзакция, 3-фазный flush, аудит и replay

- Dirty `ChangeTracker` guard (`BeginCleanTransactionAsync`, бросает `InvalidOperationException` при наличии несохранённых изменений до начала транзакции).
- Порядок блокировок: `InventoryWriteLocks.AcquireIdempotencyLockAsync` → поиск `(ownerId, idempotencyKey)` в `DomainOperationRow` → только для новой записи `BrewSessionWriteLocks.AcquireOwnerSessionLockAsync`.
- Свежая загрузка сессии: отцепить только устаревший `Unchanged` экземпляр `BrewSessionRow` для `(ownerId, brewSessionId)` (без `ChangeTracker.Clear()`).
- Проверки сессии: отсутствует/чужая → `NotFound("BrewSessionId")`; архив или `Cancelled` → `Conflict("BrewSessionId")`; неизвестный статус → `InvalidData("Status")`; `BrewPlanId == Guid.Empty || PlanRevisionId == Guid.Empty` → `InvalidData("BrewPlanId")`; `ConcurrencyVersion < 1` → `InvalidData("SessionConcurrencyVersion")`; `ConcurrencyVersion == long.MaxValue || ConcurrencyVersion != ExpectedSessionConcurrencyVersion` → `Conflict("ExpectedSessionConcurrencyVersion")`.
- `now = BrewSessionValidation.NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow())`; `nextSessionVersion = checked(session.ConcurrencyVersion + 1L)`; `previousCalculationId = session.CurrentCalculationId`.
- **Фаза 1 flush** (единственное продвижение версии сессии с сохранением прежнего `CurrentCalculationId`, чтобы `IBrewActualResultWriter.StageAsync` мог прочитать предпочтения предыдущего расчёта):
  - `session.UpdatedAt = now`; пометить `UpdatedAt` изменённым если tracked (либо продвинуть `ConcurrencyVersion` если detached в тестовом двойнике без прикреплённого `BrewBotDbContext`); `await this.unitOfWork.SaveChangesAsync(cancellationToken)`.
- **Staging расчёта через `IBrewActualResultWriter.StageAsync`:**
  - Передать `new BrewActualResultWriteContext(ownerId, session.Id, nextSessionVersion, now, OperationCreatedCorrectionIdsByRevisionId: null)`.
  - При ошибке: `await transaction.RollbackCleanAsync(cancellationToken)` и вернуть ошибку без изменений.
- **Фаза 2 flush** (сохранить расчёт, входы, созданные поправки, операцию, событие и аудиты **до** установки `session.CurrentCalculationId` для соблюдения FK `brew_session.current_calculation_id -> brew_calculation.id`):
  - `DomainOperationRow`: `Kind = "BrewActualResultRecalculate"`, `Status = Committed`, `TargetSessionId = session.Id`, `CommittedAt = now`, все 4 колонки подтверждения `null`.
  - `BrewEventRow`: `Kind = "ActualResultCalculated"`, `OccurredAt = now`, `CreatedAt = now`, непустое `Description` со ссылкой на `CalculationId`.
  - Основной `DomainAuditRow`: `EntityKind = "BrewCalculation"`, `EntityId = receipt.CalculationId`, `Action = "BrewActualResultRecalculate"`, `CreatedAt = now`, `Details` (`schemaVersion = 1`: `brewSessionId`, `expectedSessionConcurrencyVersion`, `sessionConcurrencyVersion`, `calculationId`, `previousCalculationId`, `createdCorrectionCount`, `createdCorrectionIds`, `committedAt` и неизменяемые метаданные снимка для верификации replay).
  - Связь `DomainAuditRow` на каждую созданную поправку из `receipt.CreatedCorrectionIds`: `EntityKind = "MeasurementCorrection"`, `EntityId = corrId`, `Action = "Created"`, `Details = null`, те же `UserId`, `OperationId`, `CreatedAt = now` (0 связей при пустом списке).
  - `await this.unitOfWork.SaveChangesAsync(cancellationToken)`.
- **Фаза 3 flush** (обновить `session.CurrentCalculationId` **без** второго продвижения `ConcurrencyVersion`):
  - `session.CurrentCalculationId = receipt.CalculationId`;
  - `using var suppressed = this.dbContext.SuppressConcurrencyVersionAdvance(); await this.unitOfWork.SaveChangesAsync(cancellationToken);`
- **Commit:** `await transaction.CommitAsync(cancellationToken)`.
- **Обработка сбоев:** перехват `DbUpdateConcurrencyException` → `Conflict("ExpectedSessionConcurrencyVersion")`, `PostgresException(SqlState=23505, ConstraintName="uq_domain_operation_idempotency")` → `Conflict("IdempotencyKey")`; несвязанные исключения не скрывать; освобождать `audit.Details` при сбое; откат при отмене и ошибках.
- **Replay** (только idempotency-блокировка, **без** чтения живой `BrewSessionRow`, текущих выборов, шага кипячения или расходов):
  - Сверить `DomainOperationRow`: `Status == Committed`, `Kind == "BrewActualResultRecalculate"`, `RequestHash`, `TargetSessionId == BrewSessionId` (иначе `Conflict("IdempotencyKey")`); `CommittedAt != null`, `ExpectedSessionConcurrencyVersion != long.MaxValue`, все 4 колонки подтверждения `null` через редактированную проекцию без выборки байтов digest (иначе `InvalidData("IdempotencyKey")`).
  - Загрузить все `DomainAuditRow` по `(ownerId, operationId)` без фильтра по `EntityKind`/`Action` (чтобы отловить дубли и лишние строки); освобождать каждый `JsonDocument` в `finally` (включая ошибки).
  - Проверить точное множество аудита: ровно 1 основной `DomainAuditRow` (`EntityKind == "BrewCalculation"`, `Action == "BrewActualResultRecalculate"`, `CreatedAt == committedAt`, `schemaVersion == 1`) + точная биекция `createdCorrectionCount` связей (`EntityKind == "MeasurementCorrection"`, `Action == "Created"`, `Details == null`, `CreatedAt == committedAt`), совпадающая с `createdCorrectionIds` без пропусков, дублей и лишних строк.
  - Проверить неизменяемый граф в БД для `(ownerId, calculationId)`:
    - `BrewCalculationRow` (`Scope == "ActualResult"`, `BrewSessionId == command.BrewSessionId`, `SessionVersion == expected + 1`, `CreatedAt == committedAt`).
    - Пакетная проекция `CalculationMeasurementInputRow` (с `MeasurementRevisionRow` для `MeasurementId` и `MeasurementCorrectionRow` для проверки владения/существования/полей) и `CalculationUsageInputRow` (с `BrewUsageRevisionRow` для `UsageId`); каждая `createdCorrectionId` существует в `MeasurementCorrectionRow` для `(ownerId, sessionId)` с `CreatedAt == committedAt`.
    - Восстановить `BrewActualResultCommandResult` напрямую из проверенной `BrewCalculationRow`, её неизменяемых строк входов, `previousCalculationId` и `createdCorrectionIds` из аудита с `WasReplayed = true`, `OperationId`, `CommittedAt`. Любое несоответствие/повреждение → `InvalidData("IdempotencyKey")` с `RollbackCleanAsync` и нулём записей.
    - Replay обязан работать после последующего пересчёта (`CurrentCalculationId` сменился), изменения замеров/ролей/шагов/расходов и отмены/архивирования сессии.
- **DI (`DependencyInjection.cs`):**
  - `AddBrewBotApplication`: `services.AddScoped<IBrewActualResultCommands, BrewActualResultCommands>();`
  - `AddBrewBotPersistence`: `services.AddScoped<IBrewActualResultWriteRepository, BrewActualResultWriteRepository>();`
- **Каталог инструментов:** создать `docs/agent-tools/measurements/actual-results.md` (`brew_actual_result_recalculate`) и добавить строку в `docs/agent-tools/README.md`; явно указать, что автоматические триггеры, GET-чтения MES-09, HTTP API и runtime AI-адаптер ещё не реализованы.

## 4. Обязательные сценарии и проверки

1. Отмена, проверка доступа/viewer (`PermissionDenied` до валидации и replay), валидация всех полей (включая многобайтный ключ 256/257 UTF-8 байт, `\0`, пустой GUID, версию `<= 0`), независимый 85-байтный SHA-256 вектор `c92ca27ae8293a0945bc69ff2334433aa771333cf75402acb9779622ecc836b4`, чувствительность к каждому полю и инвариантность к `IdempotencyKey`.
2. Положительный end-to-end пересчёт с настоящими `BrewActualResultWriter` и `BrewActualResultCalculator` (1.050 SG OG, 1.010 SG FG, 1.050 SG PreBoilGravity, 20 L PostBoilVolume, 30 g WholeLeaf 12% AA 60 мин → 5.32% ABV, 41.52 IBU, 20000 ml, 4 созданные поправки + 4 связи аудита `MeasurementCorrection` + 1 аудит `BrewCalculation` + `BrewEventRow("ActualResultCalculated")`, обновлён `CurrentCalculationId`, одно продвижение `SessionConcurrencyVersion`).
3. Второй пересчёт с новым ключом и версией `V + 1`: предыдущий расчёт сохранён в истории, предпочтения прежних поправок переиспользованы (`CreatedCorrectionIds` пуст, 0 связей поправок), `CurrentCalculationId` указывает на новый `CalculationId`, версия `V + 2`.
4. Частичные/пустые факты (без замеров/шага кипячения) → валидный `ActualResult` с nullable метриками, `MissingInputCodes` и пустым `CreatedCorrectionIds`.
5. Отказы, владение, жизненный цикл: чужая/отсутствующая сессия (`NotFound`), `Cancelled`/архив (`Conflict`), допустимы `Brewing`/`Fermenting`/`Packaging`/`Completed`, несовпадение версии / `long.MaxValue` (`Conflict`), ошибка `StageAsync` чисто откатывает Фазу 1 (`RollbackCleanAsync`, 0 commit).
6. Replay после следующего пересчёта, мутаций замеров/шага и отмены/архивации сессии: только idempotency-блокировка, возвращает исходные ID и `Snapshot` с `WasReplayed = true`; отказы при ином намерении/незавершённой операции (`Conflict`), непустых колонках подтверждения / отсутствии или дубле аудита / лишней или потерянной связи поправки / неизвестной `schemaVersion` / подмене строк расчёта или входов (`InvalidData("IdempotencyKey")`), `JsonDocument` освобождается и при ошибках.
7. `EfUnitOfWork` + реальный `BrewBotDbContext`: dirty tracker guard, целевое отцепление устаревшего `Unchanged` `BrewSessionRow` без `ChangeTracker.Clear()`, порядок 3-фазного flush (Фаза 1 продвигает версию один раз при прежнем `CurrentCalculationId` → Фаза 2 вставляет граф расчёта → Фаза 3 меняет `CurrentCalculationId` под `SuppressConcurrencyVersionAdvance()`, итого **ровно одно** продвижение версии даже при `UpdatedAt == now`), откат при сбое между фазами, `DbUpdateConcurrencyException`, `uq_domain_operation_idempotency`, несвязанное исключение не скрыто, откат при отмене.
8. Npgsql `.ToQueryString()` для всех проекций репозитория (составные ключи владельца, узкие проекции, без байтов digest, без N+1).
9. DI-тесты (`ValidateScopes = true, ValidateOnBuild = true`, раздельно и совместно с `AddBrewBotApplication`).

Строгий TDD: минимальный scaffold для компиляции → поведенческий RED (`red.trx`, `red-app.trx`) → реализация → целевой GREEN (`green.trx`, `green-app.trx`) → стиль, форматирование, diff-check, единая сборка `Release -m` → параллельные полные `Infrastructure.Tests` и `Application.Tests` через `System.Diagnostics.Process` (`--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `infra.trx`, `app.trx`).

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
$app = 'server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultCommand" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test $app -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultCommand|FullyQualifiedName~BrewActualResultHash" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
git diff --check
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $infra -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test $app -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Клиентские GET-пути и схема БД не затрагиваются; интеграционных запусков PostgreSQL нет. Сохранить логи и TRX в `.artifacts/APP-MES-08C-RECALC/` до приёмки.
Остановить все команды и записи, вернуть краткий статус, Task ID, абсолютный путь к отчёту, однострочные сводки по тестовым прогонам и подтверждение остановки всех команд и записей. Не изменять `.agent-exchange/mailbox.json` и не делать `git commit`/`push`/`merge`.
