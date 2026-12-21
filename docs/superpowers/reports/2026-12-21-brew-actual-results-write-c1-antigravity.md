# APP-MES-08C-WRITE-C1 — Отчёт Antigravity/Gemini (Correction Round 1)

- **Задача:** `APP-MES-08C-WRITE-C1` (mailbox `#340` → `RUNNING #341`, correction round 1 к `APP-MES-08C-WRITE`)
- **Сессия:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Ветка / HEAD:** `feat/application` @ `e3ca4901bcef19aec0fd0e32b018e6656e2c333e`
- **План корректировки:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-21-brew-actual-results-write-c1.md`
- **Исполнитель:** Antigravity/Gemini (файловый режим)
- **Логические процессоры (CPU):** `16` (`[Environment]::ProcessorCount`)

---

## 1. Устранённые расхождения и изменённые файлы (строго allowlist C1)

1. **Пункт 1 — Исторические ссылки предыдущего `ActualResult` и `SelectionProjection.ConcurrencyVersion`:**
   - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Projections.cs`:
     - `BuildPreviousCalculationMeasurementInputsQueryable` переведён на групповые `LEFT JOIN` с `MeasurementRevisionRow` (`(UserId, BrewSessionId, MeasurementRevisionId == Id)`) и `MeasurementCorrectionRow` (`(UserId, BrewSessionId, MeasurementRevisionId, CorrectionId == Id)`) в одном запросе (без per-row запросов и без скрытия сирот).
     - В `SelectionProjection` и `BuildSelectionsQueryable` добавлен столбец `ConcurrencyVersion`.
   - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.cs`:
     - В `LoadPreviousCalculationPreferencesAsync` для **каждой** строки входа предыдущего `ActualResult` (включая `Role == null`, сменённую или снятую ревизию) проверяется существование исторической ревизии (`MatchedRevisionId == MeasurementRevisionId`, без требования, чтобы она оставалась текущей) и, при непустом `CorrectionId`, точное совпадение с её реальной целью (`MatchedCorrectionId == CorrectionId`). Некорректная ссылка → `InvalidData("CurrentCalculationId")` без постановки строк. Законные `Role = null` / `CorrectionId = null` сохраняются без предпочтения; предпочтение фиксируется только для пары `(Role, MeasurementRevisionId)`.
   - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Measurements.cs`:
     - В `LoadSelectionFactsAsync` добавлена проверка `sel.ConcurrencyVersion < 1 → InvalidData("Selections")`.

2. **Пункт 2 — Проверка всех ссылок снимка в `ValidateSnapshotAndStage` (заменяемый через DI калькулятор):**
   - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Usages.cs`:
     - `LoadedUsagesResult` передаёт `ActiveRevisionInfoByUsageId` (`RevisionId`, `CanonicalAtUseId`).
   - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Inputs.cs`:
     - Проверка всех 5 полей шага (`BoilStepId`, `BoilStepVersion`, `BoilStepStatus`, `BoilStartedAt`, `BoilEndedAt`) против загруженного `boilStepFact` (включая `null`, когда шаг не выбран, и UTC-нормализацию при наличии).
     - Проверка `OriginalExtractRevisionId` / `OriginalExtractBrix`: ненулевой `OriginalExtractRevisionId` допустим **только** для зависимой `FG` (`Role == "FG"`, `Method == "Refractometer"`, `FermentationContext == "AlcoholPresent"`) и **только** на выбранную `OG.CurrentRevisionId` (`OriginalExtractBrix` может быть `null`); при `OriginalExtractRevisionId == null` запрещён ненулевой `OriginalExtractBrix`.
     - Проверка для каждого `UsageInput`: `CanonicalAtCalculationId == expectedRevisionInfo.CanonicalAtUseId` и `IngredientReferenceId is null`.

3. **Пункт 3 — Дополненные доказательства в тестах:**
   - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterOwnershipTests.cs`:
     - Добавлены RED→GREEN тесты: сломанные исторические ссылки предыдущего `ActualResult` при смене `OG`, при снятии `OG`, при `Role = null` + чужая поправка, плюс положительный сценарий с законными `null` и корректной исторической связью; `Selection.ConcurrencyVersion = 0`; чужой `UsageId` на том же `Id` ревизии расхода; чужой `BrewPlanId` у расхода; чужие `BrewPlanId`/`PlanRevisionId`/`UserId`/`BrewSessionId`/нулевая версия у `BrewSessionStepRow`.
   - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterCorrectionsTests.cs`:
     - Добавлена явная проверка выбора наименьшего `Guid` без подсказок при перестановке кандидатов с одинаковым `CreatedAt`.
   - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTests.cs`:
     - Добавлен тест с `RecordingActualResultCalculator`: проверка всех реально переданных полей (`TemperatureC = 24.5`, `CalibrationTemperatureC = 15.5`, `InstrumentOffset = -0.002 SG`, `WortCorrectionFactor = 1.045`, `PreBoilVolume = 0 ml`, `CanonicalAtUseId`, `OccurredAt` из ревизии вместо события), точного соответствия всех ID квитанции поставленным строкам и отсутствия мутации предыдущего `BrewCalculationRow`.
     - Добавлен RED→GREEN тест с `Override` на 12 точечных подмен полей корректного снимка (`ForeignBoilStepId`, `WrongBoilStepVersion`, `WrongBoilStepStatus`, `WrongBoilStartedAt`, `WrongBoilEndedAt`, `InjectedBoilStepWhenNull`, `ForeignOriginalExtractRevisionIdOnFg`, `NonNullOriginalExtractRevisionIdOnOg`, `ForeignCanonicalAtCalculationId`, `NonNullIngredientReferenceId`, `DuplicateMeasurementRole`, `InjectedVoidUsageRevision`) — каждый даёт `InvalidData` и 0 поставленных строк.
   - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterSqlTests.cs`:
     - Используются те же runtime-коллекции `HashSet<Guid>`; проверяются фактические `WHERE` и `JOIN` (`INNER JOIN` цепочки плана, `LEFT JOIN` на `measurement_revision` и `measurement_correction` для предыдущего расчёта, `user_id`/`brew_session_id`/`id`, оба фильтра `usage_id` и `operation_id` у `brew_event`); сохранён тест постоянства материализаций `1` vs `100` (`CountingUnitOfWork`).

