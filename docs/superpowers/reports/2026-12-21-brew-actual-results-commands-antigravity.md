# APP-MES-08C-TX — Отчёт Antigravity/Gemini

- **Задача:** `APP-MES-08C-TX` (mailbox `#344` → `RUNNING #345`)
- **Сессия:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Ветка / HEAD:** `feat/application` @ `c7b7fcad30d35153747002890eee41be78cc18b5`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-21-brew-actual-results-commands.md`
- **Исполнитель:** Antigravity/Gemini (файловый режим)
- **Логические процессоры (CPU):** `16` (`[Environment]::ProcessorCount`)

---

## 1. Изменённые и добавленные файлы (строго allowlist)

### Infrastructure (`server/src/BrewBotApp.Infrastructure/Repositories/`)
1. `BrewMeasurementWriteRepository.Transaction.cs` (новый partial):
   - `BeginCleanMeasurementTransactionAsync(CancellationToken)` — общий вход открытия транзакции для всех четырёх команд (`RecordAsync`, `ReviseAsync`, `ChangeSelectionAsync`, `CorrectAsync`) после проверки отмены и аргументов. Выполняет `this.dbContext.ChangeTracker.DetectChanges()` и при `HasChanges() == true` выбрасывает `InvalidOperationException` **до** `BeginTransactionAsync`, блокировок и SQL-запросов, не очищая и не фиксируя чужие несохранённые изменения и не отравляя `IUnitOfWork`.
   - `DetachUnchangedSession(ownerId, brewSessionId)` — адресное отсоединение только `EntityState.Unchanged` `BrewSessionRow` этого владельца и варки перед tracking-запросом сессии (без `ChangeTracker.Clear()`, без затрагивания чужих владельцев/варок/типов).
   - `DetachUnchangedMeasurement(ownerId, brewSessionId, measurementId)` — адресное отсоединение `EntityState.Unchanged` `BrewMeasurementRow` перед tracking-запросом в `ReviseAsync`.
   - `DetachUnchangedSelections(ownerId, brewSessionId, role, relatedRole)` — адресное отсоединение `EntityState.Unchanged` `BrewMeasurementSelectionRow` для целевой и зависимой ролей (`OG`/`FG`) перед tracking-запросом в `ChangeSelectionAsync`.
2. `BrewMeasurementWriteRepository.cs`:
   - `RecordAsync` переведён на `BeginCleanMeasurementTransactionAsync`.
   - В `TryBeginIdempotentOperationAsync` успешная ветка replay (`RecordAsync`/`ReviseAsync`) переведена с `CommitAsync` на `RollbackCleanAsync` (нулевой flush/commit, только idempotency lock).
   - В `LoadOwnedSessionForMeasurementMutationAsync` добавлен вызов `DetachUnchangedSession` перед tracking-запросом.
3. `BrewMeasurementWriteRepository.Revisions.cs`:
   - `ReviseAsync` переведён на `BeginCleanMeasurementTransactionAsync`, перед tracking-запросом `BrewMeasurementRow` добавлен `DetachUnchangedMeasurement`.
4. `BrewMeasurementWriteRepository.Selections.cs`:
   - `ChangeSelectionAsync` переведён на `BeginCleanMeasurementTransactionAsync`, перед tracking-запросом `BrewMeasurementSelectionRow` добавлен `DetachUnchangedSelections` (для `Role` и `relatedRole`).
5. `BrewMeasurementWriteRepository.Corrections.cs`:
   - `CorrectAsync` переведён на `BeginCleanMeasurementTransactionAsync`.
6. `BrewMeasurementWriteRepository.SelectionReplay.cs`:
   - В `TryBeginSelectionIdempotentOperationAsync` (`ChangeSelectionAsync`) и `TryBeginCorrectIdempotentOperationAsync` (`CorrectAsync`) успешные ветки replay переведены с `CommitAsync` на `RollbackCleanAsync`.

### Тесты
1. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs` (новый файл):
   - Реальный `EfUnitOfWork` + инструментированный `IdentityMapUnitOfWorkSession` + реальный `BrewBotDbContext` (`UseNpgsql(SuppressDbConnection)` + перехват блокировок):
     - Повтор всех четырёх команд (`RecordAsync`, `ReviseAsync`, `ChangeSelectionAsync`, `CorrectAsync`): `FlushCount == 0`, `CommitCount == 0`, `RollbackCount == 1`, `AddCount == 0`, ровно 1 lock (только idempotency lock, без session lock), возврат исходного результата `WasReplayed == true` даже после последующего изменения версии сессии, и успешная последующая запись в том же экземпляре `EfUnitOfWork`.
     - Грязный `ChangeTracker` (`Added`, `ModifiedProperty` без явного `EntityState.Modified`, `Deleted` на постороннем `EquipmentRow`): приоритет отмены (`OperationCanceledException`), отказ `InvalidOperationException` на всех 4 входах до `BeginTransactionAsync`/блокировок/flush, полная сохранность состояния и значений постороннего объекта, восстановление работоспособности того же scope после разрешения изменений их владельцем.
     - Устаревший identity map: сценарий `Scope A preview → Scope B обновляет сессию (v4→v5, CurrentCalculationId) и выбор OG (m1→m2, v1→v2) → Scope A со старой версией получает Conflict, со свежей версией видит новое назначение и новый указатель результата без дубля ключа, подтверждает с единственным увеличением версии (5→6) и свежим original concurrency token (5)`; посторонние `BrewSessionRow` другого владельца и другой варки остаются `Unchanged`; отдельный тест `ReviseAsync` на обнаружение новой `CurrentRevisionId` у обновлённого замера.
