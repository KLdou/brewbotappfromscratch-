# APP-MES-08C-INPUTS — Отчёт Antigravity/Gemini

- **Задача:** `APP-MES-08C-INPUTS` (mailbox `#332` → `RUNNING #333`)
- **Сессия:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Ветка / HEAD:** `feat/application` @ `89258e4f9282decaa31816a437a1d74471d38667`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-21-brew-actual-result-inputs.md`
- **Исполнитель:** Antigravity/Gemini (файловый режим)
- **Логические процессоры (CPU):** `16` (`[Environment]::ProcessorCount`)

---

## 1. Изменённые и добавленные файлы (в пределах allowlist)

1. `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementCorrectionService.cs`
   - В `ComputeHydrometerCorrection` и `ComputeRefractometerCorrection` проверка `InstrumentOffsetUnit` вынесена из `if (target.InstrumentOffset.HasValue)` и выполняется всегда, когда `target.InstrumentOffsetUnit is not null`.
   - Рефрактометр принимает только точный код `"Brix"`; ареометр — только точные коды `"SG"`, `"Brix"`, `"Plato"`.
   - Значение `InstrumentOffset` без единицы (`InstrumentOffsetUnit is null`), включая явный `0m`, возвращает `Unavailable` с `UnsupportedInstrumentOffsetUnit` и применимым `FormulaKey`/`FormulaVersion` (`hydrometer_temp_lyons` / `refractometer_wcf` / `refractometer_terrill_cubic`, `1.0.0`) без подстановки из `RawUnit`.
   - Пары `null`/`null` и `null` с поддерживаемой единицей допустимы; `null` не заменяется нулём при передаче в `IMeasurementCorrectionCalculator`.
   - Политика прочих ошибок, объёмов, версии формул и валидация записи не изменялись.
2. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementCorrectionServiceTests.cs`
   - Добавлены тесты RED→GREEN для `InstrumentOffset = null` с несовместимой единицей: рефрактометр `BeforeAlcohol` (`13 Brix`, WCF `1.04`, `InstrumentOffsetUnit = "SG"`), ареометр (`1.050 SG`, `20/20 °C`, `InstrumentOffsetUnit = "ml"`), рефрактометр `AlcoholPresent` с валидной OG и несовместимой единицей у FG (`"SG"`).
   - Добавлена матрица проверок: явный `0m` и ненулевое смещение без единицы → `Unavailable`/`UnsupportedInstrumentOffsetUnit`; неверные коды/регистр/пустая строка при `null`-смещении → `Unavailable`; `null`/`null` и `null` с допустимыми единицами (`Brix` для рефрактометра; `SG`, `Brix`, `Plato` для ареометра) → `Calculated` (`12.500 Brix`, `1.05000 SG`, `1.04800 SG` при `-0.002 SG`), с подтверждением через `CapturingMeasurementCalculator`, что `CalibrationOffset` остаётся `null`.
3. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultInputBoundaryTests.cs` (новый файл из allowlist)
   - Сквозной RED→GREEN через реальный `BrewActualResultCalculator`:
     - Дефектная выбранная `OG` (`13.00 Brix`, WCF `1.04`, `BeforeAlcohol`, `InstrumentOffset = null`, `InstrumentOffsetUnit = "SG"`) + зависимая `FG` (`6.24 Brix`, WCF `1.04`, `AlcoholPresent`) при наличии прежних `Calculated`-кандидатов с `PreviousCalculationCorrectionId`: `IsSuccess = true`, `OgBrix = null`, `FgBrix = null`, `AbvPercent/AbvMethod/AbvFormulaVersion = null`, обе попытки `Unavailable` (`UnsupportedInstrumentOffsetUnit` для `OG` и `UnavailableOriginalGravity` с `OriginalExtractRevisionId = ogRevId`, `OriginalExtractBrix = null` для `FG`), `CorrectionId = null` (прежние `Calculated` не переиспользованы), кандидаты и исходные raw/unit не изменены, независимые входы IBU дают `41.52` (`tinseth_ibu` `1.0.0`). Контроль с исправной `OG` (`InstrumentOffset = null`, `InstrumentOffsetUnit = "Brix"`) и той же `FG` даёт `12.500 Brix` и `1.01117 SG`.
     - Дефект только у `PreBoilGravity` (ареометр `1.050 SG`, `20/20 °C`, `InstrumentOffset = null`, `InstrumentOffsetUnit = "ml"` с прежним `Calculated`-кандидатом) при независимых `OG 1.050 SG` и `FG 1.010 SG`: `AbvPercent = 5.32%` (`asbc_balling_abv` `1.0.0`), `Ibu/IbuMethod/IbuFormulaVersion = null`, Tinseth (`CalculateBitterness`) не вызван, `PRE_BOIL_GRAVITY_CORRECTION_UNAVAILABLE`, `CorrectionId = null`.
   - Регрессии раздела 2 (существующая семантика, без искусственного RED):
     - Вторая активная ревизия с `IngredientKind = null` и нераспознанным кодом (`"UnrecognizedKind"`), `EventStepId = null`, временем внутри интервала и `BoilEndUtc + 1 µs`: сохранены обе ссылки `UsageInputs`, `USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId D>`, `Ibu/IbuMethod/IbuFormulaVersion = null`, Tinseth не вызван, `AbvPercent = 5.32%`. Та же ревизия с `IsVoid = true` исключается чисто (`41.52 IBU`, 1 ссылка). Известный `Hop` внутри с `OtherStepId` → `USAGE_BOIL_STEP_CONFLICT` и обе ссылки; известный `Hop` снаружи (`+1 µs`, без конфликта) и известный `Other` исключаются чисто (`41.52 IBU`).
     - Контроль Tinseth: `20 000 ml`, `1.050 SG` до кипячения, `WholeLeaf`, `60 мин`, порции `A` (`30 g / 12%`) и `B` (`10 g / 6%`) в одно время → `48.44 IBU`; проверен записанный `BitternessRequest` с сопоставлением обеих порций по `UsageId` (`MassG`, `AlphaAcidPercent`, `HopForm`, `BoilTime`) и сопоставление `UsageInputs` по `UsageId`/`UsageRevisionId`/`EffectiveAlphaAcidPercent`/`Snapshot`. Отдельно проверены `12.0000000m` (`41.52 IBU`, `12`/`Snapshot`), `12.0000001m` (`USAGE_ALPHA_ACID_MISSING`, `Unknown`), явный `0m` (`0 IBU`, `0`/`Snapshot`) и `null` (`USAGE_ALPHA_ACID_MISSING`, `Unknown`).
4. `docs/agent-tools/measurements/selection-and-corrections.md`
   - Описаны условия доступности приборных поправок при `Set`, `Correct` и `Revise`, включая независимую проверку `InstrumentOffsetUnit` при `InstrumentOffset = null`, допустимые коды для ареометра/рефрактометра, запрет подстановки из `RawUnit` и отсутствие замены `null` нулём. Статус будущей карточки без runtime-адаптера сохранён.
5. `docs/agent-tools/measurements/record-and-revise.md`
   - Уточнены условия доступности автоматической поправки при `Revise` со ссылкой на общие правила `IBrewMeasurementCorrectionService`. Статус будущей карточки без runtime-адаптера сохранён.
6. `docs/superpowers/reports/2026-12-21-brew-actual-result-inputs-antigravity.md` — настоящий отчёт.

Файлы вне allowlist (план, дизайн, `docs/development/external-reviews.csv`, `.artifacts/codex-8c-write/`, код CALC, репозитории, схема, API, конфигурация и неотслеживаемые файлы) не изменялись. Git-индекс, коммиты, push и merge не затрагивались.

---

## 2. Доказательства RED → GREEN

### Фаза RED (до правок в `BrewMeasurementCorrectionService.cs`)
- **Команда:**
  `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementCorrectionServiceTests|FullyQualifiedName~BrewActualResult" --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-INPUTS -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Сводка:** `APP-RED | FAIL (expected RED) | passed=65 failed=6 skipped=0 total=71 | 20.24s | exit=1`
