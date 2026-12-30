# Склад: общие и подробные остатки

Статус на 2026-10-11: Application реализован и независимо проверен Codex в APP-INV-01;
списки выбора [APP-INV-SELECT-01 после C1](../../superpowers/reports/2026-10-11-inventory-ingredient-selections-codex.md)
также независимо проверены и приняты Codex.
Окончательная пользовательская приёмка фичи ожидается.

На 2026-12-30 в [офлайн-пилоте](../README.md) проверен `inventory_get_detailed`.
Подключения к Telegram и реальной модели нет.

Основание: [принятый дизайн Application](../../superpowers/specs/2026-10-10-application-inventory-queries-design.md),
[план реализации списков выбора](../../superpowers/plans/2026-10-11-inventory-ingredient-selections.md)
и [отчёт приёмки](../../superpowers/reports/2026-10-10-application-inventory-queries-codex.md).
Карточки соответствуют папкам Inventory/Models/Queries, Inventory/Models/Results и
Inventory/Models/Filters; общая идентичность ингредиента находится в Common/Models/Ingredients.

## Выбор инструмента

| Вопрос | Tool | Фильтр |
| --- | --- | --- |
| «Что у меня есть на складе?», «Перечисли все ингредиенты» | inventory_get_common | Все типы, без предметных фильтров |
| «Сколько у меня хмеля?» | inventory_get_detailed | ingredients: [{ ingredientKind: "Hop" }] |
| «Сколько солода и хмеля?» | inventory_get_detailed | ingredients: [{ ingredientKind: "Malt" }, { ingredientKind: "Hop" }] |
| «Сколько дрожжей?» | inventory_get_detailed | ingredients: [{ ingredientKind: "Yeast" }] |
| «Сколько Magnum?» | inventory_get_detailed | ingredients: [{ canonicalIngredientId: <Magnum-Id> }] (ID получается через [canonical_search_ingredients](../canonical/ingredient-search.md#canonical_search_ingredients)) |
| «Покажи весь склад подробно» | inventory_get_detailed | ingredients: null или [] |

Common используется только для общего списка всего склада по иерархии категорий. Detailed допустим как для
ограниченной области (один или несколько типов/ингредиентов), так и для полного подробного списка. Для разрешения
текстового названия или алиаса ингредиента в точный `canonicalIngredientId` предварительно вызывается
[canonical_search_ingredients](../canonical/ingredient-search.md#canonical_search_ingredients). Ни один инструмент не показывает
отдельные mapped упаковки с их характеристиками: detailed агрегирует их по ингредиенту и единице.

## inventory_get_common

**Область:** inventory. **Когда вызывать:** пользователь просит общий обзор всех ингредиентов.

**Application:**
[IInventoryQueries.GetCommonAsync](../../../server/src/BrewBotApp.Application/Inventory/Queries/IInventoryQueries.cs)
принимает [InventoryCommonQuery](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryCommonQuery.cs)
и CancellationToken; возвращает
`QueryResult<InventoryCommonPage>`.

**Проектное описание для модели:**
«Получить физические остатки всех типов ингредиентов текущего пользователя, сгруппированные
по верхней родительской группе внутри типа и единице измерения. Использовать для общего
обзора всего склада. Для одного типа, конкретного ингредиента, набора ингредиентов или полного подробного списка
вызывать inventory_get_detailed. Резервы не вычитаются; ответ может содержать несколько страниц».

**Аргументы:** includeArchived=false, includeEmpty=false, offset=0, limit=50. Их типы,
валидация и соответствие DTO описаны ниже. Предметные фильтры не экспонируются этим tool:
контракт `InventoryCommonQuery` намеренно не содержит селекторов ингредиентов.

**Успешный ответ:** `Value.Items` в [InventoryCommonPage](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryCommonPage.cs) содержит
[InventoryCommonBalance](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryCommonBalance.cs).

| Поле Application | Тип | Значение |
| --- | --- | --- |
| RootIngredient | [IngredientIdentity](../../../server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs) | Доменная ссылка: IngredientKind (string?, тип ингредиента) и CanonicalIngredientId (Guid?, верхний узел фактической иерархии внутри типа; null для несопоставленных остатков) |
| RootName | string? | Имя верхнего узла; null для несопоставленных остатков |
| Unit | string | Каноническая единица: g, ml или each |
| Amount | decimal | Сумма CurrentAmount группы в указанной единице |
| PackageCount | long | Число включённых физических упаковок группы |
| IsUnmapped | bool | true для группы упаковок без сопоставления с canonical ingredient |

Для цепочки «Базовый солод → Pilsner → разновидность» результат относится к «Базовый солод».
Узел без parent является собственной верхней группой. Названия категорий не выводятся из
названий ингредиентов. Несопоставленные остатки группируются отдельно внутри типа и единицы;
это не доказательство общей идентичности ингредиентов. Служебное название такой группы задаёт
адаптер, сохраняя RootIngredient.CanonicalIngredientId/RootName=null и IsUnmapped=true.

**Пример:** «Что у меня есть на складе?» → аргументы `{}`. Если на складе Pilsner 1000 g
и 500 g, Pale Ale 200 g под тем же верхним узлом «Базовый солод» и Caramel 300 g под другим,
common возвращает «Базовый солод»: 1700 g, PackageCount=3; «Карамельный солод»: 300 g,
PackageCount=1. Это пример данных, а не фиксированные названия словаря.

## inventory_get_detailed

**Область:** inventory. **Когда вызывать:** пользователь спрашивает количество одного или нескольких типов,
конкретных ингредиентов или просит полный подробный список.

**Application:**
[IInventoryQueries.GetDetailedAsync](../../../server/src/BrewBotApp.Application/Inventory/Queries/IInventoryQueries.cs)
принимает [InventoryDetailedQuery](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryDetailedQuery.cs)
и CancellationToken; возвращает
`QueryResult<InventoryDetailedPage>`.

**Проектное описание для модели:**
«Получить физические остатки ингредиентов текущего пользователя. Упаковки сопоставленного
ингредиента объединяются по canonical ingredient и единице; несопоставленные упаковки
возвращаются отдельно. Можно передать список выбора ingredients (дизъюнкция OR между элементами,
конъюнкция AND внутри каждого элемента) или опустить его для получения всех ингредиентов.
Резервы не вычитаются. Для полного списка прочитать все страницы; индивидуальные свойства
упаковок этим инструментом не возвращаются».

**Аргументы:** ingredients=null (список до 100 элементов [IngredientIdentity](../../../server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs); для разрешения названий или алиасов в `canonicalIngredientId` вызывается [canonical_search_ingredients](../canonical/ingredient-search.md#canonical_search_ingredients)),
includeArchived=false, includeEmpty=false, offset=0, limit=50. Отсутствие или пустота списка ingredients означает
подробный список всего склада. Элементы списка объединяются логикой OR. Внутри каждого элемента
пара `(ingredientKind, canonicalIngredientId)` объединяется логикой AND.

Null-элемент или пара с обоими null-полями недопустимы. Лимит 100 проверяется до
устранения повторов; повторные и пересекающиеся условия не удваивают строки, суммы
или PackageCount. Валидный неизвестный ID и несовместимая пара дают пустое совпадение.

**Успешный ответ:** `Value.Items` в [InventoryDetailedPage](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryDetailedPage.cs) содержит
[InventoryIngredientBalance](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryIngredientBalance.cs).

| Поле Application | Тип | Значение |
| --- | --- | --- |
| Ingredient | [IngredientIdentity](../../../server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs) | Доменная ссылка: IngredientKind (string?, канонический или сохранённый тип) и CanonicalIngredientId (Guid?, заполнен у сопоставленной строки) |
| InventoryItemId | Guid? | Заполнен только у несопоставленной упаковки |
| Name | string | Canonical.Name у сопоставленной строки, OriginalName у несопоставленной |
| Unit | string | Каноническая единица: g, ml или each |
| Amount | decimal | Сумма физического CurrentAmount строки в указанной единице |
| PackageCount | long | Число включённых физических упаковок строки |

Ровно один из двух ID (CanonicalIngredientId или InventoryItemId) заполнен. Сопоставленные упаковки группируются по CanonicalIngredientId
и Unit. Несопоставленные — по InventoryItemId и Unit: совпадение имён не объединяет их.
Объединённые mapped упаковки могут иметь разные характеристики; их общая масса не доказывает
взаимозаменяемость для расчёта рецепта. Для выбора конкретной упаковки нужен отдельный сценарий.

**Примеры:**

- «Сколько хмеля?» → `{"ingredients":[{"ingredientKind":"Hop"}]}`. Две упаковки одного Magnum с остатками
  80 g и 45 g дают одну строку Magnum: Amount=125, Unit=g, PackageCount=2.
- «Сколько хмеля и солода?» → `{"ingredients":[{"ingredientKind":"Hop"},{"ingredientKind":"Malt"}]}`.
  Возвращаются все остатки хмеля и солода.
- «Сколько Magnum?» → `{"ingredients":[{"canonicalIngredientId":"11111111-1111-4111-8111-111111111111"}]}`,
  только если этот примерный ID уже подтверждён доверенным словарным результатом.
- «Покажи весь склад подробно» → `{}`. Вернуть все ингредиенты с остатком каждого,
  продолжая пагинацию при HasMore=true.

## Общие аргументы и контекст

Здесь lowerCamelCase обозначает проектные аргументы tool; PascalCase — поля Application DTO.
Адаптер должен явно сохранять это соответствие.

| Аргумент tool → поле Application | Тип | Default и ограничения |
| --- | --- | --- |
| ingredients → Ingredients | list? | Только detailed; null или пустой список отключает фильтр. Максимум 100 элементов. Каждый элемент содержит хотя бы одно из полей ingredientKind или canonicalIngredientId |
| ingredients[i].ingredientKind | string? | Допустимы Malt, Hop, Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other; ordinal/case-sensitive. Пустые, пробельные и неизвестные строки недопустимы |
| ingredients[i].canonicalIngredientId | UUID? | Известный canonical ID, Guid.Empty недопустим. Семантика точного ID (не включает потомков) |
| includeArchived → IncludeArchived | bool | false; true включает архивные упаковки |
| includeEmpty → IncludeEmpty | bool | false; true включает нулевые остатки |
| offset → Offset | int | 0; >=0, включая int.MaxValue |
| limit → Limit | int | 50; от 1 до 200 включительно |

По умолчанию читаются неархивные упаковки с CurrentAmount>0. Неактивный canonical ingredient
не скрывает имеющийся stock. CancellationToken передаёт host; агент его не назначает.
UserId, ownerId и permissions не входят в аргументы. Доверенный scoped actor уже установлен
до вызова, требуется только аутентифицированный контекст владельца. Ни чтение, ни смена фильтров не меняют этого пользователя.
Операции не изменяют склад, не резервируют его и не запускают варку.

## Интерпретация результата и пагинация

[QueryResult<T>](../../../server/src/BrewBotApp.Application/Common/Queries/QueryResult.cs) содержит
IsSuccess и либо Value, либо Error. Это описание Application-результата, а не окончательная
JSON-схема AI-провайдера. Адаптер обязан сохранять различие успеха и ошибки.

Value — [InventoryCommonPage](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryCommonPage.cs)
или [InventoryDetailedPage](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryDetailedPage.cs):
Items, Query с фактически применёнными фильтрами, TotalRows и HasMore. TotalRows — число
строк выбранного представления после группировки до пагинации, а не число упаковок или
общая масса. Суммы и PackageCount вычисляются до пагинации.

Если HasMore=true, текущая страница не является полным списком. Для полного ответа сохранить
фильтры и запросить следующую страницу с offset=предыдущий offset+Items.Count. Складывать
страничные массы без учёта состава и единиц нельзя. Пустой склад и offset за концом дают
успешную пустую страницу; за концом сохраняется TotalRows, HasMore=false.

Общий порядок common: RootIngredient.IngredientKind, RootName,
RootIngredient.CanonicalIngredientId, Unit; detailed: Ingredient.IngredientKind, Name,
Ingredient.CanonicalIngredientId, InventoryItemId, Unit. Строковые сравнения ordinal, null первым.
UUID разрешают совпадения. Это живые чтения: склад между вызовами может измениться,
единого snapshot или cursor гарантии нет.

Amount — физический остаток, включая зарезервированную часть. Он не равен доступному
для варки остатку; ReservedAmount и FreeAmount эти tools не возвращают. g, ml и each
сохраняются раздельно. Адаптер может форматировать g как kg для ответа пользователю,
сохраняя исходное значение и единицу; неизвестное значение не превращается в ноль.

## Ошибки и отмена

Порядок Application: проверить отмену, прочитать trusted UserId один раз через IQueryAccessService
(возвращает AuthenticationRequired при пустом UserId), затем проверить
query, размер списка Ingredients (>100), элементы Ingredients в порядке индексов
(пара null/empty -> IngredientKind -> CanonicalIngredientId), Offset и Limit.
При отказе репозитории не вызываются. Наличие чужих упаковок не проверяется и не раскрывается.
IQueryRequestValidator переиспользуется для пагинации и снимка Ingredients; query проверяет сам сценарий.

| QueryError.Kind | Field | Интерпретация для агента |
| --- | --- | --- |
| AuthenticationRequired | null | Trusted actor содержит пустой UserId; не предлагать модели назначить ID, требуется восстановление доверенной сессии |
| InvalidRequest | query, Ingredients, Ingredients[i], Ingredients[i].IngredientKind, Ingredients[i].CanonicalIngredientId, Offset или Limit | Исправить указанный ввод; не повторять тот же неверный вызов |
| InvalidData | CanonicalHierarchy | Только common: в используемой цепочке цикл, отсутствующий предок или переход между типами; не выдавать частичные суммы и не исправлять словарь чтением |

Повреждённые неиспользуемые ветви не блокируют common. Detailed не обходит parent-цепочки.
Если host вообще не предоставил IApplicationActorContext, разрешение handler через DI
отказывает до вызова метода; это не успешный вызов tool с AuthenticationRequired.
Отсутствие строк — успешный пустой результат, не NotFound. Ошибки репозитория и
OperationCanceledException распространяются из Application: их будущий транспортный формат
ещё не закреплён. Адаптер не должен подменять их нулевыми остатками или раскрывать SQL,
credentials и внутренние исключения. Документация не объявляет эти adapter gates выполненными.
