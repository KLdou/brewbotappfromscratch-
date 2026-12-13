# Отчёт: Stage R1 — исправление приоритетных дефектов внешнего ревью (`MAJOR-01..15`, `SEC-01`, `SEC-05`, `PERF-06`)

- **Дата:** 2026-12-13
- **Ветка:** `feat/application` (базовый коммит `28f9e8e`)
- **Исполнитель:** Antigravity/Gemini (автономный режим без Codex по явному поручению пользователя: «вариант 1, разрешаю»)
- **Статус:** Завершено, проверено двумя независимыми параллельными ревьюерами, все проверки после финальных правок зелёные.

---

## 1. Объём выполненной работы

### 1.1. Серверные права на доменные мутации (`SEC-01`)
- Добавлены `CommandFailureKind.PermissionDenied`, свойство `IApplicationActorContext.CanMutateDomain`, интерфейс `ICommandAccessService` и реализация `CommandAccessService` (`server/src/BrewBotApp.Application/Common/Identity/`).
- Порядок проверок на границе Application для всех команд: `CancellationToken` -> `UserId == Guid.Empty` (`AuthenticationRequired`, `Field = null`) -> `!CanMutateDomain` (`PermissionDenied`, `Field = null`) -> `command is null` и валидация параметров.
- Подключено во всех 14 командных сервисах (38 командных методов). Read-only `*Queries` используют `IQueryAccessService.CheckAccess` и не требуют `CanMutateDomain`.
- Маппинг `CommandFailureKind.PermissionDenied -> QueryFailureKind.PermissionDenied` добавлен в `BrewPlanAdaptationQueries` и `RecipePreviewQueries`; `ICommandAccessService` зарегистрирован (scoped) в `AddBrewBotApplication`.

### 1.2. Инфраструктура, DI, UnitOfWork и persistence (`MAJOR-01..06`, `MAJOR-10`, `SEC-05`, `PERF-06`)
- **`MAJOR-01`:** `MigrationsHistoryTable("__EFMigrationsHistory", "public")` в `AddBrewBotPersistence`.
- **`MAJOR-02` / `PERF-06`:** `TimeProvider.System` и 8 stateless-калькуляторов через `TryAddSingleton`; в `AddBrewBotPersistence` добавлены `TryAddSingleton(TimeProvider.System)` и `IBrewVolumeAndEquipmentCalculator` (подтверждено DI-тестом с `ValidateScopes/ValidateOnBuild`).
- **`SEC-05`:** `BrewBotDbContextFactory` больше не содержит fallback-строки подключения; требуется `BREWBOT_DESIGN_CONNECTION`.
- **`MAJOR-03`:** `EfUnitOfWork.CommitCoreAsync` — `.WaitAsync(commitTimeout.Token)`.
- **`MAJOR-04/05/06`:** все write-репозитории коммитят транзакцию до возврата `Success` на replay-ветках; удалены лишние `SaveChangesAsync` перед `CommitAsync`; `LoadAndParseSingleAuditAsync<T>` проверяет единственность audit и освобождает `JsonDocument`; `BrewBotDbContext.AdvanceConcurrencyVersions` нормализует `UpdatedAt` через `.ToUniversalTime()`.
- **`MAJOR-10`:** `VerifyActiveUserAsync` во всех 4 методах `EquipmentWriteRepository`.

### 1.3. Доменные дефекты (`MAJOR-07..09`, `MAJOR-11..15`)
- **`MAJOR-07`:** отказ при `'\0'` в текстовом поиске (`CanonicalIngredientQueries`, `CanonicalIngredientSearchRepository`, `EquipmentQueries`, `BrewPlanQueries`, `RecipeQueries`).
- **`MAJOR-08/09`:** поупаковочное усечение свободного пула в `InventoryPackageMatchEvaluator`; канонические резервы в `InventoryMatchingQueries` загружаются всегда.
- **`MAJOR-11`:** `WaterCalculationQueries` — без fallback `snapshots[0]`, `Fermenter` не подставляет лимиты/boil-off котла.
- **`MAJOR-12`:** `WaterSaltInventoryClassifier` — пропорциональное распределение канонического резерва между бакетами солей без двойного вычитания.
- **`MAJOR-13/14`:** `BrewPlanAdaptationQueries` — последовательное списание пула (`Math.Truncate` для `each`), раздельные `Boil`/`Whirlpool`, диагностика `MissingHopWhirlpoolTime`.
- **`MAJOR-15`:** `BrewPlanAdaptationReadRepository` — фильтр по единице и расчёт резерва по `INV-13`.

### 1.4. Документация и PG-тесты
- Обновлены `docs/agent-tools/README.md` и карточки инструментов (20 файлов `docs/agent-tools/`).
- В `BrewBotApp.Postgres.IntegrationTests` исправлены устаревшие фикстуры/скоупы под реальную схему (`ck_equipment_value_kind`, двухшаговая вставка `Draft -> Started` с `FrozenRevisionId`, `UnmappedPackageId`, разделение скоупов после ожидаемых откатов UoW).

---

## 2. Доказательства TDD (`RED -> GREEN`)

