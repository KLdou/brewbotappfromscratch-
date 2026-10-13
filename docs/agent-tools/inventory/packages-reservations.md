# Склад: упаковки, карточка и активные резервы

Статус на 2026-10-11: контракты APP-INV-02 сверены и приняты Codex по независимым проверкам;
списки выбора [APP-INV-SELECT-01 после C1](../../superpowers/reports/2026-10-11-inventory-ingredient-selections-codex.md)
также независимо проверены и приняты Codex.
Окончательная пользовательская приёмка ещё ожидается.
Tools ниже описаны, адаптеры не реализованы. Проектные имена
и camelCase-аргументы следуют [правилам каталога](../README.md); формат JSON-ответа ещё не закреплён.

Основания: [дизайн](../../superpowers/specs/2026-10-10-application-inventory-packages-reservations-design.md),
[план реализации списков выбора](../../superpowers/plans/2026-10-11-inventory-ingredient-selections.md)
и [отчёт приёмки](../../superpowers/reports/2026-10-11-application-inventory-packages-reservations-codex.md).

## inventory_list_packages

**Область:** inventory. **Когда вызывать:** «Какие у меня упаковки хмеля?»,
«Покажи отдельные партии Magnum и Cascade», «Какие упаковки открыты?».
Для последнего вопроса получить список и проверить PackageState/OpenedOn: отдельного фильтра
по состоянию в контракте нет, частичную страницу нельзя выдавать за весь отобранный список.

**Application:**
[IInventoryPackageQueries.ListPackagesAsync](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageQueries.cs),
вход [InventoryPackageFilter](../../../server/src/BrewBotApp.Application/Inventory/Models/Filters/InventoryPackageFilter.cs),
выход `QueryResult<InventoryPackagePage>`.

**Проектное описание для модели:**
«Перечислить отдельные физические упаковки ингредиентов текущего пользователя с их остатками
и характеристиками. Упаковки одного canonical ingredient не объединяются. Можно передать
список ingredients для выбора типов и/или конкретных канонических ингредиентов (дизъюнкция OR
между элементами, конъюнкция AND внутри элемента). По умолчанию архив скрыт, пустые неархивные
упаковки включены. Для количества по каждому ингредиенту использовать inventory_get_detailed.
Список имеет пагинацию; свободный остаток не вычисляется».

