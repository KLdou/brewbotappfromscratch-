# Профиль пользователя и настройки (`ACC-02`–`ACC-08`)

Описание проектных (будущих) tool-контрактов для чтения профиля и настроек текущего пользователя (`ACC-02`), обновления отображаемого имени профиля (`ACC-03`) и создания/обновления настроек пользователя, включая единицы, часовой пояс, язык, метод/прибор плотности по умолчанию и напоминания (`ACC-04`–`ACC-08`).

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IAccountQueries.GetProfileAsync`, `IAccountCommands.UpdateProfileAsync`, `IAccountCommands.UpdateSettingsAsync`). Модульные тесты и тесты replay пройдены; проверки на реальной PostgreSQL БД (GET и мутирующая запись) отложены по [политике целевых интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md). Runtime AI/API-адаптер ещё не реализован; сценарии описаны как будущие tools.

---

## account_get_profile

- **Область:** Профиль (`Account`)
- **Application-метод:** [`IAccountQueries.GetProfileAsync`](../../../server/src/BrewBotApp.Application/Account/Queries/IAccountQueries.cs)
- **Вход:** Без пользовательских аргументов (кроме `CancellationToken`).
- **Результат:** `Task<QueryResult<`[`AccountProfileDetails`](../../../server/src/BrewBotApp.Application/Account/Models/Results/AccountProfileDetails.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа (`account_get_profile`)

- Идентификатор владельца (`ownerId`) берётся строго из доверенного серверного контекста (`IQueryAccessService.CheckAccess` / `IApplicationActorContext.UserId`). Tool никогда не принимает `UserId`.
- Если `UserId == Guid.Empty` или сессия не аутентифицирована, возвращается `QueryFailureKind.AuthenticationRequired`.
- Сценарий доступен только для чтения; допустим и в режиме `Viewer`.

### Выходные данные (`AccountProfileDetails`)

| Поле | Тип | Описание |
| --- | --- | --- |
| `UserId` | `Guid` | Идентификатор пользователя `app_user.id`. |
| `DisplayName` | `string?` | Отображаемое имя пользователя (`null`, если не задано). |
| `CreatedAt` | `DateTimeOffset` | Время создания профиля (UTC). |
| `UpdatedAt` | `DateTimeOffset` | Время последнего изменения профиля (UTC). |
| `ProfileConcurrencyVersion` | `long` | Текущая версия конкуренции строки `app_user`. |
| `Settings` | [`AccountSettingsDetails`](../../../server/src/BrewBotApp.Application/Account/Models/Results/AccountSettingsDetails.cs)`?` | Текущие настройки пользователя или `null`, если строка `user_settings` ещё не создана. |

### Ошибки (`account_get_profile`)

| `QueryFailureKind` | Когда возникает |
| --- | --- |
| `AuthenticationRequired` | Анонимный/отсутствующий актёр (`UserId == Guid.Empty`). |
| `NotFound` | Запись `app_user` не найдена или архивирована (`ArchivedAt != null`). |

---

## account_update_profile

- **Область:** Профиль (`Account`)
- **Application-метод:** [`IAccountCommands.UpdateProfileAsync`](../../../server/src/BrewBotApp.Application/Account/Commands/IAccountCommands.cs)
- **Вход:** [`UpdateAccountProfileCommand`](../../../server/src/BrewBotApp.Application/Account/Models/Commands/UpdateAccountProfileCommand.cs)
- **Результат:** `Task<CommandResult<`[`UpdateAccountProfileResult`](../../../server/src/BrewBotApp.Application/Account/Models/Results/UpdateAccountProfileResult.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа (`account_update_profile`)

- Идентификатор владельца берётся только из `IApplicationActorContext.UserId`; tool никогда не принимает `UserId`.
- Если `IApplicationActorContext.CanMutateDomain == false` (например, режим `Viewer` / read-only), команда немедленно возвращает `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`; будущий адаптер также обязан проверять право на запись и передавать `IdempotencyKey` из доверенных метаданных вызова.

### Входные параметры (`UpdateAccountProfileCommand`)

Порядок валидации: `CancellationToken`, аутентификация (`UserId`), право на мутацию (`CanMutateDomain`), `command != null`, `IdempotencyKey`, наличие указанного patch-поля (`DisplayName.IsSpecified == true`), значение `DisplayName`, `ExpectedConcurrencyVersion >= 1`.

1. `IdempotencyKey` (`string`, обязательный): `Trim()`, непустой, без `'\0'`, `<= 256` байт UTF-8 после trim.
2. `ExpectedConcurrencyVersion` (`long`, обязательный): `>= 1`.
3. `DisplayName` (`AccountFieldPatch<string>`, обязательный patch):
   - `AccountFieldPatch<string>.Set(value)`: строка `Trim()`, непустая/не только пробелы, без `'\0'`, `<= 200` символов;
   - `AccountFieldPatch<string>.Clear`: очищает `DisplayName` в `null`.

### Выходные данные (`UpdateAccountProfileResult`)

| Поле | Тип | Описание |
| --- | --- | --- |
| `OperationId` | `Guid` | Идентификатор зафиксированной `domain_operation` (`Kind = "UpdateAccountProfile"`). |
| `UserId` | `Guid` | Идентификатор владельца `app_user.id`. |
| `DisplayName` | `string?` | Зафиксированное отображаемое имя (`null`, если очищено). |
| `ProfileConcurrencyVersion` | `long` | Версия конкуренции сразу после операции (`ExpectedConcurrencyVersion + 1`). |
| `UpdatedAt` | `DateTimeOffset` | Время обновления профиля в UTC (усечено до микросекунд). |
| `CommittedAt` | `DateTimeOffset` | Момент фиксации операции в UTC (усечён до микросекунд). |
| `WasReplayed` | `bool` | `false` при новой записи; `true` при идемпотентном повторе. |

### Ошибки (`account_update_profile`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право на доменные мутации (`IApplicationActorContext.CanMutateDomain == false`, например viewer/read-only сессия). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"DisplayName"` или `"ExpectedConcurrencyVersion"` | Нарушение контракта входных параметров или пустой patch (`!DisplayName.IsSpecified`). |
| `NotFound` | `"UserId"` | Запись `app_user` не найдена. |
| `Conflict` | `"UserId"` | Профиль архивирован (`ArchivedAt != null`). |
| `Conflict` | `"ExpectedConcurrencyVersion"` | Устаревшая версия конкуренции, достигнут `long.MaxValue` или `DbUpdateConcurrencyException`. |
| `Conflict` | `"IdempotencyKey"` | Повтор с другим `Kind`, `Status != "Committed"`, другим `RequestHash` или нарушение `uq_domain_operation_idempotency`. |
| `InvalidData` | `"IdempotencyKey"` | При повторе отсутствует `CommittedAt` или повреждён/отсутствует снимок `domain_audit`. |

