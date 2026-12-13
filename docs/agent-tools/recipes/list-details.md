# Рецепты: просмотр списка и деталей версий

Статус на 2026-10-13: Application (`IRecipeQueries`) и Infrastructure (`RecipeRepository`) прошли независимую приёмку Codex и GET-проверки на настоящем PostgreSQL. Карточки описывают будущие AI-инструменты; runtime-адаптеры ещё не реализованы. Доказательства: [отчёт приёмки](../../superpowers/reports/2026-10-13-recipe-read-queries-acceptance-codex.md).

Основание: [принятый дизайн Application](../../superpowers/specs/2026-10-12-recipe-read-queries-design.md),
[первоначальный план реализации](../../superpowers/plans/2026-10-12-recipe-read-queries.md),
[план коррекции C1](../../superpowers/plans/2026-10-12-recipe-read-queries-correction-1.md),
[план коррекции C2](../../superpowers/plans/2026-10-13-recipe-read-queries-correction-2.md).
Контракты находятся в каталоге `server/src/BrewBotApp.Application/Recipes/`.

## Выбор инструмента

| Вопрос | Tool | Назначение |
| --- | --- | --- |
| «Покажи мои рецепты», «Найди рецепт Pilsner» | recipe_list | Постраничный список рецептов текущего владельца с фильтрацией по имени и архивации |
| «Покажи состав рецепта X», «Какие шаги в Pilsner?» | recipe_get_version | Полные детали выбранной (по умолчанию текущей принятой) версии рецепта (параметры, стиль, источник, ингредиенты, шаги) |

Инструменты чтения рецептов строго изолированы доверенным идентификатором владельца (`UserId`)
из контекста выполнения (`IApplicationActorContext.UserId`). Инструменты никогда не принимают `userId`
в аргументах, возвращают только рецепты владельца при любом Visibility (включая Public), не возвращают
непринятые версии-кандидаты (`AcceptedAt == null`) и не выполняют модификаций данных.
Отдельный сценарий листинга истории версий исключён архитектурным решением; доступ к конкретным
ревизиям выполняется по идентификатору версии.

---

## recipe_list

**Область:** recipes. **Когда вызывать:** требуется получить список рецептов пользователя, найти рецепт
по части названия или отобразить портфолио сохранённых рецептов владельца.

**Application:**
[IRecipeQueries.ListRecipesAsync](../../../server/src/BrewBotApp.Application/Recipes/Queries/IRecipeQueries.cs)
принимает [RecipeListQuery](../../../server/src/BrewBotApp.Application/Recipes/Models/Queries/RecipeListQuery.cs)
и `CancellationToken`; возвращает `QueryResult<RecipePage>`. Отмена через `CancellationToken`
порождает `OperationCanceledException` (не преобразуется в бизнес-ошибку).

