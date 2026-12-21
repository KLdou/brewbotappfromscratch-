# Приёмка: APP-MES-08C-ROLES — явная плотность до кипячения

- **Task ID:** `APP-MES-08C-ROLES`
- **Branch / Base HEAD:** `feat/application` / `4eacf447e5db3abeac04874999471113350cec5b`
- **Plan:** `docs/superpowers/plans/2026-12-21-brew-actual-results-roles.md`
- **Implementer Report:** `docs/superpowers/reports/2026-12-21-brew-actual-results-roles-antigravity.md`
- **Reviewer:** Neon (в роли Codex)
- **Status:** ACCEPTED

## 1. Проверка `ExternalReview/`

`./artifacts/reusable/get-external-review-status.ps1`: 37 записей, 0 незарегистрированных. Новых неинвентаризованных ревью, блокирующих задачу, нет.

## 2. Независимая проверка кода, тестов и контрактов

- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementSelectionValidation.cs`: роль `PreBoilGravity` добавлена в `allowedRoles` с нормализацией `Trim()` + `OrdinalIgnoreCase` → каноническое `"PreBoilGravity"`.
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs`:
  - `IsCompatible` разрешает `PreBoilGravity` строго для `Density + PreBoil + BeforeAlcohol`;
  - в `BuildRevisionConsequences` / `BuildRevisionConsequenceCodes` и `BuildSelectionChangeConsequences` / `BuildSelectionChangeConsequenceCodes` добавлены тексты и стабильные коды последствий для Tinseth IBU (`RolePreBoilGravityAffectsIbu`, `RolePostBoilVolumeAffectsIbu`, `IbuUnavailableWithoutPreBoilGravity`, `IbuUnavailableWithoutPostBoilVolume`) с сохранением `RoleVolumeCheckpointAffected:PostBoilVolume` и без обещаний по ABV, эффективности или готовому пересчёту.
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.cs`: временная ветка для `PreBoilGravity` в `IsCompatibleRole` удалена; проверка делегирует напрямую в `BrewMeasurementRoleRules.IsCompatible`.
- Аудит `v2`, версии хешей (`BrewMeasurementRevisePreview:v3`, `BrewMeasurementSelectionPreview:v2`), алгоритм replay и исходники Infrastructure не изменялись.
- Тесты (`BrewMeasurementPreBoilGravityTests.cs`, `BrewMeasurementWritePreBoilGravityTests.cs`) независимо проверяют матрицу совместимости, негативные кейсы, владение, устаревшие версии/ревизии, границу подтверждения 30:00, независимые поправки и `Unavailable`, отсутствие влияния на OG/FG и replay с нулём записей.
- Карточки инструментов синхронизированы: `docs/agent-tools/measurements/{list,detail,record-and-revise,selection-and-corrections}.md` и строка `brew_measurement_change_selection` в `docs/agent-tools/README.md` (`7 ролей`).

## 3. Подтверждённые проверки (из `.artifacts/APP-MES-08C-ROLES/`)

- Поведенческий RED:
  - `red.trx`: `outcome=Failed total=74 executed=74 passed=70 failed=4 notExecuted=0` (4 новых теста упали поведенчески).
  - `red-app.trx`: `outcome=Failed total=233 executed=233 passed=228 failed=5 notExecuted=0` (5 новых кейсов упали поведенчески).
- Целевой GREEN:
  - `green.trx`: `outcome=Completed total=74 executed=74 passed=74 failed=0 notExecuted=0`.
  - `green-app.trx`: `outcome=Completed total=233 executed=233 passed=233 failed=0 notExecuted=0`.
- Полные параллельные unit-наборы (`Release -m --no-build`, 16 логических процессоров):
  - `infra.trx`: `outcome=Completed total=2810 executed=2810 passed=2810 failed=0 notExecuted=0`.
  - `app.trx`: `outcome=Completed total=1126 executed=1126 passed=1126 failed=0 notExecuted=0`.
- Форматирование, стиль, diff и сборка:
  - `tool-restore.log`, `format-style.log` (`IDE0011 IDE0009 IDE1006`), `csharpier.log`, `style-check.log`, `diff-check.log`, `build.log` (`Release -m`, `0 Warning(s)`, `0 Error(s)`).

## 4. Политика целевых интеграций и очистка

- Клиентские GET-пути чтения не изменялись; интеграционные наборы PostgreSQL не выбирались и не запускались. Мутирующие проверки БД отложены согласно `docs/decisions/2026-10-11-targeted-integration-tests.md`.
- Временный каталог `.artifacts/APP-MES-08C-ROLES/` удаляется после приёмки; план и отчёты сохраняются в Git.