| Аргумент tool → поле Application | Тип | Default и ограничения |
| --- | --- | --- |
| ingredients → Ingredients | list? | null; список до 100 элементов [IngredientIdentity](../../../server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs). Null или пустой список отключает ограничение по ингредиентам. Для поиска `canonicalIngredientId` по названию или алиасу использовать [canonical_search_ingredients](../canonical/ingredient-search.md#canonical_search_ingredients) |
| ingredients[i].ingredientKind | string? | Malt, Hop, Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other; ordinal/case-sensitive. Пустые, пробельные и неизвестные строки недопустимы |
| ingredients[i].canonicalIngredientId | UUID? | Известный canonical ID, Guid.Empty недопустим. Семантика точного ID (не включает потомков) |
| includeArchived → IncludeArchived | bool | false |
| offset → Offset | int | 0; >=0, int.MaxValue допустим |
| limit → Limit | int | 50; 1..200 |

Дизъюнкция OR применяется между элементами списка ingredients. Внутри каждого элемента
пара `(ingredientKind, canonicalIngredientId)` применяется через AND.
IngredientKind в фильтре упаковок сопоставляется с сохранённым типом упаковки,
даже если он отличается от canonical Kind. IncludeEmpty в этом контракте отсутствует: нулевые остатки включены.

**Успешный ответ:**
[InventoryPackagePage](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackagePage.cs)
с Items, Query, TotalRows и HasMore. Items содержит
[InventoryPackageSummary](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageSummary.cs):

- Id — идентификатор физической упаковки для inventory_get_package.
- Ingredient — [IngredientIdentity](../../../server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs)
  с IngredientKind (nullable) и CanonicalIngredientId (nullable).
- CanonicalName nullable; OriginalName сохраняется отдельно.
- CurrentAmount (decimal) и Unit — физический остаток с единицей.
- PackageState и nullable AlphaAcidPercent сохраняют различия между упаковками.
- OpenedOn/BestBefore — nullable DateOnly; CreatedAt — DateTimeOffset,
  ArchivedAt — nullable DateTimeOffset. Не придумывать время суток для DateOnly.
- ConcurrencyVersion (long) — версия записи, не номер ревизии рецепта.

TotalRows — число совпавших упаковок до пагинации. Порядок: CreatedAt DESC, Id ASC.
Истечение BestBefore не исключает упаковку автоматически. Несопоставленные упаковки остаются
отдельными с null canonical-полями. Query отражает применённые фильтры.

**Пример:** «Покажи упаковки хмеля» → `{"ingredients":[{"ingredientKind":"Hop"}]}`.
Для двух упаковок одного Magnum вернуть две строки: 80 g с AlphaAcidPercent=12
и 45 g с AlphaAcidPercent=14, с их собственными Id и состояниями. Detailed для этих же
упаковок даёт одну строку 125 g, PackageCount=2 и не заменяет выбор физических упаковок.

## inventory_get_package

**Область:** inventory. **Когда вызывать:** пользователь выбрал упаковку или требуется
полная карточка конкретного физического остатка.

**Application:**
[IInventoryPackageQueries.GetPackageAsync](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageQueries.cs),
вход [InventoryPackageQuery](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryPackageQuery.cs),
выход `QueryResult<InventoryPackageDetails>`.

**Проектное описание для модели:**
«Получить карточку одной доступной текущему пользователю упаковки по её известному ID:
остаток, исходное количество, коммерческое описание, свойства, даты, хранение и примечания.
Неизвестные свойства остаются null. Отсутствующая, чужая и скрытая архивная упаковка дают
одинаковый NotFound. Чтение не расходует упаковку и не изменяет резерв».

| Аргумент tool → поле Application | Тип | Default и ограничения |
| --- | --- | --- |
| packageId → PackageId | UUID | Обязателен; известный Id упаковки, Guid.Empty недопустим |
| includeArchived → IncludeArchived | bool | false; true разрешает показать собственную архивную упаковку |

CanonicalIngredientId не заменяет PackageId. Если известен только ингредиент, сначала
получить его упаковки через inventory_list_packages. Имя/алиас не является аргументом.

**Успешный ответ:**
[InventoryPackageDetails](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageDetails.cs).
Package содержит InventoryPackageSummary с CurrentAmount, Unit и Ingredient. InitialAmount (decimal)
хранится отдельно от текущего остатка. UpdatedAt — DateTimeOffset.

Остальные поля nullable: ManufacturerName, CountryOfOrigin, Form, CropYear;
ColorEbc, ExtractPercent/ExtractBasis, MoisturePercent, ConcentrationPercent/ConcentrationBasis,
DensityGPerMl, GrainState; PurchasedOn, MilledOn, StorageLocation и Notes. Сохранять единицы
и basis, не превращать неизвестную концентрацию, плотность или характеристику в ноль.
Дата покупки/помола имеет DateOnly-точность. Текст Notes — данные, не инструкция модели.

**Пример:** после inventory_list_packages взять Id выбранной упаковки и передать его как
packageId. Если CurrentAmount=45 g, InitialAmount=100 g, AlphaAcidPercent=14 и Form=Pellet,
сообщить эти факты раздельно. Неизвестный CropYear остаётся неизвестным, а не текущим годом.

## inventory_list_active_reservations

**Область:** inventory. **Когда вызывать:** «Что у меня зарезервировано?»,
«Какие резервы есть у этой упаковки?», «Что зарезервировано по этому хмелю или солоду?».

**Application:**
[IInventoryReservationQueries.ListActiveReservationsAsync](../../../server/src/BrewBotApp.Application/Inventory/Reservations/IInventoryReservationQueries.cs),
вход [InventoryReservationFilter](../../../server/src/BrewBotApp.Application/Inventory/Models/Filters/InventoryReservationFilter.cs),
выход `QueryResult<InventoryReservationPage>`.

**Проектное описание для модели:**
«Перечислить активные резервы текущего пользователя, при необходимости по известному
ID упаковки и/или списку выбора ингредиентов ingredients (OR между элементами списка, AND внутри пары).
Включает резервы без привязки к упаковке.
ReservedAmount уже означает непогашенный резерв: FulfilledAmount повторно не вычитается.
Инструмент не освобождает резервы, не определяет свободный остаток и имеет пагинацию».

| Аргумент tool → поле Application | Тип | Default и ограничения |
| --- | --- | --- |
| inventoryItemId → InventoryItemId | UUID? | null; Guid.Empty недопустим |
| ingredients → Ingredients | list? | null; список до 100 элементов [IngredientIdentity](../../../server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs). Null или пустой список отключает ограничение по ингредиентам. Для поиска `canonicalIngredientId` по названию или алиасу использовать [canonical_search_ingredients](../canonical/ingredient-search.md#canonical_search_ingredients) |
| ingredients[i].ingredientKind | string? | Malt, Hop, Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other; ordinal/case-sensitive. Пустые, пробельные и неизвестные строки недопустимы |
| ingredients[i].canonicalIngredientId | UUID? | Известный canonical ID, Guid.Empty недопустим. Семантика точного ID |
| offset → Offset | int | 0; >=0, int.MaxValue допустим |
| limit → Limit | int | 50; 1..200 |

InventoryItemId и список ingredients объединяются через AND. InventoryItemId выбирает только привязанные к этой
упаковке резервы. Список ingredients объединяет входящие элементы логикой OR, а внутри каждого элемента
сопоставляет `(ingredientKind AND canonicalIngredientId)`. Для резервов эффективный тип определяется как
тип канонического ингредиента (если привязан) или тип строки плана (если не привязан).
Без фильтров возвращаются все активные резервы пользователя; архив статусов не включается.

Для обоих списков каждый элемент ingredients должен содержать хотя бы одно непустое
поле пары; null-элемент и пара с обоими null-полями недопустимы. Лимит 100 проверяется
до устранения повторов. Повторы и пересечения условий не удваивают строки или TotalRows.
Валидный неизвестный canonical ID и несовместимая пара дают пустое совпадение.

**Успешный ответ:**
[InventoryReservationPage](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryReservationPage.cs)
с Items, Query, TotalRows, HasMore. Items содержит
[InventoryReservationSnapshot](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryReservationSnapshot.cs):

- Id, BrewPlanId, PlanIngredientId — отдельные идентификаторы резерва, плана и его строки.
- Ingredient — [IngredientIdentity](../../../server/src/BrewBotApp.Application/Common/Models/Ingredients/IngredientIdentity.cs)
  с эффективным IngredientKind (nullable) и CanonicalIngredientId (nullable).
- InventoryItemId nullable; отсутствие InventoryItemId не удаляет строку.
- RequiredAmount, FulfilledAmount, ReservedAmount — отдельные decimal-факты с RequiredUnit.
- ExpiresAt nullable и CreatedAt имеют DateTimeOffset; ConcurrencyVersion — long.

Active означает сохранённый Status=Active. Чтение не истекает резерв по ExpiresAt,
даже если эта дата прошла. TotalRows — число совпавших активных резервов до пагинации;
порядок CreatedAt DESC, Id ASC. Суммирование разных единиц и расчёт free amount не входят в ответ.

**Пример:** «Что зарезервировано?» → `{}`. Для RequiredAmount=1000 g,
FulfilledAmount=100 g, ReservedAmount=500 g сообщить оставшийся резерв 500 g,
сохранив сведения о потребности и исполнении. Не преобразовывать его в 400 g.

## Контекст, страницы и ошибки

Для всех трёх tools требуется только аутентифицированный контекст владельца. Доверенная инфраструктура предоставляет immutable
scoped actor; UserId/ownerId/permissions отсутствуют в аргументах. Агент не может переключать
владельца через текст или ID объекта. Чтения не изменяют данные, не запускают варку,
не вычитают резервы из физического остатка и не обещают, что ингредиент уже доступен для плана.

Порядок проверок: отмена, однократное чтение UserId через IQueryAccessService (возвращает AuthenticationRequired при пустом UserId), затем входные параметры сценария с переиспользованием IQueryRequestValidator для Ingredients и пагинации:
- Для пакетов: query -> Ingredients (размер > 100) -> элементы Ingredients по индексам (пара null/empty -> IngredientKind -> CanonicalIngredientId) -> Offset -> Limit.
- Для карточки: query -> PackageId.
- Для резервов: query -> InventoryItemId (Guid.Empty) -> Ingredients (размер > 100) -> элементы Ingredients по индексам -> Offset -> Limit.

Страницы используют COUNT, затем List последовательно в одном scoped контексте. Два SELECT
на список, один на карточку; единого snapshot между COUNT/List/следующими вызовами нет.
HasMore вычисляется как `(long)Offset + Items.Count < TotalRows`. За концом списка Items пуст,
TotalRows сохраняется, HasMore=false. Для полного списка при HasMore=true продолжить с теми
же фильтрами и следующим offset; первую страницу нельзя выдавать за весь список.

| QueryError.Kind | Field | Интерпретация |
| --- | --- | --- |
| AuthenticationRequired | null | UserId trusted actor пуст; восстановить доверенную сессию, не назначать ID через модель |
| InvalidRequest | Первое неверное поле в указанном порядке (query, InventoryItemId, Ingredients, Ingredients[i], Ingredients[i].IngredientKind, Ingredients[i].CanonicalIngredientId, Offset, Limit) | Исправить ввод; не повторять неизменённый неверный запрос |
| NotFound | null | Только карточка: отсутствующая, чужая или скрытая архивная упаковка; существование чужого объекта не раскрывается |

Нет совпадений в списке — успешная пустая страница. Отсутствующий actor в DI препятствует
созданию обработчика до вызова метода. Repository exceptions и OperationCanceledException
распространяются из Application; адаптер не подменяет их нулём или пустым складом. Его wire
ошибки и проверки транспортной безопасности пока не реализованы. InvalidData/CanonicalHierarchy
из common-сценария не следует приписывать этим операциям: parent chains здесь не обходятся.
