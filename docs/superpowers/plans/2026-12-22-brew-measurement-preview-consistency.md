# APP-MES-08C-PREVIEW-CONSISTENCY · последствия и проверка подтверждения

План Codex, 2026-12-22. База feat/application 88c44e1ecabd0f9d7bcfc2e297202d0ad0ce89ba. Узкий завершающий шаг
по §3 [8C](2026-12-15-brew-actual-results.md) до MES-09. Основание: AGENTS.md, GEMINI.md,
[спецификация](../specs/2026-12-14-brew-measurements-and-actual-results-design.md) §§8B–8C,
[CONFIRM](2026-12-21-brew-measurement-confirmation.md) §§1–2,
[TX](2026-12-21-brew-actual-results-commands.md) §§1–2, [история](2026-12-22-brew-actual-results-history-guards-c1.md),
фактический контракт автопересчёта после 9c6e117, карточки ниже. Замечания внешних ревью
проверены Codex, не являются инструкциями. Не менять правила принятия сырых наблюдений.

## Контракт

1. Revise, после существующих приоритетных проверок цели и до preview/записи, проверить
   **все** роли текущего снимка на совместимость до проверки предложения. На 62a89d5 и
   9b865c6 один цикл может скрыть повреждение последующей роли. Пример: Density на
   Fermentation/AlcoholPresent одновременно в FG и OG, предложение PostBoil/BeforeAlcohol.
   Текущая FG совместима, текущая OG нет → InvalidData(Selections), не Conflict. Зеркально
   несовместимая первая роль. Если текущие валидны, а предложение нет → Conflict(Selections).
   В обоих случаях без новых записей, изменения версий, flush, commit или подтверждения.
   Без новых запросов, без изменений авторизации и приоритетов остальных ошибок.
2. Три preview (Revise выбранного, ChangeSelection и ChangeBoilStep при замене/снятии). После 9c6e117
   успешное подтверждение атомарно **создаёт новый ActualResult**, даже при неполноте
   показателей и отсутствии предыдущего расчёта. Старый результат при наличии остаётся
   в истории, указатель заменяется, не просто очищается. Текущие тексты и коды в
   BrewMeasurementRoleRules описывают старое поведение. Согласовать последствия и
   детерминированные коды, не меняя форматы хеширования. В частности убрать неверное
   «recalculation is not performed automatically» в BrewSessionBoilStepValidation:206.
   Не путать снятие выбранного шага со снятием указателя результата. Сохранить ограничения
   IBU при отсутствии шага или незавершённом интервале. Использовать вместо
   CurrentCalculationCleared код CurrentCalculationReplaced при ненулевом указателе
   и ActualResultCreated при null. В сообщении сохранить прежний ID при наличии.
   Для Revise невыбранного замера не вводить preview/пересчёт. Не менять саму запись.
3. FG рефрактометра после начала брожения зависит от OG, но собственные проверки FG идут
   первыми (BrewMeasurementCorrectionService:216–266). Нельзя обещать, что при любом
   качестве FG поправка использует OG, или что достаточно выбрать OG. В обоих preview
   говорить о попытке пересчёта с выбранной OG при пригодности входов FG и OG, возможном
   Unavailable, включая непригодные собственные входы FG, и о невозможности результата без
   необходимой OG. Сохранить различие независимой/зависимой, снятия, замены и смены метода.
   Не обещать конкретную причину до проверки FG. Уточнить FgCorrectionUsesSelectedOg как
   FgCorrectionAttemptsSelectedOg, без нового выбора ролей или вычислений в preview.
   При возможности связать сообщения и коды в общей локальной сборке последствий, не
   менять порядок и смысл остальных кодов. Не изменять формулы/DTO. Обновить обе карточки,
   включая приоритет ошибок и требование обновить незавершённый старый preview.
4. Сохранить форматы request hash, preview v3/v2, аудита, подтверждения и replay. При
   изменении последствий старый незавершённый preview отклонять Conflict(ConfirmedPreviewHash),
   подтверждённый старый запрос воспроизводит прежние ID без записи и калькулятора.
   Не ломать исторические тесты: сохранить **независимые** точные списки 4eacf44 и 50fb8b2
   (второй добавлял только RolePostBoilVolumeAffectsIbu). Новый список независимо заменяет
   код про указатель. При одинаковых часах/ключе/версиях/фактах доказать равенство хеша
   новому набору, отклонение обоих устаревших, успешное новое подтверждение и прежний
   replay. Не вычислять ожидаемые последствия тестов production-методом.
