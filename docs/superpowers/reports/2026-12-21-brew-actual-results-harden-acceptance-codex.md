# Приёмка: APP-MES-08C-HARDEN — усиление инвариантов Calculator и Writer

- **Task ID:** `APP-MES-08C-HARDEN`
- **Branch / Base HEAD:** `feat/application` / `b8a9d74d7ede56cdb03e1523e3289d965e60be9e`
- **Plan:** `docs/superpowers/plans/2026-12-21-brew-actual-results-harden.md`
- **Implementer Report:** `docs/superpowers/reports/2026-12-21-brew-actual-results-harden-antigravity.md`
- **Reviewer:** Neon (в роли Codex)
- **Status:** ACCEPTED

## 1. Проверка `ExternalReview/`

`./artifacts/reusable/get-external-review-status.ps1`: 44 записи, 0 незарегистрированных.
В `docs/development/external-reviews.csv` обновлены диспозиции:
- `brewbot-review-89258e4f9282.md` → `PARTIAL` (P2 #1 отклонён решением пользователя 2026-12-21; P2 #2 закрыт этой задачей; P3 остаются открытыми).
- `brewbot-review-c7b7fcad30d3.md` → `PARTIAL` (P2 #1, P2 #2 и P3 #1 закрыты этой задачей; P3 #2 остаётся открытым).

## 2. Независимая проверка кода, тестов и контрактов

- Allowlist соблюдён; исключения не затронуты.
- `BrewActualResultCalculator.Bitterness.cs`: при `boilStep is not null && !boilStepEligible` явно привязанный действующий `Hop` сохраняется в `UsageInputs`, при `OccurredAt == null` добавляется `USAGE_OCCURRED_AT_MISSING:<UsageId:D>`, длительность и IBU не выдумываются; поведение для неизвестного вида расхода не изменено (решение пользователя от 21 декабря).
- `BrewActualResultWriter.Measurements.cs` и `BrewActualResultWriter.Inputs.cs`:
  - `MatchesCorrectionOutcome` проверяет все 9 полей существующего кандидата поправки перед постановкой строк в `IUnitOfWork` (иначе `InvalidData("MeasurementInputs")`, 0 строк);
  - строгий контракт снимка `ActualResult` отклоняет непустые `PredictedIntoFermenterMl`, `ColorEbc`, `EffectiveEfficiencyPercent`, `EffectiveEfficiencyBasis`, `EfficiencySource != "Unknown"` и `null`-коллекции (`InvalidData("CalculationSnapshot")`, 0 строк).
- `BrewActualResultWriter.Projections.cs` и `BrewActualResultWriter.Usages.cs`: `BuildUsageEventsBatchQueryable` выполняет `INNER JOIN` с `brew_usage_revision` по `(UserId, BrewSessionId, UsageId, OperationId)` (подтверждено в Npgsql `.ToQueryString()`), в памяти пары вне `activePairs` пропускаются до проверки ID события.

## 3. Подтверждённые проверки (из `.artifacts/APP-MES-08C-HARDEN/`)

- Поведенческий RED:
  - `red.trx`: `outcome=Failed total=34 executed=34 passed=29 failed=5 notExecuted=0` (exit `1`).
  - `red-app.trx`: `outcome=Failed total=67 executed=67 passed=65 failed=2 notExecuted=0` (exit `1`).
- Целевой GREEN:
  - `green.trx`: `outcome=Completed total=34 executed=34 passed=34 failed=0 notExecuted=0` (exit `0`).
  - `green-app.trx`: `outcome=Completed total=67 executed=67 passed=67 failed=0 notExecuted=0` (exit `0`).
- Полные параллельные unit-наборы (`Release -m --no-build`, 16 логических процессоров):
  - `infra.trx`: `outcome=Completed total=2849 executed=2849 passed=2849 failed=0 notExecuted=0` (exit `0`).
  - `app.trx`: `outcome=Completed total=1149 executed=1149 passed=1149 failed=0 notExecuted=0` (exit `0`).
- Стиль, diff и сборка: `tool-restore`, `format-style`, `csharpier`, `check-code-style`, `git diff --check`, `build.log` (`Release -m`, `0 Error(s)`, `0 Warning(s)`) — exit `0`.

## 4. Политика целевых интеграций и очистка

- Клиентские GET-пути и схема БД не изменялись; живые интеграционные запуски PostgreSQL не выбирались (`docs/decisions/2026-10-11-targeted-integration-tests.md`).
- Временный каталог `.artifacts/APP-MES-08C-HARDEN/` удалён после приёмки; план и отчёты сохранены в Git.
