# Списание остатка упаковки на складе (`inventory_record_waste`)

Описание проектного (будущего) tool-контракта для standalone-списания физического остатка конкретной упаковки на складе владельца (`INV-08`, например: порча, просыпание, истечение срока годности вне варки).

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IInventoryWasteCommands.RecordWasteAsync`). Runtime AI/API-адаптер ещё не реализован; сценарий описан как будущий tool.

## inventory_record_waste

- **Область:** Склад (`Inventory`)
- **Application-метод:** `IInventoryWasteCommands.RecordWasteAsync(RecordInventoryWasteCommand command, CancellationToken cancellationToken = default)`
- **Результат:** `Task<CommandResult<RecordInventoryWasteResult>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из доверенного серверного контекста `IApplicationActorContext.UserId`; tool и команда никогда не принимают и не переопределяют `UserId`.
- Если `UserId == Guid.Empty`, команда немедленно (после проверки `CancellationToken`) возвращает `CommandFailureKind.AuthenticationRequired` с `Field = null`.
- Если `IApplicationActorContext.CanMutateDomain == false` (например, сессия `Viewer` / read-only), команда немедленно возвращает `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`; одного скрытия кнопок в UI недостаточно. Будущий серверный адаптер также проверяет право на запись и передаёт `IdempotencyKey` из доверенных метаданных вызова.

### Входные параметры (`RecordInventoryWasteCommand`)

Порядок валидации: `CancellationToken`, аутентификация (`UserId`), право на мутацию (`CanMutateDomain`), `command != null`, `IdempotencyKey`, `PackageId`, `Unit`, `Amount`, `ExpectedConcurrencyVersion`, `Intent`, `Reason`.

1. `IdempotencyKey` (`string`, обязательный)
   - Обрезается с краёв (`Trim()`), должен быть непустым (не состоящим только из пробелов), не содержать `'\0'`, а в кодировке UTF-8 после trim занимать не более `256` байт.
   - Сравнивается регистрозависимо в пределах одного владельца `(UserId, IdempotencyKey)`.
2. `PackageId` (`Guid`, обязательный)
   - Должен быть непустым (`!= Guid.Empty`). Должен принадлежать текущему владельцу и не быть архивирован (`ArchivedAt == null`).
3. `Amount` (`decimal`, обязательный)
   - Валидируется после `Unit` с теми же единицами и коэффициентами, что и `inventory_record_receipt`, при `allowZero: false`.
   - Должен быть строго положительным (`> 0`). Отклоняет `0`, отрицательные значения, положительные значения, округляющиеся к `0` (underflow), дробные значения для `each`, арифметическое переполнение и значения больше `999999999999.999999` после перевода в каноническую единицу.
4. `Unit` (`string`, обязательный)
   - Валидируется **до** `Amount`. Обрезается (`Trim()`) и сопоставляется без учёта регистра:
     - масса -> `g`: `g` (`×1`), `kg` (`×1000`), `oz` (`×28.349523125`), `lb` (`×453.59237`);
     - объём -> `ml`: `ml` (`×1`), `l` (`×1000`), `fl_oz` (`×29.5735295625`), `qt` (`×946.352946`), `gal` (`×3785.411784`). Имперские обозначения соответствуют жидким мерам США;
     - штуки -> `each`: `each` (`×1`).
   - Округление массы и объёма выполняется один раз до 6 знаков (`MidpointRounding.AwayFromZero`).
   - Каноническая единица после перевода должна совпадать с `inventory_item.initial_unit` выбранной упаковки; при несовпадении размерности возвращается `InvalidRequest` (`Field = "Unit"`).
5. `ExpectedConcurrencyVersion` (`long`, обязательный)
   - На входе должен быть `>= 1`.
   - На новом пути записи должен совпадать с текущим `inventory_item.concurrency_version`, при этом `concurrency_version == long.MaxValue` отклоняется конфликтом до инкремента.
6. `Intent` (`InventoryWasteIntent`, обязательный)
   - Поддерживаемые значения: `Requested = 1` (планируемое списание, которое ещё не произошло физически) и `AlreadyDiscarded = 2` (физическая утрата уже фактически произошла).
   - Значение по умолчанию (`0`) или любое неизвестное значение отклоняются с `InvalidRequest` (`Field = "Intent"`).
   - Адаптер вправе передавать `AlreadyDiscarded` **только** когда пользователь явно сообщил, что физическое списание/выброс уже совершены; при двусмысленной формулировке требуется уточнение до вызова. `Intent` отражает физический факт, а не обход подтверждения.
