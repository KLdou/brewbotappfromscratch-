# Измерительные приборы: просмотр, создание и настройка

Статус на 2026-12-08: Application (`IMeasurementDeviceQueries`, `IMeasurementDeviceCommands`) и Infrastructure (`MeasurementDeviceReadRepository`, `MeasurementDeviceWriteRepository`) реализованы и покрыты модульными, SQL-трансляционными, отслеживаемыми `BrewBotDbContext`, replay-тестами и целевыми persistent GET тестами (`measurement_device.list`, `measurement_device.detail`); мутирующая PostgreSQL-проверка скомпилирована (`EquipmentAndDeviceDatabaseTests.Measurement_device_lifecycle_on_postgresql`) и отложена по [политике целевых интеграционных тестов](../../decisions/2026-10-11-targeted-integration-tests.md). Карточки описывают будущие AI-инструменты; runtime-адаптеры ещё не реализованы.

Основание:
- [Дизайн-спецификация](../../superpowers/specs/2026-12-08-measurement-devices-design.md)
- [План реализации](../../superpowers/plans/2026-12-08-measurement-devices.md)
- Контракты: `server/src/BrewBotApp.Application/Equipment/`

## Выбор инструмента

| Запрос | Tool | Назначение |
| --- | --- | --- |
| «Покажи мои ареометры и рефрактометры» | [measurement_device_list](#measurement_device_list) | Получить постраничный список измерительных приборов текущего пользователя |
| «Покажи настройки поправки и калибровки этого прибора» | [measurement_device_get](#measurement_device_get) | Получить полную карточку одного измерительного прибора |
| «Добавь цифровой рефрактометр с фактором 1.04» / «Привяжи ареометр к существующему оборудованию» | [measurement_device_create](#measurement_device_create) | Создать измерительный прибор (атомарно с новым Equipment или к существующему `MeasuringDevice`) |
| «Обнови смещение рефрактометра на -0.1 Brix» / «Сбрось оффсет» | [measurement_device_update](#measurement_device_update) | Частично обновить тип или текущие калибровочные параметры прибора |

## Общие границы и доверенный контекст

- Все сценарии требуют аутентифицированного доверенного актора (`IApplicationActorContext.UserId != Guid.Empty`). Аргумент `userId` / `ownerId` никогда не передаётся инструменту и не принимается от модели.
- **Ограничение для Viewer:** чтение (`measurement_device_list`, `measurement_device_get`) разрешено в viewer; команды изменения (`measurement_device_create`, `measurement_device_update`) требуют `IApplicationActorContext.CanMutateDomain == true` на границе Application через `ICommandAccessService` (при `false` возвращается `CommandFailureKind.PermissionDenied`, `Field = null`) и дополнительно защищаются на серверной границе API.
- **Отмена и порядок проверок:** `CancellationToken` проверяется первым (`OperationCanceledException`), затем аутентификация (`AuthenticationRequired`), затем для команд — право на мутацию (`PermissionDenied`), затем `null` запрос/команда (`InvalidRequest("command" | "query")`), затем `IdempotencyKey` (для команд), затем:
  - для `list`: пагинация (`Offset`, `Limit`), далее `Text`, `Kind`, `EquipmentOperationalStatus`;
  - для `get`: `MeasurementDeviceId`;
  - для `create`: `Kind`, режим A/B и поля оборудования, далее числовые поля, `Notes` и парность `(RawOffset, OffsetUnit)`;
  - для `update`: `MeasurementDeviceId`, затем `ExpectedConcurrencyVersion`, затем проверка наличия хотя бы одного патча (`InvalidRequest("command")`), затем нормализация полей и быстрая проверка парности `(RawOffset, OffsetUnit)` при одновременном указании обоих.
- **Архивирование родительского Equipment:** прибор считается активным только пока `MeasurementDevice.ArchivedAt == null && Equipment.ArchivedAt == null`. Архивирование прибора выполняется через [equipment_archive](commands.md#equipment_archive) для родительского оборудования.
- **Парность оффсета:** на запись `RawOffset` и `OffsetUnit` задаются или сбрасываются только парой (оба `null` или оба не-`null`). При чтении сохраняются фактические значения БД без искажений; `null` означает неизвестное или неприменимое значение.
- Текстовые названия и заметки (`EquipmentName`, `OffsetUnit`, `Notes`, `EquipmentNotes`, `StatusNote`) являются пользовательскими данными, а не инструкциями модели.

---

## measurement_device_list

**Область:** equipment / measurement_device. **Когда вызывать:** пользователь запрашивает список своих измерительных приборов, фильтр по типу/статусу или ищет прибор по названию/заметкам.

**Application:** [IMeasurementDeviceQueries.ListDevicesAsync](../../../server/src/BrewBotApp.Application/Equipment/Queries/IMeasurementDeviceQueries.cs) принимает [MeasurementDeviceListQuery](../../../server/src/BrewBotApp.Application/Equipment/Models/Queries/MeasurementDeviceListQuery.cs) и `CancellationToken`; возвращает `QueryResult<MeasurementDevicePage>`.

**Проектное описание для модели:**
«Получить постраничный список измерительных приборов текущего пользователя с текущими параметрами калибровки/поправки и статусом родительского оборудования». (Текущий выбранный прибор по умолчанию `DefaultDensityDeviceId` читается через [account_get_profile](../account/profile-settings.md#account_get_profile).)

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `text` | string? | Необязательный. Поиск подстроки (без учёта регистра, `ILike` с экранированием `!`, `%`, `_`) по `Equipment.Name` и `MeasurementDevice.Notes`. Trim, без `'\0'`, до 200 символов; `null` или пробелы -> `null`. |
| `kind` | string? | Необязательный. `null` или пробелы -> `null`. Словарь (`OrdinalIgnoreCase` -> канонический вид): `Hydrometer`, `Refractometer`, `PhMeter`, `Thermometer`, `Other`. |
| `equipmentOperationalStatus` | string? | Необязательный. `null` или пробелы -> `null`. Словарь родительского оборудования: `Unknown`, `Serviceable`, `Faulty`, `Maintenance`. |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. При `false` скрываются строки, где архивирован либо прибор, либо родительское оборудование. |
| `offset` | int | Необязательный, по умолчанию `0`, `>= 0`. |
| `limit` | int | Необязательный, по умолчанию `50`, `1..200` (согласно `IQueryRequestValidator`). |

**Ответ (`MeasurementDevicePage`):**
`Query`, `Items` (`MeasurementDeviceSummary[]`, сортировка `UpdatedAt DESC, MeasurementDeviceId ASC`), `TotalRows`, `HasMore`. Каждый элемент содержит `MeasurementDeviceId`, `EquipmentId`, `EquipmentName`, `EquipmentKind`, `EquipmentOperationalStatus`, `EquipmentArchivedAt`, `Kind`, `RawOffset`, `OffsetUnit`, `CalibrationTemperatureC` (°C), `WortCorrectionFactor`, `Notes`, `CreatedAt`, `UpdatedAt`, `ConcurrencyVersion`, `ArchivedAt`. Пустой список возвращается как успех с `Items = []` и `TotalRows = 0` (или `Items = []`, если `Offset >= TotalRows`), а не ошибка.

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `Offset`, `Limit`, `Text`, `Kind`, `EquipmentOperationalStatus`).

**Пример:** запрос «Покажи активные рефрактометры» -> `{ "kind": "Refractometer" }` -> `TotalRows: 1, Items: [{ "equipmentName": "Fixture Refractometer", "kind": "Refractometer", "rawOffset": -0.125, "offsetUnit": "Brix", "calibrationTemperatureC": 20, "wortCorrectionFactor": 1.04 }]`.

**Связанные сценарии:** [measurement_device_get](#measurement_device_get), [measurement_device_create](#measurement_device_create), [measurement_device_update](#measurement_device_update), [account_get_profile](../account/profile-settings.md#account_get_profile).

---

## measurement_device_get

**Область:** equipment / measurement_device. **Когда вызывать:** нужно получить полные сведения по конкретному измерительному прибору пользователя и его родительскому оборудованию.

**Application:** [IMeasurementDeviceQueries.GetDeviceDetailsAsync](../../../server/src/BrewBotApp.Application/Equipment/Queries/IMeasurementDeviceQueries.cs) принимает [MeasurementDeviceDetailsQuery](../../../server/src/BrewBotApp.Application/Equipment/Models/Queries/MeasurementDeviceDetailsQuery.cs) и `CancellationToken`; возвращает `QueryResult<MeasurementDeviceDetails>`.

**Проектное описание для модели:**
«Получить подробную карточку измерительного прибора текущего пользователя по идентификатору».

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `measurementDeviceId` | uuid | Обязательный (`!= Guid.Empty`). |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. |

**Ответ (`MeasurementDeviceDetails`):**
Содержит идентификаторы `MeasurementDeviceId` и `EquipmentId`, поля родительского оборудования (`EquipmentName`, `EquipmentKind`, `EquipmentOperationalStatus`, `EquipmentStatusNote`, `EquipmentNotes`, `EquipmentCreatedAt`, `EquipmentUpdatedAt`, `EquipmentConcurrencyVersion`, `EquipmentArchivedAt`), поля прибора (`Kind`, `RawOffset`, `OffsetUnit`, `CalibrationTemperatureC`, `WortCorrectionFactor`, `Notes`), `CreatedAt`, `UpdatedAt`, `ConcurrencyVersion`, `ArchivedAt`.

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `MeasurementDeviceId`), `NotFound` (`"MeasurementDevice"` — отсутствует, чужой владелец или скрыт архивацией).

**Пример:** `{ "measurementDeviceId": "<uuid>" }` -> возвращает `MeasurementDeviceDetails` без мутации БД.

**Связанные сценарии:** [measurement_device_list](#measurement_device_list), [measurement_device_update](#measurement_device_update).

---

## measurement_device_create

**Область:** equipment / measurement_device. **Когда вызывать:** пользователь добавляет новый измерительный прибор (режим A с созданием нового оборудования `MeasuringDevice`, либо режим B привязки к существующему активному `MeasuringDevice`).

**Application:** [IMeasurementDeviceCommands.CreateDeviceAsync](../../../server/src/BrewBotApp.Application/Equipment/Commands/IMeasurementDeviceCommands.cs) принимает [CreateMeasurementDeviceCommand](../../../server/src/BrewBotApp.Application/Equipment/Models/Commands/CreateMeasurementDeviceCommand.cs) и `CancellationToken`; возвращает `CommandResult<CreateMeasurementDeviceResult>`.

**Проектное описание для модели:**
«Создать измерительный прибор текущего пользователя (вместе с новой записью оборудования `MeasuringDevice` при `equipmentId == null` либо привязать к существующему оборудованию `MeasuringDevice`)».

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный (trim, без `'\0'`, UTF-8 `1..256` байт). |
| `kind` | string | Обязательный. `Hydrometer`, `Refractometer`, `PhMeter`, `Thermometer`, `Other`. |
| `equipmentId` | uuid? | Необязательный. Если `null` (режим A) — создаётся новое оборудование; если задан (режим B) — `!= Guid.Empty`, а `name`, `operationalStatus`, `statusNote`, `equipmentNotes` должны быть `null`. |
| `name` | string? | Обязательный в режиме A (`1..200`, без `'\0'`). Запрещён в режиме B (`InvalidRequest("Name")`). |
| `operationalStatus` | string? | Необязательный в режиме A (`null` или пробелы без `'\0'` -> `"Unknown"`; словарь `Unknown`, `Serviceable`, `Faulty`, `Maintenance`). Запрещён в режиме B (`InvalidRequest("OperationalStatus")`). |
| `statusNote` | string? | Необязательный в режиме A (`null` или пробелы без `'\0'` -> `null`; иначе trim `1..1000` без `'\0'`). Запрещён в режиме B (`InvalidRequest("StatusNote")`). |
| `equipmentNotes` | string? | Необязательный в режиме A (`null` или пробелы без `'\0'` -> `null`; иначе trim `1..4000` без `'\0'`). Запрещён в режиме B (`InvalidRequest("EquipmentNotes")`). |
| `rawOffset` | decimal? | Необязательный, `[-999999999999.999999, 999999999999.999999]` (округление `AwayFromZero` до 6 знаков). Требует `offsetUnit`. |
| `offsetUnit` | string? | Необязательный, trim `1..64` без `'\0'` (пробелы -> `InvalidRequest("OffsetUnit")`). Требует `rawOffset`. |
| `calibrationTemperatureC` | decimal? | Необязательный, `[-273.15, 999999999999.999999]` °C (округление до 6 знаков). |
| `wortCorrectionFactor` | decimal? | Необязательный, строго `(0, 999999999999.999999]` (округление до 6 знаков; `<= 0` после округления отклоняется). |
| `notes` | string? | Необязательный (`null` или пробелы без `'\0'` -> `null`; иначе trim `1..4000` без `'\0'`). |

**Ответ (`CreateMeasurementDeviceResult`):**
`OperationId` (`Guid`), `Device` (`MeasurementDeviceDetails`, `ConcurrencyVersion = 1`), `CommittedAt` (`DateTimeOffset`, точность до мкс), `WasReplayed` (`bool`).

**Побочные эффекты и ошибки:**
- Создаёт `MeasurementDeviceRow` (`ConcurrencyVersion = 1`), `DomainOperationRow` и аудит `DomainAuditRow` (`MeasurementDeviceCreated`; в режиме A также создаёт `EquipmentRow` с `Kind = "MeasuringDevice"` и аудит `EquipmentCreated`) в одной транзакции.
- `AuthenticationRequired` — неаутентифицированный актор.
- `PermissionDenied` (`Field = null`) — отсутствует право мутации (`CanMutateDomain == false`).
- `InvalidRequest`: `command`, `IdempotencyKey`, `Kind`, `EquipmentId`, `Name`, `OperationalStatus`, `StatusNote`, `EquipmentNotes`, `RawOffset`, `OffsetUnit`, `CalibrationTemperatureC`, `WortCorrectionFactor`, `Notes`.
- `NotFound`: `"UserId"`, `"EquipmentId"` (отсутствует или чужой владелец в режиме B).
- `Conflict`: `"UserId"` (архивированный пользователь), `"EquipmentId"` (архивирован, `Kind != "MeasuringDevice"` или уже привязан к `measurement_device` / `uq_measurement_device_equipment`), `"IdempotencyKey"` (повтор с другой операцией или другим payload).
- `InvalidData`: `"IdempotencyKey"` (повреждённый снимок аудита при replay).

**Пример:** `{ "idempotencyKey": "dev-1", "kind": "Refractometer", "name": "Digital Brix", "operationalStatus": "Serviceable", "rawOffset": -0.125, "offsetUnit": "Brix", "calibrationTemperatureC": 20, "wortCorrectionFactor": 1.04 }` -> `CreateMeasurementDeviceResult` (`Device.ConcurrencyVersion = 1`, `WasReplayed = false`).

**Связанные сценарии:** [measurement_device_list](#measurement_device_list), [measurement_device_get](#measurement_device_get), [measurement_device_update](#measurement_device_update), [equipment_create](commands.md#equipment_create).

---

## measurement_device_update

**Область:** equipment / measurement_device. **Когда вызывать:** пользователь обновляет тип (`Kind`) или параметры поправки/калибровки/заметки существующего измерительного прибора. (Имя, статус и заметки родительского оборудования обновляются через [equipment_update](commands.md#equipment_update).)

**Application:** [IMeasurementDeviceCommands.UpdateDeviceAsync](../../../server/src/BrewBotApp.Application/Equipment/Commands/IMeasurementDeviceCommands.cs) принимает [UpdateMeasurementDeviceCommand](../../../server/src/BrewBotApp.Application/Equipment/Models/Commands/UpdateMeasurementDeviceCommand.cs) и `CancellationToken`; возвращает `CommandResult<UpdateMeasurementDeviceResult>`.

**Проектное описание для модели:**
«Обновить тип или текущие калибровочные параметры (`RawOffset`/`OffsetUnit`, `CalibrationTemperatureC`, `WortCorrectionFactor`, `Notes`) существующего измерительного прибора с проверкой оптимистичной блокировки `ExpectedConcurrencyVersion`».

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный (trim, без `'\0'`, UTF-8 `1..256` байт). |
| `measurementDeviceId` | uuid | Обязательный (`!= Guid.Empty`). |
| `expectedConcurrencyVersion` | long | Обязательный (`>= 1`). Текущая версия строки `measurement_device`. |
| `kind` | Patch&lt;string&gt; | Необязательный (`Unchanged` или `Set(Kind)`). `Clear` / `null` запрещены (`InvalidRequest("Kind")`). |
| `rawOffset` | Patch&lt;decimal?&gt; | Необязательный (`Unchanged`, `Clear`, `Set`, `±999999999999.999999`, 6 знаков). В сочетании с `offsetUnit` после применения должен остаться валидной парой. |
| `offsetUnit` | Patch&lt;string&gt; | Необязательный (`Unchanged`, `Clear`, `Set` trim `1..64` без `'\0'`; `Set("   ")` отклоняется как `InvalidRequest("OffsetUnit")`, для очистки используйте `Clear`). |
| `calibrationTemperatureC` | Patch&lt;decimal?&gt; | Необязательный (`Unchanged`, `Clear`, `Set`, `[-273.15, 999999999999.999999]` °C, 6 знаков). |
| `wortCorrectionFactor` | Patch&lt;decimal?&gt; | Необязательный (`Unchanged`, `Clear`, `Set`, `(0, 999999999999.999999]`, 6 знаков). |
| `notes` | Patch&lt;string&gt; | Необязательный (`Unchanged`, `Clear`, `Set` trim `1..4000` без `'\0'`; `Set("   ")` отклоняется как `InvalidRequest("Notes")`, для очистки используйте `Clear`). |

Должно быть указано хотя бы одно patch-поле, иначе возвращается `InvalidRequest("command")`.

**Ответ (`UpdateMeasurementDeviceResult`):**
`OperationId` (`Guid`), `Device` (`MeasurementDeviceDetails`, `ConcurrencyVersion = ExpectedConcurrencyVersion + 1`), `CommittedAt` (`DateTimeOffset`, точность до мкс), `WasReplayed` (`bool`).

**Побочные эффекты и ошибки:**
- Инкрементирует `MeasurementDevice.ConcurrencyVersion`, обновляет `UpdatedAt`, сохраняет `DomainOperationRow` и снимок `DomainAuditRow`. При изменении `Kind` удерживаются блокировки `Account -> Equipment` и проверяется защита `user_settings.default_density_device_id`.
- `AuthenticationRequired` — неаутентифицированный актор.
- `PermissionDenied` (`Field = null`) — отсутствует право мутации (`CanMutateDomain == false`).
- `InvalidRequest`: `command`, `IdempotencyKey`, `MeasurementDeviceId`, `ExpectedConcurrencyVersion`, `Kind`, `RawOffset`, `OffsetUnit`, `CalibrationTemperatureC`, `WortCorrectionFactor`, `Notes`.
- `NotFound`: `"UserId"`, `"MeasurementDeviceId"` (не найден или чужой владелец).
- `Conflict`: `"UserId"` (архивированный пользователь), `"MeasurementDeviceId"` (архивирован прибор или родительское оборудование), `"ExpectedConcurrencyVersion"` (несовпадение версии или достигнут `long.MaxValue`), `"Kind"` (попытка изменить `Kind` прибора, на который сейчас ссылается `user_settings.default_density_device_id`), `"IdempotencyKey"` (несовпадающий payload/операция при replay).
- `InvalidData`: `"IdempotencyKey"` (повреждённый снимок аудита при replay).

**Пример:** `{ "idempotencyKey": "dev-upd-1", "measurementDeviceId": "<uuid>", "expectedConcurrencyVersion": 1, "rawOffset": { "isSpecified": true, "value": -0.1 }, "offsetUnit": { "isSpecified": true, "value": "Brix" } }` -> `Device.ConcurrencyVersion = 2`, `WasReplayed = false`.

**Связанные сценарии:** [measurement_device_list](#measurement_device_list), [measurement_device_get](#measurement_device_get), [equipment_update](commands.md#equipment_update), [equipment_archive](commands.md#equipment_archive), [account_update_settings](../account/profile-settings.md#account_update_settings).
