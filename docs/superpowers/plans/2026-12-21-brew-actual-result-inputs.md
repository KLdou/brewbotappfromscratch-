# APP-MES-08C-INPUTS · Достоверность входов перед записью ActualResult

Основание: feat/application, код 89258e4. [Решения 8B–8C](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[8B](2026-12-14-brew-measurements-selection-and-corrections.md), [8C §2](2026-12-15-brew-actual-results.md),
[CALC §§1–4](2026-12-18-brew-actual-results-calculation.md) и [C1](2026-12-18-brew-actual-results-calculation-c1.md).
Выполнить только этот план. Это не повтор прежнего handoff. До передачи в WRITE исключить
ложную доступность поправки и закрепить приоритет неизвестного вида. Не менять историю.

## 1. Контракт и RED

- [ ] На 89258e4 BrewMeasurementCorrectionService.cs:76,220 проверяет единицу только при
  наличии числа. Схема MeasurementRevisionConfiguration не требует наличия обоих.
  Сначала зафиксировать реальные RED в Application на входах с InstrumentOffset=null:
  рефрактометр raw 13 Brix, WCF 1.04, BeforeAlcohol, InstrumentOffsetUnit=SG;
  ареометр 1.050 SG, 20/20 °C, единица неизвестна (например ml). Прочие входы валидны.
  Оба должны дать Unavailable, UnsupportedInstrumentOffsetUnit, правильный ключ применимой
  формулы и версию, без CorrectedValue, CorrectedUnit или пригодного DerivedExtractBrix.
  Проверить также AlcoholPresent с пригодной OG и несовместимой единицей у FG.
- [ ] Проверять присутствующую единицу независимо от наличия смещения. Рефрактометр
  допускает только Brix; ареометр — существующие точные коды SG, Brix, Plato.
  Не подставлять единицу из raw. Число без единицы, включая явный 0, недоступно.
  null/null и поддерживаемая единица без значения допустимы, не подменять null нулём.
  Проверить 13 / 1.04 = 12.500 Brix, 1.050 SG при 20/20 °C без смещения и 1.048 SG
  при −0.002 SG. Не менять политику других ошибок, объёмов, версии формул и валидацию записи.
- [ ] Доказать через реальный CALC поведенческий RED и GREEN: выбранная OG с таким
  дефектом и зависимая FG 6.24 Brix (WCF 1.04, AlcoholPresent). Нет пригодного
  начального экстракта, нет ABV, обе попытки Unavailable с верными причинами и ссылками.
  Ранее сохранённый Calculated для этой ревизии не подходит даже при прежней ссылке.
  Не менять кандидатов; исходные raw и единица остаются. Независимые валидные входы IBU
  дают 41.52. Для контрольной исправной OG и той же FG проверить 12.500 и 1.01117 SG.
  При дефекте только PreBoilGravity, независимых OG и FG 1.050 и 1.010 SG:
  ABV 5.32%, IBU и его метод/версия null, Tinseth не вызван. Проверять IsSuccess,
  ссылки, точные причины и отсутствие подстановок, не только итоговые числа.

## 2. Регрессии расчёта (существующая семантика, не требовать искусственного RED)

- [ ] Вторая активная ревизия с IngredientKind=null или нераспознанным кодом,
  StepId=null, время внутри или конец +1 мкс: по решению от 21 декабря оставить
  обе ссылки, USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId D>, IBU/метод/версия null,
  нет вызова Tinseth, ABV 5.32%. Та же void исключается. Известный Hop внутри
  с другим StepId даёт USAGE_BOIL_STEP_CONFLICT и обе ссылки; снаружи без конфликта
  исключается. Известный Other не блокирует. Не менять классификатор и формулы.
- [ ] Контроль: 20 000 ml, 1.050 SG до кипячения, WholeLeaf, 60 мин, A 30 g / 12%,
  B 10 g / 6% в одно время. По Tinseth из [формул §3.2](../../../server/src/BrewBotApp.BrewingCalculations/FORMULAS.md)
  сумма до округления 41.519533… × (1 + 1/6) → 48.44 IBU. Записать настоящий запрос,
  сопоставить две порции по разным UsageId с массой, AA, формой и временем;
  на выходе сопоставить каждую с её ревизией и AA/Snapshot. Отдельно A с 12.0000000m
  даёт 41.52 и 12/Snapshot. Сохранить проверки 12.0000001m, явного нуля и null.
  Не путать тест внутреннего decimal с допустимостью строки в БД.

## 3. Владение и проверки

Antigravity редактирует только:
- server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementCorrectionService.cs;
- в server/tests/BrewBotApp.Application.Tests/BrewMeasurements/ только
  BrewMeasurementCorrectionServiceTests.cs, BrewActualResultCorrectionTests.cs,
  BrewActualResultBoilInputTests.cs, при необходимости новый BrewActualResultInputBoundaryTests.cs;
- docs/agent-tools/measurements/selection-and-corrections.md и record-and-revise.md в той же
  папке: описать условия доступности при Set, Correct и Revise без заявления о runtime-адаптере;
- docs/superpowers/reports/2026-12-21-brew-actual-result-inputs-antigravity.md.
  Все логи, TRX и временные данные под .artifacts/APP-MES-08C-INPUTS/.
  Codex во время RUNNING пишет только в .artifacts/codex-8c-write/ по принятым коммитам.

Не менять другие файлы, включая план, реестр, код CALC, репозитории, схему, API, конфигурацию
и чужие неотслеживаемые файлы. Проверки отмечать в отчёте. Не коммитить и не публиковать.
AGENTS.md, GEMINI.md, docs/agent-collaboration.md, docs/agent-file-protocol.md обязательны.
По вопросам библиотек сначала Context7 resolve ID → query docs и сверка версий проекта.
Если покрытия нет, сообщить и использовать первичные официальные источники.

- [ ] Выполнить [CALC §4](2026-12-18-brew-actual-results-calculation.md#4-команды-анализ-и-отчёт)
  с этими заменами: вместо обоих узких запусков (DI не меняется) дважды команду ниже,
  сначала RED до реализации, затем GREEN. Подставить red и green в $phase соответственно.
  В обоих финальных запусках использовать каталог текущего задания вместо старого CALC.
  Весь остальной порядок, locked restore, проверки стиля, одна финальная Release-сборка -m
  и оба полных параллельных unit-проекта --no-build обязательны.

```powershell
dotnet test $app -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementCorrectionServiceTests|FullyQualifiedName~BrewActualResult" --logger "trx;LogFileName=$phase.trx" --results-directory .artifacts/APP-MES-08C-INPUTS -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

- [ ] По [политике](../../decisions/2026-10-11-targeted-integration-tests.md) изменяется
  только вычисление при записи, не GET или схема. Не запускать интеграции или операции БД.
  Для каждого процесса сохранить stdout/stderr и exit до анализа. Проверить свежий TRX
  каждого проекта и фазы, положительное число выполненных тестов, отсутствие пропусков.
  В отчёте указать файлы, команды, CPU, параллельность, время, результаты, конкретные RED
  и GREEN, ограничения, очистку и оставшиеся свидетельства. При блокере не расширять объём.
  Остановить команды и записи перед RESULT. Соблюдать STOP, затем scripted wait.
