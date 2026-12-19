# APP-MES-08C-CALC · Отчёт Antigravity (Gemini)

- **Дата:** 2026-12-18
- **Ветка / HEAD:** `feat/application` / `2d4a1095feffba2b771c2381a4c5405817e50c4e`
- **Рабочий корень:** `D:\Projects\brewbotappfromscratch`
- **Сессия:** `48736138-32dc-4928-8ec6-c65d6c5c8590` (`antigravity/file`)
- **Задание:** `APP-MES-08C-CALC` (plan `docs/superpowers/plans/2026-12-18-brew-actual-results-calculation.md`, §§1–4)
- **Среда:** Windows, .NET SDK `10.0.401`, EF Core `10.0.12`, xUnit `2.9.3`, логических процессоров: **16**, настройки параллельности: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, финальная сборка `-m`.
- **Context7 MCP:** недоступен в данной сессии Antigravity (инструменты Context7 не подключены). Все использованные API .NET 10, `Microsoft.Extensions.DependencyInjection` и контракты `BrewBotApp.BrewingCalculations` / `BrewBotApp.Application` сверены с закреплённым SDK `10.0.401` и исходным кодом репозитория.

## 1. Проверка исходного состояния до правок

- `.agent-exchange/STOP` отсутствует (`False`), `.agent-exchange/writer.lock` отсутствует (`False`); задача `APP-MES-08C-CALC` принята под lock (`sequence=323 → 324`, `READY → RUNNING`).
- `BRANCH=feat/application`, `HEAD=2d4a1095feffba2b771c2381a4c5405817e50c4e`, `CPU=16`.
- `dotnet restore server/BrewBotApp.slnx --locked-mode`: `exit=0`, `2.06s`.

## 2. Выполненные изменения (строго в allowlist)

### Application (`server/src/BrewBotApp.Application/`)

1. `BrewMeasurements/IBrewActualResultCalculator.cs` — синхронный интерфейс `CommandResult<BrewActualResultSnapshot> Calculate(BrewActualResultFacts facts)`.
2. `BrewMeasurements/Models/Results/BrewActualResult{Facts,Selection,BoilStep,Usage,Snapshot,MeasurementInput,UsageInput}.cs` — неизменяемые DTO входов и итогового снимка (без ввода-вывода, без EF, без часов, без случайных ID).
3. `BrewMeasurements/BrewActualResultCalculator.cs` — валидация согласованности `UserId`, `BrewSessionId`, обязательных ID, цепочки текущих ревизий, запрет void-ревизии в назначениях, проверка совместимости 6 ролей через `BrewMeasurementRoleRules.IsCompatible` и локальной 7-й роли `PreBoilGravity` (`Density` + `PreBoil` + `BeforeAlcohol`), запрет дублей ролей/ревизий/расходов и противоречивых кандидатов поправок с одним ID, проверка обратного интервала шага кипячения и точности мельче микросекунды (`UtcTicks % 10 != 0`), проверка `FitsNumeric18_6`, сборка `BrewActualResultSnapshot` с `EngineVersion = "1.0.0"`, `EfficiencySource = "Unknown"`, пустыми цветом/эффективностью/прогнозом и независимыми от мутации коллекциями.
4. `BrewMeasurements/BrewActualResultCalculator.Corrections.cs` — повторный расчёт эталона `ComputeCorrection` (с передачей `selectedOg` только для `FG` + `Refractometer` + `AlcoholPresent`), точное сравнение всех 9 полей кандидата (`MeasurementRevisionId`, `FormulaKey`, `FormulaVersion`, `State`, `CorrectedValue`, `CorrectedUnit`, `OriginalExtractRevisionId`, `OriginalExtractBrix`, `UnavailableReason`, включая `null`, без учёта `CreatedAt` и `DerivedExtractBrix`), приоритет совпадений: `PreviousCalculationCorrectionId` → `OperationCreatedCorrectionId` → наименьший `CorrectionId` (`ToString("D")`, `Ordinal`), либо `null` для вставки в той же транзакции.
5. `BrewMeasurements/BrewActualResultCalculator.Measurements.cs` — извлечение 4 объёмов строго по ролям в `ml` с проверкой `>= 0` и `numeric(18,6)` (без усечения и без потери поправки), преобразование одиночных/парных плотностей через `ConvertGravity` (отрицательная `FG` в Brix допустима, отрицательная `OG` запрещена, без подстановки `OG` в `FG`), вызов `CalculateFermentationAndAlcohol` строго с одной шкалой на аргумент и `YeastApparentAttenuationPercent: null`, приём только `Success` + `IsAlcoholFromMeasuredFg` + `Calculated` + `Unit = "%"` + `FormulaKey = "asbc_balling_abv"` непосредственно с метрики `AbvPercent.Formula` (не из позиции `FormulasUsed`).
6. `BrewMeasurements/BrewActualResultCalculator.Bitterness.cs` — проверка шага кипячения (`Timed`, `Completed`, `ActualStartAt < ActualEndAt`), фильтрация действующих расходов (`IsVoid` и известные не-`Hop` исключаются, неизвестный `IngredientKind`, отсутствующий `OccurredAt`, явный конфликт шага и времени фиксируются с `UsageId` и блокируют IBU; заведомо внешние порции без конфликта исключаются), включительные границы в UTC с сохранением дробных секунд (`ActualEndAt - OccurredAt`), довызовная проверка полноты порций в Application (включая 0 мин flameout с неизвестной AA/формой/отсутствующей `PreBoilGravity`/нулевым `PostBoilVolume`), сохранение `BrewActualResultUsageInput` с `CanonicalAtCalculationId = CanonicalAtUseId`, `IngredientReferenceId = null`, `EffectiveExtractAsIsPercent = null` (`Unknown`), `EffectiveColorEbc = null` (`Unknown`), `EffectiveAlphaAcidPercent` (`Snapshot` или `Unknown`), вызов `CalculateBitterness` с `IbuMethod.Tinseth` и единственной шкалой `PreBoilGravity`, приём только `Success` + пустой `ExcludedHopIds` + `Calculated` + `Unit = "IBU"` + `FormulaKey = "tinseth_ibu"` с метрики `TotalIbu.Formula`.
7. `BrewSessions/BrewSessionHopForm.cs` и `BrewSessions/BrewSessionActualForecastCalculator.cs` — вынесен общий `internal static class BrewSessionHopForm` с сохранением всех соответствий 7B (`pellet`/`pellets`, `plug`, `whole`/`wholecone`/`wholeleaf`/`cone`/`leaf`, `null`).

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)

