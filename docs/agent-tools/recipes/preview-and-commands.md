# Рецепты: предпросмотр расчётов, создание, ревизии, метаданные и архивация

Статус на 2026-12-08: Application (`IRecipePreviewQueries`, `IRecipeCommands`) и Infrastructure (`RecipePreviewReadRepository`, `RecipeWriteRepository`) реализованы и покрыты модульными, SQL-трансляционными, replay-тестами и целевой PostgreSQL GET-проверкой (`recipes.preview`). Runtime AI-адаптеры ещё не реализованы.

Основание: [спецификация дизайна](../../superpowers/specs/2026-12-08-recipe-preview-and-commands-design.md), [план реализации](../../superpowers/plans/2026-12-08-recipe-preview-and-commands.md).
Контракты находятся в каталоге `server/src/BrewBotApp.Application/Recipes/`.

## Выбор инструмента

| Запрос / намерение | Tool | Назначение |
| --- | --- | --- |
| «Проверь рецепт и посчитай OG, IBU, ABV, цвет», «Попадает ли рецепт в стиль?» | `recipe_preview_calculate` | Проверка и расчёт предложенного или редактируемого черновика без записи в БД |
| «Сохрани этот рецепт», «Создай новый рецепт» | `recipe_create` | Атомарное создание нового сохранённого рецепта и первой принятой ревизии |
| «Измени засыпь/хмель/шаги рецепта» | `recipe_create_revision` | Создание новой неизменяемой ревизии (`RevisionNumber = max + 1`) без правки старых ревизий и существующих планов |
| «Переименуй рецепт», «Смени видимость, заметки, стиль или источник» | `recipe_update_metadata` | Обновление корневых метаданных на месте или клонирование в новую ревизию при изменении стиля/источника |
| «Архивируй рецепт» | `recipe_archive` | Архивация активного рецепта без удаления истории версий и ссылок в планах варки |

Все сценарии строго привязаны к доверенному идентификатору пользователя из контекста (`IApplicationActorContext.UserId`) и никогда не принимают `userId` или произвольный SQL. Команды создания/изменения/архивации идемпотентны по `(UserId, IdempotencyKey)` и защищены оптимистической конкуренцией (`ExpectedConcurrencyVersion`).

---

## recipe_preview_calculate

**Область:** recipes. **Когда вызывать:** пользователь просит оценить, рассчитать или сверить со стилем предложенный либо редактируемый рецепт до сохранения в базу.

