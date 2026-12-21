# APP-MES-08C-RECALC — Отчёт о реализации (Antigravity)

- **Task ID:** `APP-MES-08C-RECALC`
- **План:** `docs/superpowers/plans/2026-12-21-brew-actual-results-recalculate.md`
- **Рабочая копия и ветка:** `D:\Projects\brewbotappfromscratch`, ветка `feat/application`, базовый `HEAD` `c91b31df6618de7ac76fe6e1b7dd6be5cc22b177`
- **Исполнитель:** Antigravity/Gemini (без `git commit`, `git push`, `git merge`, без linked worktrees)

## 1. Изменённые и добавленные файлы

Все изменения выполнены строго в пределах allowlist задания:

### Application (`server/src/BrewBotApp.Application/BrewMeasurements/`)
- `Models/Commands/RecalculateBrewActualResultCommand.cs` — входной DTO `(IdempotencyKey, BrewSessionId, ExpectedSessionConcurrencyVersion)` без клиентских результатов, поправок, границ кипячения и `UserId`.
- `Models/Commands/PreparedRecalculateBrewActualResult.cs` — подготовленная команда с `RequestHash`.
- `Models/Results/BrewActualResultCommandResult.cs` — контракт результата команды (`BrewSessionId`, `SessionConcurrencyVersion`, `OperationId`, `CommittedAt`, `WasReplayed`, `CalculationId`, `PreviousCalculationId`, `Snapshot`, `CreatedCorrectionIds`).
- `BrewActualResultValidation.cs` — валидация и нормализация команды (`IdempotencyKey` через `BrewSessionValidation.TryValidateIdempotencyKey`: `Trim()`, `1..256` байт UTF-8, без `\0`; непустой `BrewSessionId`; `ExpectedSessionConcurrencyVersion >= 1`), статусы записи и нормализация UTC до 1 мкс.
- `Commands/BrewActualResultHash.cs` — бинарный big-endian SHA-256 хеш с префиксом `"brew-actual-result-recalculate:v1"`, `BrewSessionId` в `"D"` и `ExpectedSessionConcurrencyVersion` (без `IdempotencyKey`), дающий 85-байтный контрольный вектор `c92ca27ae8293a0945bc69ff2334433aa771333cf75402acb9779622ecc836b4`.
- `IBrewActualResultWriteRepository.cs` — интерфейс репозитория записи.
- `Commands/IBrewActualResultCommands.cs` и `Commands/BrewActualResultCommands.cs` — публичный сервис команд с проверкой отмены (`ThrowIfCancellationRequested`) и `ICommandAccessService.CheckMutationAccess` **до** валидации и replay (`viewer` → `PermissionDenied`, `Field = null`).

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `DependencyInjection.cs` — регистрация `IBrewActualResultCommands -> BrewActualResultCommands` в `AddBrewBotApplication` и `IBrewActualResultWriteRepository -> BrewActualResultWriteRepository` в `AddBrewBotPersistence`.
- `Repositories/BrewActualResultWriteRepository.cs` — транзакция, dirty `ChangeTracker` guard, порядок блокировок (`AcquireIdempotencyLockAsync` → lookup `DomainOperation` → `AcquireOwnerSessionLockAsync`), целевое отцепление устаревшего `Unchanged` `BrewSessionRow` без `ChangeTracker.Clear()`, проверки корня сессии, 3-фазный flush (`UpdatedAt` + продвижение версии в Фазе 1 с прежним `CurrentCalculationId` → `IBrewActualResultWriter.StageAsync` → Фаза 2 с `BrewCalculation`, входами, поправками, `DomainOperation`, `BrewEvent("ActualResultCalculated")`, основным `DomainAudit` и связями `MeasurementCorrection` → Фаза 3 `session.CurrentCalculationId = receipt.CalculationId` под `SuppressConcurrencyVersionAdvance()`), маппинг `DbUpdateConcurrencyException` и `uq_domain_operation_idempotency`, освобождение `audit.Details` при сбоях.
- `Repositories/BrewActualResultWriteRepository.Projections.cs` — узкие `.AsNoTracking()` проекции без выборки `confirmation_callback_digest` байтов и без фильтрации `EntityKind`/`Action` при чтении аудитов операции, пакетные `LEFT JOIN` проекции для `CalculationMeasurementInputRow` и `CalculationUsageInputRow`, пакетная проверка `MeasurementCorrectionRow` для `createdCorrectionIds`.
- `Repositories/BrewActualResultWriteRepository.Replay.cs` — проверка заголовка операции (все 4 колонки подтверждения `null`), точная биекция основного и связных `DomainAuditRow`, проверка неизменяемого графа (`BrewCalculationRow`, входы, созданные поправки), восстановление `BrewActualResultCommandResult` с `WasReplayed = true` напрямую из БД и аудита с освобождением каждого `JsonDocument` в `finally`, без обращения к живой `BrewSessionRow`, текущим ролям, шагу кипячения или расходам.
- `Repositories/BrewActualResultAuditSnapshots.cs` — сериализация и строгий парсер `schemaVersion = 1` аудита `BrewCalculation` со всеми неизменяемыми метаданными снимка.