8. `DependencyInjection.cs` — добавлена scoped-регистрация `services.AddScoped<IBrewActualResultCalculator, BrewActualResultCalculator>();` в `AddBrewBotApplication`.

### Тесты (`BrewBotApp.Application.Tests` и `BrewBotApp.Infrastructure.Tests`)

9. `BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResult{TestData,Calculator,Correction,Alcohol,Bitterness,Volume,Integrity}Tests.cs` — 29 тестов, покрывающих пустой и полный наборы, перестановки/культуру/изоляцию мутаций, все 9 полей сопоставления поправок и приоритеты, рефрактометр с алкоголем (`13 Brix / 1.04 → 12.500 Brix`, `FG 6.24 → 1.01117 SG`), `OG 1.050 / FG 1.010 → 5.32% ABV`, захват аргументов и защиту от подмены `FormulasUsed[0]`, Tinseth (`WholeLeaf 41.52`, `Plug 42.35`, `Pellet 45.67`, 4 порции без преждевременного округления `111.08 IBU`), `PreBoilGravity` рефрактометр `13.00 Brix / 1.04 → 41.34 IBU` независимо от `OG`, границы `±1 мкс`, 0 мин и 0% AA, flameout-контроли, объёмы и границы `numeric(18,6)` (`1000000000000` vs `999999999999.99` и 7-й знак), все проверки целостности `InvalidData`.
10. `BrewBotApp.Infrastructure.Tests/BrewActualResultRegistrationTests.cs` — проверка scoped-регистрации и повторного разрешения в одном и разных scopes без открытия соединений с БД.

## 3. Точный словарь `MissingInputCodes` (для следующей задачи записи)

Все коды детерминированы, без дублей и свободного текста, отсортированы через `StringComparer.Ordinal`:

