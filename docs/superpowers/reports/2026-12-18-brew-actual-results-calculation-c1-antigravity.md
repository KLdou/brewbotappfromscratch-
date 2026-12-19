# APP-MES-08C-CALC-C1 · Отчёт Antigravity (Gemini)

- **Дата:** 2026-12-18
- **Ветка / HEAD:** `feat/application` / `9b0ca79cb9aaf8891f8242dff68889c2c925087d`
- **Рабочий корень:** `D:\Projects\brewbotappfromscratch`
- **Сессия:** `48736138-32dc-4928-8ec6-c65d6c5c8590` (`antigravity/file`)
- **Задание:** `APP-MES-08C-CALC-C1` (plan `docs/superpowers/plans/2026-12-18-brew-actual-results-calculation-c1.md`, §§1–3; коррекция раунда 1 к `APP-MES-08C-CALC`)
- **Среда:** Windows, .NET SDK `10.0.401`, EF Core `10.0.12`, xUnit `2.9.3`, логических процессоров: **16**, настройки параллельности: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, финальная сборка `-m`.
- **Context7 MCP:** недоступен в данной сессии Antigravity (инструменты Context7 не подключены). Ограничения `BrewUsageRevisionConfiguration` (`ingredient_kind`) и `CalculationStatus` сверены непосредственно по исходникам репозитория и SDK `10.0.401`.

## 1. Проверка исходного состояния до правок

- `.agent-exchange/STOP` отсутствует (`False`), `.agent-exchange/writer.lock` отсутствует (`False`); задача `APP-MES-08C-CALC-C1` принята под lock (`sequence=327 → 328`, `READY → RUNNING`).
- `BRANCH=feat/application`, `HEAD=9b0ca79cb9aaf8891f8242dff68889c2c925087d`, `CPU=16`.
- Сверка 24 сохранённых путей по `.artifacts/APP-MES-08C-CALC-codex/files.csv` (`CSV_SHA256=df4e0e5895dee6a1eea35e4fb69114723eea76e05e372b05562733dd4f794705`): `CSV_ROWS=24 MISMATCHES=0`.
- `dotnet restore server/BrewBotApp.slnx --locked-mode`: `exit=0`, `4.57s`.

## 2. Выполненные изменения (строго в allowlist §3)

Проверка после всех правок и форматирования: `CHANGED_FROM_24=4 OUTSIDE_ALLOWLIST=0` (плюс новый `BrewActualResultBoilInputTests.cs` и этот отчёт; все остальные 20 файлов CALC и исходный отчёт не изменились ни на байт).

### Исправления в `server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.Bitterness.cs`

1. **Отсутствующий `OccurredAt` при `EventStepId` другого шага:** удалён пропуск порции по `EventStepId != boilStep.StepId` при `OccurredAt == null`. Любая не-void порция хмеля без `OccurredAt` при пригодном шаге кипячения сохраняется в `UsageInputs`, добавляет `USAGE_OCCURRED_AT_MISSING:<UsageId:D>` и блокирует расчёт IBU без вызова `CalculateBitterness`.
2. **Единое правило пригодности альфа-кислоты (включая `numeric(18,6)`):** вынесен общий предикат `IsValidAlphaAcid(decimal? aa) => aa is >= 0m and <= 100m && FitsNumeric18_6(aa.Value)`, применяемый одновременно в `TryBuildHopAddition` и `CreateUsageInput`. Непредставимое значение (например `12.0000001%`) сохраняется в `UsageInputs` как `null` / `"Unknown"`, добавляет `USAGE_ALPHA_ACID_MISSING:<UsageId:D>` и блокирует расчёт IBU без усечения и без вызова `CalculateBitterness`.
3. **Различение известных видов не-хмеля и неизвестных кодов:** добавлен точный набор `knownNonHopIngredientKinds` по `ck_brew_usage_revision_value_ingredient_kind` из `BrewUsageRevisionConfiguration.cs`: `Malt`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, `Other`. Только эти 6 кодов молча исключаются как не-хмель; `"Hop"` участвует в логике кипячения; любые иные значения (`null`, пустая строка, `"Unknown"`, нераспознанный код) сохраняются в `UsageInputs`, добавляют `USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId:D>` и блокируют расчёт IBU.

### Тесты (`server/tests/BrewBotApp.Application.Tests/BrewMeasurements/`)

