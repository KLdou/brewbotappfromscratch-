# План варки: сохранённые ресурсы (оборудование и вода)

**Проектный tool:** `brew_plan_get_resources`. **Статус:** будущая карточка; runtime-адаптер не реализован.
**Application:** [`IBrewPlanResourcesQueries.GetResourcesAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Queries/IBrewPlanResourcesQueries.cs)
принимает [`BrewPlanResourcesQuery`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Queries/BrewPlanResourcesQuery.cs)
и возвращает `QueryResult<BrewPlanResources>`.

## Когда вызывать

Для отдельной загрузки сохранённых снимков оборудования и водных групп конкретной ревизии плана
варки (например, при открытии разделов оборудования или водоподготовки без повторного запроса
полной детализации плана). Если `revisionId` опущен, возвращаются ресурсы текущей ревизии
корневого плана; для просмотра старой ревизии передайте явный `revisionId`. Этот tool не
перечисляет историю ревизий и не вызывает оптимизатор воды.

## Аргументы

| Имя | Тип | Правила |
| --- | --- | --- |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `revisionId` | `string?` (UUID) | Необязательный, по умолчанию `null` означает точно текущую ревизию корневого плана; пустой GUID недопустим. Явный ID должен принадлежать тому же владельцу и плану. |
| `includeArchived` | `bool` | По умолчанию `false`; управляет видимостью только корневого плана. Архивация исходных оборудования, мощности, профиля воды или рецепта не скрывает сохранённые снимки ресурсов. |

## Доверие и обработка

Требуется аутентифицированный trusted actor. Владелец задаётся только серверным контекстом;
аргумент `userId` отсутствует, дополнительный read grant не требуется. Отмена выбрасывает
`OperationCanceledException`. Порядок проверок до БД: отмена, аутентификация, затем `query`
(`null`), `BrewPlanId` (`Guid.Empty`) и `RevisionId` (`Guid.Empty`).

При чтении сначала проверяются корневой план и согласованность его указателей текущей и
замороженной ревизий — эта проверка выполняется также при запросе старой ревизии. Явная ревизия
ищется с owner, plan и revision predicates в SQL. Отсутствующий план, чужой план, скрытый
архивный план, несуществующая, чужая или относящаяся к другому плану ревизия возвращают
одинаковую ошибку `NotFound` без поля и не раскрывают чужие записи.

## Ответ

Ответ — [`BrewPlanResources`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanResources.cs):
`Context`, `Equipment` и `WaterGroups`. После успешного чтения пустые списки `Equipment`,
`WaterGroups` или `Additions` означают подтверждённое отсутствие записей, а не отказ. Данные не
пагинируются и не содержат искусственного `Position` на оборудовании или водных группах.

- **`Context`** ([`BrewPlanResourceContext`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanResourceContext.cs)):
  `PlanId`, выбранные `RevisionId` и `RevisionNumber`, раздельные `PlanSourceRecipeVersionId`
  (корень) и `RevisionSourceRecipeVersionId` (выбранная ревизия), а также ID-флаги `IsCurrent` и
  `IsFrozen`. Не дублирует заметки, цели, шаги и сессию плана.
- **`Equipment`** (список [`BrewPlanEquipmentSnapshot`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanEquipmentSnapshot.cs)):
  сохранённые снимки `LinkId`, `EquipmentId`, nullable `PowerId`, `Role`, `NameSnapshot`, nullable
  `CapacityMl`, `WorkingMinMl`, `WorkingMaxMl`, `FermentationMaxMl` (в `ml`), nullable `Watts`
  (в `W`), nullable `HeatingCPerSecond` (`°C/s`), nullable `BoilOffMlPerHour` (`ml/h`) и
  `CreatedAt`. Сортировка: `Role` (ordinal `ASC`), затем `LinkId` (`ASC`). Одно оборудование может
  повторяться под разными ролями без дедупликации.
- **`WaterGroups`** (список [`BrewPlanWaterGroup`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanWaterGroup.cs)):
  `WaterGroupId`, `Kind` (`Mash` или `Sparge`), nullable `WaterProfileId` и `SourceName`,
  nullable `VolumeMl` (`ml`), `Source` ([`BrewPlanWaterSource`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanWaterSource.cs):
  шесть nullable ионов `CaPpm`, `MgPpm`, `NaPpm`, `ClPpm`, `So4Ppm`, `Hco3Ppm` в `ppm` и nullable
  `Ph`), `Target` ([`BrewPlanWaterTarget`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanWaterTarget.cs):
  шесть независимых диапазонов [`BrewPlanWaterIonRange`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanWaterIonRange.cs)
  с nullable `MinPpm`/`MaxPpm` в `ppm`), `Predicted` ([`BrewPlanWaterIons`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanWaterIons.cs):
  шесть nullable предсказанных ионов в `ppm`), `TreatmentState`, nullable `CalculationMethod` и
  `Notes`, `CreatedAt` и `Additions`. Сортировка групп: `Mash`, затем `Sparge`, затем
  `WaterGroupId` (`ASC`). Известный ноль (`0`) сохраняется отдельно от `null` (неизвестно);
  неполные диапазоны сохраняются как есть без выбора середины или вычислений.
- **`Additions`** (список [`BrewPlanWaterAddition`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanWaterAddition.cs)):
  `AdditionId`, `CreatedAt` и полный связанный [`BrewPlanIngredient`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanIngredient.cs)
  той же ревизии (`Identity` с canonical/declared kind, доза, единица, концентрация и база,
  плотность, исходные ID и свойства снимка). Сортировка внутри группы: `Ingredient.Position ASC`,
  `Ingredient.IngredientId ASC`, `AdditionId ASC`. Непривязанные к воде ингредиенты плана в ответ
  не попадают. Одна строка ингредиента может быть привязана только к одной водной группе ревизии.

## Ошибки

1. Отмена -> `OperationCanceledException`.
2. Аутентификация -> `AuthenticationRequired`.
3. `query == null` -> `InvalidRequest`, поле `query`.
4. Пустой `brewPlanId` -> `InvalidRequest`, поле `BrewPlanId`; пустой явный `revisionId` -> `InvalidRequest`, поле `RevisionId`.
5. Недоступный корень или выбранная ревизия -> `NotFound`, без поля.
6. Повреждённый контекст текущей/замороженной ревизии -> `InvalidData`, поле `CurrentRevisionId` или `FrozenRevisionId`; повреждённая выбранная ревизия -> `RevisionId`; несогласованные снимки оборудования -> `Equipment`; несогласованные водные группы -> `WaterGroups`; отсутствующая/чужая/дублирующая привязка добавки, отсутствие связанного ингредиента или несовпадение `SourceRecipeVersionId` -> `WaterAdditions`.

## Ограничения чтения

Не более 5 SELECT суммарно: корень с проверкой текущей ревизии, (при явной другой ревизии)
выбранная ревизия, сохранённые снимки оборудования, водные группы и добавки воды с LEFT JOIN
на сохранённые ингредиенты ревизии и их canonical-справочник. Все owner/plan/revision predicates
выполняются в SQL; отсутствуют lazy loading, tracking, N+1, обращения к текущим таблицам
`equipment`, `equipment_power`, `water_profile`, `inventory_item`, `brew_session` и
`brew_plan_step`. Побочных эффектов и записей нет.

```json
{
  "brewPlanId": "0000000f-0000-0000-0000-000000000002",
  "revisionId": "00000010-0000-0000-0000-000000000002",
  "includeArchived": false
}
```

Связанные сценарии: [`brew_plan_list`](list.md), [`brew_plan_get`](detail.md).