2. `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8BDatabaseTests.cs`:
   - Добавлен отложенный двухконтекстный PostgreSQL-тест `Two_scopes_sharing_session_refresh_stale_identity_map_without_clearing_scope_A_tracker` (`scopeA` и `scopeB` на общей сессии без очистки трекера `scopeA`). Только скомпилирован в Release-сборке, **не запускался** по политике.
3. `docs/superpowers/reports/2026-12-21-brew-actual-results-commands-antigravity.md` — настоящий отчёт.

Посторонние файлы (`Application`, DTO, схема, DI, `IUnitOfWork`/`EfUnitOfWork`/`DbContext`, `ActualResult`, карточки, `.artifacts/codex-8c-confirmation/`, план и Git-индекс) не изменялись.

---

## 2. Граница транзакции

- **Предусловие чистого контекста:** все 4 команды замеров требуют отсутствия несохранённых изменений в scoped `BrewBotDbContext` на входе (`DetectChanges()` + `HasChanges()`); нарушение является ошибкой внутреннего вызывающего кода (`InvalidOperationException`) и не открывает транзакцию.
- **Успешный replay:** удерживает только idempotency lock, читает `DomainOperationRow`/`DomainAuditRow` через `AsNoTracking()`, завершает транзакцию через `RollbackCleanAsync` без `FlushAsync`/`CommitAsync` и оставляет `EfUnitOfWork` пригодным для последующих операций.
- **Новая операция после блокировки:** адресно отсоединяет только `Unchanged`-записи изменяемого корня сессии, замера `Revise` и целевых/зависимых ролей `ChangeSelection` для `(ownerId, brewSessionId)`, гарантируя чтение свежих значений и актуальных original concurrency tokens из БД.

---

## 3. Доказательства RED → GREEN и полные проверки

Настройки параллельности: `CPU=16`, сборка `-m`, тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `Infrastructure.Tests` и `Application.Tests` запущены **одновременно** поверх одной финальной Release-сборки.

