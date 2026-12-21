# APP-MES-08C-HARDEN · Усиление инвариантов BrewActualResultCalculator и BrewActualResultWriter

- **Task ID:** `APP-MES-08C-HARDEN`
- **План:** `docs/superpowers/plans/2026-12-21-brew-actual-results-harden.md`
- **Рабочая копия / ветка / базовый HEAD:** `D:\Projects\brewbotappfromscratch` / `feat/application` / `b8a9d74d7ede56cdb03e1523e3289d965e60be9e`
- **Исполнитель:** Antigravity (без `git commit`/`push`/`merge`)
- **CPU / среда:** `16` логических процессоров (`[Environment]::ProcessorCount`), .NET SDK `10.0.401`, конфигурация `Release`, `net10.0`

---

## 1. Изменённые файлы (строго в allowlist)

### Исходный код
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.Bitterness.cs`
  - При `boilStep is not null && !boilStepEligible` (например, `Active` с `ActualEndAt == null`, `Pending`, или `Completed` при `ActualStartAt == ActualEndAt`) действующие (`!usage.IsVoid`) расходы `Hop` с `usage.EventStepId == boilStep.StepId` сохраняются в `UsageInputs` через `CreateUsageInput(usage)` (сохраняя `UsageId`, `UsageRevisionId`, `CanonicalAtCalculationId`, `EffectiveAlphaAcidPercent`, `EffectiveAlphaAcidPercentSource`); при `!usage.OccurredAt.HasValue` добавляется `USAGE_OCCURRED_AT_MISSING:<UsageId:D>`. Длительность кипячения не выдумывается, IBU/метод/версия остаются `null`. Хмель вне явной привязки к `boilStep.StepId` и при `boilStep is null` не включается. Поведение для неизвестного `IngredientKind` (`USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId:D>`) сохранено без изменений согласно решению пользователя от 21 декабря.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Measurements.cs`
  - В `LoadedMeasurementsResult` заменена карта `CorrectionIdsByRevisionId` на `CorrectionsByKey` (`IReadOnlyDictionary<(Guid MeasurementRevisionId, Guid CorrectionId), BrewMeasurementCorrection>`), чтобы сохранять полные загруженные факты поправки по ключу `(MeasurementRevisionId, CorrectionId)`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Inputs.cs`
  - В `ValidateSnapshotAndStage`:
    1. Усилен контракт снимка `ActualResult` до постановки строк в `IUnitOfWork`: отклоняются ненулевые `PredictedIntoFermenterMl`, `ColorEbc`, `EffectiveEfficiencyPercent`, `EffectiveEfficiencyBasis`, `EfficiencySource != "Unknown"` (регистрочувствительно `Ordinal`), а также `null`-коллекции снимка — возвращается `InvalidData("CalculationSnapshot")` при 0 добавленных строк.
    2. При `mi.CorrectionId.HasValue` выполняется поиск в `loadedMeasurements.CorrectionsByKey` по `(mi.MeasurementRevisionId, mi.CorrectionId.Value)` и точное сравнение всех 9 полей (`MeasurementRevisionId`, `FormulaKey`, `FormulaVersion`, `State`, `CorrectedValue`, `CorrectedUnit`, `OriginalExtractRevisionId`, `OriginalExtractBrix`, `UnavailableReason`) с `mi.CorrectionOutcome` через `MatchesCorrectionOutcome`. При любом несовпадении возвращается `InvalidData("MeasurementInputs")` до постановки строк в `IUnitOfWork`.
  - Примечание: `BrewBotApp.Application` не имеет `InternalsVisibleTo` к `BrewBotApp.Infrastructure`, поэтому локальный helper `MatchesCorrectionOutcome` размещён в `BrewActualResultWriter.Inputs.cs` без изменения `BrewActualResultCalculator.Corrections.cs` и `.csproj`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Projections.cs`
  - `BuildUsageEventsBatchQueryable` принимает `(IQueryable<BrewEventRow> events, IQueryable<BrewUsageRevisionRow> revisions, Guid ownerId, Guid sessionId, IReadOnlyCollection<Guid> activeRevisionIds)` и выполняет `INNER JOIN` `events` с `revisions` (`r.UserId == ownerId && r.BrewSessionId == sessionId && activeRevisionIds.Contains(r.Id)`) по точному ключу `(UserId, BrewSessionId, UsageId, OperationId)`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Usages.cs`
  - Передаёт `activeRevisionIds` в `BuildUsageEventsBatchQueryable`, строит `activePairs = HashSet<(Guid UsageId, Guid OperationId)>` и пропускает строки вне `activePairs` до проверки `ev.Id` и `ev.StepId`.

### Тесты
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultBoilInputTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterInputsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterSqlTests.cs`

### Отчёт
- `docs/superpowers/reports/2026-12-21-brew-actual-results-harden-antigravity.md`

Исключённые файлы и каталоги (`.agent-exchange/mailbox.json`, `ExternalReview/`, `docs/development/external-reviews.csv`, `docs/agent-tools/`, `BrewActualResultWriteRepository*.cs`, `BrewMeasurementWriteRepository*.cs`, `BrewSession*WriteRepository*.cs`, `DependencyInjection.cs` и несвязанные файлы) не изменялись.

---