| Категория | Код | Значение |
| --- | --- | --- |
| Отсутствующие роли | `OG_MISSING` | Не назначено измерение роли `OG` |
| Отсутствующие роли | `FG_MISSING` | Не назначено измерение роли `FG` |
| Отсутствующие роли | `PRE_BOIL_GRAVITY_MISSING` | Не назначено измерение роли `PreBoilGravity` |
| Отсутствующие роли | `PRE_BOIL_VOLUME_MISSING` | Не назначено измерение роли `PreBoilVolume` |
| Отсутствующие роли | `POST_BOIL_VOLUME_MISSING` | Не назначено измерение роли `PostBoilVolume` |
| Отсутствующие роли | `INTO_FERMENTER_VOLUME_MISSING` | Не назначено измерение роли `IntoFermenterVolume` |
| Отсутствующие роли | `PACKAGED_VOLUME_MISSING` | Не назначено измерение роли `PackagedVolume` |
| Недоступная поправка | `OG_CORRECTION_UNAVAILABLE` | Поправка `OG` не рассчитана или в неподходящей единице |
| Недоступная поправка | `FG_CORRECTION_UNAVAILABLE` | Поправка `FG` не рассчитана или в неподходящей единице |
| Недоступная поправка | `PRE_BOIL_GRAVITY_CORRECTION_UNAVAILABLE` | Поправка `PreBoilGravity` не рассчитана |
| Недоступная поправка | `PRE_BOIL_VOLUME_CORRECTION_UNAVAILABLE` | Поправка `PreBoilVolume` не рассчитана или не в `ml` |
| Недоступная поправка | `POST_BOIL_VOLUME_CORRECTION_UNAVAILABLE` | Поправка `PostBoilVolume` не рассчитана или не в `ml` |
| Недоступная поправка | `INTO_FERMENTER_VOLUME_CORRECTION_UNAVAILABLE` | Поправка `IntoFermenterVolume` не рассчитана или не в `ml` |
| Недоступная поправка | `PACKAGED_VOLUME_CORRECTION_UNAVAILABLE` | Поправка `PackagedVolume` не рассчитана или не в `ml` |
| Непредставимость / диапазон | `OG_UNREPRESENTABLE` | `OgBrix` вне `[0, 100]` или не представим в `numeric(18,6)` |
| Непредставимость / диапазон | `FG_UNREPRESENTABLE` | `FgBrix` выше `100` или не представим в `numeric(18,6)` |
| Непредставимость / диапазон | `PRE_BOIL_VOLUME_UNREPRESENTABLE` | `PreBoilMl < 0` или не представим в `numeric(18,6)` |
| Непредставимость / диапазон | `POST_BOIL_VOLUME_UNREPRESENTABLE` | `PostBoilMl < 0` или не представим в `numeric(18,6)` |
| Непредставимость / диапазон | `POST_BOIL_VOLUME_NOT_POSITIVE` | `PostBoilMl <= 0` (сохраняется `0`, но IBU недоступен) |
| Непредставимость / диапазон | `INTO_FERMENTER_VOLUME_UNREPRESENTABLE` | `IntoFermenterMl < 0` или не представим в `numeric(18,6)` |
| Непредставимость / диапазон | `PACKAGED_VOLUME_UNREPRESENTABLE` | `PackagedMl < 0` или не представим в `numeric(18,6)` |
| Непредставимость / диапазон | `ABV_UNREPRESENTABLE` | `AbvPercent` вне `[0, 100]` или не представим в `numeric(18,6)` |
| Непредставимость / диапазон | `IBU_UNREPRESENTABLE` | `Ibu < 0` или не представим в `numeric(18,6)` |
| Отказ расчёта | `ABV_CALCULATION_UNAVAILABLE` | `CalculateFermentationAndAlcohol` не вернул валидный измеренный `asbc_balling_abv` |
| Отказ расчёта | `IBU_CALCULATION_UNAVAILABLE` | `CalculateBitterness` вернул не-`Success`, непустой `ExcludedHopIds` или невалидный `tinseth_ibu` |
| Шаг кипячения | `BOIL_STEP_MISSING` | Пользователь не выбрал шаг кипячения |
| Шаг кипячения | `BOIL_STEP_NOT_TIMED` | Выбранный шаг имеет `Kind != "Timed"` |
| Шаг кипячения | `BOIL_STEP_NOT_COMPLETED` | Выбранный шаг не в статусе `Completed` (`Pending`/`Active`/`Skipped`/`Cancelled`) |
| Шаг кипячения | `BOIL_STEP_BOUNDS_MISSING` | Отсутствует `ActualStartAt` и/или `ActualEndAt` |
| Шаг кипячения | `BOIL_STEP_DURATION_NOT_POSITIVE` | `ActualStartAt == ActualEndAt` (нулевая длительность; границы сохранены) |
| Порции хмеля | `BOIL_HOPS_MISSING` | Нет ни одной подтверждённой порции хмеля в окне кипячения |
| Порции хмеля | `USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId>` | У не-void расхода неизвестен `IngredientKind` |
| Порции хмеля | `USAGE_OCCURRED_AT_MISSING:<UsageId>` | У порции хмеля отсутствует `OccurredAt` (без явной привязки к другому шагу) |
| Порции хмеля | `USAGE_BOIL_STEP_CONFLICT:<UsageId>` | Явное противоречие между `EventStepId` и попаданием `OccurredAt` в интервал кипячения |
| Порции хмеля | `USAGE_MASS_INVALID:<UsageId>` | Масса порции хмеля не в `g` или `<= 0` |
| Порции хмеля | `USAGE_HOP_FORM_UNKNOWN:<UsageId>` | Форма хмеля не распознаётся `BrewSessionHopForm.Parse` |
| Порции хмеля | `USAGE_ALPHA_ACID_MISSING:<UsageId>` | Альфа-кислота отсутствует или вне `[0, 100]` |

