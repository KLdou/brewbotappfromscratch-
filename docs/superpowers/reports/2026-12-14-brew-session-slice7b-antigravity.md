# Отчёт: Slice 7B — фактический расход ингредиентов, складские и резервные эффекты, исправления, прогноз и хронология (`BRE-04`, `BRE-05`, `BRE-06`, `BRE-12`, `BRE-21`)

- **Дата:** 2026-12-14
- **Ветка:** `feat/application` (после коммитов `d306c3c` и `5e6cd7e`)
- **Спецификация:** [2026-12-14-brew-session-usage-forecast-timeline-design.md](../specs/2026-12-14-brew-session-usage-forecast-timeline-design.md)
- **Статус:** Завершено и проверено; все не-мутирующие тестовые наборы и доступные целевые PostgreSQL GET-сценарии зелёные.

---

## 1. Объём выполненной работы

### 1.1. Application (`BrewBotApp.Application/BrewSessions/`)
- **Контракты и DTO:**
  - `IBrewSessionUsageCommands` (`RecordIngredientUsageAsync`, `CorrectIngredientUsageAsync`, `AssociateStandaloneTransactionAsync`) + `BrewSessionUsageCommands` с проверками `CancellationToken` -> `ICommandAccessService.CheckMutationAccess()` (`AuthenticationRequired` / `PermissionDenied`, `Field = null`) -> валидация входов -> детерминированный SHA-256 `RequestHash` (`BrewSessionUsageRecordRequestHash`, `BrewSessionUsageCorrectionRequestHash`, `BrewSessionUsageAssociateRequestHash`).
  - `IBrewSessionAnalysisQueries` (`ForecastActualCompositionAsync`, `ListSessionTimelineAsync`) + `BrewSessionAnalysisQueries` (`IQueryAccessService.CheckAccess()`, read-only доступ для viewer).
  - Репозиторные интерфейсы `IBrewSessionUsageWriteRepository`, `IBrewSessionAnalysisReadRepository`.
  - Модели команд (`RecordBrewIngredientUsageCommand`, `CorrectBrewIngredientUsageCommand`, `AssociateBrewUsageTransactionCommand` + `Prepared*`), запросов (`BrewSessionActualForecastQuery`, `BrewSessionTimelineQuery`) и результатов (`BrewIngredientUsageOperationResult`, `BrewSessionActualForecast`, `BrewSessionTimelinePage`, `AffectedBrewPlanImpact`, `StandaloneTransactionAssociationPreview`, `BrewSessionUsageWarning`).
- **Доменные калькуляторы:**
  - `BrewSessionReservationImpactCalculator`: первоочередное исполнение собственного резерва плана (`Active -> Fulfilled`), пересчёт дефицита по остальным планам с приоритетом наиболее поздней плановой даты (`ScheduledAt` / `ScheduledOn`) и флагом `RequiresTargetPlanClarification` при совпадении/отсутствии дат, сохранение статуса `Active` у затронутых планов для корректного `GetPlanCoverageAsync`, а также откат собственного резерва при уменьшении расхода в активной сессии.
  - `BrewSessionActualForecastCalculator`: расчёт прогнозируемых объёмов, OG, FG, ABV, цвета (EBC) и горечи (IBU) через `IBrewRecipeAndBatchCalculator` без изменения `BrewPlan` и `RecipeVersion`, с маркировкой `IsBitternessIncomplete` при неизвестной альфа-кислоте или тайминге хмеля.

### 1.2. Infrastructure & DI (`BrewBotApp.Infrastructure/`)
- `BrewSessionUsageWriteRepository` (`BrewSessionUsageWriteRepository.cs`, `.Corrections.cs`, `.Helpers.cs`):
  - Глобальный порядок advisory-блокировок без deadlock: `Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession`.
  - Двухфазная вставка `BrewIngredientUsageRow.CurrentRevisionId` (`NOT DEFERRABLE` FK) с `SuppressConcurrencyVersionAdvance()` для сохранения `ConcurrencyVersion = 1L` при создании.
  - Чистый откат (`RollbackCleanAsync`) на всех ранних ошибках и непишущих шлюзах (`InsufficientPhysicalStock`, `ConfirmationRequired`), не отравляющий scoped `IUnitOfWork`.
  - Полное разделение леджера в `BRE-05`: возврат физического остатка только по `StockEffect` (`InventoryTransaction(Kind = "Correction")`); отмена `Associate`-связей через `UsageLedgerAllocation(Kind = "ReverseAssociation")` без возврата остатка на склад; атомарная замена упаковки; сохранение терминального статуса `Completed`/`Cancelled`.
  - Идемпотентный replay через `BrewSessionUsageAuditSnapshots` и `DomainAuditRow`.
