# Упаковки с истёкшим или приближающимся сроком, открытые и смолотые (`inventory_list_freshness_alerts`)

Описание проектного (будущего) tool-контракта для чтения упаковок на складе владельца, требующих внимания по сроку годности, состоянию вскрытия или помола (`INV-14`).

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IInventoryFreshnessQueries.ListFreshnessAlertsAsync`). Модульные тесты и целевые PostgreSQL `GET`-проверки (`inventory.freshness`) пройдены с явным `AsOfDate`. Проверка `user_settings.time_zone` на живой PostgreSQL-БД ожидает обновления профиля фикстур `GET`-тестов (до тех пор покрыта модульными и репозиторными тестами). Runtime AI/API-адаптер ещё не реализован; сценарий описан как будущий tool.

## inventory_list_freshness_alerts

- **Область:** Склад (`Inventory`)
- **Application-метод:** [`IInventoryFreshnessQueries.ListFreshnessAlertsAsync`](../../../server/src/BrewBotApp.Application/Inventory/Freshness/IInventoryFreshnessQueries.cs)
- **Вход:** [`InventoryFreshnessQuery`](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryFreshnessQuery.cs)
- **Результат:** `Task<QueryResult<`[`InventoryFreshnessPage`](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryFreshnessPage.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из доверенного серверного контекста `IQueryAccessService.CheckAccess`; tool и запрос никогда не принимают и не переопределяют `UserId`.
- При `UserId == Guid.Empty` возвращается `QueryFailureKind.AuthenticationRequired`.
- Запрос строго read-only (`AsNoTracking`), не изменяет склад и не удаляет просроченные упаковки.

### Когда вызывать

Вызывать при вопросах о просроченных упаковках, приближающихся сроках годности (`BestBefore`), уже вскрытых упаковках (`PackageState == "Open"`) или смолотом солоде (`GrainState == "Milled"`), чтобы показать фактические даты и возраст в днях без выдуманных лимитов хранения.

### Входные параметры (`InventoryFreshnessQuery`)

| Поле | Тип | По умолчанию | Правила валидации |
| --- | --- | --- | --- |
| `Ingredients` | `IReadOnlyList<IngredientIdentity>?` | `null` | До `50` элементов; каждый элемент должен указывать `IngredientKind`, `CanonicalIngredientId` или оба. |
| `AsOfDate` | `DateOnly?` | `null` | При `null` вычисляется текущая локальная дата владельца по `UserSettings.TimeZone` (с fallback на UTC). |
| `ExpiringWithinDays` | `int` | `30` | В `[0, 3650]`. Граничная дата `ExpiringCutoffDate = min(AsOfDate + ExpiringWithinDays, DateOnly.MaxValue)`. |
| `IncludeExpired` | `bool` | `true` | Включает упаковки с `BestBefore < AsOfDate`. |
| `IncludeExpiringSoon` | `bool` | `true` | Включает упаковки с `AsOfDate <= BestBefore <= ExpiringCutoffDate`. |
| `IncludeOpen` | `bool` | `true` | Включает упаковки с `PackageState == "Open"`. |
| `IncludeMilled` | `bool` | `true` | Включает упаковки с `GrainState == "Milled"`. |
| `IncludeEmpty` | `bool` | `false` | По умолчанию исключает пустые (`CurrentAmount == 0`). |
| `IncludeArchived` | `bool` | `false` | По умолчанию исключает архивные (`ArchivedAt != null`). |
| `Offset` | `int` | `0` | `>= 0`. |
| `Limit` | `int` | `50` | В `[1, 200]`. |

Если все четыре флага категорий (`IncludeExpired`, `IncludeExpiringSoon`, `IncludeOpen`, `IncludeMilled`) равны `false`, возвращается `QueryFailureKind.InvalidRequest` (`Field = "query"`).

### Смысл результата (`InventoryFreshnessPage` и `InventoryFreshnessAlertItem`)

- Возвращает применённые `AsOfDate`, `ExpiringWithinDays`, страницу элементов `Items`, `TotalRows` и `HasMore`.
- Сортировка детерминированная по срочности: `Expired` (0) -> `ExpiringSoon` (1) -> `Open` (2) -> `Milled` (3), далее `BestBefore ASC` (null в конце), `OpenedOn ASC` (null в конце), `MilledOn ASC` (null в конце), `CreatedAt ASC`, `Id ASC`.
- Каждый элемент содержит `Package` (`InventoryPackageSummary`), `GrainState`, `MilledOn`, `StorageLocation`, флаги `IsExpired`, `IsExpiringSoon`, `IsOpen`, `IsMilled` (одна упаковка может иметь несколько флагов одновременно) и фактические разницы в днях `DaysUntilBestBefore` (отрицательное число для просроченных), `DaysSinceOpened`, `DaysSinceMilled` (`null`, если соответствующая дата неизвестна).

### Ошибки (`QueryError`)

| `QueryFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `UserId == Guid.Empty`. |
| `InvalidRequest` | `"query"`, `"Ingredients"`, `"Ingredients[i]"`, `"ExpiringWithinDays"`, `"Offset"`, `"Limit"` | `query == null`, некорректный фильтр ингредиентов, все 4 категории отключены или нарушены границы окна/пагинации. |

### Пример вызова и результата

Запрос (`InventoryFreshnessQuery`):

```json
{
  "asOfDate": "2026-12-01",
  "expiringWithinDays": 30,
  "includeExpired": true,
  "includeExpiringSoon": true,
  "includeOpen": true,
  "includeMilled": true,
  "offset": 0,
  "limit": 50
}
```

Результат (`InventoryFreshnessPage`, сокращённо):

```json
{
  "asOfDate": "2026-12-01",
  "expiringWithinDays": 30,
  "totalRows": 1,
  "hasMore": false,
  "items": [
    {
      "package": {
        "id": "00000003-0000-0000-0000-000000000002",
        "originalName": "Pilsner Malt Package 2",
        "currentAmount": 500,
        "unit": "g",
        "packageState": "Open",
        "openedOn": "2026-10-01",
        "bestBefore": "2026-11-30"
      },
      "grainState": null,
      "milledOn": null,
      "storageLocation": null,
      "isExpired": true,
      "isExpiringSoon": false,
      "isOpen": true,
      "isMilled": false,
      "daysUntilBestBefore": -1,
      "daysSinceOpened": 61,
      "daysSinceMilled": null
    }
  ]
}
```

### Связанные сценарии

- [inventory_list_packages](packages-reservations.md#inventory_list_packages) и [inventory_get_package](packages-reservations.md#inventory_get_package) — полный список и карточка упаковки.
- [inventory_match_packages](package-matching.md#inventory_match_packages) — подбор и ранжирование упаковок под потребность рецепта или варки.
