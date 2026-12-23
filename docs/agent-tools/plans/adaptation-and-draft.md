# Планы варки: предпросмотр адаптации, черновики, оборудование, вода и замены

Статус на 2026-12-09: Application (`IBrewPlanAdaptationQueries`, `IBrewPlanDraftCommands`) и Infrastructure (`BrewPlanAdaptationReadRepository`, `BrewPlanWriteRepository`) реализованы и покрыты модульными, SQL-трансляционными, replay-тестами и целевой PostgreSQL GET-проверкой (`plans.adaptation`, `plans.substitution`, за исключением ветвей чтения `brew_equipment_use` и `ingredient_reference`, ожидающих `GRANT SELECT` в persistent-фикстуре `inventory-history-v1`). Runtime AI-адаптеры ещё не реализованы.

Основание: [спецификация дизайна](../../superpowers/specs/2026-12-09-brew-plan-draft-and-adaptation-design.md), [план реализации](../../superpowers/plans/2026-12-09-brew-plan-draft-and-adaptation.md).
Контракты находятся в каталоге `server/src/BrewBotApp.Application/BrewPlans/`.

## Выбор инструмента

| Запрос / намерение | Tool | Назначение |
| --- | --- | --- |
| «Адаптируй рецепт под этот объём / моё оборудование», «Хватит ли ингредиентов?» | `brew_plan_preview_adaptation` | Read-only предпросмотр масштабирования рецепта, расчёта метрик, проверки остатков на складе и предупреждений по оборудованию |
| «Создай черновик плана варки из рецепта» | `brew_plan_create_draft` | Идемпотентное создание `BrewPlan` в статусе `Draft` (`ConcurrencyVersion = 1`) и первой ревизии с шагами, оборудованием и водой |
| «Измени объём, цели, засыпь или шаги черновика плана» | `brew_plan_update_draft` | Обновление корневых полей на месте (`CreatedNewRevision = false`) или создание новой ревизии `Draft` (`CreatedNewRevision = true`) |
| «Выбери котёл/ферментер для черновика плана» | `brew_plan_set_equipment` | Выбор оборудования для новой ревизии `Draft` со снимком параметров и неблокирующими предупреждениями (включая занятость) |
| «Настрой воду и добавки солей/кислот в черновике» | `brew_plan_set_water` | Настройка водных профилей `Mash`/`Sparge` и добавок водоподготовки в новой ревизии `Draft` |
| «Чем и в каком количестве заменить этот ингредиент в плане?» | `brew_plan_calculate_substitution` | Read-only расчёт эквивалентного количества для замены (хмель по α-кислоте, солод по экстракту), остатков упаковки и известных отличий |
| «Примени эту замену к ингредиенту в плане» | `brew_plan_apply_substitution` | Применение замены выбранного ингредиента в новой ревизии `Draft` с перепривязкой шагов и добавок воды к новому `IngredientId` |

Все сценарии строго привязаны к доверенному идентификатору пользователя из контекста (`IApplicationActorContext.UserId`) и никогда не принимают `userId` или произвольный SQL. Команды изменения черновика (`brew_plan_create_draft`, `brew_plan_update_draft`, `brew_plan_set_equipment`, `brew_plan_set_water`, `brew_plan_apply_substitution`) дополнительно требуют `IApplicationActorContext.CanMutateDomain == true` (`PermissionDenied`, `Field = null` для viewer/read-only сессии), работают только со статусом `Draft`, не создают резервов склада (`inventory_reservation`), не замораживают ревизию (`FrozenRevisionId = null`), идемпотентны по `(UserId, IdempotencyKey)` и защищены `ExpectedConcurrencyVersion` (`ConcurrencyVersion` увеличивается строго на `+1` при каждом успешном обновлении).

---

## brew_plan_preview_adaptation

**Область:** plans. **Когда вызывать:** пользователь хочет заранее оценить пересчёт выбранной версии рецепта под целевой объём, эффективность, оборудование и воду, а также проверить наличие ингредиентов на складе без создания плана в БД.