### Поведенческий RED (до правок в `BrewMeasurementWriteRepository.*.cs`)
- **Сводка:** `TX-RED | FAIL (expected RED) | executed=45 passed=39 failed=6 skipped=0 | 14.03s | exit=1` (`red.trx`)
- **Конкретные отказы RED (все 6 новых тестов `BrewMeasurementWriteScopeTests`):**
  1. `Replay_of_all_four_commands_...` — Expected `FlushCount = 0`, Actual `1` (`CommitAsync` сбрасывал UoW на replay).
  2. `Dirty_change_tracker_...(Added)` — `InvalidOperationException` не выброшено.
  3. `Dirty_change_tracker_...(ModifiedProperty)` — `InvalidOperationException` не выброшено.
  4. `Dirty_change_tracker_...(Deleted)` — `InvalidOperationException` не выброшено.
  5. `Stale_identity_map_entries_...` — повтор со старой версией 4 вернул успех вместо `Conflict` (из-за stale `Unchanged` в трекере).
  6. `ReviseAsync_refreshes_stale_tracked_measurement_...` — Expected `"ExpectedCurrentRevisionId"`, Actual `"ExpectedSessionConcurrencyVersion"` (stale `BrewSessionRow` v4 в трекере).

### Таблица всех прогонов

| Шаг | Команда | Exit | Время | Результат / TRX |
| --- | --- | ---: | ---: | --- |
| Restore | `dotnet restore server/BrewBotApp.slnx --locked-mode` | 0 | 1.41s | OK (`restore.stdout.log`) |
| Narrow RED | `dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-TX -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | 14.03s | `45 executed / 39 passed / 6 failed / 0 skipped` (`red.trx`) |
| Narrow GREEN | та же команда с `LogFileName=green.trx` | 0 | 17.31s | **PASS** `45 executed / 45 passed / 0 failed / 0 skipped` (`green.trx`) |
| Tool restore | `dotnet tool restore` | 0 | 0.65s | OK |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 29.00s | OK |
| CSharpier | `dotnet csharpier format .` | 0 | 1.44s | OK |
| Code style | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 35.48s | OK |
| Diff check | `git diff --check` | 0 | 0.06s | OK |
| Release build | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 5.62s | OK (включая компиляцию `BrewBotApp.Postgres.IntegrationTests`) |
| Full Infra Tests (concurrent) | `dotnet test $infra -c Release -f net10.0 --no-build --logger "trx;LogFileName=infra.trx" --results-directory .artifacts/APP-MES-08C-TX -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 154.00s | **PASS** `2781 executed / 2781 passed / 0 failed / 0 skipped` (`infra.trx`) |
| Full App Tests (concurrent) | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=app.trx" --results-directory .artifacts/APP-MES-08C-TX -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.89s | **PASS** `1101 executed / 1101 passed / 0 failed / 0 skipped` (`app.trx`), wall `154.00s` |

---

## 4. Разграничение проверок без сервера, ограничения и очистка

- **Unit vs отложенный PostgreSQL-сценарий:**
  - Все 6 новых тестов `BrewMeasurementWriteScopeTests` выполнены на реальных `EfUnitOfWork` и `BrewBotDbContext.ChangeTracker` (`UseNpgsql(SuppressDbConnection)`) без подключения к серверу БД. Они подтверждают поведение `ChangeTracker`, отсутствие flush/commit на replay и адресное отсоединение, но **не являются доказательством реальной записи/блокировок PostgreSQL**.
  - Двухконтекстный тест `BrewMeasurementSlice8BDatabaseTests.Two_scopes_sharing_session_refresh_stale_identity_map_without_clearing_scope_A_tracker` скомпилирован в Release-сборке и **отложен** (интеграционные тесты и живая БД не запускались согласно политике `docs/decisions/2026-10-11-targeted-integration-tests.md`).
- **Context7 MCP:** внешние запросы не потребовались — использовались стандартные API EF Core `ChangeTracker.DetectChanges()`, `ChangeTracker.HasChanges()` и `ChangeTracker.Entries<T>()`, проверенные напрямую в `BrewMeasurementWriteScopeTests`.
- **Очистка и сохранённые свидетельства:** лишние временные файлы не создавались; все логи и TRX (`red.trx`, `green.trx`, `infra.trx`, `app.trx`, `*.stdout.log`, `*.stderr.log`) сохранены в `.artifacts/APP-MES-08C-TX/` до независимой приёмки Codex. Ошибок очистки нет.
- **Подтверждение остановки:** все команды и записи задачи полностью остановлены до публикации `RESULT`.
