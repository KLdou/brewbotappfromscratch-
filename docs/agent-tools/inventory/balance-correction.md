# Коррекция остатка упаковки на складе (`inventory_correct_package_balance`)

Описание проектного (будущего) tool-контракта для standalone-исправления физического остатка конкретной упаковки на складе владельца (например, после перевзвешивания/ревизии).

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IInventoryBalanceCommands.CorrectPackageBalanceAsync`). Runtime AI/API-адаптер ещё не реализован; сценарий описан как будущий tool.

## inventory_correct_package_balance

- **Область:** Склад (`Inventory`)
- **Application-метод:** `IInventoryBalanceCommands.CorrectPackageBalanceAsync(CorrectInventoryPackageBalanceCommand command, CancellationToken cancellationToken = default)`
- **Результат:** `Task<CommandResult<CorrectInventoryPackageBalanceResult>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из доверенного серверного контекста `IApplicationActorContext.UserId`; tool и команда никогда не принимают и не переопределяют `UserId`.
- Если `UserId == Guid.Empty`, команда немедленно (после проверки `CancellationToken`) возвращает ошибку `CommandFailureKind.AuthenticationRequired` с `Field = null`.
- Если `IApplicationActorContext.CanMutateDomain == false` (например, сессия `Viewer` / read-only), команда немедленно возвращает `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`; одного скрытия кнопок в UI недостаточно. Будущий серверный адаптер также проверяет право на запись и передаёт `IdempotencyKey` из доверенных метаданных вызова.

### Входные параметры (`CorrectInventoryPackageBalanceCommand`)

Порядок валидации: `CancellationToken`, аутентификация (`UserId`), право на мутацию (`CanMutateDomain`), `command != null`, `IdempotencyKey`, `PackageId`, `Unit`, `RemainingAmount`, `ExpectedConcurrencyVersion`, `Reason`.

1. `IdempotencyKey` (`string`, обязательный)
   - Обрезается с краёв (`Trim()`), должен быть непустым (не состоящим только из пробелов), не содержать `'\0'`, а в кодировке UTF-8 после trim занимать не более `256` байт.
   - Сравнивается регистрозависимо в пределах одного владельца `(UserId, IdempotencyKey)`.
2. `PackageId` (`Guid`, обязательный)
   - Должен быть непустым (`!= Guid.Empty`). Должен принадлежать текущему владельцу и не быть архивирован (`ArchivedAt == null`).
3. `RemainingAmount` (`decimal`, обязательный)
   - Валидируется после `Unit`. Разделяет правила пересчёта и округления с `inventory_record_receipt`.
   - Допускает буквальный `0` во всех поддерживаемых единицах; `0` не архивирует упаковку автоматически.
   - Отклоняет отрицательные значения, положительные значения, округляющиеся к `0` (underflow), дробные значения для `each`, арифметическое переполнение и значения больше `999999999999.999999` после перевода в каноническую единицу.
   - Для повторного (без изменения) текущего остатка упаковки (`corrected == current`) на новом пути записи возвращается ошибка `InvalidRequest` (`Field = "RemainingAmount"`).
4. `Unit` (`string`, обязательный)
   - Валидируется **до** `RemainingAmount`. Обрезается (`Trim()`) и сопоставляется без учёта регистра:
     - масса -> `g`: `g` (`×1`), `kg` (`×1000`), `oz` (`×28.349523125`), `lb` (`×453.59237`);
     - объём -> `ml`: `ml` (`×1`), `l` (`×1000`), `fl_oz` (`×29.5735295625`), `qt` (`×946.352946`), `gal` (`×3785.411784`). Имперские обозначения соответствуют жидким мерам США;
     - штуки -> `each`: `each` (`×1`).
   - Округление массы и объёма выполняется один раз до 6 знаков (`MidpointRounding.AwayFromZero`).
   - Каноническая единица после перевода должна совпадать с `inventory_item.initial_unit` выбранной упаковки; при несовпадении размерности возвращается `InvalidRequest` (`Field = "Unit"`).
5. `ExpectedConcurrencyVersion` (`long`, обязательный)
   - На входе должен быть `>= 1`.
   - На новом пути записи должен совпадать с текущим `inventory_item.concurrency_version`, при этом `concurrency_version == long.MaxValue` отклоняется конфликтом до инкремента.
