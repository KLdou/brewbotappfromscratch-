# Следующий срез после оборудования — APP-PLAN-GET-01

Дата: 2026-10-13. Статус: подготовленное предложение по запросу пользователя «пока Gemini работает».
Это не разрешение на реализацию, обновление фикстур или публикацию нового READY.

## Место в очереди

1. Закончить текущий PREP-EQUIP-GET-01: независимая проверка остановленного C3, разрешённое
   обслуживание текущей GET-базы, проверка сохранности остальных данных и focused commit.
2. Выполнить уже выбранный APP-EQUIP-GET-01: список/карточка оборудования, мощности, optional прибор.
3. Рекомендуемый следующий Application-срез — **APP-PLAN-GET-01: список планов и основа карточки ревизии**.

Следующий срез нужен согласованному viewer: пользователь видит, что запланировано, на какой рецепт
опирается план, когда предполагается варка и какой состав/этапы/цели сохранены. Рецепт остаётся
источником, оборудование — отдельными текущими фактами, план — самостоятельным адаптированным
контекстом. Этот шаг не требует запуска варки, резервирования или калькуляторов.

Альтернативы: сразу начать команды создания/запуска плана либо объединить все данные плана,
оборудование, воду, дефициты и фактическую варку в одну задачу. Первое требует отдельного дизайна
записи, подтверждений и транзакций; второе существенно расширяет объём. Предлагается закончить
небольшие клиентские сценарии чтения и затем отдельно проектировать предметные команды.

## Основания и изоляция параллельной работы

Прочитаны ТОЛЬКО зафиксированные версии из HEAD
`275fcbcd7cde7bb29a1ad0333c14ad5d55e1a11d` через git show: roadmap, UI read models, basic-read
decision, BrewPlan/Revision/Ingredient/Step/Session rows, конфигурации корня/ревизии, существующие
RecipeTargets/RecipeBeerStyle и плановые read fixtures. Частичная реализация текущего Gemini
PREP-EQUIP-GET-01-C3 не читалась; его документы/исходники/mailbox/HEAD этим планом не меняются.
Файл находится вне его allowlist. Коммит во время RUNNING не выполняется.

База требований — исходная спецификация, fresh-start/UI решения и
[общая очередь](2026-10-13-next-query-scenarios.md). Наличие таблиц не означает готовность сценариев.

## Два метода и пользовательский результат

```csharp
BrewPlanListQuery(
    string? Text = null,
    IReadOnlyList<string>? Statuses = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50);

BrewPlanDetailsQuery(
    Guid BrewPlanId,
    Guid? RevisionId = null,
    bool IncludeArchived = false);
```

`IBrewPlanQueries.ListPlansAsync` возвращает `QueryResult<BrewPlanPage>`,
`GetPlanAsync` — `QueryResult<BrewPlanDetails>`; оба async с CancellationToken.
DTO и интерфейсы принадлежат Application. Infrastructure реализует IBrewPlanRepository через
тот же scoped IUnitOfWork. Композиция существующих IQueryAccessService/IQueryRequestValidator,
без base query/handler, feature flags, дополнительных read grants или actor в аргументах.

Предлагаемые группы ответа:

| DTO | Содержание |
| --- | --- |
| BrewPlanPage | Нормализованный Query, Items, TotalRows, HasMore |
| BrewPlanSummary | PlanId, Name, Status, SourceRecipeVersionId, сохранённое SourceRecipeName; расписание; CurrentRevisionId/FrozenRevisionId/FrozenAt; summary текущей ревизии; CreatedAt/UpdatedAt/ArchivedAt |
| BrewPlanMetadata | Те же root-факты плюс Notes и ConcurrencyVersion, отдельно от номера ревизии |
| BrewPlanSchedule | SchedulePrecision, ScheduledOn, ScheduledAt, ScheduleTimeZone без подстановок |
| BrewPlanRevisionSummary | RevisionId, RevisionNumber, NameSnapshot, SourceRecipeVersionId, CreatedAt, CalculationPolicyId, сохранённые targets и ссылка на версионный стиль |
| BrewPlanDetails | Metadata, выбранная Revision, IsCurrent, IsFrozen, Ingredients и Steps именно этой ревизии |
| BrewPlanTargets | TargetVolumeMl/TargetVolumeBasis; Og/FgBrix; AbvPercent/IBU/ColorEbc; EfficiencyPercent/EfficiencyBasis; всё nullable как в модели |
| BrewPlanIngredient | ID/Position/Stage; OriginalName; canonical identity и stored IngredientKind; SourceIngredientId/UnmappedPackageId/IngredientReferenceId; Amount+Unit; все сохранённые typed properties; PropertyBasis/StockMode |
| BrewPlanStep | ID/ParentStepId/IngredientId/SourceStepId; Position/Kind/Name/Description; DurationSeconds/RelativeOffsetSeconds; TemperatureMin/MaxC, PhMin/Max, ExpectedMeasurement |

