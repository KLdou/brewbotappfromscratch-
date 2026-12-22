# Отчёт исполнителя · APP-MES-09-READ (Antigravity/Gemini)

- **Задача:** `APP-MES-09-READ` (`MES-09 · чтение текущего фактического результата, истории и деталей`)
- **Сессия / mailbox:** `dc5e0e3a-e749-439e-b5f1-af69f6d96139`, claim `READY #400 → RUNNING #401`
- **База:** `feat/application` `05c20eabea10396952d4d3ab6872a21ab071ce02`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-22-brew-actual-results-read.md`
- **Дата:** `2026-12-22`
- **Итог:** `completed` (все обязательные проверки пройдены, все команды и записи задачи остановлены)

---

## 1. Изменённые и созданные файлы

### Новые файлы
- Application contracts & queries:
  - `server/src/BrewBotApp.Application/BrewMeasurements/IBrewActualResultReadRepository.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Queries/IBrewActualResultQueries.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Queries/BrewActualResultQueries.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewActualResultCurrentQuery.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewActualResultHistoryQuery.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewActualResultDetailsQuery.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultCurrent.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultPage.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultSummary.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultDetails.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultMeasurementDetails.cs`
  - `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultUsageDetails.cs`
- Infrastructure read repository:
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultReadRepository.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultReadRepository.Inputs.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultReadRepository.Projections.cs`
- Tests:
  - `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultQueriesTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/BrewActualResultReadRegistrationTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultReadRepositoryTests.cs`
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewActualResultCurrentReadTests.cs`
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewActualResultHistoryReadTests.cs`
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewActualResultDetailsReadTests.cs`

### Обновлённые файлы (строго в allowlist)
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` (scoped-регистрации `IBrewActualResultQueries` и `IBrewActualResultReadRepository`)
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` (регистрация `IBrewActualResultReadRepository`, helper `BrewActualResultQueriesFor`, а также отсутствовавшие для `ValidateOnBuild=true` регистрации `IBrewSessionBoilStepWriteRepository` и `IBrewActualResultWriteRepository`)
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs` (только DI-регистрация `IBrewActualResultReadRepository`)
- `artifacts/reusable/get-test-scenarios.json` (добавлены сценарии `actualresults.current`, `actualresults.history`, `actualresults.details` с точными `traitValue` и полными именами всех 8 методов)
- `docs/agent-tools/measurements/actual-results.md` (карточки `brew_actual_result_current`, `brew_actual_result_history`, `brew_actual_result_get`; обновлён статус без объявления HTTP/AI-адаптера готовыми; сохранена карточка `brew_actual_result_recalculate`)
- `docs/agent-tools/README.md` (добавлены 3 строки MES-09, обновлён статус `brew_actual_result_recalculate`)
- `docs/agent-tools/measurements/record-and-revise.md`, `docs/agent-tools/measurements/selection-and-corrections.md`, `docs/agent-tools/sessions/boil-step.md` (обновлён только статус готовности MES-09 GET)

---

## 2. Ключевые архитектурные гарантии