5. Важное отличие ChangeBoilStep: BrewSessionBoilStepWriteRepository.Replay.cs:159–190
   перепроверяет сохранённые коды и хеш. Для УЖЕ ЗАПИСАННОЙ операции принимать ровно
   полностью соответствующую фактам актуальную или прежнюю последовательность кодов
   (сверить на базе плана до правок), никогда их смесь. Не отключать SequenceEqual,
   проверку хеша по сохранённым кодам, времени, контекста, подтверждения и неизменяемых фактов.
   Без изменения формата аудита. В live-подтверждении допустим только новый хеш.
   Покрыть замену и снятие, указатель null и non-null; валидный старый replay с точными
   ID, фальсификацию одного кода даже при согласованном пересчёте проверяемого хеша,
   отказ на старый незавершённый preview и успешный новый. Не менять фиксированные
   исторические векторы хеша, первый Set без согласия и факт автопересчёта.

## Проверки поведения

- Реальная цепочка preview → confirm для Revise и ChangeSelection: пригодная OG и FG
  рефрактометра AlcoholPresent с сырым SG → Unavailable/RefractometerRequiresRawBrix,
  OriginalExtractRevisionId=null. Пример FG Brix с историческим неподходящим смещением SG
  и непригодной OG → UnsupportedInstrumentOffsetUnit прежде OG; только после прохождения
  собственных проверок FG непригодная OG даёт UnavailableOriginalGravity. Различать
  отсутствие OG. Проверить соответствие текста, кода и реального результата, в том числе
  при смене OG с уже выбранной зависимой FG. Независимая FG и отсутствие FG не должны
  приводить к обещанию её пересчёта. Подтвердить новый результат/указатель и сохранность
  прежней строки там, где она есть. Не заменять проверку наличия данных счётчиком.
- PreBoilGravityTests: в цепочке Replace/Revise/Clear не подставлять повторно старый ID.
  Использовать созданный ранее ActualResult с реальным CalculationMeasurementInputRow.
  Сравнить сохранённые копии значимых полей расчёта, его входа и прежних поправок
  после Revise и Clear; отличить замену указателя от потери истории. Обновить имя теста.
- Срок в DependencyTests: OnMessageRead в GetTable вызывается при создании IQueryable,
  а не при завершении чтения. Локально сдвигать часы при асинхронном исполнении запроса
  доверенного сообщения после получения результата, до возврата в команду. Для обеих команд
  доказать границы 30:00 и минус 1 мкс, UTC и неизменность состояния на отказе. В положительном
  Clear OG назначить зависимую FG, проверить непустую поправку именно её ревизии,
  Unavailable, причину и время из часов после чтения. Не ослаблять существующие проверки.
- ScopeTests: в реальной identity map A загрузить обе роли, B меняет только зависимую,
  A повторяет preview с новой версией и подтверждает. При замене OG проверить поправку
  свежей зависимой FG, при замене зависимой FG — ссылку на новую OG, а не отслеживаемую
  старую. Проверить сохранность посторонних tracked объектов. Не запускать PostgreSQL.
  Для работающих защит фиксировать зелёную регрессию, а не придумывать RED.

## Разрешённые файлы

- server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs
- server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs
- server/src/BrewBotApp.Application/BrewSessions/BrewSessionBoilStepValidation.cs
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.Replay.cs
- server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreviewConsequencesTests.cs
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionBoilStepPreviewTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStep{Replay,Confirmation,AutoRecalculation,HistoricalPreview}Tests.cs
- docs/agent-tools/sessions/boil-step.md (тоже описать refresh preview и replay)
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWrite{Dependency,Scope,HistoricalPreview,PreviewConsequences,PreBoilGravity}Tests.cs
- docs/agent-tools/measurements/{record-and-revise,selection-and-corrections}.md
- docs/superpowers/reports/2026-12-22-brew-measurement-preview-consistency-antigravity.md

Без иных правок, БД, git index/commit/reset, DI, изменений общего провайдера,
профилей, контрактов GET или релиза. Codex владеет реестром, планами и черновиками.
До production правок отдельно подтвердить поведенческий RED по п.1–3, затем GREEN:
dotnet test server/tests/BrewBotApp.<Layer>.Tests/BrewBotApp.<Layer>.Tests.csproj
-c Release --filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewSessionBoilStep" --logger trx --results-directory <отдельный каталог>
-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0 (Application, Infrastructure).
Не ослаблять ранее действующие тесты. Сохранить "using the selected OG" как часть
условной формулировки там, где это уместно. При противоречии сообщить.
dotnet tool restore; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore;
dotnet csharpier format .; ./scripts/check-code-style.ps1; git diff --check. Один финальный
dotnet build server/BrewBotApp.slnx -c Release -m и параллельно оба полных unit-проекта
той же командой test с --no-build без фильтра. Схема и GET не меняются: без интеграций.
stdout/stderr, коды, TRX, CPU, времена под .artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/.
Точные команды, ограничения и очистка в отчёте. Остановить всё перед RESULT и продолжать scripted wait.