- `BrewSessionAnalysisReadRepository`: strictly `.AsNoTracking()`, owner-scoped чтение источника прогноза и хронологической ленты `BrewEvent` + истории ревизий и аллокаций.
- Зарегистрировано в `DependencyInjection.cs` (`AddBrewBotApplication`, `AddBrewBotPersistence`), `PostgresCommandTestServiceCollectionExtensions.cs` и `PersistentGetFixture.cs`.

### 1.3. Каталог tools и документация
- Создана карточка [docs/agent-tools/sessions/usage-and-analysis.md](../../agent-tools/sessions/usage-and-analysis.md) и добавлены 5 строк в [docs/agent-tools/README.md](../../agent-tools/README.md).

---

## 2. Доказательства TDD (`RED -> GREEN`)

1. **Application RED:** запущены 4 новых тестовых класса (`BrewSessionReservationImpactCalculatorTests`, `BrewSessionActualForecastCalculatorTests`, `BrewSessionUsageCommandsTests`, `BrewSessionAnalysisQueriesTests`) с заглушками `NotImplementedException` -> **10/10 Failed (`NotImplementedException`)**.
2. **Application GREEN:** после реализации калькуляторов, сервисов и двух правок по ревью (дефицит/статус резервов и частичные патчи `ExtractPercent`/`ConcentrationPercent`) -> **11/11 Passed, 0 Failed**.
3. **Infrastructure & GET:** добавлены `BrewSessionSlice7BRegistrationTests`, `BrewSessionAnalysisReadRepositoryTests`, `BrewSessionUsageWriteReplayTests`, `BrewSessionAnalysisReadTests` (`sessions.forecast`), а также `BrewSessionSlice7BDatabaseTests` (только компиляция).

---

## 3. Финальная верификация (`LogicalCPUs=16`)

| Проверка | Параллелизм / Настройки | Результат | Время |
| --- | --- | --- | --- |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | default | exit `0` | — |
| `dotnet csharpier check server` | default | exit `0`, `Checked 1328 files` | `4.75 s` |
| `git diff --check` | — | exit `0` | — |
| `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` | `-m`, 10 проектов | `0 Warning(s), 0 Error(s)` | `7.71 s` (финальная); `23.19 s` (после правок репозитория) |
| `BrewBotApp.Application.Tests` | `MaxCpuCount=0 xUnit.MaxParallelThreads=0` | **918/918**, `Failed: 0, Skipped: 0` | `2.88 s` |
| `BrewBotApp.BrewingCalculations.Tests` | `MaxCpuCount=0 xUnit.MaxParallelThreads=0` | **188/188**, `Failed: 0, Skipped: 0` | `2.24 s` |
| `BrewBotApp.Infrastructure.Tests` | `MaxCpuCount=0 xUnit.MaxParallelThreads=0` | **2323/2323**, `Failed: 0, Skipped: 0` | `110.96 s` |
| `BrewBotApp.Get.IntegrationTests` (`sessions.forecast`, `sessions.progress`) | `MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `inventory-history-v1` | **2/2**, `Failed: 0, Skipped: 0` | `7.83 s` |

---

## 4. Ограничения, отложенные проверки и очистка

- **Целевая GET-проверка `sessions.timeline`:** при первом прогоне против `inventory-history-v1` получена ошибка `42501: permission denied for table brew_event` (у read-only роли `inventory-history-v1` ещё нет `GRANT SELECT` на `brew_event`). По политике персистентная БД не модифицировалась; тест `sessions.timeline` отложен до выдачи `GRANT SELECT` на `brew_event` и `usage_ledger_allocation`.
- **Мутирующие PostgreSQL-тесты (`BrewSessionSlice7BDatabaseTests`):** скомпилированы в составе `BrewBotApp.Postgres.IntegrationTests`, но **не запускались** в соответствии с [политикой целевых интеграционных тестов](../../decisions/2026-10-11-targeted-integration-tests.md) (схема БД не менялась, явного запроса на прогон мутирующих наборов не было).
- **Очистка и стоп:** временные файлы не создавались; `.env` и секреты в отчёт не попадали; сторонние неотслеживаемые каталоги (`Calculators/`, `ExternalReview/`, `Label.jpg`, `transcriber/`, `external knowledge/`, и др.) не затрагивались. Все команды и записи задачи остановлены.