6. `Reason` (`string?`, необязательный)
   - Не может содержать `'\0'`.
   - Обрезается с краёв (`Trim()`); `null` или пробельная строка нормализуются к `"Manual balance correction"`.
7. `OccurredAt` (`DateTimeOffset?`, необязательный)
   - Необязательная отметка физического времени ревизии/пересчёта.
   - При наличии переводится в UTC и усекается до микросекундной точности PostgreSQL; `null` остаётся `null`.

### Выходные данные (`CommandResult<CorrectInventoryPackageBalanceResult>`)

При успехе (`IsSuccess = true`, `Error = null`) возвращается `CorrectInventoryPackageBalanceResult`:

| Поле | Тип | Описание |
| --- | --- | --- |
| `OperationId` | `Guid` | Идентификатор зафиксированной `domain_operation`. |
| `PackageId` | `Guid` | Идентификатор скорректированной упаковки `inventory_item`. |
| `InventoryTransactionId` | `Guid` | Идентификатор строки журнала `inventory_transaction` (`LineNumber = 0`, `Kind = "ManualAdjustment"`). |
| `PreviousAmount` | `decimal` | Остаток упаковки до коррекции в канонической единице. |
| `CorrectedAmount` | `decimal` | Новый физический остаток упаковки в канонической единице. |
| `DeltaAmount` | `decimal` | Знаковая дельта (`CorrectedAmount - PreviousAmount`) в канонической единице. |
| `Unit` | `string` | Хранимая каноническая единица упаковки (`g`, `ml` или `each`). |
| `ResultingConcurrencyVersion` | `long` | Версия конкуренции упаковки сразу после данной операции (`ExpectedConcurrencyVersion + 1`). |
| `CommittedAt` | `DateTimeOffset` | Момент фиксации операции в UTC, усечённый до микросекунд. |
| `WasReplayed` | `bool` | `false` при новой записи; `true` при идемпотентном повторе. |
| `Shortfalls` | `IReadOnlyList<InventoryBalanceShortfall>` | Не-null список созданных или усилившихся нехваток по активным резервам (пустой, если новая нехватка не возникла и прежняя не выросла). |

Элемент `InventoryBalanceShortfall`:

| Поле | Тип | Описание |
| --- | --- | --- |
| `Scope` | `InventoryBalanceShortfallScope` | `Package` (резервы, привязанные к этой упаковке) или `CanonicalPool` (свободные от привязки к упаковке резервы по её `CanonicalIngredientId`). Идёт в порядке `Package`, затем `CanonicalPool`. |
| `MissingAmount` | `decimal` | Итоговая нехватка после коррекции в единице результата (`Unit`). |
| `BrewPlanIds` | `IReadOnlyList<Guid>` | Непустой отсортированный список уникальных `BrewPlanId`, участвующих в данном расчёте нехватки. |

### Правила расчёта нехваток и неопределённость при нескольких планах

- Физический баланс сохраняется, даже если после коррекции остаток оказывается меньше активных резервов (например, `173 g -> 73 g` при резерве `100 g` сохраняет `73 g`, записывает `-100 g` `ManualAdjustment` и возвращает `Package`-предупреждение о нехватке `27 g` для затронутого плана).
- Учитываются только активные (`Status = "Active"`) резервы того же владельца с `ReservedAmount > 0` в совпадающей единице `InitialUnit`; `FulfilledAmount` дополнительно не вычитается, а просроченный `ExpiresAt` не исключает активный резерв.
- Привязанные к упаковке резервы учитываются только в своей упаковке (`Package` или уменьшение её вклада свободного остатка `max(0, current - pinned)` в пул). В `CanonicalPool` попадают только резервы с тем же `CanonicalIngredientId`, `InventoryItemId = null` и совпадающей единицей, а пул собирается по неархивированным упаковкам владельца с тем же `CanonicalIngredientId` и единицей. Немаппированная упаковка получает только проверку `Package`.
- При одном участвующем плане вся величина `MissingAmount` относится к нему. При нескольких участвующих планах `MissingAmount` является суммарной нехваткой группы: команда возвращает все участвующие `BrewPlanIds` без распределения дефицита по конкретным планам и без выдумывания приоритетов.

