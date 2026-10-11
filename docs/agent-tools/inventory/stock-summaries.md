# Склад: общие и подробные остатки

Статус на 2026-10-11: Application реализован и независимо проверен Codex в APP-INV-01;
окончательная пользовательская приёмка фичи ожидается. Ни один из описанных tools пока
не зарегистрирован и не реализован. Названия и JSON-аргументы — проект адаптера.

Основание: [принятый дизайн Application](../../superpowers/specs/2026-10-10-application-inventory-queries-design.md)
и [отчёт приёмки](../../superpowers/reports/2026-10-10-application-inventory-queries-codex.md).
Карточки приведены в соответствие с текущей структурой контрактов Application (папки Models/Queries, Models/Results, Models/Filters).

## Выбор инструмента

| Вопрос | Tool | Фильтр |
| --- | --- | --- |
| «Что у меня есть на складе?», «Перечисли все ингредиенты» | inventory_get_common | Все типы, без предметных фильтров |
| «Сколько у меня хмеля?» | inventory_get_detailed | ingredientKind: Hop |
| «Сколько солода?» | inventory_get_detailed | ingredientKind: Malt |
| «Сколько дрожжей?» | inventory_get_detailed | ingredientKind: Yeast |
| «Сколько Magnum?» | inventory_get_detailed | Уже разрешённый canonicalIngredientId |
| «Покажи весь склад подробно» | inventory_get_detailed | Оба предметных фильтра отсутствуют |

Common используется только для общего списка всего склада. Detailed допустим как для
ограниченной области, так и для полного подробного списка. Ни один инструмент не показывает
отдельные mapped упаковки с их характеристиками: detailed агрегирует их по ингредиенту и единице.

## inventory_get_common

**Область:** inventory. **Когда вызывать:** пользователь просит общий обзор всех ингредиентов.

**Application:**
[IInventoryQueries.GetCommonAsync](../../../server/src/BrewBotApp.Application/Inventory/Queries/IInventoryQueries.cs)
принимает [InventorySummaryQuery](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventorySummaryQuery.cs)
и CancellationToken; возвращает
`QueryResult<InventorySummaryPage<InventoryCommonBalance>>`.

**Проектное описание для модели:**
«Получить физические остатки всех типов ингредиентов текущего пользователя, сгруппированные
по верхней родительской группе внутри типа и единице измерения. Использовать для общего
обзора всего склада. Для одного типа, конкретного ингредиента или полного подробного списка
вызывать inventory_get_detailed. Резервы не вычитаются; ответ может содержать несколько страниц».

**Аргументы:** includeArchived=false, includeEmpty=false, offset=0, limit=50. Их типы,
валидация и соответствие DTO описаны ниже. IngredientKind и CanonicalIngredientId не
экспонируются этим tool: адаптер передаёт оба как null. Прямой Application-вызов common
с любым ненулевым предметным фильтром возвращает InvalidRequest до чтения данных.

**Успешный ответ:** `Value.Items` содержит
[InventoryCommonBalance](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryCommonBalance.cs).

| Поле Application | Тип | Значение |
| --- | --- | --- |
| IngredientKind | string? | Тип ингредиента; null остаётся неизвестным типом |
| RootIngredientId | Guid? | Верхний узел фактической иерархии внутри типа; null для несопоставленных остатков |
| RootName | string? | Имя верхнего узла; null для несопоставленных остатков |
| Unit | string | Каноническая единица: g, ml или each |
| Amount | decimal | Сумма CurrentAmount группы в указанной единице |
| PackageCount | long | Число включённых физических упаковок группы |
| IsUnmapped | bool | true для группы упаковок без сопоставления с canonical ingredient |

Для цепочки «Базовый солод → Pilsner → разновидность» результат относится к «Базовый солод».
Узел без parent является собственной верхней группой. Названия категорий не выводятся из
названий ингредиентов. Несопоставленные остатки группируются отдельно внутри типа и единицы;
это не доказательство общей идентичности ингредиентов. Служебное название такой группы задаёт
адаптер, сохраняя RootIngredientId/RootName=null и IsUnmapped=true.