### Тесты
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultHashTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultCommandsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandTestSession.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandTestData.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandWriteTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandSqlTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandTransactionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandRegistrationTests.cs`

### Документация и отчёт
- `docs/agent-tools/measurements/actual-results.md` — карточка будущего инструмента `brew_actual_result_recalculate` с явной фиксацией нереализованности авто-триггеров, MES-09 GET, HTTP API и runtime-адаптера.
- `docs/agent-tools/README.md` — строка в каталоге инструментов.
- `docs/superpowers/reports/2026-12-21-brew-actual-results-recalculate-antigravity.md` — настоящий отчёт.

**Исключения:** `BrewActualResultWriter*.cs`, `BrewActualResultCalculator*.cs`, `BrewMeasurementWriteRepository*.cs`, `BrewSession*WriteRepository*.cs`, `EfUnitOfWork.cs`, `BrewBotDbContext.cs`, схема/миграции, GET-запросы, существующие тесты, `.agent-exchange/mailbox.json`, `ExternalReview/` и прочие несвязанные файлы не изменялись.

## 2. Выполненные команды, параметры и результаты

Оборудование: `[Environment]::ProcessorCount = 16`. Для всех прогонов xUnit/VSTest применялись `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Логи и TRX сохранены в `.artifacts/APP-MES-08C-RECALC/`.

| Этап | Команда / фильтр | Exit | Сводка / счётчики | Время |
| --- | --- | --- | --- | --- |
| Restore | `dotnet restore server/BrewBotApp.slnx --locked-mode` | 0 | Up-to-date | — |
| RED Application | `dotnet test ...Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultCommand\|FullyQualifiedName~BrewActualResultHash" --logger "trx;LogFileName=red-app.trx"` | 1 | `total=10 passed=0 failed=10 skipped=0` (поведенческие падения без ошибок компиляции и `NotImplementedException`) | 17.50s |
| RED Infrastructure | `dotnet test ...Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultCommand" --logger "trx;LogFileName=red.trx"` | 1 | `total=14 passed=0 failed=14 skipped=0` (поведенческие падения без ошибок компиляции и `NotImplementedException`) | 22.87s |
| Tools restore | `dotnet tool restore` | 0 | Восстановлены локальные инструменты | — |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | Нарушений не осталось | — |
| CSharpier | `dotnet csharpier format .` | 0 | Отформатировано чисто | — |
| Repo style script | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | Пройден | — |
| Diff check | `git diff --check` | 0 | Без замечаний по пробелам/окончаниям строк | — |
| Single build | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | Единая сборка `Release` без ошибок и предупреждений | 24.83s |
| GREEN Application (после финальной правки) | `--no-build --filter "FullyQualifiedName~BrewActualResultCommand\|FullyQualifiedName~BrewActualResultHash" --logger "trx;LogFileName=green-app.trx"` | 0 | `total=10 passed=10 failed=0 skipped=0` | 2.35s |
| GREEN Infrastructure (после финальной правки) | `--no-build --filter "FullyQualifiedName~BrewActualResultCommand" --logger "trx;LogFileName=green.trx"` | 0 | `total=14 passed=14 failed=0 skipped=0` | 8.40s (wall 8.48s) |
| Full Application.Tests (parallel `System.Diagnostics.Process`) | `dotnet test ...Application.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=app.trx"` | 0 | `total=1147 passed=1147 failed=0 skipped=0` | 3.53s |
| Full Infrastructure.Tests (parallel `System.Diagnostics.Process`) | `dotnet test ...Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=infra.trx"` | 0 | `total=2846 passed=2846 failed=0 skipped=0` | 153.12s (wall 153.44s) |

## 3. Технические заметки, ограничения и отложенные проверки

1. **Откат после Фазы 1 flush в `EfUnitOfWork`:** при ошибке `StageAsync` после Фазы 1 `SaveChangesAsync` свойство `EfUnitOfWork.activeTransactionFlushed` уже установлено в `true`, поэтому вызов `RollbackCleanAsync` после Фазы 1 вызывает `InvalidOperationException` внутри `EfUnitOfWork`. Для всех выходов до Фазы 1 (replay и проверки сессии) используется `transaction.RollbackCleanAsync(cancellationToken)` (без отравления UoW); при ошибке `StageAsync` после Фазы 1 используется `await transaction.DisposeAsync()`, что откатывает транзакцию (`RollbackCount == 1`, `CommitCount == 0`) и возвращает `CommandResult.Failure` от `StageAsync`.
2. **`DerivedExtractBrix` при replay:** поле `BrewMeasurementCorrectionOutcome.DerivedExtractBrix` является расчётным вспомогательным значением в памяти и не хранится в таблице `measurement_correction`. При восстановлении `Snapshot` из неизменяемых строк БД на replay это поле возвращается как `null`, при этом все сохраняемые поля поправки и все метрики снимка полностью воспроизводятся и перекрёстно проверяются.
3. **PostgreSQL интеграционные тесты:** по политике `docs/decisions/2026-10-11-targeted-integration-tests.md` клиентские GET-пути и схема БД не затронуты, интеграционные запуски PostgreSQL не выполнялись; мутирующая проверка PostgreSQL остаётся отложенной. Перевод LINQ-проекций в PostgreSQL SQL подтверждён через Npgsql `.ToQueryString()` в `BrewActualResultCommandSqlTests`.
4. **Context7 MCP:** в текущей среде Context7 MCP недоступен; сверка контрактов выполнена непосредственно по исходным файлам репозитория, `BrewBotDbContext.cs`, `EfUnitOfWork.cs` и существующим реализациям `BrewActualResultWriter` / `BrewSessionBoilStepWriteRepository`.

## 4. Очистка и подтверждение остановки

- Артефакты прогонов (`red.trx`, `red-app.trx`, `green.trx`, `green-app.trx`, `infra.trx`, `app.trx` и соответствующие `.log`) сохранены в `.artifacts/APP-MES-08C-RECALC/` для независимой приёмки Codex.
- Посторонних временных файлов вне `.artifacts/APP-MES-08C-RECALC/` не создавалось; фоновых задач нет (`manage_task list` пуст).
- **Подтверждение:** все команды и записи по задаче `APP-MES-08C-RECALC` полностью остановлены.
