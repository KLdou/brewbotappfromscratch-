# APP-MES-08C-CALC и CALC-C1 · Отчёт независимого ревью и приёмки (Antigravity)

- **Дата:** 2026-12-19
- **Ветка / базовый HEAD:** `feat/application` / `9b0ca79cb9aaf8891f8242dff68889c2c925087d`
- **Рабочий корень:** `D:\Projects\brewbotappfromscratch`
- **Сессия:** `48736138-32dc-4928-8ec6-c65d6c5c8590`
- **Исполнитель ревью:** Antigravity (выполнено напрямую по явному запросу пользователя без Codex)
- **Планы:** [APP-MES-08C-CALC](../plans/2026-12-18-brew-actual-results-calculation.md), [APP-MES-08C-CALC-C1](../plans/2026-12-18-brew-actual-results-calculation-c1.md)
- **Отчёты реализации:** [CALC](2026-12-18-brew-actual-results-calculation-antigravity.md), [CALC-C1](2026-12-18-brew-actual-results-calculation-c1-antigravity.md)
- **Среда:** Windows, .NET SDK `10.0.401`, EF Core `10.0.12`, xUnit `2.9.3`, логических CPU: **16**, Release / `net10.0`, параллельность: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, сборка `-m`.

## 1. Итоги ревью и внесённые исправления

Проверены все production-файлы (`IBrewActualResultCalculator`, `BrewActualResultCalculator*.cs`, DTO в `Models/Results/`, `BrewSessionHopForm.cs`, diff `BrewSessionActualForecastCalculator.cs` и `DependencyInjection.cs`), все тесты в `BrewBotApp.Application.Tests/BrewMeasurements/` и `BrewActualResultRegistrationTests.cs`, а также соответствие ограничениям `BrewCalculationConfiguration`, `BrewUsageRevisionConfiguration`, `CalculationUsageInputConfiguration` и `BrewMeasurementRoleRules`.

Все три дефекта C1 (отсутствующий `OccurredAt` при `EventStepId` другого шага, непредставимая альфа-кислота с 7-м знаком `numeric(18,6)` и нераспознанный `IngredientKind`) корректно устранены и покрыты тестами.

Дополнительно при ревью выявлены и исправлены:

1. **P2 — нормализация `BoilStartedAt` / `BoilEndedAt` в UTC:** в `server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.cs` значения границ шага кипячения переносились в снимок с исходным смещением (`DateTimeOffset`), что при сохранении в PostgreSQL `timestamptz` через Npgsql вызывает отказ при ненулевом offset. Исправлено на `.ToUniversalTime()`.
   - **RED:** `BrewActualResultBoilInputTests.Boil_step_timestamps_with_non_utc_offset_are_normalized_to_utc_in_snapshot` — `status=Failed passed=0 failed=1 skipped=0 elapsed=12.89s exit=1` (`Expected: 00:00:00 Actual: 03:00:00`).
   - **GREEN:** тот же тест — `status=Completed passed=1 failed=0 skipped=0 elapsed=15.33s exit=0`.
2. **Гигиена тестов:** добавлены явные проверки `Assert.True(...IsSuccess)` перед разыменованием `.Value!` в `BrewActualResultVolumeTests.cs`, `BrewActualResultAlcoholTests.cs`, `BrewActualResultBitternessTests.cs` и `BrewActualResultCorrectionTests.cs`.
3. **Согласованность `docs/development/external-reviews.csv`:**
   - В строках `brewbot-review-9177f6df36ed.md` и `brewbot-review-69e27540cb8b.md` дата обновлена на `2026-12-19`, а ссылка на отсутствующий `2026-12-18-brew-actual-results-calculation-acceptance-codex.md` заменена на данный отчёт.
   - Добавлены 4 записи `NEW` (`Inventory only. Assessment pending.`) для `brewbot-review-5e3dd14c6e36.md`, `brewbot-review-5f38bb559f7e.md`, `brewbot-review-b85a102111bf.md` и `brewbot-review-d81809263bba.md`.
   - Примечание: повторный полный запуск `./artifacts/reusable/get-external-review-status.ps1` показал ещё 10 незарегистрированных файлов в `ExternalReview/` (в том числе `2d4a1095feff`, `9b0ca79cb9aa`, `347f6dbd0bd5`, `6dc9e7b5c2e5`, `722b93c25f43`, `b28cd63e2261`, `c44b30db2eeb`, `d24591338d53`, `e6b954a23993`, `e8eb984ebbcf`) — они не входили в скоуп данного коммита и остаются на последующую инвентаризацию.

## 2. Финальные проверки §4 (16 CPU, Release / `net10.0`)

| Команда | Exit | Время |
| --- | ---: | ---: |
| `dotnet tool restore` | 0 | 0.61s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 29.91s |
| `dotnet csharpier format .` | 0 | 1.33s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 36.11s |
| `git diff --check` | 0 | 0.07s |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 3.70s (0 предупреждений, 0 ошибок) |

Параллельно на одной финальной Release-сборке (`--no-build`, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, общая длительность 161.55s):

- `BrewBotApp.Application.Tests`: `status=Completed passed=1089 failed=0 skipped=0 total=1089 elapsed=3.77s exit=?` (в `app.log`: `Passed! - Failed: 0, Passed: 1089, Skipped: 0, Total: 1089, Duration: 629 ms`, `app.err` пуст; PowerShell `Start-Process -PassThru` не сохранил свойство `ExitCode` после редиректа).
- `BrewBotApp.Infrastructure.Tests`: `status=Completed passed=2744 failed=0 skipped=0 total=2744 elapsed=161.13s exit=?` (в `infra.log`: `Passed! - Failed: 0, Passed: 2744, Skipped: 0, Total: 2744, Duration: 2 m 33 s`, `infra.err` пуст).

## 3. Отложенные проверки и очистка

- **Интеграционные тесты:** не запускались согласно [политике выборочных интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md), так как изменения касаются только чистого расчётного сервиса Application, регистрации DI и модульных тестов без SQL, схемы и GET-путей.
- **Очистка:** удалены временные каталоги `.artifacts/APP-MES-08C-CALC`, `.artifacts/APP-MES-08C-CALC-C1`, `.artifacts/APP-MES-08C-CALC-codex`, `.artifacts/APP-MES-08C-CALC-C1-codex` и `.artifacts/APP-MES-08C-CALC-review`. Черновик следующей задачи `.artifacts/codex-8c-write/` не затрагивался.
- **Коммит:** выполнен без `push` и `merge`. Неотслеживаемые пользовательские файлы (`ExternalReview/`, изображения, `tools/label-printer/`, `transcriber/` и др.) в коммит не включены.