**Application:**
[`IBrewPlanAdaptationQueries.PreviewAdaptationAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Queries/IBrewPlanAdaptationQueries.cs)
принимает [`BrewPlanAdaptationPreviewQuery`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Queries/BrewPlanAdaptationPreviewQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewPlanAdaptationPreview>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Выполнить read-only предпросмотр адаптации версии рецепта под целевой объём, эффективность, политику расчётов, выбранное оборудование и водные профили. Возвращает отмасштабированные ингредиенты и шаги, рассчитанные целевые показатели (`CalculatedTargets`, с раздельной обработкой `Boil` и `Whirlpool` хмеля и учётом температуры whirlpool-шага), сравнение со стилем (`StyleComparison`), последовательную оценку доступности на складе по `(CanonicalIngredientId, Unit)` (с последовательным вычитанием потребляемого остатка из пула для повторяющихся позиций и округлением вниз для `"each"`), неблокирующие предупреждения по оборудованию (`EquipmentWarnings`), допущения (`Assumptions`), диагностики (`Diagnostics`, включая `MissingHopWhirlpoolTime` при отсутствии длительности whirlpool-шага) и недостающие входы (`MissingInputs`) без изменения базы данных».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `recipeVersionId` | `string` (UUID) | Обязательный, не пустой GUID версии рецепта владельца. |
| `targetVolumeMl` | `decimal?` | Необязательный, `> 0` (в мл). Если не задан, используется объём исходной версии рецепта. Если у исходного рецепта объём не задан или `<= 0`, ингредиенты не масштабируются и добавляется `MissingInputs = ["MissingOriginalVolume"]`. |
| `targetVolumeBasis` | `string?` | Необязательный: `PreBoil`, `PostBoil`, `IntoFermenter` (по умолчанию при задании `targetVolumeMl`), `Packaged`. |
| `targetEfficiencyPercent` | `decimal?` | Необязательный, `0.000001..100` % (`> 0` и `<= 100`). |
| `targetEfficiencyBasis` | `string?` | Необязательный: `MashExtraction`, `IntoFermenter` (по умолчанию при задании `targetEfficiencyPercent`). |
| `calculationPolicyId` | `string?` (UUID) | Необязательный, не пустой GUID политики расчётов. |
| `selectedEquipment` | `array?` | Необязательный (до `50` элементов) список `{ equipmentId, role, powerId? }`; `equipmentId` и `powerId` должны принадлежать владельцу и не быть архивированы; `role` нормализуется (`Trim()`, `1..200`). |
| `waterSelections` | `array?` | Необязательный (до `2` элементов с уникальным `kind`) список [`BrewPlanWaterSelectionPreviewInput`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Queries/BrewPlanWaterSelectionPreviewInput.cs): `{ kind: "Mash" \| "Sparge", waterProfileId?, sourceName?, volumeMl? }`. |
| `ibuMethod` | `string?` | Необязательный, по умолчанию `"Tinseth"` (`Tinseth`, `Rager`). |
| `preBoilVolumeMl` | `decimal?` | Необязательный, `> 0` мл. |
| `yeastApparentAttenuationPercent` | `decimal?` | Необязательный, `0..110` %. |
| `includeArchivedRecipe` | `bool` | Необязательный, по умолчанию `false`. |

**Ошибки:** `AuthenticationRequired`, `InvalidRequest`, `NotFound` (`RecipeVersionId`, `CalculationPolicyId`, `SelectedEquipment[i].EquipmentId`, `SelectedEquipment[i].PowerId`, `WaterSelections[i].WaterProfileId`).

**Успешный ответ:** [`BrewPlanAdaptationPreview`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanAdaptationPreview.cs):
- `Status` (`Success`, `Partial`, `Unavailable`): при ошибках калькулятора (`ScaleRecipe` / `CalculateRecipeSummary`, например `OutOfRangeTemperature`) возвращается `Unavailable` внутри успешного `QueryResult` с дедуплицированными `Diagnostics` (`Error`), без возврата устаревших OG/FG/ABV/IBU/EBC или нулей и без тихого линейного масштабирования при провале `ScaleRecipe` (исходные количества сохраняются, `VolumeScaleFactor` и `EfficiencyScaleFactor` равны `null`); при неполных данных или `Partial`/`Unavailable` без ошибок (с допустимым fallback) статус не повышается до `Success` и возвращается `Partial` с сохранением дедуплицированных `MissingInputs` и `Diagnostics`, `SourceRecipeId`, `SourceRecipeVersionId`, `SourceRevisionNumber`, `SourceRecipeName`
- `OriginalVolumeMl`, `OriginalVolumeBasis`, `TargetVolumeMl`, `TargetVolumeBasis`, `VolumeScaleFactor`, `EfficiencyScaleFactor`
- `CalculatedTargets` (`BrewPlanTargets`; при разрешении времени связанных шагов хмеля собственная `DurationSeconds` приоритетна, отсутствие `RelativeOffsetSeconds` наследует длительность родителя, `RelativeOffsetSeconds <= parent.DurationSeconds` даёт `parent - offset`, а шаг с `RelativeOffsetSeconds > parent.DurationSeconds` пропускается до следующего пригодного шага либо даёт `MissingHopWhirlpoolTime`), `BeerStyle` (`BrewPlanBeerStyle?`), `StyleComparison` (`BrewPlanStyleComparison?`)
- `Ingredients` (`BrewPlanAdaptedIngredientPreview[]`), `Steps` (`BrewPlanAdaptedStepPreview[]`)
- `EquipmentWarnings` (`BrewPlanEquipmentWarning[]` — неблокирующие предупреждения по статусу, активной занятости `EquipmentOccupied` с `RelatedSessionId`/`RelatedSessionName` и лимитам объёма)
- `Availability` (`BrewPlanIngredientAvailabilityPreview[]` — сравнение каждой строки с каноническим пулом склада в тех же единицах `TotalPhysicalAmount`, `ReservedByOtherPlansAmount`, `FreeAmount`, `ShortfallAmount`, `AvailabilityStatus`, `RequiresCanonicalMapping`; по единому правилу пула от 2026-12-23 закреплённые активные резервы относятся строго к фактической неархивной упаковке владельца с совпадающей единицей `InitialUnit == RequiredUnit` и текущим `CanonicalIngredientId`, включая неархивные нулевые упаковки, исключая архивные упаковки и несовпадающие единицы; незакреплённые активные резервы учитываются по `CanonicalIngredientId`)
- `Assumptions` (`CalculationAssumption[]`), `Diagnostics` (`CalculationDiagnostic[]`), `MissingInputs` (`string[]`)

---

## brew_plan_create_draft

**Область:** plans. **Когда вызывать:** пользователь подтверждает создание нового черновика плана варки (`Draft`) на основе версии рецепта.

**Application:**
[`IBrewPlanDraftCommands.CreateDraftPlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanDraftCommands.cs)
принимает [`CreateBrewPlanDraftCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/CreateBrewPlanDraftCommand.cs)
и `CancellationToken`; возвращает `CommandResult<CreateBrewPlanDraftResult>`.

**Проектное описание для модели:**
«Идемпотентно создать черновик плана варки (`Draft`, `ConcurrencyVersion = 1`) и его первую ревизию (`RevisionNumber = 1`) на основе принадлежащей владельцу принятой версии рецепта, сохраняя снимок целей, ингредиентов, шагов, выбранного оборудования и водных групп без создания резервов склада и без заморозки ревизии».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `sourceRecipeVersionId` | `string` (UUID) | Обязательный, не пустой GUID принятой версии рецепта владельца. |
| `name` | `string` | Обязательный, `1..200` символов после `Trim()`. |
| `revisionName` | `string?` | Необязательный, `1..200` символов (по умолчанию `name`). |
| `targets` | `object?` | Необязательный [`BrewPlanTargetsInput`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/BrewPlanTargetsInput.cs): `targetVolumeMl >= 0.000001m` (`> 0`), `targetVolumeBasis` (`PreBoil`, `PostBoil`, `IntoFermenter`, `Packaged`), `targetOgBrix`, `targetFgBrix`, `targetAbvPercent`, `targetIbu`, `targetColorEbc`, `efficiencyPercent` (`0..100`), `efficiencyBasis` (`MashExtraction`, `IntoFermenter`). |
| `beerStyleId` | `string?` (UUID) | Необязательный, активный стиль пива. |
| `calculationPolicyId` | `string?` (UUID) | Необязательный, существующая политика расчётов. |
| `notes` | `string?` | Необязательный, до `4000` символов. |
| `ingredients` | `array?` | До `500` элементов (`amount > 0`, `unit`: `g`/`ml`/`each`, `stage`: `Mash`/`Boil`/`Whirlpool`/`Fermentation`/`Packaging`/`WaterTreatment`/`Other`, `propertyBasis`: `Package`/`Recipe`/`Reference`/`Explicit`/`Unknown`, `stockMode`: `Tracked`/`AssumedAvailable`). |
| `steps` | `array?` | До `500` шагов (`kind`: `Action`/`Timed`/`Wait`/`Measurement`/`Heating`/`Fermentation`, ацикличные `clientKey`/`parentStepClientKey` и `ingredientClientKey`). |
| `equipment` | `array?` | До `50` привязок оборудования `{ equipmentId, role, powerId? }`. |
| `waterGroups` | `array?` | Водные группы `Mash`/`Sparge` с `treatmentState` (`NotCalculated`/`Calculated`/`UnknownSource`/`Incomplete`) и добавками воды. |

**Ошибки:**
- `AuthenticationRequired`: неаутентифицированный пользователь.
- `PermissionDenied`: отсутствует право на доменные мутации (`IApplicationActorContext.CanMutateDomain == false`, `Field = null`).
- `InvalidRequest`: нарушения валидации полей, циклы шагов, дубликаты позиций или ключей, несовпадение `IngredientKind` канонического справочника.
- `NotFound`: `SourceRecipeVersionId` (не найден, чужой или не принят), `BeerStyleId`, `CalculationPolicyId`, `CanonicalIngredientId`, `UnmappedPackageId`, `IngredientReferenceId`, `SourceIngredientId`, `SourceStepId`, `EquipmentId`, `PowerId`, `WaterProfileId`.
- `Conflict`: `SourceRecipeVersionId` (исходный рецепт архивирован), `IdempotencyKey` (повтор с другим `RequestHash`).
- `InvalidData`: повреждённый/отсутствующий audit-снимок при реплее.

**Успешный ответ:** [`CreateBrewPlanDraftResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/CreateBrewPlanDraftResult.cs):
`OperationId`, `PlanDetails` (`BrewPlanDetails` с `Metadata.Status = "Draft"`, `Metadata.ConcurrencyVersion = 1`, `Metadata.FrozenRevisionId = null`), `Resources` (`BrewPlanResources`), `EquipmentWarnings` (`BrewPlanEquipmentWarning[]`), `CommittedAt`, `WasReplayed`.