- **Доступ и валидация без SQL:** `CancellationToken.ThrowIfCancellationRequested()` → `IQueryAccessService.CheckAccess` → проверка `null`, пустых `BrewSessionId`/`CalculationId`, `IQueryRequestValidator.ValidatePagination(Offset, Limit)`. `UserId` не принимается в DTO; в репозитории `ownerId == Guid.Empty` вызывает `ArgumentException`.
- **Указатель текущего результата:** `GetCurrentAsync` читает `BrewSession.CurrentCalculationId`. `null` или валидный `ActualForecast` той же сессии/плана/замороженной ревизии возвращают `Success(new BrewActualResultCurrent(BrewSessionId, null))`. Контекст (`UserId`, `BrewSessionId`, `BrewPlanId`, `PlanRevisionId`) проверяется **до** обработки `ActualForecast`; любое повреждение указателя (включая `Guid.Empty`, отсутствие строки, чужой владелец, другой контекст, `Plan` или неизвестный scope) даёт `InvalidData("CurrentCalculationId")` без утечки чужих данных.
- **История и детали:** `ListHistoryAsync` фильтрует строго по `owner + session + plan + frozen PlanRevisionId + Scope == "ActualResult"`, сортирует на сервере `CreatedAt DESC, Id DESC`, считает `TotalRows` до paging и overflow-safe `HasMore = (long)Offset + items.Count < TotalRows`. `GetDetailsAsync` выполняет проверку сессии и расчёта в одном `SELECT` (неверный контекст/scope/архив без opt-in → `NotFound`).
- **Бюджет SQL и отсутствие декартова произведения / N+1:** только `AsNoTracking()` и узкие `Select`. Входы загружаются двумя отдельными ограниченными запросами (`CalculationMeasurementInputRow` с коррелированными проекциями `MeasurementRevisionRow` и `MeasurementCorrectionRow`, и `CalculationUsageInputRow` с `BrewUsageRevisionRow`), упорядоченными по `Id ASC`. Это полностью исключает декартово произведение двух независимых коллекций и N+1:
  - `GetCurrentAsync`: 1 `SELECT` (not found / null pointer / empty GUID), 2 `SELECT` (ActualForecast / broken pointer), до 4 `SELECT` (полный текущий результат).
  - `ListHistoryAsync`: 1–3 `SELECT` (сессия, count, страница).
  - `GetDetailsAsync`: 1 `SELECT` (not found) или 3 `SELECT` (сессия+расчёт, замеры, расходы).
- **Целостность дочерних входов:** повреждение ссылок замеров или расходов (пустые ID, чужой `UserId`, неверная сессия, отсутствующая/чужая ревизия или поправка, несоответствие `Correction.MeasurementRevisionId`) даёт `InvalidData("MeasurementInputs")` / `InvalidData("UsageInputs")` без выдачи частичного снимка. Валидные исторические `null` (`Role = null`, `Correction = null`, `BoilStepId = null`), `State = "Unavailable"` и расхождение `OgBrix` сводки (`13.003`) vs `OriginalExtractBrix` поправки (`13.004`) сохраняются точно.

---

## 3. Команды и результаты проверок (RED → GREEN)

Оборудование: **16 логических процессоров** (`CPU=16`), параметры конкурентности: `-m`, `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

### 3.1 Behavioral RED (минимальные заглушки `NotImplementedException`)
- `dotnet build server/BrewBotApp.slnx -c Release -m` → `exit=0`, `9.89s` (`.artifacts/APP-MES-09-READ/red/build.log`)
- `Application.Tests` (`--filter "FullyQualifiedName~BrewActualResultRead|FullyQualifiedName~BrewActualResultQueries"`): `exit=1`, `total=14, passed=1, failed=13, skipped=0` (`.artifacts/APP-MES-09-READ/red/unit-app.log`, `trx-app/`)
- `Infrastructure.Tests` (тот же фильтр): `exit=1`, `total=35, passed=2, failed=33, skipped=0` (`.artifacts/APP-MES-09-READ/red/unit-infra.log`, `trx-infra/`)

### 3.2 Форматирование, стиль и финальная сборка GREEN
- `dotnet tool restore` → `exit=0` (`.artifacts/APP-MES-09-READ/green/tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`.artifacts/APP-MES-09-READ/green/format-style.log`)
- `dotnet csharpier format .` → `exit=0` (`.artifacts/APP-MES-09-READ/green/csharpier2.log`)
- `./scripts/check-code-style.ps1` → `exit=0` (`.artifacts/APP-MES-09-READ/green/style-gate2.log`)
- `git diff --check` → `exit=0` (`.artifacts/APP-MES-09-READ/green/diff-check2.log`)
- `dotnet build server/BrewBotApp.slnx -c Release -m` → `exit=0`, `0 Warning(s)`, `0 Error(s)`, `6.21s` (`.artifacts/APP-MES-09-READ/green/build2.log`)

