# Изменение карточки и архивирование упаковки на складе (`inventory_update_package`, `inventory_archive_package`)

Описание проектных (будущих) tool-контрактов для обновления метаданных, дат, состояния вскрытия и помола физической упаковки на складе владельца (`INV-09`–`INV-11`), а также её архивирования (`INV-12`).

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IInventoryPackageCommands.UpdatePackageAsync`, `IInventoryPackageCommands.ArchivePackageAsync`). Модульные тесты и тесты replay пройдены, мутирующая проверка PostgreSQL отложена по [политике целевых интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md). Runtime AI/API-адаптер ещё не реализован; сценарии описаны как будущие tools.

## Общая аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из доверенного серверного контекста `IApplicationActorContext.UserId`; tools и команды никогда не принимают и не переопределяют `UserId`.
- Если `UserId == Guid.Empty`, команда немедленно (после проверки `CancellationToken`) возвращает `CommandFailureKind.AuthenticationRequired` с `Field = null`.
- Если `IApplicationActorContext.CanMutateDomain == false` (например, режим `Viewer` / read-only), команда немедленно возвращает `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`. Перед вызовом адаптер также проверяет право на запись и передаёт `IdempotencyKey` из доверенных метаданных.

---

## inventory_update_package

- **Область:** Склад (`Inventory`)
- **Application-метод:** [`IInventoryPackageCommands.UpdatePackageAsync`](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageCommands.cs)
- **Вход:** [`UpdateInventoryPackageCommand`](../../../server/src/BrewBotApp.Application/Inventory/Models/Commands/UpdateInventoryPackageCommand.cs)
- **Результат:** `Task<CommandResult<`[`UpdateInventoryPackageResult`](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/UpdateInventoryPackageResult.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Когда вызывать

Вызывать для точечного обновления сведений о конкретной физической упаковке: характеристик ингредиента (`INV-09`: название поставщика, страна, форма, год урожая, альфа-кислота, цвет EBC, экстрактивность/базис, влажность, концентрация/базис, плотность, место хранения, заметки), дат и статуса вскрытия (`INV-10`: `PackageState`, `PurchasedOn`, `OpenedOn`, `BestBefore`), а также состояния помола и отката `Milled -> Whole` (`INV-11`: `GrainState`, `MilledOn`).

Не использовать для изменения физического остатка (`inventory_correct_package_balance` / `inventory_record_waste`) или канонического сопоставления (`inventory_map_package_canonical`).

### Входные параметры (`UpdateInventoryPackageCommand`)

Порядок валидации: `CancellationToken`, аутентификация (`UserId`), право на мутацию (`CanMutateDomain`), `command != null`, `IdempotencyKey`, `PackageId`, наличие хотя бы одного заданного поля patch (`IsSpecified == true`, иначе `InvalidRequest`, `Field = "command"`), поочерёдная валидация заданных полей patch, stateless перекрёстные проверки, `ExpectedConcurrencyVersion >= 1`.

1. `IdempotencyKey` (`string`, обязательный)
   - Обрезается с краёв (`Trim()`), непустой, без `'\0'`, не более `256` байт в UTF-8 после trim.
   - Регистрозависим в пределах владельца `(UserId, IdempotencyKey)`.
2. `PackageId` (`Guid`, обязательный)
   - `!= Guid.Empty`. Должен принадлежать текущему владельцу и не быть архивирован (`ArchivedAt == null`).
3. `ExpectedConcurrencyVersion` (`long`, обязательный)
   - На входе `>= 1`. На новом пути записи должен совпадать с `inventory_item.concurrency_version` (`long.MaxValue` отклоняется конфликтом).
4. Поля patch через [`InventoryFieldPatch<T>`](../../../server/src/BrewBotApp.Application/Inventory/Models/Commands/InventoryFieldPatch.cs) (`Unchanged` = не передано / не трогать, `Set(value)` = установить, `Clear` = очистить nullable-поле в `null`):
   - `OriginalName` (`InventoryFieldPatch<string>`): обязательное в БД; `Clear`, пробелы и `'\0'` отклоняются (`InvalidRequest`), непустое значение обрезается (`Trim()`).
   - `IngredientKind` (`InventoryFieldPatch<string>`): nullable; при не-null обрезается и нормализуется без учёта регистра к `Malt`, `Hop`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, `Other`.
   - `ManufacturerName`, `CountryOfOrigin`, `Form`, `StorageLocation`, `Notes` (`InventoryFieldPatch<string>`): nullable; при не-null обрезаются (`Trim()`), не допускают только пробелы и `'\0'`.
   - `CropYear` (`InventoryFieldPatch<int?>`): nullable; при не-null `>= 1900`.
   - `AlphaAcidPercent`, `ExtractPercent`, `MoisturePercent`, `ConcentrationPercent` (`InventoryFieldPatch<decimal?>`): nullable; при не-null в `[0, 100]`, округляются до 6 знаков (`MidpointRounding.AwayFromZero`).
   - `ColorEbc` (`InventoryFieldPatch<decimal?>`): nullable; при не-null в `[0, 999999999999.999999]`, округляется до 6 знаков.
   - `DensityGPerMl` (`InventoryFieldPatch<decimal?>`): nullable; при не-null в `(0, 999999999999.999999]` (включая отказ для положительных значений, округляющихся до `0`), округляется до 6 знаков.
   - `ExtractBasis` (`InventoryFieldPatch<string>`): nullable; при не-null обрезается и нормализуется без учёта регистра к `AsIs`, `DryBasis`, `Unknown`.
   - `ConcentrationBasis` (`InventoryFieldPatch<string>`): nullable; при не-null обрезается и нормализуется без учёта регистра к `MassFraction`, `VolumeFraction`, `Unknown`.
   - `GrainState` (`InventoryFieldPatch<string>`): nullable; при не-null обрезается и нормализуется без учёта регистра к `Whole`, `Milled`.
   - `PackageState` (`InventoryFieldPatch<string>`): обязательное в БД; `Clear` отклоняется (`InvalidRequest`), при не-null обрезается и нормализуется без учёта регистра к `Sealed`, `Open`, `Unknown`.
   - `PurchasedOn`, `OpenedOn`, `BestBefore`, `MilledOn` (`InventoryFieldPatch<DateOnly?>`): nullable даты.

### Правила согласованности полей

- **Базисы (`ExtractBasis`, `ConcentrationBasis`):** если после применения patch `ExtractPercent != null`, должен быть не-null `ExtractBasis` (иначе `InvalidRequest`, `Field = "ExtractBasis"`). Аналогично для `ConcentrationPercent` и `ConcentrationBasis` (`Field = "ConcentrationBasis"`).
- **Вскрытие (`PackageState`, `OpenedOn`):**
  - Явное не-null `OpenedOn` с явным `PackageState = Sealed | Unknown` -> `InvalidRequest` (`Field = "OpenedOn"`).
  - Явное не-null `OpenedOn` без указанного `PackageState` автоматически переводит `PackageState` в `"Open"`.
  - Явный `PackageState = Sealed | Unknown` без явного не-null `OpenedOn` автоматически сбрасывает `OpenedOn = null`.
- **Помол (`GrainState`, `MilledOn`):**
  - Явное не-null `MilledOn` с явным `GrainState = Whole | Clear` -> `InvalidRequest` (`Field = "MilledOn"`).
  - Явное не-null `MilledOn` без указанного `GrainState` автоматически переводит `GrainState` в `"Milled"`.
  - Явный `GrainState = Whole | Clear` без явного не-null `MilledOn` автоматически сбрасывает `MilledOn = null` (включая исправление ошибки `Milled -> Whole`).

### Выходные данные (`UpdateInventoryPackageResult`)

| Поле | Тип | Описание |
| --- | --- | --- |
| `OperationId` | `Guid` | Идентификатор зафиксированной `domain_operation` (`Kind = "UpdateInventoryPackage"`). |
| `Package` | `InventoryPackageDetails` | Полная актуальная (или историческая при replay) карточка упаковки, где `Package.Package.ConcurrencyVersion == ExpectedConcurrencyVersion + 1` и `Package.UpdatedAt == CommittedAt`. |
| `CommittedAt` | `DateTimeOffset` | Момент фиксации в UTC, усечённый до микросекунд. |
| `WasReplayed` | `bool` | `false` при новой записи; `true` при идемпотентном повторе. |

### Ошибки (`CommandError`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право на доменные мутации (`IApplicationActorContext.CanMutateDomain == false`). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"PackageId"`, имя некорректного поля patch, `"ExtractBasis"`, `"ConcentrationBasis"`, `"OpenedOn"`, `"MilledOn"` или `"ExpectedConcurrencyVersion"` | Пустой patch, некорректное значение, попытка `Clear` на `OriginalName`/`PackageState`, нарушение правил базиса, вскрытия или помола. |
| `NotFound` | `"PackageId"` | Упаковка не найдена или принадлежит другому владельцу. |
| `Conflict` | `"PackageId"` | Упаковка уже архивирована (`ArchivedAt != null`). |
| `Conflict` | `"ExpectedConcurrencyVersion"` | Устаревшая версия конкуренции, достигнут `long.MaxValue` или `DbUpdateConcurrencyException`. |
| `Conflict` | `"IdempotencyKey"` | Ключ уже использован с другим `Kind`, `Status != "Committed"`, другим `RequestHash` либо нарушение `uq_domain_operation_idempotency`. |
| `InvalidData` | `"IdempotencyKey"` | При повторе отсутствует `CommittedAt` или повреждён снимок `InventoryPackageDetails` в `domain_audit.details`. |