**Application:**
[IRecipePreviewQueries.PreviewAndCalculateAsync](../../../server/src/BrewBotApp.Application/Recipes/Queries/IRecipePreviewQueries.cs)
принимает [RecipePreviewQuery](../../../server/src/BrewBotApp.Application/Recipes/Models/Queries/RecipePreviewQuery.cs)
и `CancellationToken`; возвращает `QueryResult<RecipePreviewResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Проверить и рассчитать предложенный или изменяемый рецепт без сохранения в БД. Разрешает канонические ингредиенты, опциональную политику эффективности и стиль пива; вычисляет OG, FG, ABV, IBU, цвет (EBC) и калорийность, сравнивает метрики со стилем (`InRange`/`BelowRange`/`AboveRange`/`Unknown`), перечисляет исключённые ингредиенты и недостающие входы без додумывания неизвестных данных».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `name` | string? | Необязательный. Название рецепта (trimmed `1..200`). Отсутствие не мешает расчёту, но отмечается в `SaveReadinessIssues`. |
| `beerStyleId` | string (UUID)? | Необязательный (`!= Guid.Empty`). Стиль пива для сравнения расчётных показателей. |
| `includeInactiveStyle` | bool | Необязательный, по умолчанию `false`. Разрешать ли архивные/неактивные стили. |
| `targets` | object? | Необязательный [RecipeTargetsInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeTargetsInput.cs): `targetVolumeMl` (`>= 0`, `null` запрещает непустой basis), `targetVolumeBasis` (`PreBoil`, `PostBoil`, `IntoFermenter`, `Packaged`), `efficiencyPercent` (`0..100`), `efficiencyBasis` (`MashExtraction`, `IntoFermenter`) и опциональные ручные цели. |
| `calculationPolicyId` | string (UUID)? | Необязательный (`!= Guid.Empty`). Политика расчётов, из которой берётся `InitialEfficiencyPercent` (`PolicyDefault`), если `targets.efficiencyPercent` не задан. |
| `ingredients` | array | Обязательный (допускается `[]`, до `500` элементов) список [RecipeIngredientInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeIngredientInput.cs). `amount > 0`, `unit` (`g`, `ml`, `each`; для `each` целое число), `stage` (`Mash`, `Boil`, `Whirlpool`, `Fermentation`, `Packaging`, `WaterTreatment`, `Other`). |
| `steps` | array? | Необязательный (до `500` элементов) список [RecipeStepInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeStepInput.cs). Иерархия по `clientKey` / `parentStepClientKey` ациклична; `ingredientClientKey` ссылается на ингредиент и используется для определения времени кипячения/вирпула хмеля (собственная `DurationSeconds` приоритетна, при её отсутствии `parent.DurationSeconds - RelativeOffsetSeconds` при `RelativeOffsetSeconds <= parent.DurationSeconds`, иначе шаг пропускается до следующего пригодного либо фиксируется `MissingHopBoilTime`/`MissingHopWhirlpoolTime`; при отсутствии `RelativeOffsetSeconds` наследуется длительность родителя). |
| `kettleLossMl` | decimal? | Необязательный, `>= 0` мл. |
| `preBoilVolumeMl` | decimal? | Необязательный, `> 0` мл (если не задан и `targetVolumeBasis == "PreBoil"`, используется `targetVolumeMl`). |
| `boilGravitySg` | decimal? | Необязательный, `1.00001..1.25` SG. |
| `boilGravityBrix` | decimal? | Необязательный, `0.01..85` °Brix. |
| `yeastApparentAttenuationPercent` | decimal? | Необязательный, `0..110` %. |
| `ibuMethod` | string | Необязательный, по умолчанию `"Tinseth"` (`Tinseth`, `Rager`). |

**Доверенный контекст и побочные эффекты:**
Требует аутентифицированного пользователя (`actor.UserId != Guid.Empty`). Запрос строго read-only: не создаёт и не изменяет записи в БД.

**Ошибки:**
- `AuthenticationRequired`: пользователь не аутентифицирован.
- `InvalidRequest`: неверные значения полей, циклы шагов, `DeclaredIngredientKind` противоречит каноническому `Kind`, неизвестные ключи связей или некорректный `IbuMethod`.
- `NotFound`: не найден или неактивен указанный `CanonicalIngredientId`, не найден `BeerStyleId` или не найден `CalculationPolicyId`.

**Успешный ответ:**
[RecipePreviewResult](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipePreviewResult.cs):
- `Status` (`Success`, `Partial`, `Unavailable`): при отсутствии `TargetVolumeMl` или сбраживаемых без хмеля возвращает `Unavailable` с явными `MissingInputs` без исключений и домыслов; `0%` эффективность не вызывает ошибку и помечается в `MissingInputs`.
- `Summary` (`RecipeSummaryData?`): рассчитанные OG (SG/°Brix/°Plato), IBU, цвет (MCU/SRM/EBC), FG, ABV, калорийность.
- `BeerStyle` (`RecipeBeerStyle?`) и `StyleComparison` (`RecipeStyleComparison?` по `OgBrix`, `FgBrix`, `AbvPercent`, `Ibu`, `ColorEbc` со статусами `InRange`, `BelowRange`, `AboveRange`, `Unknown`).
- `Ingredients` (`RecipePreviewIngredientResolution[]` с флагом `RequiresCanonicalMapping`), `SkippedFromCalculation` (например, сухое охмеление или сырьё без массовой/плотностной конверсии), `Formulas`, `Assumptions` (включая `Derived` для `ml -> g` и `PolicyDefault`), `MissingInputs`, `Warnings`, `ReadyToSave` (`bool`), `SaveReadinessIssues` (`string[]`).

**Пример вызова:**
```json
{
  "name": "Czech Pilsner Draft",
  "beerStyleId": "00000007-0000-0000-0000-000000000001",
  "targets": {
    "targetVolumeMl": 20000,
    "targetVolumeBasis": "IntoFermenter",
    "efficiencyPercent": 75,
    "efficiencyBasis": "IntoFermenter"
  },
  "ingredients": [
    {
      "clientKey": "malt-1",
      "canonicalIngredientId": "71fe8bd8-792c-ef34-8b1e-398a6e562d5e",
      "originalName": "Pilsner Malt",
      "amount": 4500,
      "unit": "g",
      "position": 0,
      "stage": "Mash",
      "extractPercent": 80,
      "extractBasis": "DryBasis",
      "moisturePercent": 4,
      "colorEbc": 3.5
    }
  ],
  "preBoilVolumeMl": 23000,
  "yeastApparentAttenuationPercent": 78
}
```

---

## recipe_create

**Область:** recipes. **Когда вызывать:** пользователь подтверждает сохранение нового согласованного рецепта.

**Application:**
[IRecipeCommands.CreateRecipeAsync](../../../server/src/BrewBotApp.Application/Recipes/Commands/IRecipeCommands.cs)
принимает [CreateRecipeCommand](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/CreateRecipeCommand.cs)
и `CancellationToken`; возвращает `CommandResult<CreateRecipeResult>`.

**Проектное описание для модели:**
«Создать новый сохранённый рецепт текущего пользователя с первой принятой ревизией (`RevisionNumber = 1`), составом ингредиентов и иерархическими шагами. Операция идемпотентна по `idempotencyKey`, не создаёт план варки и не резервирует склад».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный, trimmed непустой, без `\0`, UTF-8 `<= 256` байт. |
| `name` | string | Обязательный, trimmed `1..200` символов, без `\0`. |
| `ingredients` | array | Обязательный, `1..500` элементов [RecipeIngredientInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeIngredientInput.cs). |
| `visibility` | string | Необязательный, по умолчанию `"Private"` (`Private`, `Unlisted`, `Public`). |
| `beerStyleId` | string (UUID)? | Необязательный (`!= Guid.Empty`). Должен существовать и быть активным. |
| `targets` | object? | Необязательный [RecipeTargetsInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeTargetsInput.cs). Парные инварианты `(TargetVolumeMl != null) == (TargetVolumeBasis != null)` и `(EfficiencyPercent != null) == (EfficiencyBasis != null)`. |
| `calculationPolicyId` | string (UUID)? | Необязательный (`!= Guid.Empty`). |
| `source` | object? | Необязательный [RecipeSourceInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeSourceInput.cs); по умолчанию `sourceKind = "Manual"`. `sourceRawJson` проверяется на валидный JSON. |
| `steps` | array? | Необязательный, `0..500` элементов [RecipeStepInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeStepInput.cs) (без циклов и висячих ссылок). |
| `internalNotes` | string? | Необязательный, trimmed `<= 4000`, пробельная строка нормализуется в `null`. |
| `publicNotes` | string? | Необязательный, trimmed `<= 4000`, пробельная строка нормализуется в `null`. |

**Доверенный контекст и побочные эффекты:**
Требует активного аутентифицированного пользователя. В одной транзакции переводит `recipe` `Proposed -> Saved`, создаёт первую принятую `recipe_version`, `recipe_ingredient`, `recipe_step`, а также `domain_operation` и `domain_audit` (`ConcurrencyVersion = 1`). Планы и складские остатки не затрагиваются.

**Ошибки:**
- `AuthenticationRequired`: пустой контекст пользователя.
- `PermissionDenied`: отсутствует право на доменные мутации (`IApplicationActorContext.CanMutateDomain == false`, `Field = null`).
- `InvalidRequest`: нарушение правил валидации/схемы (в т.ч. дробное количество при `unit = "each"`, отсутствие `extractBasis` при заданном `extractPercent`, невалидный JSON в `sourceRawJson`, цикл в шагах, несовпадение `IngredientKind` с каноническим типом).
- `NotFound`: пользователь не найден, либо не найден/неактивен `BeerStyleId` или `CanonicalIngredientId`, либо не найден `CalculationPolicyId`.
- `Conflict`: пользователь архивирован (`UserId`) или повторно использован `IdempotencyKey` с другим payload (`IdempotencyKey`).
- `InvalidData`: повреждена запись идемпотентности при replay.

**Успешный ответ:**
[CreateRecipeResult](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/CreateRecipeResult.cs):
`OperationId`, `Recipe` ([RecipeDetails](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeDetails.cs), включая `Recipe.ConcurrencyVersion = 1` и `Version.RevisionNumber = 1`), `CommittedAt`, `WasReplayed`.

**Пример вызова:**
```json
{
  "idempotencyKey": "rec-create-20261208-01",
  "name": "House Pilsner",
  "visibility": "Private",
  "ingredients": [
    {
      "clientKey": "m1",
      "originalName": "Pilsner Malt",
      "amount": 4500,
      "unit": "g",
      "position": 0,
      "stage": "Mash",
      "ingredientKind": "Malt"
    }
  ]
}
```

---

## recipe_create_revision

**Область:** recipes. **Когда вызывать:** пользователь изменяет ингредиенты, количества, технологические шаги или расчётные цели существующего активного рецепта.

**Application:**
[IRecipeCommands.CreateRecipeRevisionAsync](../../../server/src/BrewBotApp.Application/Recipes/Commands/IRecipeCommands.cs)
принимает [CreateRecipeRevisionCommand](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/CreateRecipeRevisionCommand.cs)
и `CancellationToken`; возвращает `CommandResult<CreateRecipeRevisionResult>`.

**Проектное описание для модели:**
«Создать новую принятую ревизию сохранённого активного рецепта с полным новым составом ингредиентов и шагов, сохраняя предыдущие ревизии неизменными и не затрагивая существующие планы варки. Требует `expectedConcurrencyVersion` и `idempotencyKey`».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный, trimmed непустой, UTF-8 `<= 256` байт. |
| `recipeId` | string (UUID) | Обязательный (`!= Guid.Empty`). |
| `expectedConcurrencyVersion` | long | Обязательный (`>= 1`). |
| `ingredients` | array | Обязательный (`1..500` элементов) полный новый список ингредиентов ревизии. |
| `nameSnapshot` | string? | Необязательный, trimmed `1..200`. Если `null`, используется текущее `Recipe.Name`. |
| `beerStyleId` | patch\<UUID?\> | Необязательный patch (`Unchanged` наследует стиль текущей ревизии; `Set` требует активный стиль; `Clear` сбрасывает в `null`). |
| `targets` | object? | Необязательный [RecipeTargetsInput](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/RecipeTargetsInput.cs). Заменяет цели новой ревизии целиком. |
| `calculationPolicyId` | patch\<UUID?\> | Необязательный patch (`Unchanged` наследует политику текущей ревизии). |
| `source` | patch\<object\> | Необязательный patch (`Unchanged` наследует источник и `SourceRaw` текущей ревизии; `Clear`/`null` запрещён). |
| `steps` | array? | Необязательный, `0..500` элементов полного нового набора шагов ревизии. |

**Доверенный контекст и побочные эффекты:**
Создаёт новую `recipe_version` (`RevisionNumber = max + 1`, `ParentVersionId = прежняя CurrentVersionId`), переводит указатель `recipe.current_version_id`, увеличивает `recipe.concurrency_version` на `+1`, пишет `domain_operation` и `domain_audit`. Предыдущие ревизии и существующие `brew_plan` не изменяются.

**Ошибки:**
- `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest`, `NotFound` (`RecipeId`, `BeerStyleId`, `CalculationPolicyId`, `CanonicalIngredientId`), `Conflict` (`UserId` если пользователь архивирован, `RecipeId` если рецепт архивирован, `ExpectedConcurrencyVersion` при устаревшей версии, `IdempotencyKey` при несовпадении hash), `InvalidData`.

**Успешный ответ:**
[CreateRecipeRevisionResult](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/CreateRecipeRevisionResult.cs):
`OperationId`, `Recipe` (`RecipeDetails` новой ревизии), `CommittedAt`, `WasReplayed`.

**Пример вызова:**
```json
{
  "idempotencyKey": "rec-rev-20261208-01",
  "recipeId": "00000006-0000-0000-0000-000000000001",
  "expectedConcurrencyVersion": 1,
  "nameSnapshot": "House Pilsner (Late Hop)",
  "ingredients": [
    {
      "originalName": "Pilsner Malt",
      "amount": 4800,
      "unit": "g",
      "position": 0,
      "stage": "Mash",
      "ingredientKind": "Malt"
    }
  ]
}
```

---

## recipe_update_metadata

**Область:** recipes. **Когда вызывать:** пользователь меняет название, видимость (`Private`/`Unlisted`/`Public`), внутренние/публичные заметки, стиль пива или метаданные источника рецепта без ручного редактирования состава и шагов.

**Application:**
[IRecipeCommands.UpdateRecipeMetadataAsync](../../../server/src/BrewBotApp.Application/Recipes/Commands/IRecipeCommands.cs)
принимает [UpdateRecipeMetadataCommand](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/UpdateRecipeMetadataCommand.cs)
и `CancellationToken`; возвращает `CommandResult<UpdateRecipeMetadataResult>`.

**Проектное описание для модели:**
«Частично обновить метаданные активного рецепта (`name`, `visibility`, `internalNotes`, `publicNotes`, `beerStyleId`, `source`). Изменение только корневых полей обновляет `recipe` на месте (`CreatedNewRevision = false`); изменение `beerStyleId` или `source` сохраняет неизменяемость истории, автоматически клонируя текущую версию, ингредиенты и шаги в новую ревизию (`CreatedNewRevision = true`)».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный, trimmed непустой, UTF-8 `<= 256` байт. |
| `recipeId` | string (UUID) | Обязательный (`!= Guid.Empty`). |
| `expectedConcurrencyVersion` | long | Обязательный (`>= 1`). |
| `name` | patch\<string\> | Необязательный patch (`Clear` и пустая строка запрещены; при задании `1..200` символов). |
| `visibility` | patch\<string\> | Необязательный patch (`Private`, `Unlisted`, `Public`; `Clear` запрещён). |
| `internalNotes` | patch\<string?\> | Необязательный patch (`Clear` сбрасывает в `null`; `Set` требует непустой trimmed `<= 4000`). |
| `publicNotes` | patch\<string?\> | Необязательный patch (`Clear` сбрасывает в `null`; `Set` требует непустой trimmed `<= 4000`). |
| `beerStyleId` | patch\<UUID?\> | Необязательный patch (`Set` требует активный стиль; `Clear` сбрасывает стиль в новой ревизии). |
| `source` | patch\<object\> | Необязательный patch (`Clear`/`null` запрещён; валидирует `RecipeSourceInput` и вызывает создание новой ревизии). |

Должен быть указан хотя бы один из patch-полей (`Name`, `Visibility`, `InternalNotes`, `PublicNotes`, `BeerStyleId`, `Source`).

**Доверенный контекст и побочные эффекты:**
Требует владения активным сохранённым рецептом и совпадения `ExpectedConcurrencyVersion`. Всегда продвигает `ConcurrencyVersion` на `+1`, пишет `domain_operation` и `domain_audit`. Если затронуты `BeerStyleId` или `Source`, создаёт новую неизменяемую `recipe_version` с полной копией ингредиентов и шагов, не изменяя прошлые ревизии и существующие планы.

**Ошибки:**
- `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (включая полностью пустой набор патчей), `NotFound`, `Conflict` (`UserId` если пользователь архивирован, `RecipeId` если рецепт архивирован, устаревший `ExpectedConcurrencyVersion`, конфликт `IdempotencyKey`), `InvalidData`.