Не использовать RecipeTargets/RecipeIngredient как DTO плана только из-за похожих полей:
смысл контекста и ID должен оставаться явно плановым. Общий IngredientIdentity можно использовать.
Свойства ингредиента берутся из PlanIngredient, а не сегодняшней упаковки или справочного среднего.
Связь BeerStyle — с конкретной существующей версией dataset; её справочные названия не называем
сохранённым snapshot, если они не сохранены в ревизии.

Пользователь отдельно согласовал2026-10-13: **в карточку одного плана добавляем optional ссылку
на связанную варку и её статус; список планов этим не расширяем**. Предлагаемый отдельный DTO:
`BrewPlanSessionReference(Guid SessionId, string Status, Guid PlanRevisionId, DateTimeOffset? ArchivedAt)`.
GetPlan возвращает SessionReference=null, если сессии нет. Ссылка относится к корню плана и содержит
точную ревизию фактической варки, даже когда сейчас просматривается другая старая ревизия плана.
Архивная связанная сессия сохраняет ссылку и ArchivedAt; IncludeArchived фильтрует root плана.
Проверять actor/PlanId у этой связи; не выводить наличие или статус сессии из статуса плана.
Полный GetSession, состав, измерения и журнал сюда не входят. Учесть brew_session и её SELECT grant
в последующей отдельной подготовке фикстур. Окончательные DTO закрепить в контракте до тестов.

## Фильтры и ошибки

- Text: trim; blank -> null; <=200 символов после trim; поиск только по root Name, literal substring
  без учёта регистра, %, _, ! и обратный слеш — обычные символы.
- Statuses: OR внутри списка, AND с Text/archive; null/empty -> без фильтра. Закрытые значения
  Draft, Planned, Started, Cancelled, Completed. Ready не существует.
- Предложение нормализации Statuses: максимум5 входных элементов до dedup, Trim и ordinal
  case-insensitive match с каноническим написанием; blank/null/unknown элемент -> InvalidRequest
  поле Statuses; detached copy, повторы dedup с сохранением первого порядка.
- Offset0, Limit50, диапазон1..200; порядок UpdatedAt DESC, PlanId ASC. TotalRows до пагинации,
  HasMore через long-арифметику; beyond-end/нет совпадений -> успешная пустая страница.
- Порядок проверки: cancellation/auth, null query, pagination, Text, Statuses. Detail: null query,
  BrewPlanId, RevisionId. Guid.Empty недопустим, отсутствующий RevisionId выбирает current.
- AuthenticationRequired для отсутствующего trusted actor; InvalidRequest с точным именем поля;
  отсутствующий/чужой/скрытый архивный root или чужая/непринадлежащая плану выбранная ревизия ->
  одинаковый NotFound без раскрытия данных. Никакого PermissionDenied для базового чтения.

## Ревизии, архив и расписание

По фактической схеме `BrewPlan.CurrentRevisionId` — обязательный Guid, не nullable.
Выбирать строго этот ID по умолчанию. Явный RevisionId разрешает выбранную старую ревизию этого
же плана; отсутствие/чужой ID не компенсировать выбором максимального RevisionNumber.
Пользователь явно подтвердил2026-10-13: в этом detail поддержать текущую и явно выбранную
старую ревизию; отдельный список истории ревизий в задачу не входит.
У PlanRevision нет AcceptedAt: правила RecipeVersion нельзя копировать механически.
Все выборки корня/ревизии/детей проверяют actor UserId и PlanId/PlanRevisionId.

Схема CHECK требует:
`(FrozenAt is null) == (FrozenRevisionId is null)` и
`FrozenRevisionId is null || FrozenRevisionId == CurrentRevisionId`.
Значит, после заморозки current и frozen у корня совпадают. Не проектировать фикстуру с разными
current/frozen в одном frozen-плане: PostgreSQL её отвергнет. При явном чтении более старой ревизии
IsCurrent/IsFrozen вычисляются точным сравнением ID, а состояние корня возвращается отдельно.
Повреждённые указатели -> InvalidData с конкретным context field; не создавать недопустимые
FK/CHECK данные в живых GET-фикстурах ради такого теста. Проверять guard/propagation отдельно.