---

## brew_plan_update_draft

**Область:** plans. **Когда вызывать:** пользователь редактирует название/заметки черновика `Draft` или обновляет цели, стиль, политику, ингредиенты и шаги.

**Application:**
[`IBrewPlanDraftCommands.UpdateDraftPlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanDraftCommands.cs)
принимает [`UpdateBrewPlanDraftCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/UpdateBrewPlanDraftCommand.cs)
и `CancellationToken`; возвращает `CommandResult<UpdateBrewPlanDraftResult>`.

**Проектное описание для модели:**
«Идемпотентно обновить черновик плана варки (`Draft`) с проверкой `ExpectedConcurrencyVersion`. Если изменены только `name`/`notes`, обновляет корневой `BrewPlan` на месте (`CreatedNewRevision = false`). При изменении ревизионных данных создаёт новую ревизию `Draft` (`CreatedNewRevision = true`) с переносом оборудования и воды».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID черновика владельца. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `> 0`. |
| `name` | `patch<string>` | Опционально: `Unchanged` или `Set` (`1..200`); `Clear` запрещён. |
| `notes` | `patch<string?>` | Опционально: `Unchanged` / `Set` / `Clear`. |
| `revisionName` | `patch<string>` | Опционально: `Unchanged` или `Set` (`1..200`); `Clear` запрещён. |
| `targets` | `patch<object?>` | Опционально: `Unchanged` / `Set` / `Clear`. |
| `beerStyleId` | `patch<string?>` | Опционально: `Unchanged` / `Set` (активный стиль) / `Clear`. Деактивированный ранее назначенный стиль переносится, если `beerStyleId` не изменяется (`Unchanged`). |
| `calculationPolicyId` | `patch<string?>` | Опционально: `Unchanged` / `Set` / `Clear`. |
| `ingredients` | `array?` | Опциональная полная замена списка ингредиентов (если передан без `steps`, прежние шаги клонируются с `IngredientId = null`, а прежние `waterAdditions` не переносятся со старыми ID). |
| `steps` | `array?` | Опциональная полная замена шагов. |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (нет ни одного патча или невалидные данные), `NotFound` (`BrewPlanId`, `BeerStyleId`, `CalculationPolicyId`, `CanonicalIngredientId`, `UnmappedPackageId`, `IngredientReferenceId`, `SourceIngredientId`, `SourceStepId`), `Conflict` (`ArchivedAt`, `Status` — не `Draft` или заморожен, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`CurrentRevisionId`, повреждённый audit).

