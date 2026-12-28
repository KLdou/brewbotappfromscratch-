# Замеры: запись и исправление наблюдений варки

**Статус:** будущая карточка; runtime-адаптер и схема провайдера не реализованы.
Контракты Application и Infrastructure реализованы в Slice 8A (MES-01…05).
Контракты чтения списка ([`brew_measurement_list`](list.md)) и карточки ([`brew_measurement_get`](detail.md)) не изменяются.

---

## brew_measurement_record

**Application:** [`IBrewMeasurementCommands.RecordAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Commands/IBrewMeasurementCommands.cs)
принимает [`RecordBrewMeasurementCommand`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/RecordBrewMeasurementCommand.cs)
и `CancellationToken`, возвращает `CommandResult<BrewMeasurementWriteResult>`.

### Когда вызывать

Для записи нового фактического наблюдения (`BrewMeasurement` + неизменяемая ревизия 1 `MeasurementRevision` + событие `MeasurementRecorded`)
в принадлежащей пользователю варке (`BrewSession`) в статусах `Brewing`, `Fermenting`, `Packaging`, а также для позднего ввода в `Completed`.
Несколько показаний за одну дату допустимы. Запись наблюдения не меняет статус варки, план, рецепт, шаги, склад, роли выбора и напоминания.
В отменённой (`Cancelled`) или архивированной варке запись запрещена.

### Аргументы

| Имя | Тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязателен. После `Trim()` не пустой, без `\0`, до 256 байт UTF-8. Генерируется адаптером/клиентом. |
| `brewSessionId` | `string` (UUID) | Обязателен (`Guid.Empty` → `InvalidRequest`, поле `BrewSessionId`). |
| `expectedSessionConcurrencyVersion` | `long` | Обязателен, `>= 1`. Текущая версия берётся из [`brew_session_get_progress`](../sessions/lifecycle-and-steps.md#brew_session_get_progress). |
| `observation.kind` | `string` | Обязателен (`[JsonRequired]`). Допустимы (без учёта регистра): `Density`, `PH`, `Temperature`, `Volume`. |
| `observation.rawValue` | `decimal` | Обязателен (`[JsonRequired]`; пропуск ключа при JSON-десериализации вызывает `JsonException` и не превращается в `0`, явный `0` допустим для объёма/pH). Точная представимость в `numeric(28,12)` без округления (до 12 значащих дробных и до 16 целых разрядов). Диапазоны: `SG > 0`; `Brix` — любое `numeric(28,12)` (включая отрицательное); `pH ∈ [0, 14]`; `C >= -273.15`; `F >= -459.67`; `Volume >= 0`. |
| `observation.observedOn` | `string` (`DateOnly`) | Обязательная календарная дата наблюдения (`[JsonRequired]`, не `default`). Достаточна для всех видов без указания времени суток. |
| `observation.rawUnit` | `string?` | Для `Density` может быть опущен (берётся из `UserSettings.DensityUnit`: `SG` или `Brix`). Для остальных видов обязателен: `PH` → `pH`; `Temperature` → `C`, `F`; `Volume` → `ml`, `L`, `US_fl_oz`, `US_qt`, `US_gal` (неоднозначное `gal` отклоняется). |
| `observation.method` | `string?` | Явные значения приоритетны. Допустимы: `Density` → `Hydrometer`, `Refractometer`; `PH` → `PhMeter`, `Other`, `Unknown`; `Temperature` → `Thermometer`, `Other`, `Unknown`; `Volume` → `Volumetric`, `Other`, `Unknown`. Если задан `deviceId`, метод должен совпадать с видом прибора (или может быть опущен — берётся вид прибора). Для `Density` при опущенных `method` и `deviceId` допускается согласованный `UserSettings.DefaultDensityDeviceId` либо `UserSettings.DensityMethod`; при отсутствии/противоречии → `InvalidRequest` (`Method`). Для остальных видов при отсутствии метода и прибора подставляется `Unknown`. |
| `observation.deviceId` | `string?` (UUID) | Необязателен (`Guid.Empty` → `InvalidRequest`, `DeviceId`). Прибор и родительское оборудование должны принадлежать владельцу и быть активными. Снимок имени и калибровки берётся с сервера; клиент калибровку не передаёт. |
| `observation.observedTimeZone` | `string?` | Необязателен при записи (берётся IANA ID из `UserSettings.TimeZone`; при отсутствии → `InvalidRequest`, `ObservedTimeZone`). Проверенный IANA ID или `UTC` (до 100 символов). |
| `observation.observedAt` | `string?` (`DateTimeOffset?`) | Необязательный точный момент (`TimePrecision = "Instant"`). Допустимый диапазон UTC по `BrewSessionValidation`: `1970-01-01T00:00:00Z` … `2999-12-31T23:59:59Z`. При `null` сохраняется `TimePrecision = "Date"` и `ObservedAt = null`. При наличии сохраняется в UTC с точностью до микросекунд (доли микросекунды отклоняются → `InvalidRequest`, `ObservedAt`) и проверяется совпадение календарной даты в `observedTimeZone` с `observedOn` (несовпадение → `InvalidRequest`, `ObservedOn`). |
| `observation.stage` | `string` | По умолчанию `"Unknown"`. Допустимы: `Mash`, `PreBoil`, `Boil`, `PostBoil`, `IntoFermenter`, `Fermentation`, `Packaging`, `Other`, `Unknown`. Для `PH` (MES-02) в 8A допустима **только** стадия `Mash` (любая другая, включая `Unknown`, отклоняется с `InvalidRequest`, поле `Stage`, без молчаливой подстановки). Поздний ввод не выводит стадию из статуса варки. |
| `observation.stepId` | `string?` (UUID) | Необязателен (`Guid.Empty` → `InvalidRequest`, `StepId`). Должен принадлежать владельцу и этой же сессии. |
| `observation.fermentationContext` | `string` | По умолчанию `"Unknown"`. Допустимы: `BeforeAlcohol`, `AlcoholPresent`, `Unknown`. |
| `observation.temperatureC` | `decimal?` | Необязательная температура образца в °C (`>= -273.15`, точная представимость в `numeric(18,6)`). |
| `observation.notes` | `string?` | Необязательные заметки (до 4000 символов после `Trim()`, пустые/пробельные → `null`, без `\0`). |

Аргументы `userId`, прав, калибровки, рассчитанных значений, номера ревизии и `IsVoid` отсутствуют.

---

## brew_measurement_revise

**Application:** [`IBrewMeasurementCommands.ReviseAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Commands/IBrewMeasurementCommands.cs)
принимает [`ReviseBrewMeasurementCommand`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/ReviseBrewMeasurementCommand.cs)
и `CancellationToken`, возвращает `CommandResult<BrewMeasurementWriteResult>`.