4. **Новый отчёт:** `docs/superpowers/reports/2026-12-21-brew-actual-results-write-c1-antigravity.md`.

Исходный отчёт, интерфейсы, DI, калькулятор, планы, `.artifacts/APP-MES-08C-WRITE/`, `.artifacts/codex-8c-commands/` и Git-индекс не затрагивались.

---

## 2. Доказательства RED → GREEN и полные проверки

Настройки параллельности: `CPU=16`, сборка `-m`, тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `Infrastructure.Tests` и `Application.Tests` выполнены **одновременно** поверх одной финальной Release-сборки.

### Поведенческий RED (до правок в `BrewActualResultWriter.*.cs`)
- **Сводка:** `C1-RED | FAIL (expected RED) | executed=31 passed=28 failed=3 skipped=0 | 16.27s | exit=1` (`red.trx`)
- **Конкретные отказы RED:**
  1. `BrewActualResultWriterOwnershipTests.Previous_actual_result_broken_links_are_rejected_even_when_selection_changed_cleared_or_role_is_null` — Expected `False`, Actual `True` (сломанная историческая ссылка прошла проверку).
  2. `BrewActualResultWriterOwnershipTests.Selection_with_non_positive_concurrency_version_returns_InvalidData` — Expected `False`, Actual `True` (`ConcurrencyVersion = 0` не проверялась).
  3. `BrewActualResultWriterTests.StageAsync_rejects_calculator_injected_foreign_step_original_extract_canonical_or_usage_references_with_zero_staged_rows` — Expected `InvalidData` for mutation `'ForeignBoilStepId'` (подменённые ссылки снимка пропускались).

### Таблица всех прогонов C1

| Шаг | Команда | Exit | Время | Результат / TRX |
| --- | --- | ---: | ---: | --- |
| Narrow RED | `dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultWriter" --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-WRITE-C1 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | 16.27s | `31 executed / 28 passed / 3 failed / 0 skipped` (`red.trx`) |
| Narrow GREEN | та же команда с `LogFileName=green.trx` | 0 | 17.64s | **PASS** `31 executed / 31 passed / 0 failed / 0 skipped` (`green.trx`) |
| Tool restore | `dotnet tool restore` | 0 | 0.65s | OK |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 29.20s | OK |
| CSharpier | `dotnet csharpier format .` | 0 | 1.41s | OK |
| Code style | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 35.82s | OK |
| Diff check | `git diff --check` | 0 | 0.05s | OK |
| Release build | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 7.88s | OK (одна финальная сборка) |
| Full Infra Tests (concurrent) | `dotnet test $infra -c Release -f net10.0 --no-build --logger "trx;LogFileName=infra.trx" --results-directory .artifacts/APP-MES-08C-WRITE-C1 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 155.28s | **PASS** `2775 executed / 2775 passed / 0 failed / 0 skipped` (`infra.trx`) |
| Full App Tests (concurrent) | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=app.trx" --results-directory .artifacts/APP-MES-08C-WRITE-C1 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.54s | **PASS** `1101 executed / 1101 passed / 0 failed / 0 skipped` (`app.trx`), wall `155.28s` |

---

## 3. Ограничения, очистка и подтверждение остановки

- **SQL-трансляция vs реальное исполнение:** `BrewActualResultWriterSqlTests` доказывает Npgsql-трансляцию всех 13 проекций (`ToQueryString` без открытия соединения к БД), включая `LEFT JOIN` для исторических входов предыдущего `ActualResult`, `INNER JOIN` цепочки плана и `WHERE`-фильтры. Поведенческие тесты и подсчёт материализаций (`CountingUnitOfWork`) выполнены в памяти; живая БД и интеграционные тесты **не запускались** по политике `docs/decisions/2026-10-11-targeted-integration-tests.md`.
- **Context7 MCP:** внешние запросы к Context7 не потребовались — использовались стандартные LINQ/EF Core 10.0.12 паттерны `GroupJoin`/`DefaultIfEmpty` и `ToQueryString`, проверенные напрямую через `Npgsql` provider в `BrewActualResultWriterSqlTests`.
- **Очистка и сохранённые свидетельства:** прежние свидетельства `.artifacts/APP-MES-08C-WRITE/` сохранены нетронутыми; все свидетельства раунда C1 (`red.trx`, `green.trx`, `infra.trx`, `app.trx` и `*.stdout.log`/`*.stderr.log`) сохранены в `.artifacts/APP-MES-08C-WRITE-C1/` до независимой приёмки Codex. Лишние временные файлы отсутствуют, ошибок очистки нет.
- **Подтверждение остановки:** все команды и записи задачи полностью остановлены до публикации `RESULT`.
