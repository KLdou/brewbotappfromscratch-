# Отчёт исполнителя: `APP-INV-WASTE-01` — Standalone inventory write-off

- **Задача:** `APP-INV-WASTE-01` (`Implement standalone inventory write-off with explicit disposal intent and reservation outcomes`)
- **Исполнитель:** Antigravity/Gemini (`file` transport, session `39b201f6-e502-4ed4-9f74-b86db894306c`)
- **Ветка и база:** `feat/application` в `D:\Projects\brewbotappfromscratch` от коммита `39fcdbc7ae8355f8e8a0f615d1354e9d592da339`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-02-inventory-waste.md`
- **Дата:** `2026-12-02`

## Изменённые и добавленные файлы

### Application (`server/src/BrewBotApp.Application/Inventory/`)

- Добавлен порт: `server/src/BrewBotApp.Application/Inventory/IInventoryWasteRepository.cs`
- Добавлены модели команд:
  - `server/src/BrewBotApp.Application/Inventory/Models/Commands/InventoryWasteIntent.cs` (`Requested = 1`, `AlreadyDiscarded = 2`)
  - `server/src/BrewBotApp.Application/Inventory/Models/Commands/RecordInventoryWasteCommand.cs`
  - `server/src/BrewBotApp.Application/Inventory/Models/Commands/PreparedInventoryWaste.cs`
- Добавлены модели результатов:
  - `server/src/BrewBotApp.Application/Inventory/Models/Results/RecordInventoryWasteStatus.cs` (`Committed`, `ConfirmationRequired`, `InsufficientPhysicalStock`)
  - `server/src/BrewBotApp.Application/Inventory/Models/Results/RecordInventoryWasteResult.cs`
- Добавлено поведение команды, хэш, и политика решения:
  - `server/src/BrewBotApp.Application/Inventory/Waste/IInventoryWasteCommands.cs`
  - `server/src/BrewBotApp.Application/Inventory/Waste/InventoryWasteCommands.cs`
  - `server/src/BrewBotApp.Application/Inventory/Waste/InventoryWasteRequestHash.cs`
  - `server/src/BrewBotApp.Application/Inventory/Waste/InventoryWasteDecision.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)

- Добавлены классы и общие хэлперы:
  - `server/src/BrewBotApp.Infrastructure/Repositories/InventoryWasteRepository.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/InventoryReservationShortfalls.cs` (вынесенный общий запрос и расчёт нехваток резервов)
  - `server/src/BrewBotApp.Infrastructure/Repositories/InventoryShortfallAuditJson.cs` (вынесенный общий кодек массива `shortfalls`)
  - `server/src/BrewBotApp.Infrastructure/Repositories/InventoryWasteAuditSnapshot.cs` (`schemaVersion: 1`, `previousAmount`, `remainingAmount`, `shortfalls`)
- Изменены в рамках allowlist:
  - `server/src/BrewBotApp.Infrastructure/Repositories/InventoryBalanceRepository.cs` — переведён на переиспользование `InventoryReservationShortfalls.ComputeAsync` и `InventoryShortfallAuditJson` без изменения контракта, имён полей и порядка.
  - `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` — добавлены scoped-регистрации `IInventoryWasteCommands`/`InventoryWasteCommands` и `IInventoryWasteRepository`/`InventoryWasteRepository`.

### Тесты

- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryWasteCommandsTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryWasteDecisionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/InventoryWasteRegistrationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryWasteReplayTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryWasteDatabaseTests.cs` (скомпилирован, не запускался)

### Документация каталога tools

- `docs/agent-tools/inventory/waste.md` — карточка будущего tool `inventory_record_waste`
- `docs/agent-tools/README.md` — добавлена ссылка и статус в таблицу сценариев `Склад`

Несвязанные файлы и предварительные правки пользователя (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-02-inventory-waste.md`, `external knowledge/`, `transcriber/`) не изменялись. Коммиты и `git add` не выполнялись.

## Ключевые детали реализации

- **Валидация и хэш (`InventoryWasteCommands`, `InventoryWasteRequestHash`):**
  - Порядок проверок: `CancellationToken` → аутентификация (`UserId == Guid.Empty` → `AuthenticationRequired(null)`) → `command == null` → `IdempotencyKey` → `PackageId` → `Unit` → `Amount` (`InventoryReceiptQuantity.TryNormalize(..., allowZero: false, amountFieldName: "Amount")`) → `ExpectedConcurrencyVersion >= 1` → `Intent` (`Requested` / `AlreadyDiscarded`) → `Reason` (обязательный непустой trim без `'\0'`, сохраняющий регистр, пунктуацию и внутренние пробелы) → нормализация `OccurredAt` к UTC-микросекундам.
  - `RecordInventoryWaste:v1` SHA-256 (нижний регистр hex) от длины-размеченных полей в инвариантной кодировке: `PackageId`, нормализованные `Amount` и `Unit`, `ExpectedConcurrencyVersion`, `Intent`, `Reason`, nullable `OccurredAt`. Эквиваленты (`30 g` и `0.030 kg`) дают одинаковый хэш; смена `Intent` меняет хэш; `IdempotencyKey` и состояние склада/резервов в хэш не входят.
