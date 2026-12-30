# Приход ингредиента на склад (`inventory_record_receipt`)

Описание tool-контракта для standalone-прихода физического ингредиента на склад владельца.

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IInventoryReceiptCommands.RecordReceiptAsync`). В [офлайн-пилоте](../README.md) проверены аргументы, права и серверный ключ на тестовых двойниках. Реальная запись из Telegram и сценарий `AwaitingConfirmation` отложены на последующие этапы.

## inventory_record_receipt

- **Область:** Склад (`Inventory`)
- **Application-метод:** `IInventoryReceiptCommands.RecordReceiptAsync(RecordInventoryReceiptCommand command, CancellationToken cancellationToken = default)`
- **Результат:** `Task<CommandResult<RecordInventoryReceiptResult>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из серверного контекста `IApplicationActorContext.UserId`; tool и команда никогда не принимают и не переопределяют `UserId`.
- Если `UserId == Guid.Empty`, команда немедленно (после проверки `CancellationToken`) возвращает ошибку `CommandFailureKind.AuthenticationRequired` с `Field = null`.
- Если `IApplicationActorContext.CanMutateDomain == false` (например, сессия `Viewer` / read-only), команда немедленно возвращает `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`; будущий серверный адаптер также проверяет право на запись и передаёт ключ идемпотентности из доверенных метаданных вызова.

### Входные параметры (`RecordInventoryReceiptCommand`)

1. `IdempotencyKey` (`string`, обязательный)
   - Обрезается с краёв (`Trim()`), должен быть непустым (не состоящим только из пробелов), не содержать символ `'\0'`, а в кодировке UTF-8 после trim занимать не более `256` байт.
   - Сравнивается регистрозависимо в пределах одного владельца `(UserId, IdempotencyKey)`.
2. `OriginalName` (`string`, обязательный)
   - Обрезается с краёв (`Trim()`), должен быть непустым и не содержать `'\0'`.
   - Регистр, пунктуация и внутренние пробелы сохраняются без изменений.
3. `Amount` (`decimal`, обязательный)
   - Должен быть строго больше `0`.
   - Для единицы `each` допускаются только целые значения (`decimal.Truncate(amount) == amount`).
   - После перевода в каноническую единицу и округления (`MidpointRounding.AwayFromZero` до 6 знаков после запятой для массы и объёма) значение должно находиться в диапазоне `(0, 999999999999.999999]`.
4. `Unit` (`string`, обязательный)
   - Валидируется **до** `Amount`. Обрезается (`Trim()`) и сопоставляется без учёта регистра:
     - масса -> `g`: `g` (`×1`), `kg` (`×1000`), `oz` (`×28.349523125`), `lb` (`×453.59237`);
     - объём -> `ml`: `ml` (`×1`), `l` (`×1000`), `fl_oz` (`×29.5735295625`), `qt` (`×946.352946`), `gal` (`×3785.411784`). Имперские обозначения здесь соответствуют жидким мерам США.
     - штуки -> `each`: `each` (`×1`).
5. `CanonicalIngredientId` (`Guid?`, необязательный)
   - `null` допускается (немаппированный ингредиент).
   - `Guid.Empty` отклоняется на уровне валидации (`InvalidRequest`, `Field = "CanonicalIngredientId"`).
   - Непустой GUID должен ссылаться на существующий активный `canonical_ingredient` (`IsActive = true`), иначе возвращается `NotFound` (`Field = "CanonicalIngredientId"`).
6. `IngredientKind` (`string?`, необязательный)
   - Пробельные строки нормализуются в `null`.
   - Непустое значение сопоставляется без учёта регистра и канонизируется к одному из допустимых значений: `Malt`, `Hop`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, `Other`.
   - Если `IngredientKind == null` и указан активный `CanonicalIngredientId`, при сохранении `inventory_item.ingredient_kind` подставляется `canonical_ingredient.kind` (в детерминированный `request_hash` эта подстановка из БД не включается).
   - Явно заданный вид упаковки сохраняется, в том числе когда отличается от вида в Canonical. Если вид и Canonical пропущены, сохраняется `null`.
7. `PurchasedOn` (`DateOnly?`, необязательный)
   - Необязательная дата покупки/поступления (`inventory_item.purchased_on`).

### Выходные данные (`CommandResult<RecordInventoryReceiptResult>`)

При успехе (`IsSuccess = true`, `Error = null`) возвращается `RecordInventoryReceiptResult`:

| Поле | Тип | Описание |
| --- | --- | --- |
| `OperationId` | `Guid` | Идентификатор зафиксированной `domain_operation`. |
| `InventoryItemId` | `Guid` | Идентификатор созданной позиции склада `inventory_item`. |
| `InventoryTransactionId` | `Guid` | Идентификатор строки прихода `inventory_transaction` (`LineNumber = 0`, `Kind = "Receipt"`). |
| `ReceivedAmount` | `decimal` | Исходно зафиксированное количество в канонической единице. |
| `Unit` | `string` | Каноническая единица (`g`, `ml` или `each`). |
| `CommittedAt` | `DateTimeOffset` | Момент фиксации в UTC, усечённый до микросекунд. |
| `WasReplayed` | `bool` | `false` при новой записи; `true` при идемпотентном повторе. |

### Ошибки (`CommandError`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право мутации (`IApplicationActorContext.CanMutateDomain == false`, например viewer/read-only сессия). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"OriginalName"`, `"Unit"`, `"Amount"`, `"CanonicalIngredientId"` или `"IngredientKind"` | Некорректные входные данные или `command == null`. |
| `NotFound` | `"CanonicalIngredientId"` | Канонический ингредиент не найден или неактивен (`IsActive = false`). |
| `Conflict` | `"IdempotencyKey"` | Ключ уже использован с другим `Kind`, `Status != "Committed"` или другим `RequestHash`, либо перехвачено нарушение `uq_domain_operation_idempotency`. |
| `InvalidData` | `"IdempotencyKey"` | Повторный запрос обнаружил повреждённую историческую операцию (отсутствует `CommittedAt` или ожидаемая положительная строка `Receipt`). |

### Гарантии целостности и наблюдаемое поведение

- Внутри транзакции `IUnitOfWork` сначала берётся транзакционная блокировка PostgreSQL `pg_catalog.pg_advisory_xact_lock` на SHA-256 ключе `(ownerId, IdempotencyKey)`, что сериализует конкурентные вызовы с одним ключом и изолирует разных владельцев.
- Проверка идемпотентного повтора выполняется до проверки активности канонического ингредиента: повтор возвращает исторические `OperationId`, `InventoryItemId`, `InventoryTransactionId`, исходное `ReceivedAmount`, `InitialUnit` и `CommittedAt` независимо от последующих списаний остатка или деактивации каноника.
- Если результат коммита неизвестен, команда передаёт `CommitOutcomeUnknownException` вызывающей стороне. Повтор с тем же ключом и данными в новой области выполнения позволяет получить сохранённый результат или создать приход, если первая транзакция была отменена.
- Новая операция атомарно записывает 4 строки (`domain_operation`, `inventory_item` с `PackageState = "Unknown"`, `inventory_transaction`, `domain_audit`); отмена токена до запуска проверяется до открытия транзакции и не выполняет SQL.
- Созданные записи отражаются в `inventory_get_common`, `inventory_get_detailed`, `inventory_list_packages` и `inventory_get_package`.
