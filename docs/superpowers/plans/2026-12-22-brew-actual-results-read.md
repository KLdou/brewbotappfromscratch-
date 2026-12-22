# APP-MES-09-READ · текущий фактический результат и история

Задание Codex, 22 декабря 2026. База feat/application 05c20eabea10396952d4d3ab6872a21ab071ce02.
Предыдущая задача PREVIEW-CONSISTENCY принята. Соблюдать файловый протокол и STOP.
В карточках команд ниже менять только устаревшие указания об отсутствии MES-09.

## Основание

- docs/superpowers/plans/2026-12-15-brew-actual-results.md §4 и
  docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md §8C.
- docs/planning/2026-10-09-user-command-catalog.md MES-08/09, AGENTS.md, GEMINI.md,
  docs/requirements/ai_first_homebrewing_architecture_spec.md §§37–41,49, решения
  2026-10-07-fresh-start, 2026-10-07-reuse-existing-ui, 2026-10-11-targeted-integration-tests,
  docs/architecture/2026-10-07-ui-read-models.md. Не изменять контракт чтения замеров MES-08.
- Образцы в BrewMeasurementQueries / BrewMeasurementRepository и Get.IntegrationTests.
  Фикстура actual-results-v1 принята отдельно, не обновлять и не пересоздавать.

## Наблюдаемый контракт

- IBrewActualResultQueries: GetCurrentAsync, ListHistoryAsync, GetDetailsAsync, QueryResult по
  образцу MES-08. Во всех запросах BrewSessionId, IncludeArchived=false, для детали CalculationId,
  для истории Offset=0 Limit=50. Не принимать актёра в DTO. IQueryAccessService и отмена до
  валидации. Неавторизованный, null query, пустые UUID, offset < 0, limit вне 1..200:
  принятые ошибки/поля без SQL, использовать IQueryRequestValidator.ValidatePagination. Сквозной CancellationToken. Пустой owner запрещён в репозитории.
- Для каждого запроса и всех дочерних данных owner из контекста. Недоступная/чужая сессия,
  архив без opt-in, чужая запись или другой scope при запросе по ID — NotFound без утечек.
  Разрешить чтение Cancelled, архив строго по явному флагу. Для владельца пустая история
  успешна. Текущий результат брать только по указателю сессии, не по дате: null либо
  ActualForecast не дают текущего ActualResult (успешная обёртка с Result=null, без подстановки).
  Никакой Plan/ActualForecast в выборке. Ограничить расчёты owner + session + plan + frozen
  PlanRevisionId + scope; не сравнивать исторические версии с текущими. Проверить сломанные
  связи и несоответствие контекста, исключить утечку или подмешивание фактов.
  При GetCurrent для собственной видимой сессии повреждённый ненулевой указатель
  (пустой GUID, нет строки, чужая запись, другой план/ревизия/сессия, Plan или неизвестный
  scope) — InvalidData(CurrentCalculationId), без раскрытия причины и чужих полей; проверка
  контекста до обработки ActualForecast, как в BrewActualResultWriter:228–260.
  При запросе деталей по внешнему ID неверный контекст — NotFound. Не восстанавливать
  историю по текущему указателю. После установления доступности результата не отдавать
  частичный снимок при повреждении его входов: InvalidData(MeasurementInputs/UsageInputs)
  без чужих данных. Отличать от валидных исторических null и отсутствия входов.
- Список: Query, Items, TotalRows, HasMore. CreatedAt DESC, Id DESC на сервере, total до
  paging; offset за концом возвращает пустую страницу с правильным total, без overflow.
  Заголовок: ID, IsCurrent по указателю, CreatedAt, контекст и версии, CalculationPolicyId при наличии, ABV %, расчётный IBU,
  методы/версии и EngineVersion, доступные OG/FG Brix и объёмы мл, причины отсутствия.
  Цвет EBC, источник и основание эффективности, процент и прогнозный объём — только из
  сохранённой строки, с точными единицами и nullable значениями отдельно от факта.
  Не выдумывать значение, метод или единицы. Не смешивать измеренное, рассчитанное и прогноз.
- Текущий и по ID: одни и те же детали, снимок кипячения (ID, версия, статус, реальные
  границы), входные ревизии по calculation_measurement_input и calculation_usage_input.
  Сохранить роль из входа (включая null), исходное показание, единицу, точность времени,
  прибор/метод, именно указанную поправку и результат, количество и единицы расхода, момент
  внесения, сохранённые свойства сырья из самой ревизии расхода и её ID. Стабильный порядок входов по Id.
  Не брать сегодняшние CurrentRevisionId, выбор ролей/поправок, шаг, склад или плановые
  значения. Для дочерних ссылок проверить в т.ч. owner, сессию и соответствие поправки ревизии.
  Только AsNoTracking и узкие Select, без записи, пересчёта или восстановления данных. Исключить
  N+1 и декартово произведение двух коллекций; обосновать ограниченное число запросов.
- Карточки brew_actual_result_current, brew_actual_result_history, brew_actual_result_get:
  права, аргументы, порядок, границы, ошибки, null, единицы, примеры, ссылки на команды и
  MES-08. Убрать устаревшие пометки о будущих Application-запросах в карточке и
  индексе; сохранить brew_actual_result_recalculate. Не объявлять AI/HTTP адаптер реализованным.

## Файлы (от корня, фигурные скобки — перечисления)

