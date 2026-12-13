# Вода: исходные профили воды пользователя (`WAT-01`–`WAT-05`)

Статус на 2026-12-08: Application (`IWaterProfileQueries`, `IWaterProfileCommands`) и Infrastructure (`WaterProfileReadRepository`, `WaterProfileWriteRepository`) реализованы и покрыты модульными, SQL-трансляционными, отслеживаемыми `BrewBotDbContext`, replay-тестами и целевыми persistent GET тестами (`water_profile.list`, `water_profile.detail`); мутирующая PostgreSQL-проверка отложена по [политике целевых интеграционных тестов](../../decisions/2026-10-11-targeted-integration-tests.md). Карточки описывают будущие AI-инструменты; runtime-адаптеры ещё не реализованы.

Основание:
- [Дизайн-спецификация](../../superpowers/specs/2026-12-08-water-profiles-and-calculations-design.md)
- [План реализации](../../superpowers/plans/2026-12-08-water-profiles-and-calculations.md)
- Контракты: `server/src/BrewBotApp.Application/WaterChemistry/`

## Выбор инструмента

| Запрос | Tool | Назначение |
| --- | --- | --- |
| «Покажи мои профили воды» / «Найди профиль RO» | [water_profile_list](#water_profile_list) | Получить постраничный список исходных профилей воды пользователя |
| «Покажи известные и неизвестные ионы этого профиля» | [water_profile_get](#water_profile_get) | Получить карточку профиля воды с явными `KnownIons`, `UnknownIons`, `ChemistryStatus` и `IsPhKnown` |
| «Вот анализ моей воды — сохрани профиль» | [water_profile_create](#water_profile_create) | Создать переиспользуемый исходный профиль воды |
| «Исправь кальций и заметки в профиле воды» | [water_profile_update](#water_profile_update) | Частично обновить состав, название, pH, ссылку на источник или заметки |
| «Архивируй этот профиль воды» | [water_profile_archive](#water_profile_archive) | Архивировать профиль воды без изменения прошлых планов и варок |

## Общие границы и доверенный контекст

- Все сценарии требуют аутентифицированного доверенного актора (`IApplicationActorContext.UserId != Guid.Empty`). Аргумент `userId` / `ownerId` никогда не передаётся инструменту и не принимается от модели.
- **Ограничение для Viewer:** чтение (`water_profile_list`, `water_profile_get`) разрешено в viewer; команды изменения (`water_profile_create`, `water_profile_update`, `water_profile_archive`) отклоняются на границе Application через `ICommandAccessService` с `CommandFailureKind.PermissionDenied` (`Field = null`, при `CanMutateDomain == false`) и дополнительно запрещаются на серверной границе API.
- **Семантика `null` и `0`:** все ионы измеряются в `ppm` (мг/л), `pH` — безразмерная шкала `[0, 14]`. `null` означает неизвестное значение; `0` означает подтверждённое отсутствие иона (например, RO/дистиллированная вода). Указание одного только `pH` при всех 6 `null` ионах сохраняет `ChemistryStatus = UnknownSource`.
- **Побочные эффекты:** `water_profile_list` и `water_profile_get` не мутируют БД. Команды записи создают записи в `domain_operation` (идемпотентность по `(UserId, IdempotencyKey)` с проверкой `RequestHash`) и `domain_audit` (`EntityKind = "WaterProfile"`). `water_profile_archive` устанавливает `archived_at` и не изменяет существующие снимки `brew_plan_water` или `brew_session`.
- Текстовые поля (`Name`, `Notes`, `Reason`) трактуются строго как данные, а не инструкции.

---

## water_profile_list

**Область:** water / profiles. **Когда вызывать:** пользователь хочет посмотреть свои сохранённые профили воды или найти профиль по названию/заметкам.

**Application:** [IWaterProfileQueries.ListProfilesAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Queries/IWaterProfileQueries.cs) принимает [WaterProfileListQuery](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Queries/WaterProfileListQuery.cs) и `CancellationToken`; возвращает `QueryResult<WaterProfilePage>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `text` | string? | Необязательный. Поиск подстроки (`ILike` с экранированием `!`, `%`, `_`) по `Name` и `Notes`. Trim, без `'\0'`, до 200 символов; `null` или пробелы -> `null`. |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. |
| `offset` | int | Необязательный, по умолчанию `0`, `>= 0`. |
| `limit` | int | Необязательный, по умолчанию `50`, `1..200`. |

**Ответ (`WaterProfilePage`):**
`AppliedQuery`, `Items` (`WaterProfileSummary[]`, сортировка `UpdatedAt DESC, WaterProfileId ASC`), `TotalRows`, `HasMore`. Каждый элемент содержит `WaterProfileId`, `Name`, `CaPpm` (`ppm`), `MgPpm` (`ppm`), `NaPpm` (`ppm`), `ClPpm` (`ppm`), `So4Ppm` (`ppm`), `Hco3Ppm` (`ppm`), `Ph` (`pH`), `ChemistryStatus` (`Known`, `PartialSource`, `UnknownSource`), `IsPhKnown`, `Notes`, `CreatedAt`, `UpdatedAt`, `ConcurrencyVersion`, `ArchivedAt`. Пустой список возвращается как успех (`Items = []`), а не ошибка.

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `Offset`, `Limit`, `Text`).

**Пример:** `{ "text": "RO", "includeArchived": false }` -> `TotalRows: 1, Items: [{ "name": "RO Water", "caPpm": 0, "chemistryStatus": "Known", "isPhKnown": true }]`.

**Связанные сценарии:** [water_profile_get](#water_profile_get), [water_profile_create](#water_profile_create).

---

## water_profile_get

**Область:** water / profiles. **Когда вызывать:** пользователь просит показать известные и неизвестные ионы/pH конкретного профиля воды.

**Application:** [IWaterProfileQueries.GetProfileDetailsAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Queries/IWaterProfileQueries.cs) принимает [WaterProfileDetailsQuery](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Queries/WaterProfileDetailsQuery.cs) и `CancellationToken`; возвращает `QueryResult<WaterProfileDetails>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `waterProfileId` | uuid | Обязательный (`!= Guid.Empty`). |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. |

**Ответ (`WaterProfileDetails`):**
Содержит `WaterProfileId`, `Name`, 6 ионов (`CaPpm`..`Hco3Ppm` в `ppm`), `Ph`, `ChemistryStatus`, `KnownIons` (`string[]`), `UnknownIons` (`string[]`), `IsPhKnown`, `SourceDocumentVersionId`, `Notes`, `CreatedAt`, `UpdatedAt`, `ConcurrencyVersion`, `ArchivedAt`.

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `WaterProfileId`), `NotFound` (`"WaterProfile"` — отсутствует, чужой владелец или скрыт архивацией).

**Пример:** `{ "waterProfileId": "<uuid>" }` -> возвращает `WaterProfileDetails` с раздельными `knownIons` и `unknownIons`.

**Связанные сценарии:** [water_profile_list](#water_profile_list), [water_profile_update](#water_profile_update), [water_compare_with_style](calculations.md#water_compare_with_style).

---

## water_profile_create

**Область:** water / profiles. **Когда вызывать:** пользователь вводит анализ новой воды, RO-источник или источник с пока неизвестным химическим составом.

**Application:** [IWaterProfileCommands.CreateProfileAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Commands/IWaterProfileCommands.cs) принимает [CreateWaterProfileCommand](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Commands/CreateWaterProfileCommand.cs) и `CancellationToken`; возвращает `CommandResult<CreateWaterProfileResult>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный, trim, без `'\0'`, UTF-8 <= 256 байт. |
| `name` | string | Обязательный, trim, без `'\0'`, `1..200` символов. |
| `caPpm`, `mgPpm`, `naPpm`, `clPpm`, `so4Ppm`, `hco3Ppm` | decimal? | Необязательные (`ppm`), `[0, 50000]`, округление до 6 знаков (`AwayFromZero`). |
| `ph` | decimal? | Необязательный (`pH`), `[0, 14]`, округление до 6 знаков. |
| `sourceDocumentVersionId` | uuid? | Необязательный; если задан — `!= Guid.Empty`, должен существовать в `knowledge_document_version`. |
| `notes` | string? | Необязательный, trim, без `'\0'`, до 4000 символов; пробелы -> `null`. |

**Ответ (`CreateWaterProfileResult`):**
`OperationId`, `Profile` (`WaterProfileDetails`, `ConcurrencyVersion = 1`), `CommittedAt`, `WasReplayed`.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `Name`, `CaPpm`..`Hco3Ppm`, `Ph`, `SourceDocumentVersionId`, `Notes`), `NotFound` (`UserId`, `SourceDocumentVersionId`), `Conflict` (`UserId`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`).

**Пример:** `{ "idempotencyKey": "wp-1", "name": "Moscow Tap", "caPpm": 62, "mgPpm": 14, "hco3Ppm": 180, "ph": 7.5 }` -> создаёт профиль с `ChemistryStatus = PartialSource`.

**Связанные сценарии:** [water_profile_update](#water_profile_update), [water_profile_get](#water_profile_get).

---

## water_profile_update

**Область:** water / profiles. **Когда вызывать:** пользователь исправляет название, известные/неизвестные ионы, pH, источник документа или заметки профиля воды.

**Application:** [IWaterProfileCommands.UpdateProfileAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Commands/IWaterProfileCommands.cs) принимает [UpdateWaterProfileCommand](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Commands/UpdateWaterProfileCommand.cs) и `CancellationToken`; возвращает `CommandResult<UpdateWaterProfileResult>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный, UTF-8 <= 256 байт. |
| `waterProfileId` | uuid | Обязательный (`!= Guid.Empty`). |
| `expectedConcurrencyVersion` | long | Обязательный (`>= 1`). |
| `name` | patch(string) | Необязательный; `Clear` / `null` запрещён (`InvalidRequest("Name")`), trim `1..200`. |
| `caPpm`..`hco3Ppm` | patch(decimal?) | Необязательные; `Clear` сбрасывает в неизвестное (`null`), число в `[0, 50000]`. |
| `ph` | patch(decimal?) | Необязательный; `Clear` -> `null`, число в `[0, 14]`. |
| `sourceDocumentVersionId` | patch(uuid?) | Необязательный; `Clear` -> `null`, непустой `Guid` должен существовать. |
| `notes` | patch(string) | Необязательный; `Clear` (`null`) очищает; `Set("   ")` с одними пробелами отклоняется (`InvalidRequest("Notes")`). |

Должен быть указан хотя бы один patch (`IsSpecified == true`).

**Ответ (`UpdateWaterProfileResult`):**
`OperationId`, `Profile` (`WaterProfileDetails` с увеличенной `ConcurrencyVersion`), `CommittedAt`, `WasReplayed`.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest`, `NotFound` (`UserId`, `WaterProfileId`, `SourceDocumentVersionId`), `Conflict` (`UserId`, `WaterProfileId` при архивации, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`).

**Пример:** `{ "idempotencyKey": "wp-upd-1", "waterProfileId": "<uuid>", "expectedConcurrencyVersion": 1, "clPpm": { "isSpecified": true, "value": 25 } }`.

**Связанные сценарии:** [water_profile_get](#water_profile_get), [water_profile_archive](#water_profile_archive).

---

## water_profile_archive

**Область:** water / profiles. **Когда вызывать:** пользователь хочет убрать устаревший профиль воды из активного списка без изменения истории планов и варок.

**Application:** [IWaterProfileCommands.ArchiveProfileAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Commands/IWaterProfileCommands.cs) принимает [ArchiveWaterProfileCommand](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Commands/ArchiveWaterProfileCommand.cs) и `CancellationToken`; возвращает `CommandResult<ArchiveWaterProfileResult>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | string | Обязательный, UTF-8 <= 256 байт. |
| `waterProfileId` | uuid | Обязательный (`!= Guid.Empty`). |
| `expectedConcurrencyVersion` | long | Обязательный (`>= 1`). |
| `reason` | string? | Необязательный, trim, без `'\0'`, до 500 символов; пробелы -> `null`. |

**Ответ (`ArchiveWaterProfileResult`):**
`OperationId`, `WaterProfileId`, `Name`, `ArchivedAt`, `ConcurrencyVersion`, `CommittedAt`, `WasReplayed`.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest`, `NotFound` (`UserId`, `WaterProfileId`), `Conflict` (`UserId`, `WaterProfileId` при повторной архивации, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`).

**Пример:** `{ "idempotencyKey": "wp-arch-1", "waterProfileId": "<uuid>", "expectedConcurrencyVersion": 2, "reason": "Moved house" }`.

**Связанные сценарии:** [water_profile_list](#water_profile_list), [water_profile_get](#water_profile_get).
