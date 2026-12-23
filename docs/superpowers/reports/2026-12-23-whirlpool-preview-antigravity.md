# Отчёт о выполнении `ER-R1-WHIRLPOOL` (Antigravity / Gemini)

- **Задача:** `ER-R1-WHIRLPOOL` (R1 №5–6: диагностика расчёта Whirlpool и время связанных шагов, sequence 435 -> 436 -> 437)
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-whirlpool-preview.md`
- **Ветка / база:** `feat/application` (`bc7ae0a8cce7ada2f00785b9ed32719ae1ba3066`)
- **Дата (UTC):** `2026-12-23`
- **Исполнитель:** Antigravity / Gemini (file mode, session `b24bfe94-668c-4c4c-bdd8-a11fb25c4e53`)

## Что сделано

### 1. Обработка ошибок калькулятора в `BrewPlanAdaptationQueries.PreviewAdaptationAsync` (R1 №5)
- В `BrewPlanAdaptationQueries.cs`:
  - Для `ScaleRecipe`: теперь сохраняются `Warnings`, `Errors` (с дедупликацией через `AddDiagnosticsDistinct` по `(Severity, Code, Field, Message)`) и `Assumptions`. При `scalingResult.Status == CalculationStatus.InvalidInput || scalingResult.Errors.Count > 0` фиксируется `hasScalingError = true`, добавляются `scalingResult.MissingInputs`, сохраняются исходные количества ингредиентов с `VolumeScaleFactor = null` и `EfficiencyScaleFactor = null` (без тихого линейного fallback). При неполных данных без ошибок обычный `FallbackLinearScale` сохранён.
  - Для `CalculateRecipeSummary` (`ComputeSummaryTargets`): сохраняются `Warnings`, `Errors` (дедуплицированно), `Assumptions`, `MissingInputs` и `summary.Status`. При `hasScalingError || hasSummaryError` расчётные цели `TargetOgBrix`, `TargetFgBrix`, `TargetAbvPercent`, `TargetIbu`, `TargetColorEbc` возвращаются как `null` (без подстановки устаревших целей исходного рецепта и без нулей), при сохранении независимых полей (`TargetVolumeMl`, `TargetVolumeBasis`, `EfficiencyPercent`, `EfficiencyBasis`).
  - Итоговый статус `overallStatus`: `Unavailable` при `hasScalingError || hasSummaryError`; `Partial` при `missingInputs.Count > 0 || summaryStatus == CalculationStatus.Partial`; иначе `Success`.
  - Контракт ошибок `RecipePreviewQueries` не изменялся.

### 2. Единое правило времени и температуры связанных шагов хмеля (R1 №6)
- Создан внутренний helper `server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs` (`internal static class HopStepTiming`):
  - `ResolveDurationSeconds`: приоритет собственной `DurationSeconds`; при отсутствии — `parent.DurationSeconds` (если нет `RelativeOffsetSeconds`), либо `parent.DurationSeconds - RelativeOffsetSeconds` при `parent.DurationSeconds >= RelativeOffsetSeconds`, иначе `null` (пропуск непригодного шага, без подмены на `0` через `Math.Max`).
  - `ResolveTemperatureC`: температура шага (среднее `Min`/`Max` или доступная граница), иначе наследование температуры родителя.
- Оба предпросмотра (`BrewPlanAdaptationQueries.cs` и `RecipePreviewQueries.cs`) переведены на `HopStepTiming`.

### 3. Тесты и документация
- В `BrewPlanAdaptationQueriesTests.cs` добавлены поведенческие тесты с реальным `BrewRecipeAndBatchCalculator`:
  - `PreviewAdaptationAsync_reports_Unavailable_and_diagnostics_on_whirlpool_101C_without_stale_targets_or_silent_fallback`: полный рецепт с Whirlpool `101°C` (проверка `Unavailable`, единственной ошибки `OutOfRangeTemperature` с полем `WhirlpoolTemperatureC` и именем хмеля, отсутствия линейного fallback и устаревших целей-маркеров), отдельный сценарий ошибки только summary без ошибки scaling (без сбраживаемых), а также валидные `100°C` и `80°C`.
  - `PreviewAdaptationAsync_resolves_whirlpool_step_offsets_skips_out_of_range_and_uses_next_valid_step`: родитель 600 с и смещения 500/600/700, второй пригодный шаг после плохого (300 с @ 80°C), приоритет собственной длительности и наследование длительности родителя.
- В `RecipePreviewQueriesTests.cs` добавлен аналогичный тест `PreviewAndCalculateAsync_resolves_whirlpool_step_offsets_skips_out_of_range_and_uses_next_valid_step`.
- Обновлены карточки `docs/agent-tools/plans/adaptation-and-draft.md` и `docs/agent-tools/recipes/preview-and-commands.md`.

## Изменённые и добавленные файлы (в пределах allowlist)
- `server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs` (новый)
- `server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanAdaptationQueries.cs`
- `server/src/BrewBotApp.Application/Recipes/Queries/RecipePreviewQueries.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanAdaptationQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs`
- `docs/agent-tools/plans/adaptation-and-draft.md`
- `docs/agent-tools/recipes/preview-and-commands.md`

## Среда, CPU и параллелизм
- Логических процессоров (`[Environment]::ProcessorCount`): `16`
- Сборка: `dotnet build server/BrewBotApp.slnx -c Release -m` (один раз после финальных правок)
- Параллелизм тестов: `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

