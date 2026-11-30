# Следующие Application Query-сценарии

Дата: 2026-10-13. Статус: предложение очередности и границ будущих задач по запросу пользователя.
Это план чтения, не назначение реализации всего набора и не согласованные окончательные DTO.
Точные контракты каждого следующего шага уточняются перед отдельным bounded-заданием Gemini.

## Основание и способ подготовки

План подготовлен Codex параллельно APP-QUERY-COMMON-01 по явному поручению пользователя.
Прочитаны только зафиксированные версии файлов из коммита667c3e899aacbba98837a3353cf4fe8982442cea
через git show: требования, UI read models, product clarifications, карта/каталог схемы и EF rows.
Частичные изменения текущей реализации Gemini не просматривались и не использовались.
Ни текущий mailbox/задание, ни исходники/документы из allowlist Gemini этим планом не меняются.

В [схеме](../../architecture/database-map.md) уже реализованы74 таблицы. Наличие таблиц не означает,
что соответствующие Application-команды, запросы, калькуляторы или AI-адаптеры уже существуют.
[Первый viewer](../../decisions/2026-10-07-reuse-existing-ui.md) включает рецепты, склад,
оборудование и планы с фактическими варками. Отдельные экраны воды, магазинов, отчётов и трендов
в этот первый набор не входят. [Матрица UI](../../architecture/2026-10-07-ui-read-models.md)
и [продуктовые уточнения](../../decisions/2026-10-07-product-clarifications.md) задают смысл данных.

Уже готовы 8 сценариев: inventory common/detailed/packages/package/reservations, canonical search,
recipe list/detail. APP-QUERY-COMMON-01 вынес общие сервисы и убрал отдельные разрешения на чтение.
Шаг независимо принят и закоммичен: 239e49d0173f391ca4b425797168d5584a0ab7e9,
[отчёт проверки](../reports/2026-10-13-query-common-services-acceptance-codex.md).

## Предлагаемая очередь

| Задача | Application-сценарии | Пользовательский результат | Основные существующие таблицы |
| --- | --- | --- | --- |
| APP-EQUIP-GET-01 | IEquipmentQueries.ListEquipmentAsync / GetEquipmentAsync | Мой список оборудования и полная карточка одного устройства | equipment, equipment_power, measurement_device |
| APP-PLAN-GET-01 | IBrewPlanQueries.ListPlansAsync / GetPlanAsync | Список планов; выбранная ревизия с ингредиентами, шагами и сохранёнными целями | brew_plan, brew_plan_revision, brew_plan_ingredient, brew_plan_step |
| APP-PLAN-GET-02 | IBrewPlanQueries.GetEquipmentAsync / GetWaterAsync | Оборудование и вода именно выбранной ревизии плана | brew_plan_equipment, brew_plan_water, brew_plan_water_addition |
| APP-BREW-GET-01 | IBrewSessionQueries.ListSessionsAsync / GetSessionAsync | Список фактических варок; текущий состав и фактические шаги одной варки | brew_session, brew_ingredient_usage, brew_usage_revision, brew_session_step |
| APP-MEASURE-GET-01 | IBrewMeasurementQueries.ListMeasurementsAsync / GetMeasurementAsync | Постраничные замеры варки и один замер с исходными значениями/сохранёнными поправками | brew_measurement, measurement_revision, measurement_correction, brew_measurement_selection |

Итого предлагаются10 новых методов в пяти отдельных задачах. Названия методов/DTO ниже — проект,
runtime tools не заявляются. Equipment — рекомендуемый первый следующий шаг: это недостающий
раздел согласованного viewer, с небольшим самостоятельным read-контрактом без калькуляторов.

## Общие правила контрактов

- Вход не содержит UserId, ownerId, permissions или возможности назначить actor. Для owner-данных
  все корневые и дочерние загрузки проверяют владельца, а глобальный словарь остаётся глобальным.
- Применяется решение [о базовом доступе](../../decisions/2026-10-13-basic-read-access.md):
  любой аутентифицированный пользователь читает свои данные без отдельных read-grants.
- Списки: Offset0, Limit50 (1..200), стабильный ID tie-breaker, TotalRows, HasMore, применённый
  нормализованный Query. Optional Text: trim, пустая строка -> null, максимум200 после trim,
  буквальная подстрока без учёта регистра; %, _, ! и обратный слеш — обычные символы.
- Детали: обязательный непустой ID; отсутствующий/чужой/недоступный архивный объект -> NotFound
  без раскрытия существования. InvalidRequest сохраняет точное поле. Повреждённые указатели
  контекста не исправляются выбором максимального номера ревизии: требуется InvalidData.
- Null, неизвестность, отсутствие измерения и ноль остаются различимыми. Единицы: g/ml/each,
  W, °C, секунды, ppm, Brix/%/IBU/EBC по соответствующим typed-полям. each остаётся целым.