- **Политика решений и транзакция (`InventoryWasteDecision`, `InventoryWasteRepository`):**
  - В транзакции `IUnitOfWork` сохраняется принятый порядок блокировок: сначала `AcquireIdempotencyLockAsync(ownerId, IdempotencyKey)`, поиск `domain_operation` по `(UserId, IdempotencyKey)`; на новом пути записи — `AcquireOwnerStockLockAsync(ownerId)`.
  - Проверки новой записи: неизвестная/чужая упаковка (`NotFound("PackageId")`), архив (`Conflict("PackageId")`), несовпадающая каноническая единица (`InvalidRequest("Unit")`), устаревшая или `long.MaxValue` версия (`Conflict("ExpectedConcurrencyVersion")`).
  - Проверка физического остатка (`TryCheckPhysicalStock`) выполняется **до** чтения резервов: при `Amount > CurrentAmount` для любого `Intent` возвращается `InsufficientPhysicalStock` с `MissingPhysicalAmount = Amount - CurrentAmount` и пустым `Shortfalls` без записи в БД.
  - При достаточном физическом остатке вызывается `InventoryReservationShortfalls.ComputeAsync`. При `Shortfalls.Count > 0` и `Intent == Requested` возвращается `ConfirmationRequired` без записи в БД и без расхода ключа идемпотентности. При `AlreadyDiscarded` или пустых `Shortfalls` атомарно обновляется `CurrentAmount` (`CurrentAmount - Amount`, без автоархивации при `0`), добавляются `domain_operation` (`Kind = "RecordInventoryWaste"`, `Status = "Committed"`), `inventory_transaction` (`LineNumber = 0`, `Kind = "Waste"`, `AmountDelta = -Amount`, `CorrectionOfId = null`) и `domain_audit` (`EntityKind = "InventoryItem"`, `Action = "InventoryWasteRecorded"`, снимок `schemaVersion: 1`, `previousAmount`, `remainingAmount`, `shortfalls`).
  - Идемпотентный повтор проверяет `Kind`, `Status == "Committed"`, `RequestHash` (иначе `Conflict("IdempotencyKey")`), `CommittedAt != null`, `ExpectedConcurrencyVersion < long.MaxValue`, единственную строку `Waste` на операции с точным `-Amount` и `Unit`, а также аудит с границами `numeric(18,6)` / целочисленностью для `each` и инвариантом `previousAmount + delta == remainingAmount` (при повреждении — `InvalidData("IdempotencyKey")`), возвращая исторический снимок независимо от последующих изменений остатка, архива или резервов.

## Результаты TDD (RED → GREEN) и верификация

Доступно логических процессоров: `LogicalProcessors=16`. Настройки прогона xUnit/VSTest: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

### 1. Этап RED (до реализации поведения, с компилирующими заглушками)

1. `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryWasteCommandsTests|FullyQualifiedName~InventoryWasteDecisionTests|FullyQualifiedName~InventoryReceiptCommandsTests|FullyQualifiedName~InventoryBalanceCommandsTests|FullyQualifiedName~InventoryReservationShortfallCalculatorTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `1` (`ELAPSED_MS=12139`)
   - **Итог:** `Failed: 45, Passed: 96, Skipped: 0, Total: 141, Duration: 159 ms`
   - **Причина падений:** все 45 новых тестов (`InventoryWasteCommandsTests` + `InventoryWasteDecisionTests`) упали с `System.NotImplementedException` в методах-заглушках `InventoryWasteCommands.RecordWasteAsync` и `InventoryWasteDecision.*`; 96 существующих тестов прихода/коррекции/калькулятора прошли.
   - **Лог:** `.artifacts/inventory-waste/red-application.txt`
2. `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryWasteRegistrationTests|FullyQualifiedName~InventoryWasteReplayTests|FullyQualifiedName~InventoryBalanceRegistrationTests|FullyQualifiedName~InventoryBalanceReplayTests|FullyQualifiedName~InventoryReceiptRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `1` (`ELAPSED_MS=19478`) *(после исправления вывода типа `null` в одном кортеже теста)*
   - **Итог:** `Failed: 30, Passed: 14, Skipped: 0, Total: 44, Duration: 6 s`
   - **Причина падений:** все 30 новых тестов `InventoryWasteReplayTests` упали с `System.NotImplementedException` в `InventoryWasteRepository.RecordWasteAsync`; 14 тестов регистрации и replay-тестов баланса/прихода прошли.
   - **Лог:** `.artifacts/inventory-waste/red-infrastructure.txt`

