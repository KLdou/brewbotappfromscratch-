# Приёмка: APP-MES-08C-RECALC — явная команда расчёта и сохранения ActualResult

- **Task ID:** `APP-MES-08C-RECALC`
- **Branch / Base HEAD:** `feat/application` / `c91b31df6618de7ac76fe6e1b7dd6be5cc22b177`
- **Plan:** `docs/superpowers/plans/2026-12-21-brew-actual-results-recalculate.md`
- **Implementer Report:** `docs/superpowers/reports/2026-12-21-brew-actual-results-recalculate-antigravity.md`
- **Reviewer:** Neon (в роли Codex)
- **Status:** ACCEPTED

## 1. Проверка `ExternalReview/`

Обнаружены 7 новых файлов в `ExternalReview/` и зарегистрированы в `docs/development/external-reviews.csv` (`total=44, unregistered=0`).
Релевантные P2/P3 замечания по `BrewActualResultCalculator`/`BrewActualResultWriter` из `brewbot-review-89258e4f9282.md` и `brewbot-review-c7b7fcad30d3.md` поставлены в следующую задачу `APP-MES-08C-HARDEN` (ни одно из них не является регрессией `APP-MES-08C-RECALC`).

## 2. Независимая проверка кода, тестов и контрактов

- Allowlist соблюдён; исключения (`BrewActualResultWriter*.cs`, `BrewActualResultCalculator*.cs`, существующие write-репозитории, схема/миграции, GET-запросы, `EfUnitOfWork`, `BrewBotDbContext`, `.agent-exchange/mailbox.json`) не затрагивались.
- **Application (`BrewBotApp.Application/BrewMeasurements`):**
  - `IBrewActualResultCommands` / `BrewActualResultCommands`: проверка отмены и `ICommandAccessService.CheckMutationAccess` до валидации и replay; `UserId` строго из доверенного контекста.
  - `BrewActualResultValidation` и `BrewActualResultHash` (подтверждён независимый 85-байтный SHA-256 вектор `c92ca27ae8293a0945bc69ff2334433aa771333cf75402acb9779622ecc836b4`).
- **Infrastructure (`BrewBotApp.Infrastructure`):**
  - `BrewActualResultWriteRepository` (`.Projections.cs`, `.Replay.cs`), `BrewActualResultAuditSnapshots`, `DependencyInjection.cs`:
    - dirty `ChangeTracker` guard, порядок блокировок `idempotency → OwnerSession` (при replay — только `idempotency`), целевое отцепление устаревшего `Unchanged` `BrewSessionRow`;
    - 3-фазный flush в одной транзакции (Фаза 1: единственное продвижение версии с сохранением прежнего `CurrentCalculationId` → `IBrewActualResultWriter.StageAsync` → Фаза 2: расчёт, входы, созданные поправки, `DomainOperationRow`, `BrewEventRow("ActualResultCalculated")`, основной `DomainAuditRow` `schemaVersion=1` и связи `MeasurementCorrection` → Фаза 3: `CurrentCalculationId` под `SuppressConcurrencyVersionAdvance()`);
    - чистый откат через `DisposeAsync()` при ошибке `StageAsync` после Фазы 1; `mainAuditDetails?.Dispose()` на всех ошибочных ветках;
    - строгий replay по неизменяемому графу БД без чтения живой `BrewSessionRow`/выборов/шагов/расходов, с проверкой биекции связей аудита, отсутствием колонок подтверждения и освобождением всех `JsonDocument` в `finally`.
- **Тесты и SQL:**
  - Npgsql `.ToQueryString()` доказал корректность всех 6 запросов (`BrewActualResultCommandSqlTests`).
  - Проверены `EfUnitOfWork` (dirty guard, 3-фазный flush, `DbUpdateConcurrencyException`, `uq_domain_operation_idempotency`, несвязанное исключение, отмена), реальный `BrewBotDbContext` (одно продвижение версии в Фазе 1 и подавление в Фазе 3) и DI-регистрации (`ValidateScopes`, `ValidateOnBuild`).
- **Каталог инструментов:** создана карточка `docs/agent-tools/measurements/actual-results.md` (`brew_actual_result_recalculate`) и добавлена строка в `docs/agent-tools/README.md`.

## 3. Подтверждённые проверки (из `.artifacts/APP-MES-08C-RECALC/`)

- Поведенческий RED:
  - `red-app.trx`: `outcome=Failed total=10 executed=10 passed=0 failed=10 notExecuted=0` (exit `1`).
  - `red.trx`: `outcome=Failed total=14 executed=14 passed=0 failed=14 notExecuted=0` (exit `1`).
- Целевой GREEN:
  - `green-app.trx`: `outcome=Completed total=10 executed=10 passed=10 failed=0 notExecuted=0` (exit `0`).
  - `green.trx`: `outcome=Completed total=14 executed=14 passed=14 failed=0 notExecuted=0` (exit `0`).
- Полные параллельные unit-наборы (`Release -m --no-build`, 16 логических процессоров):
  - `app.trx`: `outcome=Completed total=1147 executed=1147 passed=1147 failed=0 notExecuted=0` (exit `0`).
  - `infra.trx`: `outcome=Completed total=2846 executed=2846 passed=2846 failed=0 notExecuted=0` (exit `0`).
- Стиль, diff и сборка: `format-style.log`, `csharpier.log`, `style-check.log`, `diff-check.log`, `build.log` (`Release -m`, `0 Error(s)`, `0 Warning(s)`) — exit `0`.

## 4. Политика целевых интеграций и очистка

- Клиентские GET-пути и схема БД не изменялись; живые интеграционные запуски PostgreSQL не выбирались (`docs/decisions/2026-10-11-targeted-integration-tests.md`). Мутирующие проверки БД отложены.
- Временный каталог `.artifacts/APP-MES-08C-RECALC/` удалён после приёмки; план и отчёты сохранены в Git.