**Успешный ответ:**
[UpdateRecipeMetadataResult](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/UpdateRecipeMetadataResult.cs):
`OperationId`, `Recipe` (`RecipeDetails`), `CreatedNewRevision` (`bool`), `CommittedAt`, `WasReplayed`.

**Пример вызова:**
```json
{
  "idempotencyKey": "rec-meta-20261208-01",
  "recipeId": "00000006-0000-0000-0000-000000000001",
  "expectedConcurrencyVersion": 1,
  "visibility": { "isSpecified": true, "value": "Unlisted" },
  "publicNotes": { "isSpecified": true, "value": "Crisp seasonal lager." }
}
```

---

## recipe_archive

**Область:** recipes. **Когда вызывать:** пользователь просит убрать рецепт в архив с сохранением всех прошлых версий и планов варки.

**Application:**
[IRecipeCommands.ArchiveRecipeAsync](../../../server/src/BrewBotApp.Application/Recipes/Commands/IRecipeCommands.cs)
принимает [ArchiveRecipeCommand](../../../server/src/BrewBotApp.Application/Recipes/Models/Commands/ArchiveRecipeCommand.cs)
и `CancellationToken`; возвращает `CommandResult<ArchiveRecipeResult>`.

**Проектное описание для модели:**
«Архивировать активный сохранённый рецепт текущего владельца без удаления его ревизий и без изменения связанных планов варки. Требует `expectedConcurrencyVersion` и `idempotencyKey`».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный, trimmed непустой, UTF-8 `<= 256` байт. |
| `recipeId` | string (UUID) | Обязательный (`!= Guid.Empty`). |
| `expectedConcurrencyVersion` | long | Обязательный (`>= 1`). |

**Доверенный контекст и побочные эффекты:**
Проставляет `recipe.archived_at`, обновляет `updated_at`, увеличивает `concurrency_version` на `+1`, подсчитывает число связанных планов владельца (`LinkedBrewPlanCount`), записывает `domain_operation` и `domain_audit`. Повторная архивация другим `idempotencyKey` возвращает `Conflict("RecipeId")`.

**Ошибки:**
- `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest`, `NotFound` (`RecipeId` не найден или чужой / `State != "Saved"`), `Conflict` (`UserId` если пользователь архивирован, рецепт уже архивирован `RecipeId`, конфликт `ExpectedConcurrencyVersion`, конфликт `IdempotencyKey`), `InvalidData`.

**Успешный ответ:**
[ArchiveRecipeResult](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/ArchiveRecipeResult.cs):
`OperationId`, `RecipeId`, `Name`, `ArchivedAt`, `ConcurrencyVersion`, `LinkedBrewPlanCount`, `CommittedAt`, `WasReplayed`.

**Пример вызова:**
```json
{
  "idempotencyKey": "rec-archive-20261208-01",
  "recipeId": "00000006-0000-0000-0000-000000000001",
  "expectedConcurrencyVersion": 2
}
```
