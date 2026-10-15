# План варки: детали ревизии

**Проектный tool:** `brew_plan_get`. **Статус:** будущая карточка; runtime-адаптер не реализован.
**Application:** [`IBrewPlanQueries.GetPlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Queries/IBrewPlanQueries.cs)
принимает [`BrewPlanDetailsQuery`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Queries/BrewPlanDetailsQuery.cs)
и возвращает `QueryResult<BrewPlanDetails>`.

## Когда вызывать

Для получения сохранённой спецификации плана и конкретной ревизии. Если `revisionId` опущен,
возвращаются детали текущей ревизии. Передайте идентификатор старой ревизии, если пользователь
явно запросил её. Этот tool не перечисляет историю ревизий.

## Аргументы

| Имя | Тип | Правила |
| --- | --- | --- |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `revisionId` | `string?` (UUID) | Необязательный, по умолчанию `null` означает точно текущую ревизию корневого плана; пустой GUID недопустим. Явный ID должен принадлежать тому же владельцу и плану. |
| `includeArchived` | `bool` | По умолчанию `false`; управляет видимостью только корневого плана. Архивная сессия остаётся видимой в ссылке. |

## Доверие и обработка

Нужен аутентифицированный trusted actor. Владелец задаётся серверным контекстом; аргумент
`userId` отсутствует, отдельный read grant не требуется. Отмена выбрасывает
`OperationCanceledException`. Сначала проверяется корневой план и согласованность его указателя
текущей/замороженной ревизии; эта проверка выполняется также при запросе старой ревизии.
Явная ревизия затем ищется с owner, plan и revision predicates в SQL. Отсутствие плана,
скрытая архивация, чужая ревизия, неизвестная или относящаяся к другому плану ревизия имеют
одинаковую ошибку `NotFound` без поля и не раскрывают чужие записи.

## Ответ

Ответ — [`BrewPlanDetails`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanDetails.cs):
`Metadata`, выбранная `Revision`, флаги `IsCurrent` и `IsFrozen`, упорядоченные `Ingredients`
и плоский список `Steps`, а также nullable `SessionReference`.

`Metadata` ([`BrewPlanMetadata`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanMetadata.cs))
содержит текущие root-поля плана: имя и статус, сохранённое исходное имя и ID версии рецепта,
расписание, current/frozen revision IDs и `FrozenAt`, заметки, `ConcurrencyVersion`, сохранённую
nullable-ссылку `CurrentCalculationId` (без результатов расчёта), даты создания/обновления и
`ArchivedAt`.

`Revision` ([`BrewPlanRevisionSummary`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanRevisionSummary.cs))
содержит выбранные ID, номер, имя-снимок, собственный `SourceRecipeVersionId`, дату создания,
nullable `CalculationPolicyId`, сохранённые целевые параметры и nullable идентичность стиля.
Цели сохраняют nullable против нуля: объём в ml и его база (`PreBoil`, `PostBoil`,
`IntoFermenter`, `Packaged`), OG/FG в °Brix, ABV в процентах, IBU, цвет EBC, эффективность
в процентах и её база (`MashExtraction`, `IntoFermenter`). Не пересчитывайте и не дополняйте
неизвестные значения.

Каждый [`BrewPlanIngredient`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanIngredient.cs)
сохраняет ID, `Identity`, отдельный сохранённый `DeclaredIngredientKind`, `CanonicalName?`, source
version/ingredient IDs, unmapped package/reference IDs, `OriginalName`, `Amount` вместе с
`Unit`, `Position`, `Stage`, `PropertyBasis`, `StockMode` и сохранённые nullable-свойства:
производитель, происхождение, форма, год урожая, alpha acid %, цвет EBC, экстракт % и база,
влага %, концентрация % и база, плотность g/ml и состояние зерна. Сохранённые свойства не
заменяются данными текущего склада. Для mapped-ингредиента (`CanonicalIngredientId` задан)
`Identity.IngredientKind` берётся из canonical identity. Если canonical ID отсутствует,
`Identity.IngredientKind` берётся из сохранённого `DeclaredIngredientKind`; если он тоже неизвестен,
результат остаётся `null`. `DeclaredIngredientKind` всегда сохраняет значение строки, даже если оно
отличается от canonical kind. Неизвестное свойство остаётся `null`, известный ноль остаётся нулём.
Порядок: `Position ASC`, затем `IngredientId ASC`.

Каждый [`BrewPlanStep`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanStep.cs)
сохраняет ID, родителя и ссылку на ингредиент, source version/step IDs, `Kind`, `Position`,
имя, nullable описание, длительность и offset в секундах, температурные границы в °C,
границы pH и ожидаемое измерение. Порядок: `Position ASC`, затем `StepId ASC`; список плоский,
связи родителя и ингредиента остаются явными. Источник каждого дочернего элемента должен
соответствовать выбранной ревизии.

`SessionReference` ([`BrewPlanSessionReference`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanSessionReference.cs))
есть только у root-плана, для которого существует связанная сессия; он содержит session ID,
фактический статус сессии, точный `PlanRevisionId` сессии и её `ArchivedAt`. Ссылка всегда
остаётся привязана к frozen revision корневого плана, даже когда выбрана более старая ревизия
для просмотра. Архивация сессии и статус плана не выводятся друг из друга.

## Ошибки

1. Отмена -> `OperationCanceledException`.
2. Аутентификация -> `AuthenticationRequired`.
3. `query == null` -> `InvalidRequest`, поле `query`.
4. Пустой `brewPlanId` -> `InvalidRequest`, поле `BrewPlanId`; пустой явный `revisionId` -> `InvalidRequest`, поле `RevisionId`.
5. Недоступный корень или выбранная ревизия -> `NotFound`, без поля.
6. Повреждённый контекст текущей/замороженной ревизии -> `InvalidData`, поле `CurrentRevisionId` или `FrozenRevisionId`. Повреждённая выбранная ревизия -> `RevisionId`; дочерние контексты -> `Ingredients` или `Steps`; несогласованная session-ссылка -> `SessionReference`.

## Ограничения чтения

Не более 4 SELECT суммарно: root с текущим revision guard и root session reference, выбранная
ревизия со стилем, ингредиенты и шаги. Все owner/plan/revision predicates применяются в SQL;
нет lazy loading, N+1, tracking или модификаций. Не загружаются оборудование, вода, резервы,
результаты расчётов и фактическое содержимое сессии. Исторические снимки остаются видимы,
даже если текущие рецепт, canonical данные или сессия архивированы.

```json
{
  "brewPlanId": "0000000f-0000-0000-0000-000000000002",
  "revisionId": "00000010-0000-0000-0000-000000000002",
  "includeArchived": false
}
```