---

## account_update_settings

- **Область:** Профиль (`Account`)
- **Application-метод:** [`IAccountCommands.UpdateSettingsAsync`](../../../server/src/BrewBotApp.Application/Account/Commands/IAccountCommands.cs)
- **Вход:** [`UpdateAccountSettingsCommand`](../../../server/src/BrewBotApp.Application/Account/Models/Commands/UpdateAccountSettingsCommand.cs)
- **Результат:** `Task<CommandResult<`[`UpdateAccountSettingsResult`](../../../server/src/BrewBotApp.Application/Account/Models/Results/UpdateAccountSettingsResult.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа (`account_update_settings`)

- Идентификатор владельца берётся только из `IApplicationActorContext.UserId`; tool никогда не принимает `UserId`.
- Если `IApplicationActorContext.CanMutateDomain == false` (например, сессия `Viewer` / read-only), команда немедленно возвращает `CommandFailureKind.PermissionDenied` (`Field = null`) на границе Application через `ICommandAccessService`; будущий адаптер также обязан отклонять вызов в сессии `Viewer`.

### Входные параметры (`UpdateAccountSettingsCommand`)

Порядок валидации: `CancellationToken`, аутентификация (`UserId`), право на мутацию (`CanMutateDomain`), `command != null`, `IdempotencyKey`, хотя бы одно заданное patch-поле (`IsSpecified == true`), нормализация и проверка каждого указанного поля, затем проверка пары `(ExpectedConcurrencyVersion, TimeZone)`.

1. `IdempotencyKey` (`string`, обязательный): `Trim()`, непустой, без `'\0'`, `<= 256` байт UTF-8 после trim.
2. `ExpectedConcurrencyVersion` (`long?`): `null` для первичного создания `user_settings`, либо `>= 1` для обновления существующих настроек.
3. `TimeZone` (`AccountFieldPatch<string>`, не сбрасывается в `null`; обязателен при `ExpectedConcurrencyVersion == null`): IANA-идентификатор часового пояса (`"UTC"` или валидный IANA ID, `<= 100` символов, Windows-only ID вроде `"Russian Standard Time"` отклоняются).
4. `Language` (`AccountFieldPatch<string>`, не сбрасывается в `null`; по умолчанию `"ru"` при создании): BCP-47 тег `<= 16` символов (`^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$`), нормализуется к каноническому регистру (например, `en-US`, `ru`).
5. `UnitSystem` (`AccountFieldPatch<string>`, не сбрасывается в `null`; по умолчанию `"Metric"` при создании): `"Metric"` | `"Imperial"`.
6. `DensityUnit` (`AccountFieldPatch<string>`, не сбрасывается в `null`; по умолчанию `"Brix"` при создании): `"Brix"` | `"SG"`.
7. `DensityMethod` (`AccountFieldPatch<string>`, допускает `Clear`; по умолчанию `null` при создании): `"Hydrometer"` | `"Refractometer"` | `Clear`.
8. `DefaultDensityDeviceId` (`AccountFieldPatch<Guid?>`, допускает `Clear`; по умолчанию `null` при создании): идентификатор прибора (`!= Guid.Empty`) или `Clear`.
9. `RemindersEnabled` (`AccountFieldPatch<bool?>`, не сбрасывается в `null`; по умолчанию `true` при создании): признак включения напоминаний (`bool`).
10. `RepeatSeconds` (`AccountFieldPatch<int?>`, не сбрасывается в `null`; по умолчанию `300` при создании): целое число в диапазоне `1..86400` секунд. При частичном обновлении, если `RepeatSeconds` не передан, проверяется эффективное сохранённое значение (`1..86400`, без автоматического обрезания/подмены); сохранённое значение вне диапазона исправляется явной передачей валидного `RepeatSeconds`.

### Правила согласованности прибора и метода плотности (`ACC-06`)

- При задании `DefaultDensityDeviceId`: прибор и связанное оборудование должны принадлежать владельцу (`NotFound`), не быть архивированными (`Conflict`) и иметь `Kind` `"Hydrometer"` или `"Refractometer"` (`InvalidRequest("DefaultDensityDeviceId")`). Если `DensityMethod` не указан, он автоматически выравнивается по `device.Kind`; явный `Clear` или другой `DensityMethod` отклоняется с `InvalidRequest("DensityMethod")`.
- При изменении или очистке `DensityMethod` без указания `DefaultDensityDeviceId`: несовместимый сохранённый `DefaultDensityDeviceId` автоматически очищается в `null`.

### Выходные данные (`UpdateAccountSettingsResult`)

| Поле | Тип | Описание |
| --- | --- | --- |
| `OperationId` | `Guid` | Идентификатор `domain_operation` (`Kind = "UpdateAccountSettings"`). |
| `Settings` | [`AccountSettingsDetails`](../../../server/src/BrewBotApp.Application/Account/Models/Results/AccountSettingsDetails.cs) | Итоговое состояние настроек пользователя (`Id`, `TimeZone`, `Language`, `UnitSystem`, `DensityUnit`, `DensityMethod`, `DefaultDensityDeviceId`, `DefaultDensityDevice`, `RemindersEnabled`, `RepeatSeconds`, `CreatedAt`, `UpdatedAt`, `ConcurrencyVersion`). |
| `WasCreated` | `bool` | `true`, если запись `user_settings` была создана в этой операции. |
| `CommittedAt` | `DateTimeOffset` | Момент фиксации в UTC (усечён до микросекунд). |
| `WasReplayed` | `bool` | `false` при новой записи; `true` при идемпотентном повторе. |

### Ошибки (`account_update_settings`)

| `CommandFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `IApplicationActorContext.UserId == Guid.Empty`. |
| `PermissionDenied` | `null` | У актёра отсутствует право на доменные мутации (`IApplicationActorContext.CanMutateDomain == false`). |
| `InvalidRequest` | `"command"`, `"IdempotencyKey"`, `"TimeZone"`, `"Language"`, `"UnitSystem"`, `"DensityUnit"`, `"DensityMethod"`, `"DefaultDensityDeviceId"`, `"RemindersEnabled"`, `"RepeatSeconds"` или `"ExpectedConcurrencyVersion"` | Некорректные входные данные, отсутствие `TimeZone` при создании или пустой patch. |
| `NotFound` | `"UserId"` | Запись `app_user` не найдена. |
| `Conflict` | `"UserId"` | Пользователь архивирован (`ArchivedAt != null`). |
| `NotFound` | `"DefaultDensityDeviceId"` | Прибор измерения не найден или принадлежит другому владельцу. |
| `Conflict` | `"DefaultDensityDeviceId"` | Прибор измерения или его оборудование архивированы. |
| `Conflict` | `"ExpectedConcurrencyVersion"` | Настройки уже существуют при `ExpectedConcurrencyVersion == null`, отсутствуют при `ExpectedConcurrencyVersion != null`, устарела версия или нарушено ограничение `uq_user_settings_one_per_user`. |
| `Conflict` | `"IdempotencyKey"` | Повтор с другим `Kind`, `Status != "Committed"`, другим `RequestHash` или нарушение `uq_domain_operation_idempotency`. |
| `InvalidData` | `"RepeatSeconds"` | При частичном обновлении (`RepeatSeconds` не указан) сохранённое значение `repeat_seconds` выходит за `1..86400`; запись отклоняется без мутаций до явного исправления валидным `RepeatSeconds`. |
| `InvalidData` | `"IdempotencyKey"` | При повторе отсутствует `CommittedAt` или повреждён/отсутствует снимок `domain_audit` (включая `repeatSeconds` вне `1..86400` в v1-снимке). Валидный исторический снимок повторяется независимо от текущего состояния `user_settings`. |
