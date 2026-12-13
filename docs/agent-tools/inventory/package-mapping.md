# Привязка и перепривязка упаковки к каноническому ингредиенту (`inventory_map_package_canonical`)

Описание проектного (будущего) tool-контракта для подтверждённого сопоставления физической упаковки склада с каноническим ингредиентом справочника (`INV-13`: как первичное сопоставление `null -> X`, так и пересопоставление `X -> Y`).

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IInventoryMappingCommands.MapPackageToCanonicalAsync`). Модульные тесты и тесты replay пройдены, мутирующая проверка PostgreSQL отложена по [политике целевых интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md). Runtime AI/API-адаптер ещё не реализован; сценарий описан как будущий tool.

## inventory_map_package_canonical

- **Область:** Склад (`Inventory`)
- **Application-метод:** [`IInventoryMappingCommands.MapPackageToCanonicalAsync`](../../../server/src/BrewBotApp.Application/Inventory/Mapping/IInventoryMappingCommands.cs)
- **Вход:** [`MapInventoryPackageCanonicalCommand`](../../../server/src/BrewBotApp.Application/Inventory/Models/Commands/MapInventoryPackageCanonicalCommand.cs)
- **Результат:** `Task<CommandResult<`[`MapInventoryPackageCanonicalResult`](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/MapInventoryPackageCanonicalResult.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из доверенного серверного контекста `IApplicationActorContext.UserId`; tool и команда никогда не принимают и не переопределяют `UserId`.
- Если `UserId == Guid.Empty`, команда немедленно (после проверки `CancellationToken`) возвращает `CommandFailureKind.AuthenticationRequired` с `Field = null`.
- Если `IApplicationActorContext.CanMutateDomain == false` (например, сессия `Viewer` / read-only), команда немедленно возвращает `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`; будущий серверный адаптер также проверяет право на запись и передаёт `IdempotencyKey` из доверенных метаданных вызова.

### Когда вызывать

Вызывать после того, как пользователь выбрал или подтвердил канонический ингредиент (найденный через `canonical_search_ingredients`) для несопоставленной упаковки или для исправления текущей привязки упаковки.

### Входные параметры (`MapInventoryPackageCanonicalCommand`)

Порядок валидации: `CancellationToken`, аутентификация (`UserId`), право на мутацию (`CanMutateDomain`), `command != null`, `IdempotencyKey`, `PackageId`, `CanonicalIngredientId`, `ExpectedConcurrencyVersion`.

1. `IdempotencyKey` (`string`, обязательный): обрезается (`Trim()`), непустой, без `'\0'`, `<= 256` байт UTF-8 после trim.
2. `PackageId` (`Guid`, обязательный): `!= Guid.Empty`.
3. `CanonicalIngredientId` (`Guid`, обязательный): `!= Guid.Empty`. Целевой канонический ингредиент должен существовать и быть активным (`IsActive == true`).
4. `ExpectedConcurrencyVersion` (`long`, обязательный): `>= 1`.

### Предусловия на новом пути записи

1. Целевой `canonical_ingredient` существует и `IsActive == true` (иначе `NotFound`, `Field = "CanonicalIngredientId"`). Прежний канонический ингредиент упаковки, если был задан, может быть уже неактивным — перепривязка от него всё равно разрешена.
2. Упаковка существует и принадлежит текущему владельцу (иначе `NotFound`, `Field = "PackageId"`).
3. `ArchivedAt == null` (иначе `Conflict`, `Field = "PackageId"`).
4. `ConcurrencyVersion < long.MaxValue && ConcurrencyVersion == ExpectedConcurrencyVersion` (иначе `Conflict`, `Field = "ExpectedConcurrencyVersion"`).
5. `package.CanonicalIngredientId != command.CanonicalIngredientId` (повторная привязка к тому же самому каноническому ингредиенту возвращает `Conflict`, `Field = "CanonicalIngredientId"`).

### Выходные данные (`MapInventoryPackageCanonicalResult`)

| Поле | Тип | Описание |
| --- | --- | --- |
| `OperationId` | `Guid` | Идентификатор зафиксированной `domain_operation` (`Kind = "MapInventoryPackageCanonical"`). |
| `PackageId` | `Guid` | Идентификатор сопоставленной упаковки. |
| `MappingEventId` | `Guid` | Идентификатор новой записи журнала `inventory_mapping_event`. |
| `PreviousCanonicalIngredientId` | `Guid?` | Прежний канонический ID (`null`, если упаковка ранее не была сопоставлена). |
| `PreviousCanonicalName` | `string?` | Прежнее имя канонического ингредиента (`null` при первичном сопоставлении). |
| `NewCanonicalIngredientId` | `Guid` | Новый канонический ID. |
| `NewCanonicalName` | `string` | Имя нового канонического ингредиента. |
| `PreviousIngredientKind` | `string?` | Прежний `inventory_item.ingredient_kind`. |
| `ResolvedIngredientKind` | `string` | Новый `inventory_item.ingredient_kind` (из `canonical_ingredient.kind`). |
| `UpdatedUsageCount` | `int` | Количество строк `brew_ingredient_usage` владельца для этой упаковки, у которых был обновлён `canonical_ingredient_id`. |
| `AffectedReservations` | `IReadOnlyList<AffectedInventoryReservation>` | Снимок активных резервов владельца, привязанных к этой упаковке (`InventoryItemId == PackageId && Status == "Active"`), в детерминированном порядке `CreatedAt ASC, Id ASC`; резервы не изменяются и не сливаются. |
| `PackageConcurrencyVersion` | `long` | Версия конкуренции упаковки сразу после операции (`ExpectedConcurrencyVersion + 1`). |
| `CommittedAt` | `DateTimeOffset` | Момент фиксации в UTC, усечённый до микросекунд. |
| `WasReplayed` | `bool` | `false` при новой записи; `true` при идемпотентном повторе. |

Элемент [`AffectedInventoryReservation`](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/AffectedInventoryReservation.cs): `ReservationId`, `BrewPlanId`, `PlanIngredientId`, `CanonicalIngredientId` (`Guid?`), `RequiredAmount`, `FulfilledAmount`, `ReservedAmount`, `Unit`.

### Ошибки (`CommandError`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право мутации (`IApplicationActorContext.CanMutateDomain == false`, например viewer/read-only сессия). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"PackageId"`, `"CanonicalIngredientId"` или `"ExpectedConcurrencyVersion"` | Некорректные входные данные или `command == null`. |
| `NotFound` | `"CanonicalIngredientId"` | Целевой канонический ингредиент не найден или неактивен (`IsActive == false`). |
| `NotFound` | `"PackageId"` | Упаковка не найдена или принадлежит другому владельцу. |
| `Conflict` | `"PackageId"` | Упаковка архивирована (`ArchivedAt != null`). |
| `Conflict` | `"ExpectedConcurrencyVersion"` | Устаревшая версия конкуренции, достигнут `long.MaxValue` или `DbUpdateConcurrencyException`. |
| `Conflict` | `"CanonicalIngredientId"` | Упаковка уже привязана к этому `CanonicalIngredientId`. |
| `Conflict` | `"IdempotencyKey"` | Повторный ключ с другим `Kind`, `Status != "Committed"`, другим `RequestHash` или нарушение `uq_domain_operation_idempotency`. |
| `InvalidData` | `"IdempotencyKey"` | При повторе отсутствует `CommittedAt`, отсутствует/несогласована строка `inventory_mapping_event` или повреждён снимок `domain_audit.details`. |

