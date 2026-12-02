# Отчёт реализации `APP-INV-RECEIPT-01` (Antigravity / Gemini)

- **Задача:** `APP-INV-RECEIPT-01`
- **План:** [2026-12-02-inventory-receipt.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-inventory-receipt.md)
- **Сессия:** `39b201f6-e502-4ed4-9f74-b86db894306c` (`executor = antigravity`, `transport = file`)
- **Ветка / база:** `feat/application` (базовый коммит `c1391b15f1f069f6218fc61612fe84c4fcf766a9`)
- **Mailbox sequence:** заявлена на `189` (`READY -> RUNNING`), результат публикуется с `190` (`RUNNING -> RESULT`)

## 1. Выполненный объём работ

Реализован вертикальный срез standalone-прихода физического ингредиента на склад владельца:

1. **Общие контракты команд (`Application`):**
   - `CommandFailureKind` (`AuthenticationRequired`, `PermissionDenied`, `InvalidRequest`, `InvalidData`, `NotFound`, `Conflict`), `CommandError`, `CommandResult<T>`.
2. **Контракты и реализация команды прихода (`Application`):**
   - `RecordInventoryReceiptCommand`, `PreparedInventoryReceipt`, `RecordInventoryReceiptResult`, `IInventoryReceiptCommands`, `IInventoryReceiptRepository`.
   - `InventoryReceiptCommands`: проверка `CancellationToken` до аутентификации, проверка `IApplicationActorContext.UserId == Guid.Empty` (`AuthenticationRequired`, `Field = null`), проверка `command == null` (`InvalidRequest`, `Field = "command"`), точный порядок валидации (`IdempotencyKey` trim / nonblank / без `\0` / <= 256 UTF-8 байт -> `OriginalName` trim / nonblank / без `\0` с сохранением регистра, пунктуации и внутренних пробелов -> `Unit` до `Amount` -> `Amount` -> `CanonicalIngredientId` != `Guid.Empty` -> `IngredientKind` пробелы в `null` и регистронезависимая канонизация в одно из 7 допустимых значений БД).
   - `InventoryReceiptQuantity`: конвертация массы (`g`, `kg`, `oz`, `lb` -> `g`), объёма (`ml`, `l`, `fl_oz`, `qt`, `gal` -> `ml`) и штук (`each` — только целые) с единичным округлением `MidpointRounding.AwayFromZero` до 6 знаков для массы/объёма и проверкой диапазона `numeric(18,6)` `(0, 999999999999.999999]`.
   - `InventoryReceiptRequestHash`: версионированный (`"RecordInventoryReceipt:v1"`) length-prefixed UTF-8 SHA-256 (lowercase hex 64 символа) по `OriginalName`, инвариантному каноническому количеству, `Unit`, `CanonicalIngredientId`, caller-supplied `IngredientKind` и `PurchasedOn` (без `IdempotencyKey`, `ownerId`, временных меток и БД-подстановки kind).
3. **Персистентность в PostgreSQL и DI (`Infrastructure`):**
   - `InventoryReceiptRepository` и scoped-регистрации `IInventoryReceiptCommands` / `IInventoryReceiptRepository` в `DependencyInjection`.
   - Проверка `CancellationToken` до старта транзакции (`0` SQL при пред-отменённом токене).
   - Транзакционная сериализация `SELECT pg_catalog.pg_advisory_xact_lock(...)` по SHA-256 `(ownerId, IdempotencyKey)` до чтения операции.
   - Проверка идемпотентного повтора до проверки каноника: несовпадение `Status`, `Kind` или `RequestHash` -> `Conflict("IdempotencyKey")`; некорректная/неполная историческая запись -> `InvalidData("IdempotencyKey")`; валидный повтор -> исторические `OperationId`, `InventoryItemId`, `InventoryTransactionId`, исходные `AmountDelta`, `InitialUnit` и `CommittedAt` c `WasReplayed = true` (неизменно даже после расхода остатка или деактивации каноника).
   - Проверка активного `canonical_ingredient` (`IsActive = true`, иначе `NotFound("CanonicalIngredientId")`), fallback `resolvedKind = receipt.IngredientKind ?? canonicalKind` только для `inventory_item`.
   - Атомарная запись 4 строк (`domain_operation`, `inventory_item` с `PackageState = "Unknown"`, `inventory_transaction` с `LineNumber = 0` и `Kind = "Receipt"`, `domain_audit`) с UTC-временем `TimeProvider`, усечённым до микросекунд; маппинг `23505` / `uq_domain_operation_idempotency` в `Conflict("IdempotencyKey")` без повторного чтения из повреждённого `IUnitOfWork`.