- server/src/BrewBotApp.Application/BrewMeasurements/:
  IBrewActualResultReadRepository.cs, Queries/{IBrewActualResultQueries,BrewActualResultQueries}.cs,
  Models/Queries/BrewActualResult{Current,History,Details}Query.cs,
  Models/Results/BrewActualResult{Current,Page,Summary,Details,MeasurementDetails,UsageDetails}.cs.
- server/src/BrewBotApp.Infrastructure/: DependencyInjection.cs,
  Repositories/BrewActualResultReadRepository{,.Inputs,.Projections}.cs.
- server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultQueriesTests.cs;
  server/tests/BrewBotApp.Infrastructure.Tests/{BrewActualResultReadRegistrationTests,Repositories/BrewActualResultReadRepositoryTests}.cs;
  server/tests/BrewBotApp.Get.IntegrationTests/{PersistentGetFixture,Queries/BrewActualResult{Current,History,Details}ReadTests}.cs;
  server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs (только DI).
- artifacts/reusable/get-test-scenarios.json (новые сценарии и полные имена методов);
  docs/agent-tools/{README,measurements/actual-results}.md; также только статус MES-09 в docs/agent-tools/measurements/{record-and-revise,selection-and-corrections}.md и docs/agent-tools/sessions/boil-step.md; docs/superpowers/reports/2026-12-22-brew-actual-results-read-antigravity.md.
- Никаких миграций, изменения БД/фикстур, адаптеров, перерасчёта, новых зависимостей,
  исправлений команд или обновления старых профилей. Без git index, commit, merge, push.

## Независимые проверки

1. Зафиксировать реальный behavioral RED и затем GREEN в unit и выбранных GET;
   отсутствие конфигурации, ошибка компиляции/подготовки и 0 тестов не RED.
   Фильтр unit --filter "FullyQualifiedName~BrewActualResultRead|FullyQualifiedName~BrewActualResultQueries"
   в командах ниже (RED после сборки минимальных заглушек). Прогнать три GET с тем же
   отбором сценариев и отдельной сборкой до реализации и после неё. Проверить
   DI, валидацию, ошибки/отмену до SQL, границы пагинации, принадлежность, чужие связи и
   в unit при наличии двух ActualResult:
   (a) ссылка на более ранний результат при более позднем том же scope — текущий именно
   ранний, IsCurrent только у него; (b) указатель на ActualForecast и (c) null — ни один
   не текущий, история обоих доступна. Более поздний прогноз в GET не заменяет случай (a).
   Отдельный unit-контроль: сохранённый OgBrix в сводке и OriginalExtractBrix в поправке
   зависимой FG могут различаться (13.003 и 13.004). Вернуть оба точных значения, не
   восстанавливать одно из другого. Не заменять Unavailable на null или ноль.
2. В GET только верифицированный actual-results-v1 через
   Assert.True(ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(fixture.Identity));
   [Fact, Trait("GetScenario", "...")] с точным ID без дефиса по команде ниже,
   каталог v1, traitValue и полные имена всех новых GET-методов. Не ослаблять runner.
   OwnerC/MainSession: CalcCurrentActualResult при более позднем CalcLaterActualForecast,
   5.32% и 41.52 IBU, 12.39/2.56 Brix, 20000 мл, 4 замера, разные OG и PreBoilGravity,
   HopUsageRev1, 30 г/12%, внесение 10:10 UTC. Фактическое кипячение 10:00–11:10 UTC
   15.12.2026, а не от внесения, не до исправленного 11:20 или планового 11:30. Не применять калькулятор для ожиданий.
   TotalRows=3; далее CalcHistoricalChanged, CalcLegacyUnlabelled при одинаковом CreatedAt.
   Разделить ничью на страницы. Проверить предыдущий интервал 10:00–11:00, RevFg1/CorrFg1
   вместо RevFg2/CorrFg2, RevOldPreBoil1 вместо RevPreBoil1. Различить raw и
   корректировку с конкретным ID/формулой/версией: FG 1.014 против 1.010 SG, старая
   предкипящая плотность 1.044 против 1.050 SG (hydrometer_temp_lyons 1.0.0); объём
   20 L → 20000 ml (unit_conversion_volume 1.0.0). Для legacy RevOg1, роль, поправка и шаг null,
   BOIL_STEP_MISSING и FG_MISSING. Проверить пустую, Cancelled, архив ± opt-in,
   чужого актёра, другой sessionId, Plan/Forecast по ID, стабильность, количество SELECT,
   отсутствие слежения и записей. Не делать реальный UPDATE ради проверки.
3. dotnet tool restore; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore;
   dotnet csharpier format .; ./scripts/check-code-style.ps1; git diff --check.
   После финальной правки один dotnet build server/BrewBotApp.slnx -c Release -m.
   Параллельно dotnet test server/tests/BrewBotApp.<Layer>.Tests/BrewBotApp.<Layer>.Tests.csproj
   -c Release --no-build --logger trx --results-directory <отдельный каталог> --
   RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0 для Application, Infrastructure.
   ./artifacts/reusable/verify-get-queries.ps1 -Scenarios 'actualresults.current,actualresults.history,actualresults.details' -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild
   (только постоянная read-only БД; не запускать другие интеграции).
   Уточнение при приёмке: в READY #400 ошибочно указан общий .env. Для повторения использовать только отдельный GET-профиль выше.
   Сохранить stdout/stderr, коды, время, CPU, TRX и счётчики под .artifacts/APP-MES-09-READ/.
   Проверить отличия, очистить ненужное, указать ограничения, команды и остановку в отчёте.