### Побочные эффекты и неизменность повтора

- Не изменяются `InitialAmount`, `InitialUnit`, `CurrentAmount`, `CanonicalIngredientId` и `ArchivedAt`.
- Внутри транзакции `IUnitOfWork` последовательно берутся advisory-блокировки `(ownerId, IdempotencyKey)` и `(ownerId)`.
- Сохраняются `domain_operation` (`Kind = "UpdateInventoryPackage"`) и `domain_audit` (`EntityKind = "InventoryItem"`, `Action = "InventoryPackageUpdated"`, полный снимок `InventoryPackageDetails` в JSONB `schemaVersion: 1`).
- Идемпотентный повтор возвращает сохранённый снимок даже после последующих правок или архивирования упаковки.

### Пример вызова и результата

Запрос (`UpdateInventoryPackageCommand` — вскрытие упаковки и указание даты помола):

```json
{
  "idempotencyKey": "tg-msg-4001",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "expectedConcurrencyVersion": 1,
  "openedOn": { "isSpecified": true, "value": "2026-12-05" },
  "milledOn": { "isSpecified": true, "value": "2026-12-06" },
  "storageLocation": { "isSpecified": true, "value": "Шкаф #2" }
}
```

Результат (`UpdateInventoryPackageResult`):

```json
{
  "operationId": "22222222-2222-2222-2222-222222222222",
  "package": {
    "package": {
      "id": "11111111-1111-1111-1111-111111111111",
      "ingredient": { "ingredientKind": "Malt", "canonicalIngredientId": "33333333-3333-3333-3333-333333333333" },
      "canonicalName": "Pilsner Malt",
      "originalName": "Weyermann Pilsner",
      "currentAmount": 4000,
      "unit": "g",
      "packageState": "Open",
      "alphaAcidPercent": null,
      "openedOn": "2026-12-05",
      "bestBefore": "2027-08-01",
      "createdAt": "2026-12-01T09:00:00Z",
      "archivedAt": null,
      "concurrencyVersion": 2
    },
    "initialAmount": 5000,
    "manufacturerName": null,
    "countryOfOrigin": null,
    "form": null,
    "cropYear": null,
    "colorEbc": null,
    "extractPercent": null,
    "extractBasis": null,
    "moisturePercent": null,
    "concentrationPercent": null,
    "concentrationBasis": null,
    "densityGPerMl": null,
    "grainState": "Milled",
    "purchasedOn": null,
    "milledOn": "2026-12-06",
    "storageLocation": "Шкаф #2",
    "notes": null,
    "updatedAt": "2026-12-06T10:15:30.123456Z"
  },
  "committedAt": "2026-12-06T10:15:30.123456Z",
  "wasReplayed": false
}
```