IncludeArchived управляет видимостью root. Snapshot-ревизии/ингредиенты/шаги не имеют собственного
ArchivedAt и не исчезают из-за архивирования source recipe, текущей упаковки или оборудования.
Name корня и NameSnapshot выбранной ревизии — разные поля. SourceRecipeName сохранён, не обновляется
из текущего имени рецепта. Изменение рецепта не меняет старый план.

SchedulePrecision: Unscheduled / Date / Instant. Возвращать исходную DateOnly ScheduledOn, nullable
UTC ScheduledAt и TimeZone отдельно. Date не превращать в полночь. Не пересчитывать расписание и
не менять статус просроченного плана при GET. Ingredients и плоские Steps сортируются Position ASC,
ID ASC, шаги сохраняют ParentStepId внутри той же ревизии; клиент может построить дерево.

## Что остаётся за границами

Никаких create/update/start/cancel/complete, резервирования, списаний, корректировок и расчётов.
Не возвращать пустые Equipment/Water/ActualMeasurements якобы как загруженные разделы.
Снимки оборудования/воды выбранной ревизии — следующий отдельный APP-PLAN-GET-02; дефициты —
отдельная projection, фактическая варка и измерения — последующие семейства.
Пользователь явно подтвердил2026-10-13: оборудование и водоподготовку добавляем отдельным
следующим шагом, сохраняя небольшой объём BrewPlan List/Detail. Это согласованная граница,
а не незагруженные пустые разделы карточки.
CurrentCalculationId можно оставить явно подписанной ссылкой в позднем DTO, но сами результаты
расчётов и тем более запуск калькуляторов сейчас не нужны. История всех ревизий — отдельная задача.
Runtime tool/API/UI-адаптеры не входят. Два связанных будущих tools добавляются в задаче реализации.

## Бюджет и проверка готовности

Целевой budget list<=2 SELECT (count+page); detail<=4 (root/context, выбранная ревизия,
ingredients, steps). Где root+revision можно безопасно спроецировать вместе, будет3; бюджет4
оставляет понятную отдельную загрузку выбранного контекста. Без N+1, tracking, full EF entities,
неявного Include-графа и materialization до projection. Невалидный/auth input ->0 SQL.

Существующие committed фикстуры недостаточны: только2 Planned/Unscheduled root, по одной ревизии
и6 ингредиентов; нет нужных paging-ties, старой/замороженной ревизии, Date/Instant и шагов. Это
инвентаризация source fixtures, НЕ утверждение о live counts или будущих SELECT grants.

Перед handoff отдельно проверить live read-role fixture version/ACL SELECT-only. Подготовку новых
фикстур/обслуживание базы не включать скрыто в GET. Объём текущего обслуживания оборудования
не расширяется этим планом; на последующее пополнение потребуется отдельное разрешение.

Необходимые кейсы: два владельца, все5 статусов, фильтры/escaping/пагинация/ties, архив root,
точный current/explicit-old/frozen selection, независимость от текущего рецепта/склада, Date vs Instant,
null vs zero targets/properties, два состава разных ревизий, ordered parent/child steps и null refs.
GET-сценарии `plans.list`, `plans.detail`; mutating/round-trip suites не выбираются без отдельного
запроса или изменения схемы. Предварительно миграция не нужна; это подтвердить перед реализацией.

## Следующий конкретный deliverable

После принятого оборудования оформить окончательный небольшой дизайн и exact-file allowlist
для этих двух методов с согласованным SessionReference, закрепить все DTO/error fields и отдельный
план достаточных фикстур. Затем — одно bounded-задание выбранному исполнителю. Этот документ
не публикует READY, не меняет активный mailbox и не разрешает реализовать всю roadmap.

Пользователь выбрал test-first workflow: Codex сначала изучает требования и пишет тесты, проверяет
реальный RED, затем выбранный Gemini/Luna реализует поведение до GREEN. Независимая приёмка
сверяет исходную задачу и требования отдельно от успешных тестов. Правило закреплено в AGENTS.md.
При вопросах о желаемом поведении/границах сначала обсуждать их с пользователем, затем фиксировать
контракт и тесты. Текущий PREP-EQUIP-GET-01 этим новым правилом ретроактивно не переназначается.