### 2. Форматирование, диагностика стиля и финальная сборка (после финальной правки)

| Проверка | Команда | Exit | Результат |
| --- | --- | --- | --- |
| Восстановление утилит | `dotnet tool restore` | `0` | `dotnet-ef 10.0.12`, `csharpier 1.3.0` |
| Фикс стиля IDE | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Выполнено без ошибок |
| Форматирование server | `dotnet csharpier format server` | `0` | `Formatted 776 files in 953ms` |
| Проверка CSharpier (server) | `dotnet csharpier check server` | `0` | `Checked 776 files in 2517ms` |
| Проверка стиля (server) | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | `0` | Без нарушений |
| Проверка стиля (корень) | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `1` | `dotnet format style` прошёл (`0`), `dotnet csharpier check .` упал из-за заранее существующих файлов в `Calculators/BrewingCalculations/` вне задачи (`Checked 939 files in 3575ms`, лог `.artifacts/inventory-waste/root-style-check.txt`) |
| Финальная сборка | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `Build succeeded. 0 Warning(s), 0 Error(s)`, `Time Elapsed 00:00:05.86` (`ELAPSED_MS=6271`), включая `BrewBotApp.Postgres.IntegrationTests` (лог `.artifacts/inventory-waste/build-release.txt`) |
| Проверка diff пробелов | `git diff --check` | `0` | Проблем с пробелами/переводами строк не найдено |

### 3. Этап GREEN (независимые тестовые проекты запущены параллельно с `--no-build --no-restore`)

- Общее wall-clock время параллельного запуска обоих проектов: `CONCURRENT_WALL_MS=11779` (`LogicalProcessors=16`).
1. `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryWasteCommandsTests|FullyQualifiedName~InventoryWasteDecisionTests|FullyQualifiedName~InventoryReceiptCommandsTests|FullyQualifiedName~InventoryBalanceCommandsTests|FullyQualifiedName~InventoryReservationShortfallCalculatorTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `0` (`ELAPSED_MS=2881`)
   - **Итог:** `Passed! - Failed: 0, Passed: 141, Skipped: 0, Total: 141, Duration: 121 ms`
   - **Лог:** `.artifacts/inventory-waste/green-application.txt`
2. `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryWasteRegistrationTests|FullyQualifiedName~InventoryWasteReplayTests|FullyQualifiedName~InventoryBalanceRegistrationTests|FullyQualifiedName~InventoryBalanceReplayTests|FullyQualifiedName~InventoryReceiptRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - **Exit code:** `0` (`ELAPSED_MS=9554`)
   - **Итог:** `Passed! - Failed: 0, Passed: 44, Skipped: 0, Total: 44, Duration: 6 s`
   - **Лог:** `.artifacts/inventory-waste/green-infrastructure.txt`

## Выбор интеграционных проверок и ограничения

- **Политика целевых интеграционных тестов** (`docs/decisions/2026-10-11-targeted-integration-tests.md`): данный сценарий записи и вынос общих запросов/кодека для write-репозиториев **не затрагивают** ни одного постоянного GET-сценария; прогоны на постоянной GET-БД не выбирались и не запускались.
- **Отложенная проверка PostgreSQL:** по условиям задания `BrewBotApp.Postgres.IntegrationTests` (включая `Commands/InventoryWasteDatabaseTests.cs`) только скомпилирован в Release (`0 Warnings, 0 Errors`). Подключения к PostgreSQL и исполнение мутирующих тестов (`InventoryWasteDatabaseTests`, `InventoryBalanceDatabaseTests`, runtime RED/GREEN для PostgreSQL) не выполнялись и остаются отложенными до отдельного разрешения.
- **Context7 MCP:** инструменты Context7 MCP отсутствовали в списке доступных инструментов данной сессии; дополнительный внешний поиск документации не потребовался, поскольку все используемые API (.NET 10, EF Core 10, Npgsql, `IncrementalHash`, `System.Text.Json`) совпадают с уже принятым кодом в `InventoryBalanceRepository` и `InventoryWriteLocks`.

## Очистка и подтверждение остановки

- Лишние временные файлы и рабочие процессы не создавались; в ignored каталоге `.artifacts/inventory-waste/` сохранены только журналы доказательств для независимой приёмки Codex:
  - `red-application.txt`, `red-infrastructure.txt`
  - `green-application.txt`, `green-infrastructure.txt`
  - `build-release.txt`, `root-style-check.txt`
- Сценарий `git diff` и состояние рабочего дерева проверены (`git status -sb`, `git diff --check`); старые файлы и правки пользователя не затронуты.
- Все команды, сборки, тесты и записи в файлы задачи полностью остановлены перед публикацией `RESULT`.