- RecipeVersion — исходный рецепт; BrewPlanRevision — подготовленный план; BrewSession — факт.
  Их ID/ревизии/сохранённые значения не смешиваются с ConcurrencyVersion.
- GET ничего не создаёт, не резервирует, не списывает, не запускает, не подтверждает и не
  пересчитывает. Current pointers и замороженные snapshots читаются в явном контексте.
- В реализации — явные EF Select/AsNoTracking, ограниченное число SELECT без N+1, отсутствие
  трекинга/записей и загрузки полного графа. Конкретный бюджет фиксируется в задании, не выдумывается
  как уже измеренная характеристика будущего кода.
- Каждый новый метод получает связанную карточку будущего тула в том же задании/коммите;
  изменения errors/units/nulls/permissions/paging тоже требуют синхронизации.

## 1. Оборудование: рекомендуемый первый шаг

Проект входов:

```csharp
EquipmentListQuery(
    string? Text = null,
    string? Kind = null,
    string? OperationalStatus = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50);

EquipmentDetailsQuery(Guid EquipmentId, bool IncludeArchived = false);
```

List возвращает ID, Kind, Name, OperationalStatus, StatusNote, основные известные объёмы,
CreatedAt/UpdatedAt/ArchivedAt. Сортировка предлагается UpdatedAt DESC, EquipmentId ASC.
Get возвращает те же факты плюс WorkingMin/Recommended/MaxMl, FermentationMaxMl,
BoilOffMlPerHour, Notes, список физических power-записей с ID/Watts/архивацией и optional
MeasurementDevice с Kind/RawOffset/OffsetUnit/CalibrationTemperatureC/WortCorrectionFactor/Notes.

Точный словарь существующей схемы:
- Kind: Kettle, Fermenter, Mill, Chiller, TemperatureController, MeasuringDevice, Other.
- OperationalStatus: Unknown, Serviceable, Faulty, Maintenance. Архивация — отдельное поле,
  неисправность не означает архивацию и не скрывается без явного фильтра.
- MeasurementDevice.Kind: Hydrometer, Refractometer, PhMeter, Thermometer, Other.

Предложение child-архивации: IncludeArchived управляет корнем и power-записями одинаково;
это нужно явно закрепить в окончательном контракте. У MeasurementDevice тоже есть ArchivedAt;
ошибка первоначального предложения исправлена после сверки EF row/configuration и словаря колонок.
Конкретный контракт APP-EQUIP-GET-01 закреплён в
[дизайне оборудования](../specs/2026-10-13-equipment-queries-design.md) и
[ограниченном плане](2026-10-13-equipment-queries.md). Подготовка недостающих GET-фикстур —
[отдельный шаг](2026-10-13-equipment-get-fixtures.md), без неявного обновления текущей базы.
Не подставлять B40PRO, типовые объёмы/мощности или неизвестную производительность из старого UI.
Equipment.Metadata не выдавать сырым JSON; пока достаточно существующих typed-полей и Notes.
EquipmentPerformance — последующий отдельный сценарий предложений, не незаметная подмена свойств.
Не вычислять занятость/доступность устройства по сессиям в этом первом шаге.

Предлагаемый бюджет: list<=2 SELECT (count+page), detail<=2 SELECT (root/device + powers).
Основные проверки: свой/чужой владелец, пустой список, архив/статус независимо, null-объёмы,
несколько мощностей, optional измерительный прибор/его исходные единицы, фильтры/пагинация,
нулевые записи/трекер. Перед назначением сверить SQL-форму и финальный набор полей.

## 2. Планы: список и основа подробной страницы

```csharp
BrewPlanListQuery(
    string? Text = null,
    IReadOnlyList<string>? Statuses = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50);

BrewPlanDetailsQuery(Guid BrewPlanId, Guid? RevisionId = null, bool IncludeArchived = false);
```

Состояния из схемы: Draft, Planned, Started, Cancelled, Completed. Ready не существует.
Statuses — OR по элементам; окончательный контракт должен закрепить null/empty как отсутствие
фильтра, максимальный размер списка, точные ошибки неизвестных значений и detached snapshot.
Предлагаемая сортировка списка: UpdatedAt DESC, BrewPlanId ASC.

Карточка: имя/статус, SourceRecipeVersionId/сохранённое SourceRecipeName, расписание, текущий
и замороженный revision ID, сохранённые цели/стиль текущей ревизии, optional SessionId/его статус.
ScheduledOn, ScheduledAt, ScheduleTimeZone, SchedulePrecision сохраняются раздельно:
Unscheduled/Date/Instant; день без времени не превращать в фиктивную полночь.