### Когда вызывать

Для создания новой неизменяемой ревизии (`RevisionNumber + 1`) существующего наблюдения с сохранением `MeasurementId` и полной истории прошлых ревизий и их поправок.
Если наблюдение назначено на одну или несколько ролей (`OG`, `FG`, `PreBoilGravity`, `PreBoilVolume`, `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`), команда сначала возвращает предварительный просмотр последствий (`Committed = false`, без изменений в БД) и требует повторного вызова с тем же `idempotencyKey`, теми же данными и выданным `confirmedPreviewHash`.
Совместимая правка сохраняет роль за тем же наблюдением, добавляет поправку для новой ревизии и, если замер выбран хотя бы в одной роли, в той же транзакции атомарно пересчитывает `ActualResult` (`BrewCalculation` + входы + обновление `BrewSession.CurrentCalculationId` без лишнего сдвига версии сессии). Невыбранный замер при `Revise` (и `Record`) не запускает пересчёт `ActualResult` и не меняет `CurrentCalculationId`. Прежние поправки и расчёты остаются в истории. При проверке ролей сначала проверяется совместимость текущей сохранённой ревизии со **всеми** назначенными ролями (`InvalidData`, `Selections`), и только затем совместимость предлагаемого наблюдения со всеми назначенными ролями (`Conflict`, `Selections`). Ошибка пересчёта `ActualResult` откатывает всю транзакцию (HTTP API и runtime AI-адаптер ещё не реализованы; Application/Infrastructure GET-чтения MES-09 реализованы в [`actual-results.md`](actual-results.md)).