### Ошибки (`CommandError`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право мутации (`IApplicationActorContext.CanMutateDomain == false`, например viewer/read-only сессия). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"PackageId"`, `"Unit"`, `"RemainingAmount"`, `"ExpectedConcurrencyVersion"` или `"Reason"` | Некорректные входные данные, `command == null`, несовместимая с упаковкой размерность (`Unit`) или неизменённый остаток (`RemainingAmount`). |
| `NotFound` | `"PackageId"` | Упаковка не найдена или принадлежит другому владельцу. |
| `Conflict` | `"PackageId"` | Упаковка архивирована (`ArchivedAt != null`). |
| `Conflict` | `"ExpectedConcurrencyVersion"` | Устаревшая версия конкуренции, достигнут `long.MaxValue` или перехвачен `DbUpdateConcurrencyException`. |
| `Conflict` | `"IdempotencyKey"` | Ключ уже использован с другим `Kind`, `Status != "Committed"`, другим `RequestHash` либо перехвачено `uq_domain_operation_idempotency`. |
| `InvalidData` | `"IdempotencyKey"` | При повторе обнаружена повреждённая историческая запись (отсутствует `CommittedAt`, валидная строка `ManualAdjustment` или валидный снимок предупреждений в `domain_audit.details`). |

### Побочные эффекты и неизменность повтора

- Внутри транзакции `IUnitOfWork` сначала берётся транзакционная advisory-блокировка `(ownerId, IdempotencyKey)` (общая с `inventory_record_receipt`), а на новом пути записи — также транзакционная блокировка остатков владельца `(ownerId)` перед чтением упаковки и резервов.
- Операция атомарно обновляет `inventory_item.current_amount` (с проверкой и увеличением `concurrency_version`) и добавляет `domain_operation` (`Kind = "CorrectInventoryPackageBalance"`, `Status = "Committed"`), `inventory_transaction` (`LineNumber = 0`, `Kind = "ManualAdjustment"`, `CorrectionOfId = null`) и `domain_audit` (`EntityKind = "InventoryItem"`, `Action = "InventoryPackageBalanceCorrected"`, `Details` JSONB со снимком `Shortfalls`).
- **Не изменяются:** `inventory_item.initial_amount`, `initial_unit`, `archived_at`, прежние транзакции (включая исходный `Receipt` и его идемпотентный повтор), `inventory_reservation`, планы варки и сессии варки. Фоновые уведомления и сценарии подтверждения в этот контракт не входят.
- **Долговечный replay предупреждений:** повтор с тем же ключом и эквивалентным payload (например, `0.073 kg` вместо `73 g`) возвращает исторический результат и сохранённый в `domain_audit.details` снимок `Shortfalls`, не зависящий от последующих правок остатка, архивирования упаковки или изменений резервов.
- При неизвестном результате коммита команда пробрасывает `CommitOutcomeUnknownException`; повтор в новой области выполнения с тем же ключом и намерением безопасно восстанавливает зафиксированный результат или выполняет коррекцию после отката.

### Пример вызова и результата

Запрос (`CorrectInventoryPackageBalanceCommand`):

```json
{
  "idempotencyKey": "tg-msg-2048",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "remainingAmount": 73,
  "unit": "g",
  "expectedConcurrencyVersion": 1,
  "reason": "Перевзвесили пакет на весах"
}
```

Результат (`CorrectInventoryPackageBalanceResult`):

```json
{
  "operationId": "22222222-2222-2222-2222-222222222222",
  "packageId": "11111111-1111-1111-1111-111111111111",
  "inventoryTransactionId": "33333333-3333-3333-3333-333333333333",
  "previousAmount": 173,
  "correctedAmount": 73,
  "deltaAmount": -100,
  "unit": "g",
  "resultingConcurrencyVersion": 2,
  "committedAt": "2026-12-02T16:10:20.123456Z",
  "wasReplayed": false,
  "shortfalls": [
    {
      "scope": "Package",
      "missingAmount": 27,
      "brewPlanIds": ["44444444-4444-4444-4444-444444444444"]
    }
  ]
}
```

### Связанные сценарии

- [inventory_record_receipt](receipt.md#inventory_record_receipt) — исходный приход упаковки на склад.
- [inventory_list_packages](packages-reservations.md#inventory_list_packages) и [inventory_get_package](packages-reservations.md#inventory_get_package) — просмотр обновлённого остатка и `ConcurrencyVersion` упаковки.
- [inventory_list_active_reservations](packages-reservations.md#inventory_list_active_reservations) — просмотр активных резервов планов варки.