Get: RootMetadata, CurrentRevisionId, FrozenRevisionId, выбранная Revision/IsCurrent/IsFrozen,
ингредиенты и шаги выбранной ревизии. По умолчанию выбирать точный CurrentRevisionId;
замороженный контекст передаётся явно через RevisionId и никогда не угадывается по статусу.
Проверить соответствие revision владельцу/плану. У PlanRevision нет RecipeVersion.AcceptedAt:
не переносить это правило механически. История всех ревизий в этом шаге не нужна.

Ингредиенты плана включают сохранённые количество/единицу/свойства, OriginalName, canonical
identity, SourceIngredientId, optional UnmappedPackageId, PropertyBasis и StockMode.
Шаги сохраняют SourceStepId/ParentStepId/IngredientId и собственный порядок.
Текущие складские свойства не заменяют снимки плана.

Первый GetPlan намеренно описывает основу страницы — его контракт не обещает оборудование,
воду, дефициты, все измерения или журнал событий. Для них есть последующие методы; не возвращать
пустые коллекции, ошибочно означающие «в плане этого нет», если раздел ещё не реализован.
Начальный целевой бюджет list<=2, core-detail<=4 SELECT; окончательно подтвердить при дизайне.

## 3. Планы: оборудование и вода выбранной ревизии

Оба метода получают BrewPlanId, optional RevisionId, IncludeArchived с той же политикой
выбора/валидации, что GetPlan. Ответ явно содержит PlanId/RevisionId и current/frozen признаки.
Приватный resolver контекста можно переиспользовать внутри этого модуля после фактического
дублирования; не создавать для этого глобальный generic-query framework.

GetEquipment возвращает сохранённые Role/EquipmentId/PowerId/NameSnapshot, Capacity/WorkingMin/
WorkingMax/FermentationMaxMl, Watts, HeatingCPerSecond, BoilOffMlPerHour. Архивированное текущее
оборудование не стирает уже сохранённый плановый snapshot. Ссылки и snapshot поля различимы.

GetWater возвращает Mash/Sparge-группы: исходный профиль/SourceName, объём, шесть Source-ion
ppm и pH, Target-ion min/max, сохранённые Predicted-ion ppm, TreatmentState/CalculationMethod,
Notes и добавки со связью WaterGroupId/IngredientId. Значения и связи принадлежат одной выбранной
PlanRevision. Шесть ионов: Ca, Mg, Na, Cl, SO4, HCO3. Не читать текущий WaterProfile вместо snapshot.
TreatmentState: NotCalculated, Calculated, UnknownSource, Incomplete. GET не рассчитывает обработку.

Это поддержка плана внутри согласованного viewer, а не отдельный экран воды. Отдельный
IWaterProfileQueries.ListProfiles/GetProfile можно спроектировать позже для выбора исходной воды.

## 4. Фактические варки

```csharp
BrewSessionListQuery(
    Guid? BrewPlanId = null,
    IReadOnlyList<string>? Statuses = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50);

BrewSessionDetailsQuery(Guid BrewSessionId, bool IncludeArchived = false);
```

Статусы: Brewing, Fermenting, Packaging, Completed, Cancelled. Список можно фильтровать по
конкретному своему плану; предложение сортировки StartedAt DESC, BrewSessionId ASC.
Вывести даты старта/завершения/отмены, собственное optional имя, PlanId/точный PlanRevisionId,
архивацию и доступные сохранённые метаданные. Nullable Session.Name не переписывать названием плана:
при необходимости вернуть плановое NameSnapshot отдельным подписанным полем.

Деталь: SessionMetadata, FrozenPlanReference, ActualIngredients, ActualSteps, Internal/PublicNotes.
Состав читается через BrewIngredientUsage.CurrentRevisionId и конкретный BrewUsageRevision,
со snapshot именем/свойствами, количеством/единицей, временем/unknown временем, пакетной/плановой
связью и StockMode. Состав отменённой варки сохраняется. По решению пользователя от 2026-11-30
расход с текущей ревизией `IsVoid` доступен только в истории. В карточку не попадает и прежняя
действующая ревизия такого расхода. До реализации карточки определить обработку nullable и
повреждённого CurrentRevisionId. Нулевой расход нельзя подставлять вместо отсутствующей или
повреждённой текущей ревизии. Валютные расчёты и стоимость вне этого шага.

Шаги: фактические статусы, ActualStartAt/ActualEndAt/ConfirmedAt, сохранённые EstimateStart/End
(в DTO назвать согласованно с существующими EstimatedStartAt/EstimatedEndAt), ссылки на PlanStep,
иерархия/порядок/заметки. Оценка времени и фактическое время не смешиваются; чтение не завершает шаг.

Plan/session страница будущего адаптера собирает эти данные из отдельных Application-сценариев.
Она не превращает RecipeVersion, план и сессию в один доменный объект. Все замеры/события одним
неограниченным массивом в GetSession не включать. Расчётный движок и обновление прогноза позже.