4. `BrewActualResultBoilInputTests.cs` (новый) — 3 поведенческих теста на воспроизведение дефектов C1 (с `RecordingRecipeCalculator`, доказывающим отсутствие вызова Tinseth, сохранение обеих ссылок с ревизиями, ABV `5.32%`, `Ibu/IbuMethod/IbuFormulaVersion == null`, точные коды `USAGE_*:<UsageId:D>` и `Snapshot`/`Unknown` AA); проверка всех 6 точных кодов не-хмеля; внешняя порция `+1 мкс` с другим шагом (исключается, `41.52`) и тем же шагом (`USAGE_BOIL_STEP_CONFLICT`); две полные порции в 10:30 (`83.04`); полная + неполная порция (единица, форма, AA); отсутствие порций, отсутствие границы шага, шаг не `Timed`; запись запроса Tinseth с проверкой точных времён `90/60/20/0` мин, `+1 мкс` от начала, `-1 мкс` от конца, дробной секунды, часового смещения и переноса окончания `20 → 30` мин при неизменности первого снимка; независимость порядка уточнений и `UsageInputs` от перестановки и культуры (`tr-TR`).
5. `BrewActualResultAlcoholTests.cs` — добавлены проверка передачи исправленных `12.500 Brix` и `1.01117 SG` без второй шкалы в `CalculateFermentationAndAlcohol`, проверка `CalculationStatus.Unavailable` / `InvalidInput` и границ процентов (`0`, `100` приняты; `-0.01`, `100.01`, `5.1234567` отвергнуты с `ABV_UNREPRESENTABLE`).
6. `BrewActualResultCorrectionTests.cs` — добавлены явные `Assert.True(res.IsSuccess)` до обращения к `.Value!` в двух исходных тестах кандидатов и проверка точного переиспользования `Unavailable`-кандидата при совпадении `UnavailableReason` и отказа при несовпадении причины.
7. `BrewActualResultBitternessTests.cs` — добавлены явные `Assert.True(res.IsSuccess)` до `.Value!` в двух исходных тестах и проверка `CalculationStatus.Unavailable` / `InvalidInput` для IBU.

## 3. Уточнение словаря `MissingInputCodes`

Словарь кодов из отчёта `APP-MES-08C-CALC` сохранён без переименований; уточнены условия трёх кодов порций:

- `USAGE_OCCURRED_AT_MISSING:<UsageId:D>` — любая не-void порция `Hop` с `OccurredAt == null` (в том числе при заполненном `EventStepId` другого шага).
- `USAGE_ALPHA_ACID_MISSING:<UsageId:D>` — `AlphaAcidPercent` отсутствует, вне `[0, 100]` либо не представим в `numeric(18,6)` (например, 7-й знак после запятой); в `UsageInputs` хранится `null` / `"Unknown"`.
- `USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId:D>` — `IngredientKind` равен `null`, пустой строке либо любому коду, отличному от `"Hop"` и шести кодов не-хмеля из `BrewUsageRevisionConfiguration` (`Malt`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, `Other`).

## 4. Команды и результаты проверок (16 логических CPU, Release / net10.0)

### TDD RED → GREEN (`Application.Tests`, `FullyQualifiedName~BrewActualResult`)

- **RED (до исправления `Bitterness.cs`):** `status=Failed passed=43 failed=3 skipped=0 total=46 wall=2.79s exit=1` (TRX: `.artifacts/APP-MES-08C-CALC-C1/red-app.trx`). Воспроизведены ровно 3 целевых дефекта:
  1. `Missing_hop_occurred_at_even_with_other_step_id_blocks_ibu_and_requires_clarification` (`Expected: null, Actual: 41.52`)
  2. `Unrepresentable_alpha_acid_seventh_decimal_blocks_ibu_and_stores_unknown_aa` (`Expected: null, Actual: 83.04`)
  3. `Unrecognized_ingredient_kind_blocks_ibu_and_requires_clarification` (`Expected: null, Actual: 41.52`)
- **GREEN (после исправления `Bitterness.cs`):** `status=Completed passed=46 failed=0 skipped=0 total=46 wall=2.53s exit=0` (TRX: `.artifacts/APP-MES-08C-CALC-C1/green-app.trx`).

### Финальный блок §4 (после последней правки)

| Шаг | Команда | Exit | Время |
| --- | --- | ---: | ---: |
| 1 | `dotnet tool restore` | 0 | 0.35s |
| 2 | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 30.43s |
| 3 | `dotnet csharpier format .` | 0 | 1.36s |
| 4 | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 37.11s |
| 5 | `git diff --check` | 0 | 0.08s |
| 6 | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 10.12s |

Параллельно из одной финальной Release-сборки (`--no-build`, `MaxCpuCount=0`, `MaxParallelThreads=0`, с захватом кодов процессов до чтения TRX):

- `BrewBotApp.Application.Tests` (`--no-build`): `status=Completed passed=1088 failed=0 skipped=0 total=1088 wall=3.81s trx=2.14s exit=0` (TRX: `.artifacts/APP-MES-08C-CALC-C1/app.trx`).
- `BrewBotApp.Infrastructure.Tests` (`--no-build`): `status=Completed passed=2744 failed=0 skipped=0 total=2744 wall=158.14s trx=156.08s exit=0` (TRX: `.artifacts/APP-MES-08C-CALC-C1/infra.trx`).

## 5. Ограничения, очистка и подтверждение остановки

- **Ограничения / отложенные проверки:** интеграционные тесты (GET и мутирующие) не запускались по политике [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), так как изменения ограничены чистым калькулятором Application и тестами без SQL/БД. Схема, DI, библиотека `BrewingCalculations`, исходный отчёт CALC, `commit`, `push` и `merge` не затрагивались.
- **Очистка:** удалены временные логи предварительных сборок (`red-build.{log,err}`, `green-build.{log,err}`) под `.artifacts/APP-MES-08C-CALC-C1/`. Сохранены все TRX и итоговые логи для независимой приёмки Codex. Предыдущие доказательства и файлы Codex не изменялись. Ошибок очистки нет.
- **Подтверждение остановки:** все задачные команды, сборки и записи полностью остановлены до публикации `RESULT`.
