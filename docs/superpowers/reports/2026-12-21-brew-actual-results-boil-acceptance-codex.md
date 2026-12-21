# Приёмка: APP-MES-08C-BOIL — выбор фактического шага кипячения

- **Task ID:** `APP-MES-08C-BOIL`
- **Branch / Base HEAD:** `feat/application` / `50fb8b27a199336a05c7f75eb414310687abfa4a`
- **Plan:** `docs/superpowers/plans/2026-12-21-brew-actual-results-boil.md`
- **Implementer Report:** `docs/superpowers/reports/2026-12-21-brew-actual-results-boil-antigravity.md`
- **Reviewer:** Neon (в роли Codex)
- **Status:** ACCEPTED

## 1. Проверка `ExternalReview/`

`./artifacts/reusable/get-external-review-status.ps1`: 37 записей, 0 незарегистрированных. Новых неинвентаризованных ревью, блокирующих задачу, нет.

## 2. Независимая проверка кода, тестов и контрактов

- Allowlist соблюдён; несвязанные/старые файлы и `.agent-exchange/mailbox.json` не изменялись.
- **Application (`BrewBotApp.Application/BrewSessions`):**
  - `IBrewSessionBoilStepCommands` / `BrewSessionBoilStepCommands`: проверка отмены и `ICommandAccessService.CheckMutationAccess` до валидации и replay; `UserId` строго из доверенного контекста.
  - `BrewSessionBoilStepValidation`: переиспользует `BrewSessionValidation.TryValidateIdempotencyKey`, нормализует `Set`/`Clear` (`Trim()` + `OrdinalIgnoreCase`), проверяет 64-символьный нижний hex `ConfirmedPreviewHash`, формирует стабильные тексты и коды последствий без обещаний автопересчёта.
  - `BrewSessionBoilStepHash`: request hash (`brew-session-boil-step-change:v1`, контрольный вектор 140 байт, SHA-256 `21f93d4b011c29512d940dd9428de4a3b4430285d26a5b17ffc70a1c193e281a`) и preview hash (`brew-session-boil-step-preview:v1`), привязывающий владельца, ключ, намерение, версию сессии, план/ревизию, оба полных снимка, `CurrentCalculationId`, коды последствий и UTC-окно.
  - Изолированный `IBrewSessionBoilStepConfirmationContext` + fail-closed `UnavailableBrewSessionBoilStepConfirmationContext` по умолчанию.
- **Infrastructure (`BrewBotApp.Infrastructure`):**
  - `BrewSessionBoilStepWriteRepository` (`.Confirmation.cs`, `.Projections.cs`, `.Replay.cs`), `BrewSessionBoilStepAuditSnapshots`, `DependencyInjection.cs` (`TryAddScoped` для fail-closed контекста подтверждения):
    - dirty `ChangeTracker` guard до транзакции; порядок блокировок `idempotency → OwnerSession` (при replay — только `idempotency`);
    - целевое отцепление устаревшего `Unchanged` `BrewSessionRow` без `ChangeTracker.Clear()`;
    - пакетная узкая `AsNoTracking` проекция шагов по `(UserId, BrewSessionId, stepIds)`;
    - сверка замороженных `BrewPlanId`/`PlanRevisionId`, ограничение `Timed` + `Pending`/`Active`/`Completed` для нового `Set`, разрешение `Clear`/замены ранее выбранного `Skipped`/`Cancelled`;
    - чтение `TimeProvider` UTC (усечённого до 1 мкс) **после** асинхронной проверки фактов и сообщения, проверка переполнения и границы `issued <= confirmed <= now < expires`;
    - единственное продвижение `ConcurrencyVersion` сессии даже при `UpdatedAt == now`, очистка `CurrentCalculationId`, неизменность самого шага/статусов/расходов/склада;
    - атомарная запись `DomainOperationRow`, `BrewEventRow` (`BoilStepSelectionChanged`) и `DomainAuditRow` (`schemaVersion = 1`);
    - строгий replay по неизменяемым фактам без выборки байтов `ConfirmationCallbackDigest`, с проверкой криптографической связи `PreviewHash` и освобождением всех `JsonDocument` в `finally`.
- **Тесты и SQL:**
  - Npgsql `.ToQueryString()` доказал корректность WHERE/составных ключей/узких проекций/отсутствия утечки digest для всех 5 запросов (`BrewSessionBoilStepSqlTests`).
  - Проверены `EfUnitOfWork` (dirty guard, отмена, конкуренция, `uq_domain_operation_idempotency`, несвязанное исключение, повторный preview→confirm→replay в одном scope), реальный `BrewBotDbContext` (одно продвижение версии при `UpdatedAt == now`) и DI-регистрации (`ValidateScopes`, `ValidateOnBuild`).
- **Каталог инструментов:** создана карточка `docs/agent-tools/sessions/boil-step.md` (`brew_session_change_boil_step`) и обновлена строка в `docs/agent-tools/README.md`.

## 3. Подтверждённые проверки (из `.artifacts/APP-MES-08C-BOIL/`)

- Поведенческий RED:
  - `red.trx`: `outcome=Failed total=22 executed=22 passed=2 failed=20 notExecuted=0` (exit `1`).
  - `red-app.trx`: `outcome=Failed total=11 executed=11 passed=0 failed=11 notExecuted=0` (exit `1`).
- Целевой GREEN:
  - `green.trx`: `outcome=Completed total=22 executed=22 passed=22 failed=0 notExecuted=0` (exit `0`).
  - `green-app.trx`: `outcome=Completed total=11 executed=11 passed=11 failed=0 notExecuted=0` (exit `0`).
- Полные параллельные unit-наборы (`Release -m --no-build`, 16 логических процессоров):
  - `infra.trx`: `outcome=Completed total=2832 executed=2832 passed=2832 failed=0 notExecuted=0` (exit `0`).
  - `app.trx`: `outcome=Completed total=1137 executed=1137 passed=1137 failed=0 notExecuted=0` (exit `0`).
- Стиль, diff и сборка: `style-checks.log` (`tool-restore`, `format-style`, `csharpier`, `check-code-style.ps1`, `git diff --check`) — exit `0`; `build.log` (`Release -m`, `0 Error(s)`, `0 Warning(s)`) — exit `0`.

## 4. Политика целевых интеграций и очистка

- Клиентские GET-пути не изменялись, схема БД не менялась; живые интеграционные запуски PostgreSQL не выбирались (`docs/decisions/2026-10-11-targeted-integration-tests.md`). Мутирующие проверки БД отложены.
- Временный каталог `.artifacts/APP-MES-08C-BOIL/` удалён после приёмки; план и отчёты сохранены в Git.