7. `Reason` (`string`, обязательный)
   - Не может быть `null`, пустым, состоять из пробелов или содержать `'\0'`.
   - Обрезается с краёв (`Trim()`) с сохранением регистра, пунктуации и внутренних пробелов.
8. `OccurredAt` (`DateTimeOffset?`, необязательный)
   - Необязательная отметка физического времени списания.
   - При наличии переводится в UTC и усекается до микросекундной точности PostgreSQL; `null` остаётся `null`.

### Выходные данные (`CommandResult<RecordInventoryWasteResult>`)

Адаптер обязан проверять `RecordInventoryWasteResult.Status` перед тем, как сообщать пользователю о фиксации списания:

| `Status` | Когда возвращается | `OperationId`, `InventoryTransactionId`, `RemainingAmount`, `DeltaAmount`, `CommittedAt` | `PackageConcurrencyVersion` | `MissingPhysicalAmount` | `Shortfalls` |
| --- | --- | --- | --- | --- | --- |
| `Committed` | Физического остатка достаточно и либо нет новой/усилившейся нехватки резервов, либо `Intent == AlreadyDiscarded` | Заполнены (`DeltaAmount = -RequestedAmount`, `RemainingAmount = PreviousAmount - RequestedAmount`) | `ExpectedConcurrencyVersion + 1` | `null` | Новые или усилившиеся нехватки (может быть пустым) |
| `ConfirmationRequired` | Физического остатка достаточно, но `Intent == Requested` и возникает/усиливается нехватка резервов | `null` (запись не выполнена) | Наблюдённая версия упаковки | `null` | Прогнозируемые нехватки по активным резервам |
| `InsufficientPhysicalStock` | `RequestedAmount > PreviousAmount` (для любого `Intent`, проверяется до резервов) | `null` (запись не выполнена) | Наблюдённая версия упаковки | `RequestedAmount - PreviousAmount` | `[]` (пустой список) |

Полный список полей `RecordInventoryWasteResult`:

| Поле | Тип | Описание |
| --- | --- | --- |
| `Status` | `RecordInventoryWasteStatus` | Оценённый исход операции (`Committed`, `ConfirmationRequired`, `InsufficientPhysicalStock`). |
| `OperationId` | `Guid?` | Идентификатор зафиксированной `domain_operation` (`null` при нефиксирующих исходах). |
| `PackageId` | `Guid` | Идентификатор целевой упаковки `inventory_item`. |
| `InventoryTransactionId` | `Guid?` | Идентификатор строки журнала `inventory_transaction` (`LineNumber = 0`, `Kind = "Waste"`, `null` при нефиксирующих исходах). |
| `PreviousAmount` | `decimal` | Наблюдённый (или исторический при повторе) остаток упаковки до списания в `Unit`. |
| `RequestedAmount` | `decimal` | Нормализованное запрошенное количество списания в `Unit`. |
| `RemainingAmount` | `decimal?` | Исторический остаток после списания в `Unit` (`null` при нефиксирующих исходах). |
| `DeltaAmount` | `decimal?` | Отрицательная дельта `-RequestedAmount` в `Unit` (`null` при нефиксирующих исходах). |
| `Unit` | `string` | Каноническая единица упаковки (`g`, `ml` или `each`). |
| `PackageConcurrencyVersion` | `long` | Версия после записи при `Committed` (`ExpectedConcurrencyVersion + 1`) или наблюдённая версия при нефиксирующем исходе. |
| `CommittedAt` | `DateTimeOffset?` | Момент фиксации в UTC, усечённый до микросекунд (`null` при нефиксирующих исходах). |
| `WasReplayed` | `bool` | `true` только при идемпотентном повторе ранее зафиксированного списания; `false` при новой записи и нефиксирующих исходах. |
| `MissingPhysicalAmount` | `decimal?` | Физическая нехватка `RequestedAmount - PreviousAmount` при `InsufficientPhysicalStock`, иначе `null`. |
| `Shortfalls` | `IReadOnlyList<InventoryBalanceShortfall>` | Не-null список нехваток (`Package`, затем `CanonicalPool`). |