4. **Каталог проектных tools (`docs/agent-tools/`):**
   - Создана карточка будущего tool [receipt.md](file:///d:/Projects/brewbotappfromscratch/docs/agent-tools/inventory/receipt.md) (`inventory_record_receipt`).
   - Добавлена ссылка в таблицу [README.md](file:///d:/Projects/brewbotappfromscratch/docs/agent-tools/README.md).
5. **Тесты (TDD RED -> GREEN):**
   - [InventoryReceiptCommandsTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReceiptCommandsTests.cs)
   - [InventoryReceiptRegistrationTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/InventoryReceiptRegistrationTests.cs)
   - [InventoryReceiptDatabaseTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryReceiptDatabaseTests.cs)

## 2. Изменённые и созданные файлы

- [CommandFailureKind.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Commands/CommandFailureKind.cs)
- [CommandError.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Commands/CommandError.cs)
- [CommandResult.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Commands/CommandResult.cs)
- [RecordInventoryReceiptCommand.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Commands/RecordInventoryReceiptCommand.cs)
- [PreparedInventoryReceipt.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Commands/PreparedInventoryReceipt.cs)
- [RecordInventoryReceiptResult.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Results/RecordInventoryReceiptResult.cs)
- [IInventoryReceiptRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/IInventoryReceiptRepository.cs)
- [IInventoryReceiptCommands.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Receipts/IInventoryReceiptCommands.cs)
- [InventoryReceiptCommands.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptCommands.cs)
- [InventoryReceiptQuantity.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptQuantity.cs)
- [InventoryReceiptRequestHash.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptRequestHash.cs)
- [InventoryReceiptRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs)
- [DependencyInjection.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/DependencyInjection.cs)
- [InventoryReceiptCommandsTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Application.Tests/Inventory/InventoryReceiptCommandsTests.cs)
- [InventoryReceiptRegistrationTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/InventoryReceiptRegistrationTests.cs)
- [InventoryReceiptDatabaseTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryReceiptDatabaseTests.cs)
- [receipt.md](file:///d:/Projects/brewbotappfromscratch/docs/agent-tools/inventory/receipt.md)
- [README.md](file:///d:/Projects/brewbotappfromscratch/docs/agent-tools/README.md)
- [2026-12-02-inventory-receipt-antigravity.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-12-02-inventory-receipt-antigravity.md)

*Примечание:* существовавшие в рабочем дереве до начала задачи файлы (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-02-inventory-receipt.md`, `external knowledge/`, `transcriber/`) не изменялись.

## 3. Протокол проверок: RED -> GREEN

### Аппаратная среда и настройки параллелизма

- **Логических процессоров (`[Environment]::ProcessorCount`):** `16`
- **Сборка:** `dotnet build server/BrewBotApp.slnx -c Release -m`
- **Параметры VSTest / xUnit:** `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

### Этап RED (на заглушках, до реализации логики)

1. **Сборка:** `dotnet build server/BrewBotApp.slnx -c Release -m` — `Build succeeded. 0 Warning(s), 0 Error(s)`, `00:00:05.00`.
2. **Параллельный запуск unit-тестов** (`LogicalProcessors=16`, `ElapsedSeconds=6.3794844`):
   - `BrewBotApp.Application.Tests` (`--filter "FullyQualifiedName~InventoryReceiptCommandsTests"`): `Failed: 44, Passed: 0, Skipped: 0, Total: 44, Duration: 105 ms` (ожидаемые поведенческие падения на проверке отмены, аутентификации, валидации, конвертации единиц, детерминированного хэша и проброса результата репозитория).
   - `BrewBotApp.Infrastructure.Tests` (`--filter "FullyQualifiedName~InventoryReceiptRegistrationTests"`): `Passed: 1, Failed: 0, Skipped: 0, Total: 1, Duration: 351 ms` (регистрация DI-контракта).
3. **Интеграционный прогон PostgreSQL** (`runId=8bc7cbd7a7c64d2e9ebf5073f68af103`, `LogicalProcessors=16`, `ElapsedSeconds=13.527758`, выделенная БД на базе `.env`, без вывода секретов):
   - `BrewBotApp.Postgres.IntegrationTests` (`--filter "FullyQualifiedName~InventoryReceiptDatabaseTests"`): `Failed: 6, Passed: 0, Skipped: 0, Total: 6, Duration: 1 s`, `testExitCode=1`.
   - Поведенческие падения по всем 6 тестам: не достигнут commit barrier (`NotFound` от заглушки), не выброшен `CommitOutcomeUnknownException`, не сработала предварительная отмена `OperationCanceledException`, операции записи вернули `NotFound`.
   - Очистка `BrewBotApp.TestSupport.dll cleanup`: `cleanupExitCode=0`, `HasFailures=false`, `RunLeaseFilesRemaining=0`.
   - Артефакты: `.artifacts/inventory-receipt/red-8bc7cbd7a7c64d2e9ebf5073f68af103/` (`inventory-receipt.trx`, `cleanup-report.json`).

### Этап GREEN (после всех правок исходного кода, документации и тестов)

1. **Форматирование и стиль:**
   - `dotnet tool restore` — `Restore was successful.` (`dotnet-ef` 10.0.12, `csharpier` 1.3.0).
   - `scripts/check-code-style.ps1` (запускался перед финальной точечной правкой в `InventoryReceiptCommands.cs`/`receipt.md`): `exitCode=1` исключительно из-за предсуществующих отличий форматирования в `.\Calculators\BrewingCalculations\...` (вне allowlist задачи).
   - После финальной правки:
     - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `exitCode=0`.
     - `dotnet csharpier format server` -> `Formatted 740 files in 726ms`, `exitCode=0`.
     - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> `exitCode=0`.
     - `dotnet csharpier check server` -> `Checked 740 files in 2865ms`, `exitCode=0`.
2. **Финальная сборка:**
   - `dotnet build server/BrewBotApp.slnx -c Release -m` -> `Build succeeded. 0 Warning(s), 0 Error(s)`, `00:00:04.39`.
3. **Параллельные прогоны `Application.Tests` и `Infrastructure.Tests` (после финальной правки)** (`LogicalProcessors=16`, `ElapsedSeconds=76.8804146`):
   - `BrewBotApp.Application.Tests` (полный набор): `Passed: 363, Failed: 0, Skipped: 0, Total: 363, Duration: 226 ms`, `EXIT_CODE=0`.
   - `BrewBotApp.Infrastructure.Tests` (полный набор): `Passed: 1823, Failed: 0, Skipped: 0, Total: 1823, Duration: 1 m 10 s`, `EXIT_CODE=0`.
4. **Интеграционный прогон PostgreSQL GREEN (после финальной правки)** (`runId=83bc478e63f74590bed5de2143f1a972`, `LogicalProcessors=16`, `ElapsedSeconds=15.7087071`):
   - `BrewBotApp.Postgres.IntegrationTests` (`--filter "FullyQualifiedName~InventoryReceiptDatabaseTests"`): `Passed: 6, Failed: 0, Skipped: 0, Total: 6, Duration: 2 s`, `testExitCode=0`.
   - Проверены на реальной PostgreSQL 18 (через `OwnedPersistenceFixture`): атомарный 4-табличный коммит для маппированной 1 kg записи + чтение через `IInventoryQueries` и `IInventoryPackageQueries` (`PackageState = Unknown`), неизменяемость реплея после расхода остатка и деактивации каноника, изоляция владельцев и explicit `IngredientKind` override, сериализация конкурентных вызовов с `pg_advisory_xact_lock` + конфликт при смене payload, откат всех 4 вставок (`InsertsObserved >= 4`) при сбое до `CommitAsync` и последующий успешный retry, а также `0` SQL-команд при пред-отменённом токене.
   - Очистка `BrewBotApp.TestSupport.dll cleanup`: `cleanupExitCode=0`, `HasFailures=false`, `RunLeaseFilesRemaining=0`.
   - Артефакты: `.artifacts/inventory-receipt/green-83bc478e63f74590bed5de2143f1a972/` (`inventory-receipt.trx`, `cleanup-report.json`).
5. **Чистота diff:**
   - `git diff --check` -> `exitCode=0`.

## 4. Ограничения, отложенные проверки и политика целевой интеграции

- **Постоянная GET БД:** `0` сценариев `GET` затронуто; постоянная GET-база не использовалась, не мигрировалась и не модифицировалась.
- **Невыбранные интеграционные наборы:** прочие тесты `BrewBotApp.Postgres.IntegrationTests`, а также `BrewBotApp.Get.IntegrationTests` и `BrewBotApp.RoundTrip.IntegrationTests` не запускались в рамках скоупа задачи согласно политике целевых интеграционных проверок.
- **Отложенная функциональность:** API/MCP-адаптер tool `inventory_record_receipt` и confirmation-flow (`AwaitingConfirmation`) в данную задачу не входят и описаны в карточке [receipt.md](file:///d:/Projects/brewbotappfromscratch/docs/agent-tools/inventory/receipt.md) как будущий контракт.
- **Context7 MCP:** недоступен в текущей IDE-сессии Gemini; использованы авторитетные спецификации репозитория и ссылки на первичную документацию PostgreSQL 18 / EF Core 10 из утверждённого плана.

## 5. Очистка и подтверждение остановки

- Удалены промежуточные неудачные RED-каталоги от предварительной настройки окружения (`.artifacts/inventory-receipt/red-cc84...`, `red-d782...`, `red-4ec7...`).
- Сохранены только итоговые доказательства RED (`red-8bc7cbd7a7c64d2e9ebf5073f68af103`) и GREEN (`green-83bc478e63f74590bed5de2143f1a972`) с `cleanup-report.json` (`HasFailures: false`) и `inventory-receipt.trx`.
- Все созданные данным прогоном временные БД, роли и lease-файлы удалены (`RunLeaseFilesRemaining=0`); посторонний предсуществовавший lease-файл в `.artifacts/owned-test-databases/` не затрагивался.
- Учётные данные и содержимое `.env` не выводились и не сохранялись в отчёт.
- Все команды и записи файлов по задаче `APP-INV-RECEIPT-01` полностью остановлены до публикации `RESULT`; изменения оставлены незафиксированными в рабочем дереве ветки `feat/application` для приёмки Codex.