- **Зафиксированные поведенческие отказы (6 из 6 новых проверок раздела 1):**
  1. `BrewMeasurementCorrectionServiceTests.Refractometer_before_alcohol_with_null_offset_and_sg_unit_returns_Unavailable_UnsupportedInstrumentOffsetUnit` — Expected `"Unavailable"`, Actual `"Calculated"`.
  2. `BrewMeasurementCorrectionServiceTests.Hydrometer_with_null_offset_and_unknown_unit_returns_Unavailable_UnsupportedInstrumentOffsetUnit` — Expected `"Unavailable"`, Actual `"Calculated"`.
  3. `BrewMeasurementCorrectionServiceTests.Refractometer_alcohol_present_with_valid_og_and_incompatible_fg_offset_unit_returns_Unavailable` — Expected `"Unavailable"`, Actual `"Calculated"`.
  4. `BrewMeasurementCorrectionServiceTests.Offset_unit_rules_reject_value_without_unit_including_zero_and_allow_supported_unit_with_null_without_substituting_zero` — Expected `"Unavailable"`, Actual `"Calculated"`.
  5. `BrewActualResultInputBoundaryTests.Og_with_null_offset_and_incompatible_unit_blocks_og_fg_abv_rejects_previous_candidates_and_keeps_independent_ibu` — Expected `OgBrix = null`, Actual `12.5`.
  6. `BrewActualResultInputBoundaryTests.PreBoilGravity_with_null_offset_and_unknown_unit_blocks_ibu_without_calling_tinseth_while_preserving_abv` — Expected `Ibu = null`, Actual `41.52`.
- Регрессии раздела 2 прошли сразу в фазе RED (существующая семантика, без искусственного RED).

### Фаза GREEN (после правок в `BrewMeasurementCorrectionService.cs`)
- **Команда:** та же узкая команда с `LogFileName=green.trx`
- **Сводка:** `APP-GREEN | PASS | passed=71 failed=0 skipped=0 total=71 | 11.02s | exit=0`

---

## 3. Полные проверки и тайминги

Настройки параллельности: `CPU=16`, сборка `-m`, тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `Application.Tests` и `Infrastructure.Tests` запущены **одновременно** поверх одной финальной Release-сборки.

| Шаг | Команда | Exit | Время | Результат / TRX |
| --- | --- | ---: | ---: | --- |
| Restore | `dotnet restore server/BrewBotApp.slnx --locked-mode` | 0 | 2.17s | OK (`restore.stdout.log`) |
| Narrow RED | `dotnet test $app -c Release -f net10.0 -m --no-restore --filter "..." --logger "trx;LogFileName=red.trx" ...` | 1 | 20.24s | `65 passed / 6 failed / 0 skipped` (`red.trx`, ожидаемый RED) |
| Narrow GREEN | `dotnet test $app -c Release -f net10.0 -m --no-restore --filter "..." --logger "trx;LogFileName=green.trx" ...` | 0 | 11.02s | `71 passed / 0 failed / 0 skipped` (`green.trx`) |
| Tool restore | `dotnet tool restore` | 0 | 0.66s | OK |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 35.48s | OK |
| CSharpier | `dotnet csharpier format .` | 0 | 1.46s | OK |
| Code style | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 36.23s | OK |
| Diff check | `git diff --check` | 0 | 0.08s | OK |
| Release build | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 28.63s | OK (одна финальная сборка) |
| Full App Tests (concurrent) | `dotnet test $app -c Release -f net10.0 --no-build --logger "trx;LogFileName=app.trx" --results-directory .artifacts/APP-MES-08C-INPUTS -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.63s | **PASS** `passed=1101 failed=0 skipped=0 total=1101` (`app.trx`) |
| Full Infra Tests (concurrent) | `dotnet test $infra -c Release -f net10.0 --no-build --logger "trx;LogFileName=infra.trx" --results-directory .artifacts/APP-MES-08C-INPUTS -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 161.77s | **PASS** `passed=2744 failed=0 skipped=0 total=2744` (`infra.trx`), wall `161.79s` |