**Пример:** «Что у меня есть на складе?» → аргументы `{}`. Если на складе Pilsner 1000 g
и 500 g, Pale Ale 200 g под тем же верхним узлом «Базовый солод» и Caramel 300 g под другим,
common возвращает «Базовый солод»: 1700 g, PackageCount=3; «Карамельный солод»: 300 g,
PackageCount=1. Это пример данных, а не фиксированные названия словаря.

## inventory_get_detailed

**Область:** inventory. **Когда вызывать:** пользователь спрашивает количество одного типа,
конкретного ингредиента или просит полный подробный список.

**Application:**
[IInventoryQueries.GetDetailedAsync](../../../server/src/BrewBotApp.Application/Inventory/Queries/IInventoryQueries.cs)
принимает [InventorySummaryQuery](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventorySummaryQuery.cs)
и CancellationToken; возвращает
`QueryResult<InventorySummaryPage<InventoryIngredientBalance>>`.

**Проектное описание для модели:**
«Получить физические остатки ингредиентов текущего пользователя. Упаковки сопоставленного
ингредиента объединяются по canonical ingredient и единице; несопоставленные упаковки
возвращаются отдельно. Можно выбрать тип, известный canonical ID или получить все типы.
Резервы не вычитаются. Для полного списка прочитать все страницы; индивидуальные свойства
упаковок этим инструментом не возвращаются».

**Аргументы:** ingredientKind=null, canonicalIngredientId=null, includeArchived=false,
includeEmpty=false, offset=0, limit=50. Отсутствие обоих предметных фильтров означает
подробный список всего склада. Два заданных предметных фильтра применяются через AND.

**Успешный ответ:** `Value.Items` содержит
[InventoryIngredientBalance](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryIngredientBalance.cs).

| Поле Application | Тип | Значение |
| --- | --- | --- |
| CanonicalIngredientId | Guid? | Заполнен у сопоставленной строки |
| InventoryItemId | Guid? | Заполнен только у несопоставленной упаковки |
| Name | string | Canonical.Name у сопоставленной строки, OriginalName у несопоставленной |
| IngredientKind | string? | Canonical.Kind у сопоставленной строки, сохранённый тип упаковки у несопоставленной |
| Unit | string | Каноническая единица: g, ml или each |
| Amount | decimal | Сумма физического CurrentAmount строки в указанной единице |
| PackageCount | long | Число включённых физических упаковок строки |

Ровно один из двух ID заполнен. Сопоставленные упаковки группируются по CanonicalIngredientId
и Unit. Несопоставленные — по InventoryItemId и Unit: совпадение имён не объединяет их.
Объединённые mapped упаковки могут иметь разные характеристики; их общая масса не доказывает
взаимозаменяемость для расчёта рецепта. Для выбора конкретной упаковки нужен отдельный сценарий.

**Примеры:**

- «Сколько хмеля?» → `{"ingredientKind":"Hop"}`. Две упаковки одного Magnum с остатками
  80 g и 45 g дают одну строку Magnum: Amount=125, Unit=g, PackageCount=2.
- «Сколько Magnum?» → `{"canonicalIngredientId":"11111111-1111-4111-8111-111111111111"}`,
  только если этот примерный ID уже подтверждён доверенным словарным результатом. Имя/алиас
  не является аргументом; поиск по имени ещё не реализован. Неоднозначность требует выбора,
  агент не выдумывает ID и не подменяет поиск выгрузкой чужих данных.
- «Покажи весь склад подробно» → `{}`. Вернуть все ингредиенты с остатком каждого,
  продолжая пагинацию при HasMore=true.

## Общие аргументы и контекст

Здесь lowerCamelCase обозначает проектные аргументы tool; PascalCase — существующие поля
InventorySummaryQuery. Адаптер должен явно сохранять это соответствие.

| Аргумент tool → поле Application | Тип | Default и ограничения |
| --- | --- | --- |
| ingredientKind → IngredientKind | string? | Только detailed; null отключает фильтр. Допустимы Malt, Hop, Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other; ordinal/case-sensitive. Пустые, пробельные и неизвестные строки недопустимы |
| canonicalIngredientId → CanonicalIngredientId | UUID? | Только detailed; null отключает фильтр, Guid.Empty недопустим. Передаётся известный ID, а не имя |
| includeArchived → IncludeArchived | bool | false; true включает архивные упаковки |
| includeEmpty → IncludeEmpty | bool | false; true включает нулевые остатки |
| offset → Offset | int | 0; >=0, включая int.MaxValue |
| limit → Limit | int | 50; от 1 до 200 включительно |

