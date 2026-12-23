# Отчёт о выполнении `ER-R1-WHIRLPOOL-C1` (Antigravity / Gemini)

- **Задача:** `ER-R1-WHIRLPOOL-C1` (Correction round 1, sequence 439 -> 440 -> 441)
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-whirlpool-preview.md`
- **Ветка / база:** `feat/application` (`bc7ae0a8cce7ada2f00785b9ed32719ae1ba3066`, исходные изменения R0, отчёт `2026-12-23-whirlpool-preview-antigravity.md` и свидетельства `.artifacts/er-r1-whirlpool/` сохранены без сброса)
- **Дата (UTC):** `2026-12-23`
- **Исполнитель:** Antigravity / Gemini (file mode, session `b24bfe94-668c-4c4c-bdd8-a11fb25c4e53`)

## Что сделано по пунктам `ER-R1-WHIRLPOOL-C1`

### 1. Проброс не-ошибочных статусов `Partial`/`Unavailable` и `MissingInputs` из `ScaleRecipe` и `CalculateRecipeSummary`
- В `BrewPlanAdaptationQueries.cs`:
  - `scalingResult.MissingInputs` теперь всегда копируются в `missingInputs` и `diagnostics` (дедуплицированно через `AddDiagnosticsDistinct`), независимо от наличия `Errors`. Аналогично `summary.MissingInputs` добавляются в `diagnostics` без дублирования.
  - Отслеживается `scalingStatus = scalingResult.Status`.
  - В расчёте `overallStatus`:
    - `hasScalingError || hasSummaryError` (`InvalidInput` или `Errors.Count > 0`) => `CalculationStatus.Unavailable` (как в R0).
    - `missingInputs.Count > 0 || scalingStatus is CalculationStatus.Partial or CalculationStatus.Unavailable || summaryStatus is CalculationStatus.Partial or CalculationStatus.Unavailable` => `CalculationStatus.Partial` (неполные/недоступные без ошибки вычисления с допустимым fallback не повышаются до `Success`).
    - Иначе => `CalculationStatus.Success`.
- В `BrewPlanAdaptationQueriesTests.cs`:
  - Добавлен тест `PreviewAdaptationAsync_propagates_non_error_partial_and_unavailable_statuses_and_missing_inputs_from_scaling_and_summary` с `ControlledRecipeCalculator`, изолированно проверяющий: `ScaleRecipe = Unavailable` (без ошибок, с допустимым линейным fallback и сохранением `MissingEfficiency`), `ScaleRecipe = Partial` (с сохранением `MissingHopAlphaAcid`), `CalculateRecipeSummary = Unavailable` (при успешном `ScaleRecipe`), и случай обоих `Success` => `Success`.
  - В `PreviewAdaptationAsync_scales_20L_to_25L_with_default_IntoFermenter_basis_and_read_only_stock` и валидных кейсах `100°C`/`80°C` R0-теста зафиксировано ожидание `CalculationStatus.Partial` с проверкой `HopScalingLinearFallbackWarning` (так как при отсутствии исходного pre-boil объёма `ScaleRecipe` использует линейный fallback по хмелю и возвращает `Partial`, что теперь честно сохраняется и не повышается до `Success`).
- Обновлена карточка `docs/agent-tools/plans/adaptation-and-draft.md`.

### 2. Усиление проверок смещения `offset500` и отсутствующей температуры
- В обоих тестовых файлах (`BrewPlanAdaptationQueriesTests.cs` и `RecipePreviewQueriesTests.cs`):
  - `offset500` (родитель 600 с, offset 500 с, 80°C) теперь сравнивается напрямую по точному IBU с явным шагом `direct100At80` (`DurationSeconds = 100`, 80°C), а не только по `> 0`.
  - Добавлена проверка шага с валидной длительностью `300 с` и отсутствующей температурой (`null`): `MissingHopWhirlpoolTime` отсутствует, а `DiagnosticCodes.MissingWhirlpoolTemperature` присутствует (температура не выдумывается и отличается от отсутствующего времени).

## Изменённые файлы в C1 (строго в пределах allowlist C1)
- `server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanAdaptationQueries.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanAdaptationQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs`
- `docs/agent-tools/plans/adaptation-and-draft.md`
- (все прежние файлы R0 сохранены без сброса)

## Среда, CPU и параллелизм
- Логических процессоров (`[Environment]::ProcessorCount`): `16`
- Сборка: `dotnet build server/BrewBotApp.slnx -c Release -m` (один раз после финальных правок)
- Параллелизм тестов: `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

## Результаты проверок

### RED до реализации C1
- Команда (фильтрованный прогон, Release):
  - `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~RecipePreviewQueriesTests" --logger trx --results-directory .artifacts/er-r1-whirlpool-c1/red/app-run2 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `RED-WP-C1-App | FAIL | passed=23 failed=1 skipped=0 total=24 | elapsed=5.81s | exit=1`
  - Подтверждённое поведенческое падение RED:
    - `BrewPlanAdaptationQueriesTests.PreviewAdaptationAsync_propagates_non_error_partial_and_unavailable_statuses_and_missing_inputs_from_scaling_and_summary`: `Expected: Partial, Actual: Success`.

### Форматирование, стиль, diff и сборка
- `dotnet tool restore` -> `exit=0`, `0.34s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `exit=0`, `32.50s`
- `dotnet csharpier format .` -> `exit=0`, `1.37s`
- `./scripts/check-code-style.ps1` -> `exit=0`, `39.07s`
- `git diff --check` -> `exit=0`, `0.07s`
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> `exit=0`, `12.65s`

### Финальные GREEN тесты (`--no-build`, без `--filter`)
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-r1-whirlpool-c1/green/app -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN-WP-C1-App | PASS | passed=1173 failed=0 skipped=0 total=1173 | elapsed=3.67s | exit=0`

## Ограничения и отложенные проверки
- Чтение БД и инфраструктура не изменялись; интеграционные тесты не запускались по политике целевых интеграционных тестов и плану.

## Очистка и остановка
- Удалена промежуточная директория неудачной компиляции RED `.artifacts/er-r1-whirlpool-c1/red/app/`.
- Сохранены до приёмки Codex: `.artifacts/er-r1-whirlpool-c1/red/app-run2/`, `.artifacts/er-r1-whirlpool-c1/gates/`, `.artifacts/er-r1-whirlpool-c1/green/app/`, а также исходные свидетельства `.artifacts/er-r1-whirlpool/`.
- Коммиты не выполнялись.
- **Подтверждение остановки:** все команды сборки, тестов, форматирования и записи в файлы задачи полностью завершены и остановлены до публикации `RESULT`.