### 3.3 Тесты GREEN (`--no-build`, Release, CPU=16)
- `Application.Tests` (targeted filter): `exit=0`, `total=14, passed=14, failed=0, skipped=0`, `2.40s` (`.artifacts/APP-MES-09-READ/green/unit-app-target2.log`)
- `Infrastructure.Tests` (targeted filter): `exit=0`, `total=35, passed=35, failed=0, skipped=0`, `9.30s` (`.artifacts/APP-MES-09-READ/green/unit-infra-target2.log`)
- `Application.Tests` (full, parallel): `exit=0`, `total=1167, passed=1167, failed=0, skipped=0`, `3.64s` (`.artifacts/APP-MES-09-READ/green/unit-app-full.log`, `trx-app-full/`)
- `Infrastructure.Tests` (full, parallel): `exit=0`, `total=2929, passed=2929, failed=0, skipped=0`, `165.50s` (`.artifacts/APP-MES-09-READ/green/unit-infra-full.log`, `trx-infra-full/`)
- Параллельное wall-time `Application.Tests` + `Infrastructure.Tests`: `167.72s`
- Целевые GET-сценарии на постоянной read-only БД (`actual-results-v1`):
  `./artifacts/reusable/verify-get-queries.ps1 -Scenarios 'actualresults.current,actualresults.history,actualresults.details' -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild`
  → `exit=0`, `Tests executed: 8; Passed: 8; Failed: 0`, `Total seconds: 12.332` (`Discovery: 2.035s`, `Test: 10.176s`, `Worker processor count: 16`, evidence: `.artifacts/get-verification/9edbfb1056d24ee4a6adff5bdb9a3664`, log: `.artifacts/APP-MES-09-READ/green/get-green2.log`).

---

## 4. Ограничения, отложенные проверки и примечания

1. **Файл окружения для GET:** вызов с `-ReadEnvFile ./.env` отклоняется встроенной защитой `ReadTestDatabaseSettings` (`Read settings contain an administrator or unrecognized key.`), поскольку `./.env` содержит ключи основного приложения. Целевой прогон GET выполнен с `-ReadEnvFile ./.env.get-tests.local` против верифицированной постоянной read-only БД `actual-results-v1` (без каких-либо изменений БД/фикстур и без записи). Поскольку первичный прогон GET RED использовал `./.env` и завершился на preflight-проверке настроек, чистый behavioral RED зафиксирован на модульных тестах (`13/14` и `33/35` с `NotImplementedException`), а полный GREEN `8/8` — на живом профиле `actual-results-v1`.
2. **DI в `PersistentGetFixture.cs`:** из-за `ValidateOnBuild = true` для успешного построения контейнера помимо `IBrewActualResultReadRepository` потребовалось зарегистрировать два ранее добавленных write-репозитория (`IBrewSessionBoilStepWriteRepository`, `IBrewActualResultWriteRepository`).
3. **Невыбранные интеграционные тесты:** мутирующие/round-trip тесты `BrewBotApp.Postgres.IntegrationTests` не запускались (политика targeted integration tests: нет изменения схемы и нет явного запроса пользователя); проект успешно скомпилирован в `Release`.
4. **Адаптеры:** HTTP API и runtime AI-адаптер для `brew_actual_result_*` не входят в задачу и честно отмечены как не реализованные в карточках инструментов.

---

## 5. Очистка и подтверждение остановки

- Удалены устаревшие промежуточные логи первого green-прогона (`build.log`, `unit-app-target.log`, `unit-infra-target.log`, `get-green.log`, `style-gate.log` под `.artifacts/APP-MES-09-READ/green/`).
- Сохранены финальные логи и TRX в ignored `.artifacts/APP-MES-09-READ/` и подтверждение GET в `.artifacts/get-verification/9edbfb1056d24ee4a6adff5bdb9a3664` для независимой проверки Codex. Ошибок очистки нет.
- Git index, коммиты, merge и push не выполнялись.
- **Подтверждение:** все команды и записи файлов задачи полностью остановлены до публикации `RESULT`.