По умолчанию читаются неархивные упаковки с CurrentAmount>0. Неактивный canonical ingredient
не скрывает имеющийся stock. CancellationToken передаёт host; агент его не назначает.
UserId, ownerId и permissions не входят в аргументы. Доверенный scoped actor уже установлен
до вызова, требуется InventoryRead. Ни чтение, ни смена фильтров не меняют этого пользователя.
Операции не изменяют склад, не резервируют его и не запускают варку.

## Интерпретация результата и пагинация

[QueryResult<T>](../../../server/src/BrewBotApp.Application/Common/Queries/QueryResult.cs) содержит
IsSuccess и либо Value, либо Error. Это описание Application-результата, а не окончательная
JSON-схема AI-провайдера. Адаптер обязан сохранять различие успеха и ошибки.

Value — [InventorySummaryPage<T>](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventorySummaryPage.cs):
Items, Query с фактически применёнными фильтрами, TotalRows и HasMore. TotalRows — число
строк выбранного представления после группировки до пагинации, а не число упаковок или
общая масса. Суммы и PackageCount вычисляются до пагинации.

Если HasMore=true, текущая страница не является полным списком. Для полного ответа сохранить
фильтры и запросить следующую страницу с offset=предыдущий offset+Items.Count. Складывать
страничные массы без учёта состава и единиц нельзя. Пустой склад и offset за концом дают
успешную пустую страницу; за концом сохраняется TotalRows, HasMore=false.

Общий порядок common: Kind, RootName, RootIngredientId, Unit; detailed: Kind, Name,
CanonicalIngredientId, InventoryItemId, Unit. Строковые сравнения ordinal, null первым.
UUID разрешают совпадения. Это живые чтения: склад между вызовами может измениться,
единого snapshot или cursor гарантии нет.

Amount — физический остаток, включая зарезервированную часть. Он не равен доступному
для варки остатку; ReservedAmount и FreeAmount эти tools не возвращают. g, ml и each
сохраняются раздельно. Адаптер может форматировать g как kg для ответа пользователю,
сохраняя исходное значение и единицу; неизвестное значение не превращается в ноль.

## Ошибки и отмена

Порядок Application: проверить отмену, прочитать trusted UserId один раз, проверить
InventoryRead, затем query, IngredientKind, CanonicalIngredientId, Offset и Limit.
При отказе репозитории не вызываются. Common отвергает предметные фильтры на шаге
соответствующего поля. Наличие чужих упаковок не проверяется и не раскрывается.

| QueryError.Kind | Field | Интерпретация для агента |
| --- | --- | --- |
| AuthenticationRequired | null | Trusted actor содержит пустой UserId; не предлагать модели назначить ID, требуется восстановление доверенной сессии |
| PermissionDenied | null | Нет InventoryRead; отказ в доступе, а не пустой склад |
| InvalidRequest | query, IngredientKind, CanonicalIngredientId, Offset или Limit | Исправить указанный ввод; не повторять тот же неверный вызов |
| InvalidData | CanonicalHierarchy | В используемой common-цепочке цикл, отсутствующий предок или переход между типами; не выдавать частичные суммы и не исправлять словарь чтением |

Повреждённые неиспользуемые ветви не блокируют common. Detailed не обходит parent-цепочки.
Если host вообще не предоставил IApplicationActorContext, разрешение handler через DI
отказывает до вызова метода; это не успешный вызов tool с AuthenticationRequired.
Отсутствие строк — успешный пустой результат, не NotFound. Ошибки репозитория и
OperationCanceledException распространяются из Application: их будущий транспортный формат
ещё не закреплён. Адаптер не должен подменять их нулевыми остатками или раскрывать SQL,
credentials и внутренние исключения. Документация не объявляет эти adapter gates выполненными.