При `Revise` действуют [общие правила поправок](selection-and-corrections.md#правила-и-границы-применимости-поправок).
Для ареометра и рефрактометра несовместимая единица смещения даже без числа либо число
без единицы дают `Unavailable` (`UnsupportedInstrumentOffsetUnit`). При правке выбранной
`OG` выполняется попытка пересчёта зависимой `FG` рефрактометра с `AlcoholPresent`:
сначала проверяются ранние входные условия самой `FG` — не-`Brix` исходная единица (`RefractometerRequiresRawBrix`)
и неподходящая/отсутствующая единица смещения (`UnsupportedInstrumentOffsetUnit`), которые возвращают
собственные причины без ссылки на `OG`. Только после этих ранних проверок для `AlcoholPresent`
различаются отсутствие выбранной `OG` (`MissingSelectedOriginalGravity`) и непригодность выбранной `OG`
(`UnavailableOriginalGravity`), а последующие расчётные проверки формулы (включая WCF) выполняются далее.

### Аргументы

Помимо `idempotencyKey`, `brewSessionId`, `expectedSessionConcurrencyVersion`, поле `observation` имеет отдельный тип [`BrewObservationReplacement`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/BrewObservationReplacement.cs) без значений по умолчанию и с обязательным присутствием **всех 13 ключей** (`[JsonRequired]`): `kind`, `rawValue`, `observedOn`, `rawUnit`, `method`, `deviceId`, `observedTimeZone`, `observedAt`, `stage`, `stepId`, `fermentationContext`, `temperatureC`, `notes`.
Пропуск любого из 13 ключей отклоняется десериализацией (`JsonException`). Поля `rawUnit`, `method`, `observedTimeZone`, `kind`, `stage`, `fermentationContext` обязательны и non-nullable (скрытой подстановки из текущих настроек нет; для `PH` по-прежнему требуется `stage = "Mash"`). Nullable-поля (`deviceId`, `observedAt`, `stepId`, `temperatureC`, `notes`) допускают явный `null`, но сам ключ опускать нельзя.

| Имя | Тип | Обязательность и правила |
| --- | --- | --- |
| `measurementId` | `string` (UUID) | Обязателен (`Guid.Empty` → `InvalidRequest`, `MeasurementId`). |
| `expectedCurrentRevisionId` | `string` (UUID) | Обязателен (`Guid.Empty` → `InvalidRequest`, `ExpectedCurrentRevisionId`). Берётся из [`brew_measurement_get`](detail.md) или [`brew_measurement_list`](list.md). |
| `confirmedPreviewHash` | `string?` | `null` при обычном исправлении невыбранного замера или на шаге предварительного просмотра выбранного замера; 64 строчных hex-символа (`^[0-9a-f]{64}$`) на шаге подтверждения. Сам по себе клиентский хеш означает лишь совпадение намерения и не даёт права на запись без доверенного серверного подтверждения. |

При неизменном `deviceId` сохраняется прежний снимок имени и калибровки прибора (даже если прибор был архивирован или перенастроен). Смена `deviceId` делает свежий снимок активного прибора владельца; снятие `deviceId` (`null`) обнуляет только поля снимка прибора.

---

## Доверие, ответ, ошибки и replay

- **Доступ:** требуется аутентифицированный actor с правом доменной мутации (`ICommandAccessService.CheckMutationAccess`). Проверка доступа выполняется до replay и валидации; отзыв права записи блокирует даже replay с `PermissionDenied`. Viewer получает `PermissionDenied` до валидации и БД. Отмена выбрасывает `OperationCanceledException`.
- **Граница доверия и срок подтверждения выбранной правки:**
  - Предварительный просмотр (`BrewMeasurementChangePreview`) выдаётся с временными метками `IssuedAtUtc` и `ExpiresAtUtc` (UTC до микросекунд, срок действия **ровно 30 минут**), однозначными внутренними кодами последствий, участвующими в хеше `BrewMeasurementRevisePreview:v3` (отдельным строковым полем DTO коды не выдаются; хеш привязан к `currentRevisionId` и положительному `RevisionNumber` цели, к ролям цели с их ID и версиями, а также к фактической зависимости `OG`/`FG` — отсутствию, наличию, ID/версиям назначения/замера/ревизии, методу и контексту), и точными читаемыми `Consequences`: автоматическое создание `ActualResult` отражается в хеше кодами `CurrentCalculationReplaced` (при наличии прежнего расчёта с сохранением истории) либо `ActualResultCreated` (при его отсутствии) вместо прежнего `CurrentCalculationCleared`; при правке самой зависимой `FG` рефрактометра с `AlcoholPresent` при выбранной `OG` в хеш включается `FgCorrectionAttemptsSelectedOg`, а при правке `OG` при выбранной зависимой `FG` — `DependentFgCorrectionRecalculated`, причём в обоих случаях текст `Consequences` формулируется условно (попытка расчёта по выбранной/исправленной `OG`, либо `Unavailable` при недоступных входах `FG` или `OG`, без обещания готового расчёта при непригодных входах `FG` или при одном лишь наличии `OG`); `OG` влияет на `ABV`, а не на `IBU`/эффективность; `PreBoilGravity` включает в хеш `RolePreBoilGravityAffectsIbu` и объясняет влияние на Tinseth IBU; `PostBoilVolume` сохраняет `RoleVolumeCheckpointAffected:PostBoilVolume`, включает `RolePostBoilVolumeAffectsIbu` и объясняет влияние на Tinseth IBU. Изменившийся набор последствий инвалидирует только незавершённые preview (их нужно перевыпустить), не уже записанные операции. Между preview и подтверждением открытых транзакций БД нет.
  - Запись подтверждённой правки выбранного наблюдения требует доверенного серверного контекста [`IBrewMeasurementConfirmationContext`](../../../server/src/BrewBotApp.Application/BrewMeasurements/IBrewMeasurementConfirmationContext.cs) (передаётся через DI, **никогда** из аргументов tool, JSON клиента или LLM). По умолчанию зарегистрирован [`UnavailableBrewMeasurementConfirmationContext`](../../../server/src/BrewBotApp.Application/BrewMeasurements/UnavailableBrewMeasurementConfirmationContext.cs) (`Current = null`), поэтому до появления доверенного адаптера подтверждение закрыто (fail-closed → `PermissionDenied`, без записей).
  - **Контракт поставщика свидетельства:** все временные метки свидетельства (`IssuedAtUtc`, `ExpiresAtUtc`, `ConfirmedAtUtc`) должны быть в UTC с точностью **1 мкс** (кратно `10` тикам `DateTimeOffset`); поставщик обязан отбросить остаток `100 нс` до передачи свидетельства. Уже переданное некорректное подтверждение с субмикросекундной долей не округляется и отклоняется с `Conflict` (`ConfirmedPreviewHash`). Серверная проверка срока (`IssuedAtUtc <= ConfirmedAtUtc <= now < ExpiresAtUtc`) выполняется по серверному `TimeProvider` UTC (усечённому до 1 мкс) **после** завершения чтения зависимостей и доверенного сообщения, тем же моментом `now` датируется запись (без замены `ConfirmedAtUtc`).
  - Доверенное свидетельство содержит ровно одно из двух: принадлежащий тому же владельцу `SourceMessageId` (`conversation_message` с `Role = "User"`, `Kind ∈ {"Text", "VoiceTranscript"}`, без противоречия `BrewSessionId`) либо 32-байтовый `CallbackDigest` проверенного адаптером ответа. Свидетельство сохраняется в колонках `domain_operation` (`confirmed_at`, `confirmed_preview_hash`, `confirmation_source_message_id` / `confirmation_callback_digest`) и никогда не попадает в аргументы/ответ tool, логи или JSON-аудит.
  - Отсутствие доверенного согласия, неверный субъект или некорректное свидетельство → `PermissionDenied`. Несовпадающая цель/ключ/операция, изменённые данные/калибровка или истечение 30-минутного срока (начиная с `now >= ExpiresAtUtc`) → `Conflict` (`ConfirmedPreviewHash`), после чего можно запросить новый preview без подтверждения.
- **Ответ (`BrewMeasurementWriteResult`):** `BrewSessionId`, `MeasurementId`, `SessionConcurrencyVersion`, `Committed`, `WasReplayed`, `OperationId?`, `RevisionId?`, `RevisionNumber?`, `CommittedAt?`, `Observation` ([`BrewObservationSnapshot`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewObservationSnapshot.cs)), `Preview?` ([`BrewMeasurementChangePreview`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementChangePreview.cs)).
  - При preview (`Committed = false`): `SessionConcurrencyVersion` не увеличен, `OperationId/RevisionId/RevisionNumber/CommittedAt = null`, `Observation` содержит предлагаемый снимок, `Preview` содержит `CurrentRevisionId`, `CurrentObservation`, отсортированные `AffectedRoles`, `CurrentCalculationId?`, `Consequences`, `IssuedAtUtc`, `ExpiresAtUtc` и `PreviewHash`.
  - При записи (`Committed = true`): `Preview = null`, все идентификаторы и `CommittedAt` заполнены.
- **Идемпотентность (replay):** повторный вызов с тем же `idempotencyKey` и идентичным нормализованным намерением возвращает исходный сохранённый ответ с `WasReplayed = true` (после проверки доступа actor, но до проверки изменившейся сессии/настроек, прибора, выбора ролей и свежести подтверждения; `CurrentRevisionId` и текущая ревизия не читаются — `R2` после `R3` возвращает исходную `R2` даже при равных `CreatedAt`).
  - Целостность проверяется по **двум** независимым источникам: JSON-аудиту (`EntityId`, версия ответа `expected + 1`, номер ревизии, признак/хеш подтверждения и поля намерения) и узкой no-tracking проекции неизменяемой ревизии (`ownerId + operationId`, ровно одна строка без дублей и с owned-замером той же сессии; `MeasurementKind`, `BrewSessionId`, `MeasurementId`, `RevisionId`, `RevisionNumber`, `CreatedAt == CommittedAt`, `IsVoid = false` и все поля `BrewObservationSnapshot`).
  - Свидетельство подтверждения сверяется по `domain_operation` (`confirmed_preview_hash`, `0 <= CommittedAt - ConfirmedAt < 30 минут` без проверки по текущим часам — `0` и `29:59.999999` допустимы даже спустя месяц, а ровно `30 минут`, больше и будущее отклоняются — и ровно один источник: непустой `confirmation_source_message_id` — не путать с обычным `source_message_id` — либо 32-байтовый `confirmation_callback_digest`). Для неподтверждённых операций все четыре поля обязаны быть `null`. Для исторических подтверждённых `Revise` 8A (до `563514c`) допускаются все четыре пустых поля при обязательном совпадающем `confirmedPreviewHash` в аудите (без достраивания свидетельства). Повтор не вызывает калькулятор и провайдер подтверждения и не имеет побочных эффектов в БД; любое расхождение, отсутствие/дубль ревизии или частичное/противоречивое свидетельство → `InvalidData` (`IdempotencyKey`) с чистым откатом без записей, flush и commit.
  - Другое намерение под тем же ключом → `Conflict` (`IdempotencyKey`).
- **Целостность указателя текущей ревизии (`brew_measurement_revise`):** после прямых проверок цели (приоритет `Conflict(ExpectedCurrentRevisionId)`, `void` и `int.MaxValue` сохраняются), до preview и записи проверяется отсутствие более поздней ревизии того же владельца, сессии и замера (`RevisionNumber > currentRevision.RevisionNumber`, включая `void` и пропуски номеров). Отстающий указатель либо нарушение PostgreSQL `UniqueViolation` ограничения `uq_measurement_revision_revision` при сохранении возвращают `InvalidData` (`CurrentRevisionId`) с откатом транзакции и без перескока на `max + 1`.
- **Ошибки:** `AuthenticationRequired`, `PermissionDenied`, `InvalidRequest` (с конкретным полем), `NotFound` (`BrewSessionId`, `StepId`, `DeviceId`, `MeasurementId`), `Conflict` (`BrewSessionId`, `ExpectedSessionConcurrencyVersion`, `ExpectedCurrentRevisionId`, `DeviceId`, `MeasurementId`, `Kind`, `Observation`, `Selections`, `ConfirmedPreviewHash`, `IdempotencyKey`, а при автопересчёте `ActualResult` также `SessionConcurrencyVersion` с откатом транзакции), `InvalidData` (`CurrentRevisionId`, `Selections`, `IdempotencyKey`, а при сбое автопересчёта `ActualResult` также поля стадии расчёта с полным откатом транзакции).

Для новых подтверждённых исправлений выбранного замера каждая созданная поправка (включая перерасчёт зависимой FG) получает отдельную запись аудита `MeasurementCorrection/Created` с ID поправки и операции. Связь определяется по ID, не по времени. Основной аудит v1 и ответ не меняются; повтор старой операции не требует таких записей и не создаёт их задним числом.

### Пример вызова (`brew_measurement_record`)

```json
{
  "idempotencyKey": "read-2026-12-13-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 4,
  "observation": {
    "kind": "Density",
    "rawValue": 1.020,
    "rawUnit": "SG",
    "method": "Hydrometer",
    "observedOn": "2026-12-13",
    "observedTimeZone": "Europe/Minsk",
    "stage": "Fermentation",
    "fermentationContext": "AlcoholPresent"
  }
}
```

Возвращает `Committed = true`, `SessionConcurrencyVersion = 5`, `RevisionNumber = 1`, `TimePrecision = "Date"`, `ObservedAt = null`.

### Пример предварительного просмотра и подтверждения (`brew_measurement_revise`)

Шаг 1 — запрос предварительного просмотра для выбранного наблюдения (`OG`), `confirmedPreviewHash` опущен; в `observation` переданы **все 13 ключей** (для отсутствующих nullable-значений передан явный `null`, пропуск любого ключа недопустим):

```json
{
  "idempotencyKey": "rev-og-2026-12-14-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 5,
  "measurementId": "00000036-0000-0000-0000-000000000001",
  "expectedCurrentRevisionId": "00000037-0000-0000-0000-000000000001",
  "observation": {
    "kind": "Density",
    "rawValue": 1.050,
    "observedOn": "2026-12-13",
    "rawUnit": "SG",
    "method": "Hydrometer",
    "deviceId": "00000040-0000-0000-0000-000000000001",
    "observedTimeZone": "Europe/Minsk",
    "observedAt": null,
    "stage": "PostBoil",
    "stepId": null,
    "fermentationContext": "BeforeAlcohol",
    "temperatureC": 20.0,
    "notes": "Corrected post-boil reading"
  }
}
```

Возвращает `Committed = false`, `SessionConcurrencyVersion = 5`, `Preview.AffectedRoles = ["OG"]`, `Preview.Consequences`, `Preview.IssuedAtUtc`, `Preview.ExpiresAtUtc` (`+30 минут`) и `Preview.PreviewHash` (64 строчных hex). В БД ничего не записывается.

Шаг 2 — после явного подтверждения пользователем в течение 30 минут доверенный серверный адаптер заполняет scoped `IBrewMeasurementConfirmationContext` (подтверждённый `SourceMessageId` или 32-байтовый `CallbackDigest`) и повторяет тот же запрос с тем же `idempotencyKey`, теми же 13 полями и `"confirmedPreviewHash": "<Preview.PreviewHash>"`. Команда фиксирует ревизию 2 (`Committed = true`, `SessionConcurrencyVersion = 6`, роль `OG` остаётся на том же `MeasurementId`, в той же транзакции атомарно создаётся новый расчёт `ActualResult` и обновляется `CurrentCalculationId` при сохранении истории, свидетельство согласия пишется в `domain_operation`). Формат хеша `BrewMeasurementRevisePreview:v3` сохраняется, а старый незавершённый preview с прежними кодами последствий требует перевыпуска; повтор уже подтверждённого вызова с тем же `idempotencyKey` (при сохранении права записи actor) вернёт сохранённый ответ с `WasReplayed = true` даже после истечения 30-минутного окна.

Связанные сценарии: [`brew_measurement_list`](list.md), [`brew_measurement_get`](detail.md), [`brew_session_get_progress`](../sessions/lifecycle-and-steps.md#brew_session_get_progress).