**Успешный ответ:** [`UpdateBrewPlanDraftResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/UpdateBrewPlanDraftResult.cs):
`OperationId`, `PlanDetails` (`BrewPlanDetails` с `Metadata.ConcurrencyVersion = ExpectedConcurrencyVersion + 1`), `CreatedNewRevision` (`bool`), `CommittedAt`, `WasReplayed`.

---

## brew_plan_set_equipment

**Область:** plans. **Когда вызывать:** пользователь выбирает, заменяет или очищает набор оборудования для черновика плана варки.

**Application:**
[`IBrewPlanDraftCommands.SetDraftEquipmentAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanDraftCommands.cs)
принимает [`SetBrewPlanEquipmentCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/SetBrewPlanEquipmentCommand.cs)
и `CancellationToken`; возвращает `CommandResult<SetBrewPlanEquipmentResult>`.

**Проектное описание для модели:**
«Выбрать или заменить оборудование в новой ревизии черновика плана (`Draft`), зафиксировав снимок характеристик котлов/ферментеров/мощности и рассчитав неблокирующие предупреждения по статусу, текущей занятости и лимитам объёма».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID черновика владельца. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `> 0`. |
| `equipment` | `array` | Обязательный (допускается `[]`, до `50` элементов) список [`BrewPlanEquipmentSelectionInput`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/BrewPlanEquipmentSelectionInput.cs) `{ equipmentId, role, powerId? }`. |
| `revisionName` | `string?` | Необязательный, `1..200` символов (по умолчанию переносится `NameSnapshot` предыдущей ревизии). |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest`, `NotFound` (`BrewPlanId`, `EquipmentId`, `PowerId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`CurrentRevisionId`, повреждённый audit).

**Успешный ответ:** [`SetBrewPlanEquipmentResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/SetBrewPlanEquipmentResult.cs):
`OperationId`, `BrewPlanId`, `RevisionId`, `RevisionNumber`, `ConcurrencyVersion` (`ExpectedConcurrencyVersion + 1`), `Equipment` (`BrewPlanEquipmentSnapshot[]`), `EquipmentWarnings` (`BrewPlanEquipmentWarning[]`), `CommittedAt`, `WasReplayed`. Занятость оборудования активной варкой (`EquipmentOccupied`) не блокирует сохранение.

---

## brew_plan_set_water

**Область:** plans. **Когда вызывать:** пользователь задаёт или перенастраивает водные профили `Mash`/`Sparge`, целевые/прогнозируемые ионы и добавки водоподготовки в черновике плана.

**Application:**
[`IBrewPlanDraftCommands.SetDraftWaterAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanDraftCommands.cs)
принимает [`SetBrewPlanWaterCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/SetBrewPlanWaterCommand.cs)
и `CancellationToken`; возвращает `CommandResult<SetBrewPlanWaterResult>`.

**Проектное описание для модели:**
«Настроить водные группы (`Mash`/`Sparge`) и добавки водоподготовки в новой ревизии черновика плана (`Draft`), сохранив основные ингредиенты, шаги и оборудование и заменив прежние добавки водоподготовки».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID черновика владельца. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `> 0`. |
| `waterGroups` | `array` | Обязательный (допускается `[]`) список [`BrewPlanWaterGroupInput`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/BrewPlanWaterGroupInput.cs): `kind` (`Mash`/`Sparge`), `waterProfileId?`, `sourceName?`, `volumeMl?`, исходные/целевые/прогнозируемые ионы, `treatmentState` (`NotCalculated`/`Calculated`/`UnknownSource`/`Incomplete`), `calculationMethod?`, `notes?`, `additions` (до `100` добавок воды в группе с `inlineIngredient` или `linkedIngredientClientKey`). |
| `revisionName` | `string?` | Необязательный, `1..200` символов (по умолчанию `NameSnapshot` предыдущей ревизии). |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest`, `NotFound` (`BrewPlanId`, `WaterProfileId`, `CanonicalIngredientId`, `UnmappedPackageId`, `IngredientReferenceId`, `SourceIngredientId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`CurrentRevisionId`, повреждённый audit).

