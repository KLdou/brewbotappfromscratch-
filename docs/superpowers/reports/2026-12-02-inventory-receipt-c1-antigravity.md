# Отчёт корректировки `APP-INV-RECEIPT-01-C1` (Antigravity / Gemini)

- **Задача:** `APP-INV-RECEIPT-01-C1` (Correction Round `1`)
- **План корректировки:** [2026-12-02-inventory-receipt-c1.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-inventory-receipt-c1.md)
- **Исходный план / отчёт:** [2026-12-02-inventory-receipt.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-inventory-receipt.md), [2026-12-02-inventory-receipt-antigravity.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-12-02-inventory-receipt-antigravity.md)
- **Сессия:** `39b201f6-e502-4ed4-9f74-b86db894306c` (`executor = antigravity`, `transport = file`)
- **Ветка:** `feat/application`
- **Mailbox sequence:** заявлена на `192` (`READY -> RUNNING`), результат публикуется с `194` (`RUNNING -> RESULT`)

## 1. Внесённые исправления (strictly in C1 scope)

1. **[InventoryReceiptRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs):**
   - Все чтения сущностей (`DomainOperationRow`, `InventoryTransactionRow`, `InventoryItemRow`, `CanonicalIngredientRow`) переведены на `this.unitOfWork.GetTable<T>().AsNoTracking()` с сохранением прежних явных проекций, owner-изоляции, проверки идемпотентного повтора до проверки каноника и guards `EfUnitOfWork`.
   - Все 4 отслеживаемые вставки (`DomainOperationRow`, `InventoryItemRow`, `InventoryTransactionRow`, `DomainAuditRow`) переведены на `this.unitOfWork.Add(...)`.
   - Прямое обращение к `this.dbContext` оставлено исключительно для параметризованной транзакционной блокировки `await this.dbContext.Database.ExecuteSqlAsync($"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})", cancellationToken);` на том же scoped-экземпляре `BrewBotDbContext`, что и `IUnitOfWork`.
   - Сохранены обработка отмены, `BeginTransactionAsync` / `SaveChangesAsync` / `CommitAsync`, микросекундная точность UTC и маппинг `23505` (`uq_domain_operation_idempotency`) -> `Conflict("IdempotencyKey")` без запросов к повреждённому контексту.
2. **[InventoryReceiptDatabaseTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryReceiptDatabaseTests.cs):**
   - В тесте `Concurrent_same_key_callers_serialize_and_mismatched_hash_conflicts` добавлены локальные дедлайны (`concurrencyCts` 30s, барьерные `firstDeadline`/`secondDeadline` по 15s) и блок `finally`.
   - На каждом пути (включая таймаут любого из двух барьеров и ранний сбой любого воркера) гарантируется освобождение `releaseFirstCommit.TrySetResult()`, отмена `concurrencyCts` для незавершившихся воркеров и ожидание завершения всех запущенных задач (`Task.WhenAll(startedWorkers).WaitAsync(10s)`) с корректным `ScopedSession.DisposeAsync()` без маскирования первичной ошибки теста.
   - Сохранены все проверки порядка (`Assert.False(worker1.IsCompleted)` перед снятием барьера), реплея, конфликта, подсчётов строк и отката.

## 2. Изменённые файлы в `APP-INV-RECEIPT-01-C1`

- [InventoryReceiptRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs)
- [InventoryReceiptDatabaseTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryReceiptDatabaseTests.cs)
- [2026-12-02-inventory-receipt-c1-antigravity.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-12-02-inventory-receipt-c1-antigravity.md)

*Примечание:* все ранее созданные/изменённые файлы задачи `APP-INV-RECEIPT-01`, исходный отчёт [2026-12-02-inventory-receipt-antigravity.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-12-02-inventory-receipt-antigravity.md), сохранённые артефакты RED (`red-8bc7cbd7a7c64d2e9ebf5073f68af103`) и первого GREEN (`green-83bc478e63f74590bed5de2143f1a972`), а также не относящиеся к задаче файлы рабочего дерева сохранены без изменений.

## 3. Протокол проверок после финальной правки

- **Логических процессоров (`[Environment]::ProcessorCount`):** `16`
- **Сборка:** `-c Release -m`
- **Параметры тестов:** `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

1. **Инструменты, стиль и сборка:**
   - `dotnet tool restore` -> `EXIT_CODE=0` (`dotnet-ef` 10.0.12, `csharpier` 1.3.0).
   - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `EXIT_CODE=0`.
   - `dotnet csharpier format server` -> `Formatted 740 files in 919ms`, `EXIT_CODE=0`.
   - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> `EXIT_CODE=0`.
   - `dotnet csharpier check server` -> `Checked 740 files in 2312ms`, `EXIT_CODE=0`.
   - `dotnet build server/BrewBotApp.slnx -c Release -m` -> `Build succeeded. 0 Warning(s), 0 Error(s)`, `00:00:05.95`, `EXIT_CODE=0`.
2. **Параллельный прогон unit-тестов** (`LogicalProcessors=16`, `ElapsedSeconds=70.7273426`):
   - `BrewBotApp.Application.Tests` (полный прогон): `Passed: 363, Failed: 0, Skipped: 0, Total: 363, Duration: 183 ms`, `EXIT_CODE=0`.
   - `BrewBotApp.Infrastructure.Tests` (полный прогон): `Passed: 1823, Failed: 0, Skipped: 0, Total: 1823, Duration: 1 m 5 s`, `EXIT_CODE=0`.
3. **Скоупленный прогон PostgreSQL с изолированным реестром аренд** (`runId=0d2bb39663aa483db221f0facdf25a87`, `LogicalProcessors=16`, `ElapsedSeconds=14.4766102`):
   - `BrewBotApp.Postgres.IntegrationTests` (`--filter "FullyQualifiedName~InventoryReceiptDatabaseTests"`): `Passed: 6, Failed: 0, Skipped: 0, Total: 6, Duration: 2 s`, `testExitCode=0`.
   - Очистка `BrewBotApp.TestSupport.dll cleanup --report ...`: `cleanupExitCode=0`, `HasFailures=false`, `JsonLeaseFilesRemaining=0`.
   - Сохранённые артефакты: `.artifacts/inventory-receipt/c1-0d2bb39663aa483db221f0facdf25a87/` (`inventory-receipt.trx`, `cleanup-report.json`).
4. **Проверка diff:**
   - `git diff --check` -> `EXIT_CODE=0`.

## 4. Ограничения и невыполненные проверки

- Постоянная GET-база не использовалась, не мигрировалась и не модифицировалась (`0` затронутых сценариев GET).
- Широкие мутационные наборы (`RoundTrip.IntegrationTests`, остальные классы `Postgres.IntegrationTests`), изменения схемы БД, `git add` и `git commit` не выполнялись по условиям задачи и политике целевых интеграционных проверок.

## 5. Очистка и подтверждение остановки

- Изолированный каталог аренд `.artifacts/inventory-receipt/c1-0d2bb39663aa483db221f0facdf25a87/leases` проверен (`JsonLeaseFilesRemaining=0`) и удалён после пустого каталога блокировки `resource-gates`, оставлены только `cleanup-report.json` (`HasFailures: false`) и `inventory-receipt.trx`.
- Предыдущие доказательства `red-8bc7cbd7a7c64d2e9ebf5073f68af103` и `green-83bc478e63f74590bed5de2143f1a972` сохранены нетронутыми.
- Все команды и записи файлов по задаче `APP-INV-RECEIPT-01-C1` полностью остановлены до публикации `RESULT`; секреты `.env` не выводились.