*(Примечание: первый параллельный запуск `Start-Process` без `WaitForExit()` не заполнил `ExitCode` в PowerShell 5.1; запуск был повторён с `.Handle` + `.WaitForExit()`, оба процесса подтвердили `exit=0` и свежие `app.trx`/`infra.trx`.)*

---

## 4. Чеклист соответствия плану

- [x] Раздел 1, п. 1: реальные RED на `InstrumentOffset = null` (рефрактометр `13 Brix / WCF 1.04 / BeforeAlcohol / SG`, ареометр `1.050 SG / 20-20 °C / ml`, рефрактометр `AlcoholPresent` с валидной OG и `SG` у FG) зафиксированы в `red.trx` и переведены в GREEN в `green.trx` и `app.trx`.
- [x] Раздел 1, п. 2: проверка присутствующей единицы независимо от наличия смещения, строгие коды (`Brix` для рефрактометра; `SG`/`Brix`/`Plato` для ареометра), запрет подстановки из `RawUnit`, недоступность числа без единицы включая `0`, допустимость `null/null` и поддерживаемой единицы без значения без подмены `null` нулём, числовые проверки `12.500 Brix`, `1.050 SG`, `1.048 SG` — проверены и пройдены.
- [x] Раздел 1, п. 3: реальный CALC RED→GREEN для дефектной OG + зависимой FG + независимого IBU (`41.52`), контроль исправной OG + FG (`12.500 Brix`, `1.01117 SG`), дефект только `PreBoilGravity` + независимый ABV (`5.32%`, Tinseth не вызван) — проверены и пройдены.
- [x] Раздел 2, п. 1: регрессии неизвестного активного `IngredientKind` (`null` и нераспознанный код, внутри и `+1 µs`), исключение `IsVoid`, конфликт шага для `Hop` внутри, чистое исключение `Hop` снаружи без конфликта и `Other` — пройдены без изменения классификатора и формул.
- [x] Раздел 2, п. 2: контроль Tinseth `48.44 IBU` для двух одновременных порций (`A 30g/12%`, `B 10g/6%`) с проверкой записанного запроса и выходов по `UsageId`, а также границы AA `12.0000000m`, `12.0000001m`, `0m`, `null` — пройдены.
- [x] Раздел 3: только файлы allowlist, обновлены карточки `selection-and-corrections.md` и `record-and-revise.md` без заявления о runtime-адаптере, выполнен адаптированный CALC §4 с RED/GREEN и полными параллельными unit-пакетами.

---

## 5. Политики, ограничения и очистка

- **Интеграционные тесты и БД:** не запускались и не затрагивались по политике `docs/decisions/2026-10-11-targeted-integration-tests.md` (изменялось только вычисление в памяти при записи, не GET и не схема БД).
- **Context7 MCP:** внешняя библиотечная документация для этой задачи не требовалась (все контракты и поведение подтверждены напрямую по текущему коду репозитория).
- **Очистка и сохранённые свидетельства:** временные файлы вне `.artifacts/APP-MES-08C-INPUTS/` не создавались; лишние/временные файлы отсутствуют. Все свидетельства прогона (логи и TRX: `red.trx`, `green.trx`, `app.trx`, `infra.trx` и соответствующие `*.stdout.log`/`*.stderr.log`) сохранены в `.artifacts/APP-MES-08C-INPUTS/` до независимой приёмки Codex. Ошибок очистки нет.
- **Подтверждение остановки:** все команды и записи задачи полностью остановлены до публикации `RESULT`.