- **`SEC-01`:** `CommandAccessServiceTests` и сценарии `CanMutateDomain == false` по командным сервисам -> GREEN.
- **`MAJOR-01..06`, `MAJOR-10`, `SEC-05`, `PERF-06`:** `ReplayUnitOfWorkNonPoisoningTests`, `UnitOfWorkDependencyInjectionTests`, `UnitOfWorkPhaseTests`, `AccountWriteReplayTests`, `EquipmentWriteReplayTests` — 13/13 RED -> GREEN.
- **`MAJOR-07..09`, `MAJOR-11..15`:** 24 поведенческих RED-кейса (включая Whirlpool/`MissingHopWhirlpoolTime`) -> GREEN.
- **`Postgres.IntegrationTests`:** 106/112 -> 110/112 -> 112/112 (исправление устаревших фикстур).

---

## 3. Двойное независимое ревью и исправления

1. **Code Reviewer** (`56254814-1454-4b8f-9a2e-0f14d1947a8f`): 0 Critical, 0 Major, 1 Minor — неиспользуемый параметр `IUnitOfWork unitOfWork` в `InventoryOperationPersistence.ExecuteCommitWithConflictMappingAsync` и 4 приватных обёртках. **Исправлено:** параметр удалён из метода, обёрток и вызовов в `AccountWriteRepository`, `EquipmentWriteRepository`, `InventoryMappingRepository`, `InventoryPackageWriteRepository`, `MeasurementDeviceWriteRepository`, `WaterProfileWriteRepository`.
2. **Logical & Plan/Spec Compliance Auditor** (`890d812a-4e21-4c31-b438-e8849bc8691d`): код и схема соответствуют; 4 минорных расхождения в прозе карточек. **Исправлено:** `account/profile-settings.md`, `equipment/measurement-devices.md`, `inventory/balance-correction.md`, `inventory/package-mapping.md`, `inventory/receipt.md`, `inventory/waste.md`, `inventory/package-updates.md`, `equipment-queries.md`, `plans/list.md`, `recipes/list-details.md`.

После правок заново выполнены форматирование, стиль, сборка и все тестовые наборы.

---

## 4. Финальная верификация (после всех правок), `LogicalCPUs=16`

| Проверка | Параллелизм | Результат | Время |
| --- | --- | --- | --- |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | default | exit `0` | — |
| `dotnet csharpier check server` | default | exit `0`, `Checked 1276 files` | `4.09 s` |
| `git diff --check` | — | exit `0` | — |
| `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` | `-m` | `0 Warning(s), 0 Error(s)`, 10 проектов | `21.90 s` |
| `BrewBotApp.Application.Tests` | `MaxCpuCount=0 xUnit.MaxParallelThreads=0` | **893/893** | `2.77 s` |
| `BrewBotApp.BrewingCalculations.Tests` | `MaxCpuCount=0 xUnit.MaxParallelThreads=0` | **188/188** | `2.21 s` |
| `BrewBotApp.Get.IntegrationTests` (9 `GetScenario`: `canonical.search`, `equipment.list`, `recipes.list`, `plans.list`, `inventory.matching`, `water_calculation.volumes`, `water_calculation.salts`, `plans.adaptation`, `plans.substitution`; persistent read-only `inventory-history-v1`) | `MaxCpuCount=0 xUnit.MaxParallelThreads=0` | **38/38** | `12.50 s` |
| `BrewBotApp.Infrastructure.Tests` | `MaxCpuCount=0 xUnit.MaxParallelThreads=0` | **2306/2306** | `110.36 s` |
| `BrewBotApp.Postgres.IntegrationTests` (явно разрешено пользователем) + `TestSupport.dll cleanup` | `MaxCpuCount=0 xUnit.MaxParallelThreads=4` (ограничение из-за 300 с бюджета `OwnedDatabaseMaintenanceGate` при 16 параллельных миграциях) | **112/112**, `PostgresTestExit=0`, `CleanupExit=0` | `339.53 s` |

Во всех прогонах `Failed: 0, Skipped: 0`.

### Изменённые файлы (163 + отчёт)
`docs/agent-tools/` 20; `Application src` 28; `Infrastructure src` 20; `Application.Tests` 41; `Infrastructure.Tests` 42; `Postgres.IntegrationTests` 10; `Get.IntegrationTests` 2. Новые файлы: `CommandAccessService.cs`, `ICommandAccessService.cs`, `CommandAccessServiceTests.cs`, `WaterSaltInventoryClassifierTests.cs`, `CanonicalIngredientSearchRepositoryTests.cs`, `ReplayUnitOfWorkNonPoisoningTests.cs`.

---

## 5. Ограничения и очистка

- **Отложено в Phase 4:** `VerifyActiveUserAsync` в остальных 8 write-репозиториях (`BrewPlanWriteRepository`, `BrewPlanLifecycleWriteRepository`, `BrewSessionWriteRepository`, `InventoryBalanceRepository`, `InventoryMappingRepository`, `InventoryPackageWriteRepository`, `InventoryReceiptRepository`, `InventoryWasteRepository`).
- **`scripts/check-code-style.ps1`** запускает `csharpier check .` по всему корню и падает только на нетронутой неотслеживаемой `Calculators/`; на `server/` все проверки проходят.
- **Сторонние файлы** (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/planning/2026-10-07-roadmap.md`, `Calculators/`, `ExternalReview/`, `Label.jpg`, `transcriber/`, `external knowledge/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/planning/plan for updating roadmap.md`) не изменялись и не индексировались.
- **Очистка:** `.artifacts/pg-ownership` удалён в `finally`, `CleanupExit=0`; `.env` не читался и не попал в логи/отчёт.
- Все команды и записи задачи остановлены.