## Результаты проверок

### RED до реализации
- Команда (фильтрованный прогон, Release):
  - `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~RecipePreviewQueriesTests" --logger trx --results-directory .artifacts/er-r1-whirlpool/red/app-run2 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `RED-WP-App | FAIL | passed=21 failed=2 skipped=0 total=23 | elapsed=7.07s | exit=1`
  - Подтверждённые поведенческие падения RED:
    1. `PreviewAdaptationAsync_resolves_whirlpool_step_offsets_skips_out_of_range_and_uses_next_valid_step`: `MissingHopWhirlpoolTime` отсутствовал (offset 700 > parent 600 подменялся нулём).
    2. `PreviewAdaptationAsync_reports_Unavailable_and_diagnostics_on_whirlpool_101C_without_stale_targets_or_silent_fallback`: `Expected: Unavailable, Actual: Success` (ошибка 101°C терялась).

### Форматирование, стиль, diff и сборка
- `dotnet tool restore` -> `exit=0`, `0.46s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `exit=0`, `32.23s`
- `dotnet csharpier format .` -> `exit=0`, `1.47s`
- `./scripts/check-code-style.ps1` -> `exit=0`, `38.24s`
- `git diff --check` -> `exit=0`, `0.06s`
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `12.48s`

### Финальные GREEN тесты (`--no-build`, без `--filter`)
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-whirlpool/green/app-final -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-WP-App | PASS | passed=1172 failed=0 skipped=0 total=1172 | elapsed=3.68s | exit=0`

## Ограничения и отложенные проверки
- Чтение БД и инфраструктурные репозитории не изменялись; по политике целевых интеграционных тестов (`docs/decisions/2026-10-11-targeted-integration-tests.md`) и плану интеграционные тесты не запускались.

## Очистка и остановка
- Удалены промежуточные неудачные/отменённые прогоны `.artifacts/er-r1-whirlpool/red/app`, `gates`, `gates-run2`, `green/app`, `green/app-run2`.
- Сохранены до приёмки Codex: `.artifacts/er-r1-whirlpool/red/app-run2/`, `.artifacts/er-r1-whirlpool/gates-final/`, `.artifacts/er-r1-whirlpool/green/app-final/`.
- Коммиты не выполнялись.
- **Подтверждение остановки:** все команды сборки, тестов, форматирования и записи в файлы задачи полностью завершены и остановлены до публикации `RESULT`.