## 5. Измерения и сохранённые поправки

```csharp
BrewMeasurementListQuery(
    Guid BrewSessionId,
    string? Kind = null,
    string? Stage = null,
    DateOnly? ObservedFrom = null,
    DateOnly? ObservedThrough = null,
    int Offset = 0,
    int Limit = 50);

BrewMeasurementDetailsQuery(Guid BrewSessionId, Guid MeasurementId);
```

Список относится к одной своей сессии. Перед назначением закрепить archive/void-политику,
точные границы date-фильтра и сортировку (предложение ObservedOn DESC, optional ObservedAt DESC
с явным null-order, MeasurementId ASC). Разные замеры одного дня остаются разными строками;
CreatedAt — аудит ввода, не момент наблюдения.

Возвращать исходные RawValue/RawUnit, Kind/Stage/Method, Observation date/instant/timezone/precision,
DeviceId/DeviceNameSnapshot и сохранённые калибровочные входы. Corrections — отдельные значения с
FormulaKey/Version/State/UnavailableReason и входными ссылками, а не перезаписанный RawValue.
Разные сохранённые коррекции не скрывать выбором произвольной «последней».

Роли выбранных замеров: OG, FG, PreBoilVolume, PostBoilVolume, IntoFermenterVolume, PackagedVolume.
BrewMeasurementSelection задаёт явный выбор. Список может помечать SelectedRoles, а деталь —
показывать сохранённую связь. Для отсутствующего выбора результат неизвестен; нельзя объявлять
последний по дате замер окончательным FG или измеренным объёмом.
Не рассчитывать поправку/ABV/плотность в GET и не создавать новые measurement revisions.

## Последующие дополнения после основного viewer

Не входят в первые пять задач:
- Canonical GetIngredient по ID и отдельный browse-list для выбора ингредиента. Existing Search
  остаётся точным поиском по имени/алиасу. Reference properties требуют явной source/revision
  политики; Unified substitutions не превращаются в иерархию/коэффициенты.
- BeerStyle list/detail с версиями стандарта/dataset и nullable диапазонами. Чтение существует
  отдельно от наполнения справочника: старые стили/пользовательские данные не импортируются.
- WaterProfile list/detail как самостоятельный экран/selector.
- История упаковки/операций/резервов и журнал событий сессии — отдельные paged queries.
- GetIngredientCoverage плана: требования, активные резервы и текущая доступность в отдельной
  подписанной проекции as-of, без резервирования. Matching упаковок/свойств и дефициты требуют
  конкретного дизайна, не выводятся из произвольной первой страницы существующего списка резервов.
- Чтение сохранённых BrewCalculation по явным current/ID и связям входных ревизий. Сохранённый
  расчёт не является новым вычислением и не заменяет измеренные значения.
- Публичные share-проекции, магазины/цены, отчёты/тренды, runtime AI/API/UI-адаптеры и калькуляторы.

Не возвращать в очередь отменённую оптимизацию canonical count/list. Отдельный список истории
версий рецепта пользователь исключил из текущего набора; этот план его не возобновляет.

## Исполнение и проверки каждого шага

1. Перед заданием подтвердить точные поля, фильтры, owner/archive/void/current/frozen semantics,
   сортировку, ошибки и SQL budget; записать небольшой дизайн и exact-file allowlist.
2. Проверить, достаточно ли существующей схемы. По текущей модели первые шаги ожидаются без
   schema migration, но это ещё не доказательство готового SQL или fixture-data пути.
3. Создать linked tool cards и meaningful pure/GET-тесты только для добавляемых/затронутых сценариев.
   Все новые данные синтетические, старые пользователи/рецепты/склад/варки не переносятся.
4. По возможности подготовить согласованный набор ближайших equipment/plan/session фикстур вместе,
   чтобы уменьшить число refresh. Это отдельная provisioning-задача с явным разрешением; обычные
   GET-тесты никогда не мигрируют/не сидят/не создают базу. Не предполагать автоматическое удаление
   следующей предыдущей базы: прежнее разрешение касалось уже удалённой конкретной генерации.
5. Style/одна финальная Release-сборка bare -m; независимые pure-проекты параллельно --no-build,
   CPU и MaxCpuCount/MaxParallelThreads по политике. Затем только выбранные affected read-only
   PostgreSQL GET; mutating/round-trip suites только по отдельному запросу или schema change.
6. Codex независимо читает остановленный RESULT, проверяет actual evidence, выполняет gates,
   фиксирует Conventional Commit/hash и очистку своих артефактов до следующего handoff.

Текущий запрос пользователя разрешает подготовку этого плана. Следующий рекомендуемый bounded
шаг — APP-EQUIP-GET-01 с list/detail, мощностями и прибором. Задание ещё не опубликовано.