## 4. Команды и результаты проверок (16 логических CPU, Release / net10.0)

### TDD RED → GREEN (узкие фильтры)

- **RED `Application.Tests` (`FullyQualifiedName~BrewActualResult`):** `status=Failed passed=0 failed=29 skipped=0 total=29 wall=616.37s exit=1` (TRX: `.artifacts/APP-MES-08C-CALC/red-app.trx`; 29 поведенческих отказов на минимальной заглушке без `NotImplementedException`).
- **RED `Infrastructure.Tests` (`FullyQualifiedName~BrewActualResultRegistration`):** `status=Failed passed=0 failed=1 skipped=0 total=1 wall=622.87s exit=1` (TRX: `.artifacts/APP-MES-08C-CALC/red-infra.trx`; отсутствие регистрации в `AddBrewBotApplication`).
- **GREEN `Application.Tests` (`--no-build`, `FullyQualifiedName~BrewActualResult`):** `status=Completed passed=29 failed=0 skipped=0 total=29 wall=3.06s exit=0` (TRX: `.artifacts/APP-MES-08C-CALC/green-app.trx`).
- **GREEN `Infrastructure.Tests` (`--no-build`, `FullyQualifiedName~BrewActualResultRegistration`):** `status=Completed passed=1 failed=0 skipped=0 total=1 wall=4.05s exit=0` (TRX: `.artifacts/APP-MES-08C-CALC/green-infra.trx`).

### Финальный блок §4 (после последней правки)

| Шаг | Команда | Exit | Время |
| --- | --- | ---: | ---: |
| 1 | `dotnet tool restore` | 0 | 0.38s |
| 2 | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 33.14s |
| 3 | `dotnet csharpier format .` | 0 | 6.12s |
| 4 | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 38.40s |
| 5 | `git diff --check` | 0 | 0.07s |
| 6 | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 38.19s |

Параллельно из одной финальной Release-сборки (`--no-build`, `MaxCpuCount=0`, `MaxParallelThreads=0`, с захватом кодов процессов до чтения TRX):

- `BrewBotApp.Application.Tests` (`--no-build`): `status=Completed passed=1071 failed=0 skipped=0 total=1071 wall=4.05s trx=2.37s exit=0` (TRX: `.artifacts/APP-MES-08C-CALC/app.trx`).
- `BrewBotApp.Infrastructure.Tests` (`--no-build`): `status=Completed passed=2744 failed=0 skipped=0 total=2744 wall=162.11s trx=160.03s exit=0` (TRX: `.artifacts/APP-MES-08C-CALC/infra.trx`).

## 5. Ограничения, очистка и подтверждение остановки

- **Ограничения / отложенные проверки:** интеграционные тесты (GET и мутирующие) не запускались по политике [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), так как задача не затрагивает SQL, схему, БД или пути чтения. Клиентские контракты, карточки инструментов, библиотека `BrewingCalculations`, манифесты, `ExternalReview`, `commit`, `push` и `merge` не затрагивались.
- **Очистка:** удалены промежуточные логи предварительной сборки (`green-build.log`, `green-build.err`). Сохранены все TRX и итоговые логи под `.artifacts/APP-MES-08C-CALC/` для независимой приёмки Codex. Ошибок очистки нет.
- **Подтверждение остановки:** все задачные команды, сборки и записи полностью остановлены до публикации `RESULT`.