**Успешный ответ:** [`SetBrewPlanWaterResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/SetBrewPlanWaterResult.cs):
`OperationId`, `BrewPlanId`, `RevisionId`, `RevisionNumber`, `ConcurrencyVersion` (`ExpectedConcurrencyVersion + 1`), `WaterGroups` (`BrewPlanWaterGroup[]`), `CommittedAt`, `WasReplayed`.

---

## brew_plan_calculate_substitution

**Область:** plans. **Когда вызывать:** пользователь хочет рассчитать количество и эффект замены конкретного ингредиента плана на конкретную упаковку со склада, другой канонический ингредиент или произвольное описание.

**Application:**
[`IBrewPlanAdaptationQueries.CalculateIngredientSubstitutionAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Queries/IBrewPlanAdaptationQueries.cs)
принимает [`BrewPlanSubstitutionQuery`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Queries/BrewPlanSubstitutionQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewPlanSubstitutionCalculation>`. Запрос строго read-only.

**Проектное описание для модели:**
«Рассчитать эквивалентную массу и отличия замены выбранного ингредиента плана (хмеля по α-кислоте и времени кипячения, солода по экстрактивности/влажности) на упаковку со склада или альтернативное сырьё с честным указанием отсутствующих входных данных и свободного остатка упаковки».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID плана владельца. |
| `planIngredientId` | `string` (UUID) | Обязательный, не пустой GUID ингредиента плана. |
| `revisionId` | `string?` (UUID) | Необязательный, не пустой GUID ревизии плана (по умолчанию `CurrentRevisionId`). |
| `replacementPackageId` | `string?` (UUID) | Необязательный, не пустой GUID неархивированной упаковки владельца со склада. Не подменяет `CanonicalIngredientId` исходного ингредиента, если упаковка unmapped. |
| `replacementCanonicalIngredientId` | `string?` (UUID) | Необязательный, не пустой GUID активного канонического ингредиента. |
| `replacementName` | `string?` | Необязательный, `1..200` символов (если опущен, берётся имя упаковки, канонического ингредиента или исходное имя). |
| `replacementAlphaAcidPercent` | `decimal?` | Необязательный, `0..100` % (имеет приоритет над AA% упаковки). |
| `replacementExtractPercent` | `decimal?` | Необязательный, `0..100` %. |
| `replacementExtractBasis` | `string?` | Необязательный: `AsIs`, `DryBasis`, `Unknown`. |
| `replacementMoisturePercent` | `decimal?` | Необязательный, `0..100` %. |
| `replacementColorEbc` | `decimal?` | Необязательный, `0..2000` EBC. |
| `replacementForm` | `string?` | Необязательный, `1..200` символов. |
| `replacementBoilTimeSeconds` | `int?` | Необязательный, `>= 0` с. |
| `useReferenceExtractFallback` | `bool` | Необязательный, по умолчанию `false`. При `true` для солода без `replacementExtractPercent` берёт последний `IngredientReference` целевого канонического ингредиента. |

**Ошибки:** `AuthenticationRequired`, `InvalidRequest`, `NotFound` (`BrewPlanId`, `RevisionId`, `PlanIngredientId`, `ReplacementPackageId`, `ReplacementCanonicalIngredientId`), `InvalidData` (`CurrentRevisionId`).

**Успешный ответ:** [`BrewPlanSubstitutionCalculation`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanSubstitutionCalculation.cs):
- `Status` (`Success`, `Partial`, `Unavailable`, `InvalidInput`), `BrewPlanId`, `RevisionId`, `PlanIngredientId`, `OriginalName`, `OriginalAmount`, `OriginalUnit`, `IngredientKind`
- `ReplacementName`, `ReplacementPackageId`, `ReplacementCanonicalIngredientId`, `ReplacementReferenceId`, `ReplacementPropertyBasis` (`Package`, `Reference`, `Explicit`, `Unknown`)
- `RecommendedAmount` (`decimal?`, округление калькулятора до 2 знаков; `null` при невозможности эквивалентного расчёта: неуказанный AA%/экстракт, не-граммовая единица `GramQuantityRequired`, неподдерживаемый вид `EquivalenceNotApplicableForKind`), `RecommendedUnit`, `MassRatio`
- `PackageAvailability` (`BrewPlanSubstitutionPackageAvailability?`: `PackageId`, `OriginalName`, `CurrentAmount`, `ReservedByOtherPlansAmount` — влияние на упаковку только **других** планов в той же единице `RequiredUnit == InitialUnit` по единому правилу канонического пула с сохранением фактического `pinned` других планов или прямых резервов для unmapped-упаковки; собственные резервы текущего плана никогда не включаются в `ReservedByOtherPlansAmount`, `FreeAmount` — `min(свободно на упаковке, свободно в пуле)` с учётом других планов и остальных строк того же плана, освобождая при расчёте только резерв целевой строки `(BrewPlanId, PlanIngredientId)`, `Unit`, `IsOpened`, `BestBeforeDate`, `IsExpired`)
- `KnownDifferences` (`BrewPlanSubstitutionDifference[]`), `Assumptions`, `Diagnostics`, `MissingInputs` (`string[]`, включая коды калькулятора)

---

## brew_plan_apply_substitution

**Область:** plans. **Когда вызывать:** пользователь подтверждает замену конкретного ингредиента в черновике плана `Draft`.

**Application:**
[`IBrewPlanDraftCommands.ApplyDraftSubstitutionAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanDraftCommands.cs)
принимает [`ApplyBrewPlanSubstitutionCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/ApplyBrewPlanSubstitutionCommand.cs)
и `CancellationToken`; возвращает `CommandResult<ApplyBrewPlanSubstitutionResult>`.

**Проектное описание для модели:**
«Применить замену указанного ингредиента `TargetPlanIngredientId` в новой ревизии черновика плана (`Draft`), сохранив остальные ингредиенты, оборудование, водные группы и шаги и перепривязав `IngredientId` всех зависимых шагов и добавок воды на новый `IngredientId`».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID черновика владельца. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `> 0`. |
| `targetPlanIngredientId` | `string` (UUID) | Обязательный, не пустой GUID ингредиента текущей ревизии. |
| `originalName` | `string` | Обязательный, `1..200` символов после `Trim()`. |
| `amount` | `decimal` | Обязательный, `> 0` (для `each` — целое). |
| `unit` | `string` | Обязательный: `g`, `ml`, `each`. |
| `propertyBasis` | `string` | По умолчанию `"Package"` (`Package`, `Recipe`, `Reference`, `Explicit`, `Unknown`). |
| `stockMode` | `string` | По умолчанию `"Tracked"` (`Tracked`, `AssumedAvailable`). |
| `canonicalIngredientId`, `unmappedPackageId`, `ingredientReferenceId` | `string?` (UUID) | Необязательные ссылки (проверяется принадлежность и активность). |
| `ingredientKind`, `stage`, `manufacturerName`, `countryOfOrigin`, `form`, `cropYear`, `alphaAcidPercent`, `colorEbc`, `extractPercent`, `extractBasis`, `moisturePercent`, `concentrationPercent`, `concentrationBasis`, `densityGPerMl`, `grainState`, `revisionName` | опциональные | Необязательные свойства заменяющего ингредиента и имя новой ревизии (`stage` по умолчанию сохраняется от заменяемого ингредиента). |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest`, `NotFound` (`BrewPlanId`, `TargetPlanIngredientId`, `CanonicalIngredientId`, `UnmappedPackageId`, `IngredientReferenceId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`CurrentRevisionId`, повреждённый audit).

**Успешный ответ:** [`ApplyBrewPlanSubstitutionResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/ApplyBrewPlanSubstitutionResult.cs):
`OperationId`, `BrewPlanId`, `RevisionId`, `RevisionNumber`, `ConcurrencyVersion` (`ExpectedConcurrencyVersion + 1`), `ReplacedPlanIngredientId`, `AppliedIngredient` (`BrewPlanIngredient`), `CommittedAt`, `WasReplayed`.
