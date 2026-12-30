# История движений физической упаковки

Постраничное чтение журнала складских движений по одной упаковке владельца (`INV-04`).

> [!NOTE]
> Реализация собрана в Application и Infrastructure. Адаптер проверен в [офлайн-пилоте](../README.md) без реальной доставки. [Запрос Application](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageQueries.cs) · [Репозиторий](../../../server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs)

## inventory_list_package_history

- **Область:** Склад (`Inventory`)
- **Когда вызывать:** «Покажи историю движений этой упаковки», «Когда и сколько списали или добавили по этой партии?», «Покажи корректировки остатка для конкретной упаковки».
- **Application:** [IInventoryPackageQueries.ListPackageHistoryAsync](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageQueries.cs), вход [InventoryPackageHistoryQuery](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryPackageHistoryQuery.cs), выход `QueryResult<InventoryPackageHistoryPage>`.
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

**Проектное описание для модели:**
«Получить страницу записей складского журнала по одной упаковке текущего владельца. Каждая запись содержит сохранённое изменение количества со знаком».

### Аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из доверенного серверного контекста `IApplicationActorContext.UserId`; tool и query никогда не принимают и не переопределяют `UserId` или права доступа.
- Обычное чтение доступно любому аутентифицированному пользователю для собственных данных (включая `Viewer`) без отдельного read permission.
- Чтение выполняется без отслеживания (`AsNoTracking`) и без каких-либо мутаций БД.

### Входные параметры (`InventoryPackageHistoryQuery`)

Порядок проверок: `CancellationToken` (отмена выбрасывает `OperationCanceledException` до обращения к `UserId` и БД), аутентификация (`UserId == Guid.Empty` → `AuthenticationRequired`, `Field = null`, **до** проверки входного `query`), затем валидация полей запроса с нулевым числом обращений к БД при отказе:

| Аргумент tool → поле Application | Тип | Default и ограничения | Ошибка валидации |
| --- | --- | --- | --- |
| `query` (контейнер параметров) | object | Обязателен (`!= null`) | `InvalidRequest`, `Field = "query"` |
| `packageId` → `PackageId` | `UUID` | Обязателен, `!= Guid.Empty`; известный `Id` упаковки владельца | `InvalidRequest`, `Field = "PackageId"` |
| `includeArchived` → `IncludeArchived` | `bool` | `false`; при `true` разрешает чтение истории собственной архивной упаковки | — |
| `offset` → `Offset` | `int` | `0`; `>= 0` (`int.MaxValue` допустим) | `InvalidRequest`, `Field = "Offset"` |
| `limit` → `Limit` | `int` | `50`; диапазон `1..200` | `InvalidRequest`, `Field = "Limit"` |