## 2. Проверки и результаты (TDD RED → GREEN → Style/Build → Full Parallel)

### Предварительная проверка и восстановление пакетов
- `git status --short --branch` / `git rev-parse HEAD` → ветка `feat/application`, HEAD `b8a9d74d7ede56cdb03e1523e3289d965e60be9e`, exit `0`.
- `dotnet restore server/BrewBotApp.slnx --locked-mode` → exit `0`.

### Поведенческий RED (до реализации поведения)
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultWriter" --logger "trx;LogFileName=red.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-HARDEN -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **red-infra:** `FAIL`, passed `29`, failed `5`, skipped `0` (`notExecuted=0`), elapsed `8.43s`, exit `1` (`red.trx`)
  - Отказавшие тесты: `StageAsync_rejects_calculator_returning_forbidden_actual_result_snapshot_fields_with_zero_staged_rows`, `StageAsync_rejects_calculator_reusing_existing_correction_id_of_same_revision_when_outcome_differs_with_zero_staged_rows`, `Event_matching_ignores_historical_cross_pair_events_even_with_empty_ids_and_computes_cleanly`, `All_writer_projection_queryables_translate_to_npgsql_sql_with_verified_join_and_where_clauses` (отсутствовал `INNER JOIN`), `Materialization_count_remains_constant_between_1_and_100_usages_and_corrections` (210 != 12 из-за каркасного подзапроса до `JOIN`).
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResult" --logger "trx;LogFileName=red-app.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-HARDEN -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **red-app:** `FAIL`, passed `65`, failed `2`, skipped `0` (`notExecuted=0`), elapsed `1.53s`, exit `1` (`red-app.trx`)
  - Отказавшие тесты: `Active_boil_step_preserves_explicitly_bound_hops_and_flags_missing_occurred_at_without_ibu`, `Pending_and_equal_bounds_boil_steps_preserve_bound_hops_while_null_step_excludes_hops_and_keeps_unknown_kind`.
  - Примечание: при первом прогоне `red-app` была опечатка имени параметра `version:` вместо `ConcurrencyVersion:` в `BrewActualResultBoilInputTests.cs`; после исправления подтверждён чистый поведенческий RED в `red-app.trx`.

### Целевой GREEN (после реализации)
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultWriter" --logger "trx;LogFileName=green.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-HARDEN -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **green-infra:** `PASS`, passed `34`, failed `0`, skipped `0` (`notExecuted=0`), elapsed `8.10s`, exit `0` (`green.trx`)
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResult" --logger "trx;LogFileName=green-app.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-HARDEN -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - **green-app:** `PASS`, passed `67`, failed `0`, skipped `0` (`notExecuted=0`), elapsed `1.38s`, exit `0` (`green-app.trx`)

### Форматирование, стиль, diff-check и финальная сборка
- `dotnet tool restore` → exit `0`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → exit `0`
- `dotnet csharpier format .` → exit `0`
- `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → exit `0`
- `git diff --check` → exit `0`
- `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` → exit `0`, elapsed `10.14s`

### Параллельный полный прогон обоих проектов против одной сборки (`--no-build`)
Запуск выполнен параллельно через `System.Diagnostics.Process` (`ParallelProcessRunner.RunPair`) с аргументами `-c Release -f net10.0 --no-build --logger "trx;LogFileName=..." --results-directory "D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-HARDEN" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (16 логических CPU, `MaxCpuCount=0`, `MaxParallelThreads=0`):
- **Infrastructure.Tests (full):** `PASS`, passed `2849`, failed `0`, skipped `0` (`notExecuted=0`), trxElapsed `150.62s`, wallElapsed `152.43s`, exit `0` (`infra.trx`)
- **Application.Tests (full):** `PASS`, passed `1149`, failed `0`, skipped `0` (`notExecuted=0`), trxElapsed `2.13s`, wallElapsed `3.64s`, exit `0` (`app.trx`)
- Общее настенное время параллельного прогона: `152.44s`.

---

## 3. Ограничения и очистка

- **Context7 MCP:** недоступен в текущей среде; опирались на зафиксированные в репозитории контракты и локальный код (`EF Core 10.0.12`, `Npgsql 10.0.3`, `.NET 10.0.401`).
- **PostgreSQL-интеграция:** клиентские GET-пути и схема БД не затрагивались, поэтому по политике целевых интеграций интеграционные наборы PostgreSQL не выбирались и не запускались. SQL-генерация `BuildUsageEventsBatchQueryable` подтверждена через Npgsql `.ToQueryString()` (`INNER JOIN` на `brew_usage_revision` по `(user_id, brew_session_id, usage_id, operation_id)`), но выполнение SQL на реальном экземпляре PostgreSQL остаётся отложенной проверкой до соответствующего этапа.
- **Свидетельства и очистка:** временные файлы вне `.artifacts/APP-MES-08C-HARDEN/` не создавались; логи и TRX (`red.trx`, `red-app.trx`, `green.trx`, `green-app.trx`, `infra.trx`, `app.trx`, stdout/stderr/build/style логи) сохранены в `D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-HARDEN\` для независимой приёмки.

---

## 4. Подтверждение остановки

Все команды сборки/тестирования, фоновые процессы и записи файлов задачи полностью остановлены.