### Побочные эффекты и неизменность повтора

- Обновляются `inventory_item.canonical_ingredient_id` и `inventory_item.ingredient_kind` (из `canonical_ingredient.kind`), создаётся запись `inventory_mapping_event` (`OldCanonicalId`, `NewCanonicalId`, `OperationId`), а также обновляется `brew_ingredient_usage.canonical_ingredient_id` (где отличался) для всех расходований этой упаковки у текущего владельца.
- **Не изменяются:** `inventory_item.original_name`, все физические свойства и остатки упаковки, неизменяемые снимки `brew_usage_revision` (включая `CanonicalAtUseId`), рецепты, замороженные планы варки и строки `inventory_reservation` (они возвращаются в `AffectedReservations` как есть).
- Внутри транзакции `IUnitOfWork` последовательно берутся advisory-блокировки `(ownerId, IdempotencyKey)` и `(ownerId)`.
- Сохраняются `domain_operation` (`Kind = "MapInventoryPackageCanonical"`) и `domain_audit` (`EntityKind = "InventoryItem"`, `Action = "InventoryPackageCanonicalMapped"`, снимок `schemaVersion: 1`).
- Идемпотентный повтор возвращает сохранённый снимок независимо от последующих изменений канонического справочника, расходований, резервов или повторной перепривязки.

### Пример вызова и результата

Запрос (`MapInventoryPackageCanonicalCommand`):

```json
{
  "idempotencyKey": "tg-msg-4010",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "canonicalIngredientId": "33333333-3333-3333-3333-333333333333",
  "expectedConcurrencyVersion": 1
}
```

Результат (`MapInventoryPackageCanonicalResult`):

```json
{
  "operationId": "66666666-6666-6666-6666-666666666666",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "mappingEventId": "77777777-7777-7777-7777-777777777777",
  "previousCanonicalIngredientId": null,
  "previousCanonicalName": null,
  "newCanonicalIngredientId": "33333333-3333-3333-3333-333333333333",
  "newCanonicalName": "Cascade",
  "previousIngredientKind": "Other",
  "resolvedIngredientKind": "Hop",
  "updatedUsageCount": 1,
  "affectedReservations": [
    {
      "reservationId": "88888888-8888-8888-8888-888888888888",
      "brewPlanId": "99999999-9999-9999-9999-999999999999",
      "planIngredientId": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
      "canonicalIngredientId": null,
      "requiredAmount": 40,
      "fulfilledAmount": 0,
      "reservedAmount": 40,
      "unit": "g"
    }
  ],
  "packageConcurrencyVersion": 2,
  "committedAt": "2026-12-06T11:15:00.123456Z",
  "wasReplayed": false
}
```

### Связанные сценарии

- [canonical_search_ingredients](../canonical/ingredient-search.md#canonical_search_ingredients) — поиск активного `CanonicalIngredientId` в справочнике.
- [inventory_update_package](package-updates.md#inventory_update_package) — обновление свойств, дат и состояния помола/вскрытия упаковки.
- [inventory_list_packages](packages-reservations.md#inventory_list_packages) и [inventory_get_package](packages-reservations.md#inventory_get_package) — чтение карточки и `ConcurrencyVersion` упаковки.
