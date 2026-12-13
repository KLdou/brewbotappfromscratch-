# Оборудование: создание, изменение, мощности и архивирование

Статус на 2026-12-08: Application (`IEquipmentCommands`) и Infrastructure (`EquipmentWriteRepository`) реализованы и покрыты модульными, отслеживаемыми `BrewBotDbContext` и replay-тестами; мутирующая PostgreSQL-проверка скомпилирована (`EquipmentAndDeviceDatabaseTests`) и отложена по [политике целевых интеграционных тестов](../../decisions/2026-10-11-targeted-integration-tests.md). Карточки описывают будущие AI-инструменты; runtime-адаптеры ещё не реализованы.

Основание:
- [Дизайн-спецификация](../../superpowers/specs/2026-12-08-equipment-commands-occupancy-matching-design.md)
- [План реализации](../../superpowers/plans/2026-12-08-equipment-commands-occupancy-matching.md)
- Контракты: `server/src/BrewBotApp.Application/Equipment/`

## Выбор инструмента

| Запрос | Tool | Назначение |
| --- | --- | --- |
| «Добавь котёл на 35 л с ТЭНами 1000 и 1800 Вт» | [equipment_create](#equipment_create) | Создать профиль оборудования и начальные уровни мощности |
| «У котла сломался ТЭН, отметь неисправным» / «Поправь рабочий максимум» | [equipment_update](#equipment_update) | Изменить имя, техническое состояние, паспортные объёмы, выкипание или заметки |
| «Поменяй мощности котла на 1000, 1800 и 2500 Вт» | [equipment_set_powers](#equipment_set_powers) | Синхронизировать активные уровни мощности (с реактивацией и мягким архивированием) |
| «Убери этот ферментер в архив» | [equipment_archive](#equipment_archive) | Архивировать карточку оборудования без закрытия открытых интервалов варки |

## Общие границы и доверенный контекст

- Все четыре команды требуют аутентифицированного доверенного актора (`IApplicationActorContext.UserId != Guid.Empty`) с правом на мутации (`IApplicationActorContext.CanMutateDomain == true`). Аргумент `userId` / `ownerId` никогда не передаётся инструменту и не принимается от модели.
- **Ограничение для Viewer:** только на чтение; при `CanMutateDomain == false` команды изменения оборудования возвращают `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`.
- **Отмена и порядок проверок:** `CancellationToken` проверяется первым (`OperationCanceledException` до обращения к актору и БД), затем аутентификация (`AuthenticationRequired`) и право мутации (`PermissionDenied`), затем `command == null` -> `InvalidRequest("command")`, затем `IdempotencyKey` -> `InvalidRequest("IdempotencyKey")`, далее специфичные поля команды и `ExpectedConcurrencyVersion` (для update/set-powers/archive). При новой записи во всех четырёх командах проверяется активность владельца (`NotFound("UserId")` / `Conflict("UserId")` для архивированного пользователя).
- **Идемпотентность:** все команды выполняют replay из `DomainOperationRow` / `DomainAuditRow` (снимки JSONB `schemaVersion: 1`). Повтор с тем же `IdempotencyKey` и тем же нормализованным payload возвращает `WasReplayed = true` и исходный результат; повтор с другим payload или другой операцией возвращает `Conflict("IdempotencyKey")`.
- Названия, заметки и `StatusNote` являются пользовательскими данными, а не инструкциями модели.

---

## equipment_create

**Область:** equipment. **Когда вызывать:** пользователь добавляет новую единицу оборудования (котёл, ферментер, мельницу, чиллер, контроллер, измерительное устройство и т.д.).

**Application:** [IEquipmentCommands.CreateEquipmentAsync](../../../server/src/BrewBotApp.Application/Equipment/Commands/IEquipmentCommands.cs) принимает [CreateEquipmentCommand](../../../server/src/BrewBotApp.Application/Equipment/Models/Commands/CreateEquipmentCommand.cs) и `CancellationToken`; возвращает `CommandResult<CreateEquipmentResult>`.

**Проектное описание для модели:**
«Создать новую единицу оборудования текущего пользователя с необязательными объёмными ограничениями (в мл), скоростью выкипания (мл/ч), начальным техническим состоянием и списком мощностей нагрева в Ваттах».

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный. Ключ идемпотентности (trim, без `'\0'`, UTF-8 `1..256` байт). |
| `kind` | string | Обязательный. Закрытый словарь (`OrdinalIgnoreCase` -> канонический вид): `Kettle`, `Fermenter`, `Mill`, `Chiller`, `TemperatureController`, `MeasuringDevice`, `Other`. |
| `name` | string | Обязательный. Название (trim, `1..200`, без `'\0'`). |
| `operationalStatus` | string? | Необязательный. `null` или пробелы -> `"Unknown"`. Словарь: `Unknown`, `Serviceable`, `Faulty`, `Maintenance`. |
| `statusNote` | string? | Необязательный. `null` или пробелы -> `null`; иначе `1..1000` без `'\0'`. |
| `capacityMl` | decimal? | Необязательный. `0..999999999999.999999` мл, округление до 6 знаков; `0` сохраняется как `0`. |
| `workingMinMl` | decimal? | Необязательный. Неотрицательное до 6 знаков. |
| `workingRecommendedMl` | decimal? | Необязательный. Неотрицательное до 6 знаков. |
| `workingMaxMl` | decimal? | Необязательный. Неотрицательное до 6 знаков. |
| `fermentationMaxMl` | decimal? | Необязательный. Неотрицательное до 6 знаков. |
| `boilOffMlPerHour` | decimal? | Необязательный. Скорость выкипания в мл/ч, `>= 0` до 6 знаков. |
| `notes` | string? | Необязательный. `null` или пробелы -> `null`; иначе `1..4000` без `'\0'`. |
| `powerWatts` | int[]? | Необязательный (`null` -> `[]`). До 50 уникальных целых значений `>= 1` (сортируются по возрастанию). |

**Согласованность объёмов:** `WorkingMinMl <= WorkingRecommendedMl <= WorkingMaxMl <= CapacityMl` и `FermentationMaxMl <= CapacityMl`.

**Ошибки:**

| FailureKind | Field | Причина |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | Отсутствует доверенный пользователь (`UserId == Guid.Empty`). |
| `PermissionDenied` | `null` | У актёра отсутствует право мутации (`CanMutateDomain == false`). |
| `InvalidRequest` | `command`, `IdempotencyKey`, `Kind`, `Name`, `OperationalStatus`, `StatusNote`, `CapacityMl`, `WorkingMinMl`, `WorkingRecommendedMl`, `WorkingMaxMl`, `FermentationMaxMl`, `BoilOffMlPerHour`, `Notes`, `PowerWatts` | Нарушение валидации или границ объёмов. |
| `NotFound` | `UserId` | Владелец не найден. |
| `Conflict` | `UserId` / `IdempotencyKey` | Владелец архивирован или ключ идемпотентности занят другим запросом. |
| `InvalidData` | `IdempotencyKey` | Повреждён снимок аудита при replay. |

**Успешный ответ ([CreateEquipmentResult](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/CreateEquipmentResult.cs)):**
`OperationId`, `Equipment` ([EquipmentDetails](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentDetails.cs) с `ConcurrencyVersion = 1` и отсортированными `Powers`), `CommittedAt` (UTC), `WasReplayed`.

**Пример:**
```json
{
  "idempotencyKey": "eq-create-kettle-1",
  "kind": "Kettle",
  "name": "BrewZilla 35L",
  "operationalStatus": "Serviceable",
  "capacityMl": 35000,
  "workingMinMl": 10000,
  "workingRecommendedMl": 25000,
  "workingMaxMl": 32000,
  "boilOffMlPerHour": 2500,
  "powerWatts": [1000, 1800]
}
```

---

## equipment_update

**Область:** equipment. **Когда вызывать:** пользователь обновляет название, паспортные объёмы, скорость выкипания, заметки, техническое состояние (`Faulty`/`Maintenance`/`Serviceable`/`Unknown`) или пояснение статуса.

**Application:** [IEquipmentCommands.UpdateEquipmentAsync](../../../server/src/BrewBotApp.Application/Equipment/Commands/IEquipmentCommands.cs) принимает [UpdateEquipmentCommand](../../../server/src/BrewBotApp.Application/Equipment/Models/Commands/UpdateEquipmentCommand.cs) и `CancellationToken`; возвращает `CommandResult<UpdateEquipmentResult>`.

**Семантика патчей (`EquipmentFieldPatch<T>`):**
- Поле `Kind` **неизменяемо** и не редактируется после создания.
- Минимум одно патч-поле должно быть задано (`IsSpecified == true`), иначе `InvalidRequest("command")`.
- `Name` и `OperationalStatus` **не очищаются** (`Clear` или пробельная строка в `Set("   ")` возвращают `InvalidRequest`).
- Очищаемые поля (`StatusNote`, `CapacityMl`, `WorkingMinMl`, `WorkingRecommendedMl`, `WorkingMaxMl`, `FermentationMaxMl`, `BoilOffMlPerHour`, `Notes`): `Clear` устанавливает `null`, тогда как `Set("   ")` для текстовых полей отклоняется как `InvalidRequest`.
- В репозитории выполняется проверка границ объёмов поверх **объединённого** живого состояния строки и новых значений патча.
- Изменение `OperationalStatus` **никогда не закрывает** открытые интервалы `BrewEquipmentUseRow`. Даже no-op патч продвигает `ConcurrencyVersion`.

**Ошибки:**
- `AuthenticationRequired` (`null`): пустой `UserId`.
- `PermissionDenied` (`null`): отсутствует право на мутации (`CanMutateDomain == false`).
- `InvalidRequest`: `command`, `IdempotencyKey`, `EquipmentId` (`Guid.Empty`), любое патч-поле, `ExpectedConcurrencyVersion` (`<= 0`).
- `NotFound`: `"UserId"` (пользователь отсутствует), `"EquipmentId"` (оборудование отсутствует или принадлежит другому пользователю).
- `Conflict`: `"UserId"` (пользователь архивирован), `"EquipmentId"` (оборудование уже архивировано).
- `Conflict("ExpectedConcurrencyVersion")`: несовпадение версии или достигнут `long.MaxValue`.
- `Conflict("IdempotencyKey")` / `InvalidData("IdempotencyKey")`: конфликт или сбой replay.

**Успешный ответ ([UpdateEquipmentResult](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/UpdateEquipmentResult.cs)):**
`OperationId`, `Equipment` (`EquipmentDetails` с обновлёнными `ConcurrencyVersion`, `UpdatedAt`, активными `Powers` и активным `MeasurementDevice`), `CommittedAt`, `WasReplayed`.

**Пример:**
```json
{
  "idempotencyKey": "eq-upd-fault-1",
  "equipmentId": "0000000c-0000-0000-0000-000000000001",
  "expectedConcurrencyVersion": 1,
  "operationalStatus": { "isSpecified": true, "value": "Faulty" },
  "statusNote": { "isSpecified": true, "value": "Не греет второй ТЭН" }
}
```

---

## equipment_set_powers

**Область:** equipment. **Когда вызывать:** требуется задать актуальный набор уровней нагревательной мощности (в Ваттах) для оборудования.

**Application:** [IEquipmentCommands.SetEquipmentPowersAsync](../../../server/src/BrewBotApp.Application/Equipment/Commands/IEquipmentCommands.cs) принимает [SetEquipmentPowersCommand](../../../server/src/BrewBotApp.Application/Equipment/Models/Commands/SetEquipmentPowersCommand.cs) и `CancellationToken`; возвращает `CommandResult<SetEquipmentPowersResult>`.

**Аргументы:**
- `idempotencyKey` (string, обязательный), `equipmentId` (Guid, `!= Guid.Empty`), `expectedConcurrencyVersion` (long, `>= 1`).
- `powerWatts` (int[], обязательный не-null; пустой `[]` допустим и архивирует все активные уровни; до 50 уникальных целых `>= 1`).

**Побочные эффекты:** Сохраняет совпадающие активные строки, реактивирует ранее архивированные строки с тем же `Watts` (`ArchivedAt = null`, увеличивая их `ConcurrencyVersion`), создаёт новые строки и мягко архивирует исключённые (`ArchivedAt = committedAt`) без физического удаления (`ON DELETE RESTRICT`); увеличивает `ConcurrencyVersion` родительского оборудования.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `EquipmentId`, `PowerWatts`, `ExpectedConcurrencyVersion`), `NotFound` (`"UserId"`, `"EquipmentId"`), `Conflict` (`"UserId"`, `"EquipmentId"`, `ExpectedConcurrencyVersion`, `PowerWatts` при нарушении уникальности `uq_equipment_power_watts`, `IdempotencyKey`), `InvalidData("IdempotencyKey")`.

**Успешный ответ ([SetEquipmentPowersResult](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/SetEquipmentPowersResult.cs)):**
`OperationId`, `EquipmentId`, `EquipmentConcurrencyVersion`, `UpdatedAt`, `Powers` (`IReadOnlyList<EquipmentPower>`, сортировка `Watts ASC, PowerId ASC`), `CommittedAt`, `WasReplayed`.

**Пример:**
```json
{
  "idempotencyKey": "eq-powers-2",
  "equipmentId": "0000000c-0000-0000-0000-000000000001",
  "expectedConcurrencyVersion": 2,
  "powerWatts": [1000, 1800, 2500]
}
```

---

## equipment_archive

**Область:** equipment. **Когда вызывать:** пользователь выводит оборудование из активного списка.

**Application:** [IEquipmentCommands.ArchiveEquipmentAsync](../../../server/src/BrewBotApp.Application/Equipment/Commands/IEquipmentCommands.cs) принимает [ArchiveEquipmentCommand](../../../server/src/BrewBotApp.Application/Equipment/Models/Commands/ArchiveEquipmentCommand.cs) и `CancellationToken`; возвращает `CommandResult<ArchiveEquipmentResult>`.

**Аргументы:** `idempotencyKey` (string, обязательный), `equipmentId` (Guid, `!= Guid.Empty`), `expectedConcurrencyVersion` (long, `>= 1`), `reason` (string?, пробелы нормализуются в `null`, до 500 символов без `'\0'`).

**Побочные эффекты и ответ ([ArchiveEquipmentResult](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/ArchiveEquipmentResult.cs)):**
Устанавливает `ArchivedAt` на карточке оборудования без закрытия открытых интервалов `BrewEquipmentUseRow` и без изменения дочерних строк или `UserSettings`. Возвращает `OperationId`, `EquipmentId`, `Kind`, `Name`, `ArchivedAt`, `ConcurrencyVersion`, `ActiveOccupancies` (`IReadOnlyList<EquipmentOccupancySummary>`), `CommittedAt`, `WasReplayed`.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `EquipmentId`, `Reason`, `ExpectedConcurrencyVersion`), `NotFound` (`"UserId"`, `"EquipmentId"`), `Conflict` (`"UserId"`, `"EquipmentId"`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData("IdempotencyKey")`.

**Пример:**
```json
{
  "idempotencyKey": "eq-arch-1",
  "equipmentId": "0000000c-0000-0000-0000-000000000001",
  "expectedConcurrencyVersion": 3,
  "reason": "Заменено на новый котёл"
}
```