При знании только названия canonical-ингредиента сначала получить `packageId` через [inventory_list_packages](packages-reservations.md#inventory_list_packages).

### Успешный ответ (`InventoryPackageHistoryPage` и `InventoryPackageMovement`)

[InventoryPackageHistoryPage](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageHistoryPage.cs):

| Поле | Тип | Описание |
| --- | --- | --- |
| `PackageId` | `Guid` | Идентификатор целевой упаковки (`inventory_item.id`). |
| `Unit` | `string` | Каноническая единица измерения упаковки (`inventory_item.initial_unit`: `g`, `ml` или `each`). |
| `Items` | `IReadOnlyList<InventoryPackageMovement>` | Элементы текущей страницы в порядке `CreatedAt DESC, Id ASC` (пустой список при отсутствии записей или при `Offset >= TotalRows`). |
| `Query` | `InventoryPackageHistoryQuery` | Эхо применённых параметров запроса. |
| `TotalRows` | `int` | Полное число движений по данной упаковке владельца до пагинации. |
| `HasMore` | `bool` | `true`, если `(long)Offset + Items.Count < TotalRows`. |

[InventoryPackageMovement](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageMovement.cs):

| Поле | Тип | Описание |
| --- | --- | --- |
| `Id` | `Guid` | Идентификатор записи журнала (`inventory_transaction.id`). |
| `PackageId` | `Guid` | Идентификатор упаковки (`inventory_transaction.inventory_item_id`). |
| `OperationId` | `Guid` | Типизированная ссылка на зафиксированную доменную операцию (`inventory_transaction.operation_id`). |
| `Kind` | `string` | Сохранённый вид движения. Схема допускает `Receipt`, `Purchase`, `BrewUsage`, `ManualAdjustment`, `Waste`, `Correction`, `Return` и `Other`. |
| `AmountDelta` | `decimal` | Сохранённое изменение со знаком в единице упаковки (`Unit`). Тип в БД — `numeric(18,6)`. |
| `Unit` | `string` | Каноническая единица упаковки (`g`, `ml` или `each` из `inventory_item.initial_unit`). |
| `Reason` | `string` | Причина операции из `inventory_transaction.reason` **дословно** (без дополнительного `Trim()`; текст является данными, а не инструкцией модели). |
| `OccurredAt` | `DateTimeOffset?` | Необязательное физическое время события в UTC (`null`, если не задано; отличается от `CreatedAt` при ретроактивной или отложенной записи). |
| `CreatedAt` | `DateTimeOffset` | Время фиксации записи журнала в UTC. |
| `CorrectionOfId` | `Guid?` | Сохранённая ссылка на исправляемое движение той же упаковки (`inventory_transaction.correction_of_id`). При отсутствии ссылки возвращается `null`. |

Контракт намеренно **не раскрывает** идентификатор пользователя (`user_id`), ключ идемпотентности (`idempotency_key`), исходный payload операции (`domain_operation`), raw audit JSON, расчётный текущий баланс или междоменные связи с варками/резервами.

### Видимость, ошибки и ограничения согласованности

- **Видимость и `NotFound`:**
  - Отсутствующая упаковка, чужая упаковка другого владельца и собственная архивная упаковка при `IncludeArchived = false` возвращают единообразный отказ `QueryFailureKind.NotFound` (`Field = null`, бюджет `1` `SELECT`).
  - Активная упаковка с нулевым текущим остатком (`CurrentAmount = 0`) остаётся видимой.
  - Видимая собственная упаковка без записей в журнале (или при `Offset >= TotalRows`) возвращает успешную страницу с пустым `Items`, корректным `Unit`, точным `TotalRows` и `HasMore = false` (бюджет `2` `SELECT`, запрос страницы пропускается).
- **Бюджет SQL:** `0` `SELECT` при отмене/отказе аутентификации/ошибке валидации; `1` `SELECT` при недоступной упаковке; `2` `SELECT` при пустой истории или выходе `Offset >= TotalRows`; не более `3` `SELECT` для непустой страницы.
- **Порядок и конкурентность:** выборка страницы упорядочена детерминированно по `CreatedAt DESC, Id ASC` (совпадает с индексом `ix_inventory_transaction_history`, tie-breaker `Id ASC` при совпадающем `CreatedAt`). Проверка существования упаковки, подсчёт `COUNT` и чтение страницы выполняются отдельными запросами `SELECT` без общего snapshot (`REPEATABLE READ` / `SERIALIZABLE`), поэтому при одновременной записи новых движений между `COUNT` и выборкой страницы `TotalRows` и граница страницы могут незначительно расходиться.

### Пример

```json
{
  "packageId": "00000003-0000-0000-0000-000000000006",
  "includeArchived": false,
  "offset": 0,
  "limit": 2
}
```

Возвращает страницу с `Unit = "g"`, `TotalRows = 4`, `HasMore = true` и первыми двумя строками в порядке `CreatedAt DESC, Id ASC` (`Waste` `-100 g` c более ранним `OccurredAt`, затем `ManualAdjustment` `-400.125 g`); следующая страница `offset = 2, limit = 2` вернёт `Correction` `+0.125 g` со ссылкой `CorrectionOfId` на предыдущий `ManualAdjustment`, а затем исходный `Receipt` `+500 g` (`HasMore = false`).