**Проектное описание для модели:**
«Получить постраничный список сохранённых рецептов текущего пользователя с фильтрацией по названию
и статусу архивации. Возвращает краткие карточки со сводкой текущей принятой версии (стиль, OG, ABV, IBU).
Для получения полного состава ингредиентов и технологических шагов используйте recipe_get_version».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `text` | string? | Необязательный, по умолчанию `null`. Подстрока для поиска в названии рецепта (без учёта регистра, до 200 символов после trim, без `'\0'`). Пробельная строка нормализуется в `null`. Пробелы по краям удаляются. Спецсимволы `%`, `_`, `!`, `\` экранируются буквально (поиск по литералам). |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. Если `false`, возвращаются только активные рецепты (`ArchivedAt == null`). Если `true`, включаются также архивированные. |
| `offset` | int | Необязательный, по умолчанию 0. Смещение для пагинации (`offset >= 0`). |
| `limit` | int | Необязательный, по умолчанию 50. Количество строк на страницу (от 1 до 200). |

**Доверенный контекст:**
Вызов требует аутентифицированного контекста пользователя. Чтение рецептов владельца не требует дискреционных разрешений.
Аргументы не принимают `userId`, `actor` или произвольный SQL.

**Ошибки:**
- `AuthenticationRequired`: пользователь не аутентифицирован (`actor.UserId == Guid.Empty`).
- `InvalidRequest`: некорректные параметры (`offset < 0`, `limit < 1` или `limit > 200`, `text` содержит `'\0'` или `text.Length > 200` после trim).
- `InvalidData`: у одного из рецептов, попавших в материализованную страницу, повреждён указатель текущей версии (версия отсутствует, принадлежит чужому рецепту или не имеет отметки `AcceptedAt`). Ошибка не генерируется строками за пределами текущей страницы.

**Сортировка:**
`UpdatedAt DESC`, затем `RecipeId ASC` (детерминированный тай-брейкер).

**Успешный ответ:**
Объект [RecipePage](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipePage.cs) содержит:
- `Items`: список карточек [RecipeSummary](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeSummary.cs).
- `Query`: нормализованный применённый объект [RecipeListQuery](../../../server/src/BrewBotApp.Application/Recipes/Models/Queries/RecipeListQuery.cs).
- `TotalRows`: общее количество подходящих сохранённых рецептов владельца (`int`).
- `HasMore`: признак наличия следующих страниц (`(long)Offset + Items.Count < TotalRows`).

Каждый элемент [RecipeSummary](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeSummary.cs) содержит:
- `RecipeId`: уникальный идентификатор рецепта (`Guid`).
- `Name`: название рецепта (`string`).
- `Visibility`: уровень видимости (`string`: допустимые значения по схеме `Private`, `Unlisted`, `Public`).
- `CreatedAt`: метка создания аудита (`DateTimeOffset`).
- `UpdatedAt`: метка обновления аудита (`DateTimeOffset`).
- `ArchivedAt`: метка времени архивации (`DateTimeOffset?`, `null` если активен).
- `CurrentVersion`: краткая информация о версии [RecipeVersionSummary](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeVersionSummary.cs):
  - `VersionId`: идентификатор версии (`Guid`).
  - `RecipeId`: идентификатор рецепта (`Guid`).
  - `RevisionNumber`: номер ревизии (`int`, `>= 1`).
  - `NameSnapshot`: снимок названия версии (`string`).
  - `ParentVersionId`: идентификатор родительской версии (`Guid?`, `null` для начальной версии).
  - `CreatedAt`: дата создания версии (`DateTimeOffset`).
  - `AcceptedAt`: дата принятия версии (`DateTimeOffset`).
  - `BeerStyle`: профиль стиля [RecipeBeerStyle?](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeBeerStyle.cs) (`BeerStyleId`, `Standard`, `StandardVersion`, `DatasetRevision`, `Code`, `Name`) или `null`.
  - `Targets`: целевые показатели [RecipeTargets](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeTargets.cs):
    - `TargetVolumeMl`: объём в миллилитрах (`decimal?`, `>= 0`).
    - `TargetVolumeBasis`: база объёма (`string?`: `PreBoil`, `PostBoil`, `IntoFermenter`, `Packaged`). Согласован с `TargetVolumeMl`: оба null либо оба non-null.
    - `TargetOgBrix`: начальная плотность в °Brix (`decimal?`, `0..100`).
    - `TargetFgBrix`: конечная плотность в °Brix (`decimal?`, `<= 100`).
    - `TargetAbvPercent`: алкоголь по объёму в % (`decimal?`, `0..100`).
    - `TargetIbu`: расчетная горечь в IBU (`decimal?`, `>= 0`).
    - `TargetColorEbc`: цвет в EBC (`decimal?`, `>= 0`).
    - `EfficiencyPercent`: эффективность варки в % (`decimal?`, `0..100`).
    - `EfficiencyBasis`: база эффективности (`string?`: `MashExtraction`, `IntoFermenter`). Согласован с `EfficiencyPercent`: оба null либо оба non-null.
  - `CalculationPolicyId`: идентификатор политики расчётов (`Guid?`).

**Пример вызова:**
```json
{
  "text": "Pilsner",
  "includeArchived": false,
  "offset": 0,
  "limit": 10
}
```

---

## recipe_get_version

**Область:** recipes. **Когда вызывать:** требуется получить полную спецификацию версии рецепта
(целевые параметры, профиль стиля пива, происхождение рецепта, упорядоченные ингредиенты и шаги варки).

**Application:**
[IRecipeQueries.GetVersionAsync](../../../server/src/BrewBotApp.Application/Recipes/Queries/IRecipeQueries.cs)
принимает [RecipeVersionQuery](../../../server/src/BrewBotApp.Application/Recipes/Models/Queries/RecipeVersionQuery.cs)
и `CancellationToken`; возвращает `QueryResult<RecipeDetails>`. Отмена через `CancellationToken`
порождает `OperationCanceledException` (не преобразуется в бизнес-ошибку).

**Проектное описание для модели:**
«Получить полные данные принятой версии рецепта по идентификатору рецепта и опциональному идентификатору версии.
Возвращает метаданные рецепта, указатель текущей версии, сводку выбранной версии, данные источника,
упорядоченный список ингредиентов и технологические шаги. Если идентификатор версии не указан,
загружается текущая принятая версия. Непринятые кандидаты и чужие рецепты возвращают ошибку NotFound».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `recipeId` | string (UUID) | Обязательный. Идентификатор рецепта (`Guid`, не `Guid.Empty`). |
| `versionId` | string (UUID)? | Необязательный, по умолчанию `null`. Идентификатор конкретной принятой версии. Если `null`, загружается текущая принятая версия (`CurrentVersionId`). Не допускается пустой GUID `00000000-0000-0000-0000-000000000000`. |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. Если `false`, поиск архивированного рецепта вернёт `NotFound`. |

**Доверенный контекст:**
Вызов требует аутентифицированного контекста пользователя. Чтение рецептов владельца не требует дискреционных разрешений.
Запрос строго привязан к доверенному владельцу `actor.UserId`.

**Ошибки:**
- `AuthenticationRequired`: пользователь не аутентифицирован.
- `InvalidRequest`: некорректный аргумент (`recipeId == Guid.Empty` или `versionId == Guid.Empty`).
- `NotFound`: рецепт не найден у текущего владельца, находится в состоянии `State != "Saved"` (например, `Proposed`), архивирован при `includeArchived == false`, либо запрошенная версия отсутствует, принадлежит другому рецепту/владельцу или является непринятым кандидатом (`AcceptedAt == null`).
- `InvalidData`: у рецепта повреждён указатель текущей версии (`CurrentVersionId`), даже если был передан явный `versionId`.

**Сортировка коллекций:**
- `Ingredients`: `Position ASC, Id ASC` (детерминированная сортировка).
- `Steps`: `ParentStepId.HasValue ASC` (корневые шаги первыми), затем `ParentStepId ASC`, `Position ASC`, `Id ASC`.

**Успешный ответ:**
Объект [RecipeDetails](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeDetails.cs) содержит:
- `Recipe`: [RecipeMetadata](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeMetadata.cs):
  - `RecipeId`: идентификатор рецепта (`Guid`).
  - `Name`: текущее название рецепта (`string`).
  - `Visibility`: уровень видимости (`string`: `Private`, `Unlisted`, `Public`).
  - `CreatedAt`: дата создания рецепта (`DateTimeOffset`).
  - `UpdatedAt`: дата обновления рецепта (`DateTimeOffset`).
  - `ArchivedAt`: дата архивации (`DateTimeOffset?`, `null` если активен).
  - `InternalNotes`: приватные внутренние заметки владельца (`string?`).
  - `PublicNotes`: публичные заметки к рецепту (`string?`).
  - `CopiedFromRecipeId`: идентификатор исходного рецепта при копировании (`Guid?`).
  - `ConcurrencyVersion`: версия оптимистической конкуренции корня рецепта (`long`, `>= 1`; передаётся как `expectedConcurrencyVersion` в команды изменения/архивации).
- `CurrentVersionId`: идентификатор текущей принятой версии рецепта (`Guid`).
- `IsCurrent`: признак того, что выбранная версия является текущей принятой (`bool`).
- `Version`: [RecipeVersionSummary](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeVersionSummary.cs) (полная сводка выбранной версии, включая стиль `RecipeBeerStyle?` и целевые показатели `RecipeTargets`).

Цели возвращаются как сохранённые значения выбранной версии; при чтении они не пересчитываются.
Nullable-значения сохраняют неизвестность: `null` не заменяется нулём, свойствами текущего склада
или каноническими значениями по умолчанию. Метаданные `Recipe` относятся к текущему корню рецепта,
а `Version`, `Source`, `Ingredients` и `Steps` — к выбранной принятой версии.

- `Source`: [RecipeSource](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeSource.cs):
  - `SourceKind`: тип источника (`string`, например "Manual", "BeerXML").
  - `SourceUrl`: URL источника (`string?`).
  - `SourceName`: наименование источника (`string?`).
  - `SourceAuthor`: автор источника (`string?`).
  - `SourceFormat`: формат источника (`string?`).
- `Ingredients`: упорядоченный список [RecipeIngredient](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeIngredient.cs):
  - `IngredientId`: идентификатор строки ингредиента (`Guid`).
  - `Identity`: объект `IngredientIdentity`:
    - `IngredientKind`: эффективный тип ингредиента (`string?`). При наличии связи с каноническим ингредиентом (`CanonicalIngredientId != null`) берётся тип из канонического справочника (`CanonicalIngredient.Kind`), иначе объявленный тип `DeclaredIngredientKind`.
    - `CanonicalIngredientId`: идентификатор связанного канонического ингредиента (`Guid?`, `null` если ингредиент не сопоставлен).
  - `DeclaredIngredientKind`: объявленный в рецепте тип ингредиента (`string?`, допустимые значения схемы: `Malt`, `Hop`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, `Other`, либо `null`).
  - `CanonicalName`: наименование ингредиента из канонического справочника на момент чтения (`string?`, `null` для несопоставленных).
  - `OriginalName`: оригинальное снимочное наименование ингредиента в рецепте (`string`).
  - `Amount`: количество (`decimal`, точность до 6 десятичных знаков, `> 0`).
  - `Unit`: единица измерения (`string`: `g`, `ml`, `each`). Для `each` количество является целым числом.
  - `Position`: порядковый номер (`int`, `>= 0`). Допускает одинаковые значения среди ингредиентов (тай-брейкер по `Id ASC`).
  - `Stage`: стадия внесения (`string`: `Mash`, `Boil`, `Whirlpool`, `Fermentation`, `Packaging`, `WaterTreatment`, `Other`).
  - `Notes`: технологические примечания (`string?`).
  - Технологические характеристики (все опциональные):
    - `ManufacturerName`: производитель (`string?`).
    - `CountryOfOrigin`: страна происхождения (`string?`).
    - `Form`: форма сырья (`string?`, например "Grain", "Pellet").
    - `CropYear`: год урожая (`int?`, `>= 1900`).
    - `AlphaAcidPercent`: содержание альфа-кислоты в % (`decimal?`, `0..100`).
    - `ColorEbc`: цветность в EBC (`decimal?`, `>= 0`).
    - `ExtractPercent`: экстрактивность в % (`decimal?`, `0..100`).
    - `ExtractBasis`: база экстракта (`string?`: `AsIs`, `DryBasis`, `Unknown`).
    - `MoisturePercent`: влажность в % (`decimal?`, `0..100`).
    - `ConcentrationPercent`: концентрация в % (`decimal?`, `0..100`).
    - `ConcentrationBasis`: база концентрации (`string?`: `MassFraction`, `VolumeFraction`, `Unknown`).
    - `DensityGPerMl`: плотность в г/мл (`decimal?`, `> 0`).
    - `GrainState`: состояние зерна (`string?`: `Whole`, `Milled`).
- `Steps`: упорядоченный список [RecipeStep](../../../server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeStep.cs):
  - `StepId`: идентификатор технологического шага (`Guid`).
  - `ParentStepId`: идентификатор родительского шага для иерархических пауз (`Guid?`, `null` для корневых шагов).
  - `IngredientId`: идентификатор привязанного ингредиента этой же версии (`Guid?`, например для задачи хмеля).
  - `Kind`: допустимый тип шага по схеме базы данных (`string`: `Action`, `Timed`, `Wait`, `Measurement`, `Heating`, `Fermentation`). Конкретные фазы варки (Mash, Rest, Boil) указываются в имени и описании шага.
  - `Position`: позиция шага среди сиблингов (`int`, `>= 0`).
  - `Name`: наименование шага (`string`).
  - `Description`: подробное описание (`string?`).
  - `DurationSeconds`: длительность в секундах (`int?`, `>= 0`).
  - `RelativeOffsetSeconds`: смещение в секундах относительно начала родительской операции (`int?`, `>= 0`).
  - `TemperatureMinC`, `TemperatureMaxC`: температурный диапазон в °C (`decimal?`, `>= -273.15`, `min <= max`).
  - `PhMin`, `PhMax`: диапазон pH (`decimal?`, `0..14`, `min <= max`).
  - `ExpectedMeasurement`: ожидаемый тип замера (`string?`: `Density`, `PH`, `Temperature`, `Volume`, `Other`).

**Пример вызова:**
```json
{
  "recipeId": "00000006-0000-0000-0000-000000000001",
  "versionId": null,
  "includeArchived": false
}
```