---

## inventory_archive_package

- **Область:** Склад (`Inventory`)
- **Application-метод:** [`IInventoryPackageCommands.ArchivePackageAsync`](../../../server/src/BrewBotApp.Application/Inventory/Packages/IInventoryPackageCommands.cs)
- **Вход:** [`ArchiveInventoryPackageCommand`](../../../server/src/BrewBotApp.Application/Inventory/Models/Commands/ArchiveInventoryPackageCommand.cs)
- **Результат:** `Task<CommandResult<`[`ArchiveInventoryPackageResult`](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/ArchiveInventoryPackageResult.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Когда вызывать

Вызывать для явного архивирования пустой упаковки, у которой больше нет активных резервов (например, мешок солода полностью израсходован и списан до `0`, все резервы освобождены или выполнены). Нулевой остаток сам по себе не архивирует упаковку автоматически.

### Входные параметры (`ArchiveInventoryPackageCommand`)

Порядок валидации: `CancellationToken`, аутентификация (`UserId`), право на мутацию (`CanMutateDomain`), `command != null`, `IdempotencyKey`, `PackageId`, `Reason`, `ExpectedConcurrencyVersion >= 1`.

1. `IdempotencyKey` (`string`, обязательный): trim, непустой, без `'\0'`, `<= 256` байт UTF-8.
2. `PackageId` (`Guid`, обязательный): `!= Guid.Empty`.
3. `Reason` (`string?`, необязательный): при не-null запрещён `'\0'`; обрезается (`Trim()`), пустые/пробельные строки нормализуются в `null`.
4. `ExpectedConcurrencyVersion` (`long`, обязательный): `>= 1`.

### Предусловия на новом пути записи

1. Упаковка существует и принадлежит владельцу (`NotFound`, `Field = "PackageId"`).
2. `ArchivedAt == null` (`Conflict`, `Field = "PackageId"`).
3. `ConcurrencyVersion < long.MaxValue && ConcurrencyVersion == ExpectedConcurrencyVersion` (`Conflict`, `Field = "ExpectedConcurrencyVersion"`).
4. `CurrentAmount == 0` (`Conflict`, `Field = "PackageId"`).
5. Нет ни одной записи `inventory_reservation` владельца с `InventoryItemId == PackageId` и `Status == "Active"` (`Conflict`, `Field = "PackageId"`). Неактивные резервы (`Released`, `Cancelled`, `Fulfilled`) и резервы других упаковок/пула не блокируют архивирование.

### Выходные данные (`ArchiveInventoryPackageResult`)

| Поле | Тип | Описание |
| --- | --- | --- |
| `OperationId` | `Guid` | Идентификатор зафиксированной `domain_operation` (`Kind = "ArchiveInventoryPackage"`). |
| `PackageId` | `Guid` | Идентификатор архивированной упаковки. |
| `ArchivedAt` | `DateTimeOffset` | Момент архивирования в UTC, усечённый до микросекунд. |
| `PackageConcurrencyVersion` | `long` | Версия конкуренции упаковки сразу после операции (`ExpectedConcurrencyVersion + 1`). |
| `CommittedAt` | `DateTimeOffset` | Момент фиксации операции в UTC, усечённый до микросекунд. |
| `WasReplayed` | `bool` | `false` при новой записи; `true` при идемпотентном повторе. |

### Ошибки (`CommandError`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право на доменные мутации (`IApplicationActorContext.CanMutateDomain == false`). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"PackageId"`, `"Reason"`, `"ExpectedConcurrencyVersion"` | Некорректные входные данные или `'\0'` в `Reason`. |
| `NotFound` | `"PackageId"` | Упаковка не найдена или принадлежит другому владельцу. |
| `Conflict` | `"PackageId"` | Упаковка уже архивирована, `CurrentAmount != 0`, либо есть активный резерв на этой упаковке. |
| `Conflict` | `"ExpectedConcurrencyVersion"` | Устаревшая версия, достигнут `long.MaxValue` или `DbUpdateConcurrencyException`. |
| `Conflict` | `"IdempotencyKey"` | Повторный ключ с другим `Kind`, `Status != "Committed"`, другим `RequestHash` или нарушение `uq_domain_operation_idempotency`. |
| `InvalidData` | `"IdempotencyKey"` | При повторе отсутствует `CommittedAt` или повреждён снимок `domain_audit.details` (`InventoryPackageArchived`). |

### Пример вызова и результата

Запрос (`ArchiveInventoryPackageCommand`):

```json
{
  "idempotencyKey": "tg-msg-4002",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "expectedConcurrencyVersion": 2,
  "reason": "Мешок полностью использован"
}
```

Результат (`ArchiveInventoryPackageResult`):

```json
{
  "operationId": "55555555-5555-5555-5555-555555555555",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "archivedAt": "2026-12-06T11:00:00.123456Z",
  "packageConcurrencyVersion": 3,
  "committedAt": "2026-12-06T11:00:00.123456Z",
  "wasReplayed": false
}
```

### Связанные сценарии

- [inventory_map_package_canonical](package-mapping.md#inventory_map_package_canonical) — привязка или перепривязка упаковки к каноническому ингредиенту.
- [inventory_correct_package_balance](balance-correction.md#inventory_correct_package_balance) — коррекция остатка перед архивированием.
- [inventory_list_packages](packages-reservations.md#inventory_list_packages) и [inventory_get_package](packages-reservations.md#inventory_get_package) — чтение карточки и `ConcurrencyVersion`.
- [inventory_list_active_reservations](packages-reservations.md#inventory_list_active_reservations) — проверка активных резервов перед архивированием.