### Ошибки (`CommandError`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право мутации (`IApplicationActorContext.CanMutateDomain == false`, например viewer/read-only сессия). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"PackageId"`, `"Unit"`, `"Amount"`, `"ExpectedConcurrencyVersion"`, `"Intent"` или `"Reason"` | Некорректные входные данные, `command == null` или несовместимая с упаковкой размерность (`Unit`). |
| `NotFound` | `"PackageId"` | Упаковка не найдена или принадлежит другому владельцу. |
| `Conflict` | `"PackageId"` | Упаковка архивирована (`ArchivedAt != null`). |
| `Conflict` | `"ExpectedConcurrencyVersion"` | Устаревшая версия конкуренции, достигнут `long.MaxValue` или перехвачен `DbUpdateConcurrencyException`. |
| `Conflict` | `"IdempotencyKey"` | Ключ уже использован с другим `Kind`, `Status != "Committed"`, другим `RequestHash` (включая смену `Intent`) либо перехвачено `uq_domain_operation_idempotency`. |
| `InvalidData` | `"IdempotencyKey"` | При повторе обнаружена повреждённая историческая запись (нет `CommittedAt`, отсутствует или некорректна единственная строка `Waste`, либо повреждён снимок в `domain_audit.details`). |

### Побочные эффекты и неизменность повтора

- Внутри транзакции `IUnitOfWork` сначала берётся транзакционная advisory-блокировка `(ownerId, IdempotencyKey)`, а на новом пути записи — также транзакционная блокировка остатков владельца `(ownerId)` перед чтением упаковки и резервов.
- При `Committed` операция атомарно уменьшает `inventory_item.current_amount` (с увеличением `concurrency_version`) и добавляет `domain_operation` (`Kind = "RecordInventoryWaste"`, `Status = "Committed"`), `inventory_transaction` (`LineNumber = 0`, `Kind = "Waste"`, `AmountDelta = -Amount`, `CorrectionOfId = null`) и `domain_audit` (`EntityKind = "InventoryItem"`, `Action = "InventoryWasteRecorded"`, `Details` JSONB со `schemaVersion: 1`, `previousAmount`, `remainingAmount`, `shortfalls`).
- При `ConfirmationRequired` и `InsufficientPhysicalStock` **ничего не записывается**: не меняются остаток/версия, не создаются строки журнала/аудита и не расходуется `IdempotencyKey`; повтор оценивает актуальное состояние в новой операции, транзакция не удерживается во время ожидания решения пользователя.
- **Не изменяются:** `inventory_item.initial_amount`, `initial_unit`, `archived_at` (даже при списании до `0`), резервы, планы и сессии варки. Подтверждённое списание поверх резервов, правки резервов/планов, привязка к варке (`BRE-04/05/06`), правки схемы БД, фоновые уведомления и транспортные адаптеры остаются вне этого среза.
- **Долговечный replay:** повтор с тем же `IdempotencyKey` и эквивалентным payload (например, `0.050 kg` вместо `50 g`) возвращает исходные `PreviousAmount`, `RemainingAmount`, `DeltaAmount` и сохранённый снимок `Shortfalls`, даже если позже остаток изменился или упаковка архивирована.
- При неизвестном результате коммита команда пробрасывает `CommitOutcomeUnknownException`.

### Пример вызова и результата

Запрос (`RecordInventoryWasteCommand`, упаковка 100 g с резервом 60 g для плана A):

```json
{
  "idempotencyKey": "tg-msg-3012",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "amount": 50,
  "unit": "g",
  "expectedConcurrencyVersion": 1,
  "intent": "AlreadyDiscarded",
  "reason": "Выбросил промокший хмель"
}
```

Результат (`RecordInventoryWasteResult`):

```json
{
  "status": "Committed",
  "operationId": "22222222-2222-2222-2222-222222222222",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "inventoryTransactionId": "33333333-3333-3333-3333-333333333333",
  "previousAmount": 100,
  "requestedAmount": 50,
  "remainingAmount": 50,
  "deltaAmount": -50,
  "unit": "g",
  "packageConcurrencyVersion": 2,
  "committedAt": "2026-12-02T17:10:00.123456Z",
  "wasReplayed": false,
  "missingPhysicalAmount": null,
  "shortfalls": [
    {
      "scope": "Package",
      "missingAmount": 10,
      "brewPlanIds": ["44444444-4444-4444-4444-444444444444"]
    }
  ]
}
```

### Связанные сценарии

- [inventory_correct_package_balance](balance-correction.md#inventory_correct_package_balance) — standalone-пересчёт абсолютного остатка упаковки.
- [inventory_record_receipt](receipt.md#inventory_record_receipt) — приход упаковки на склад.
- [inventory_list_packages](packages-reservations.md#inventory_list_packages) и [inventory_get_package](packages-reservations.md#inventory_get_package) — просмотр остатка и `ConcurrencyVersion` упаковки.
- [inventory_list_active_reservations](packages-reservations.md#inventory_list_active_reservations) — просмотр активных резервов планов варки.
