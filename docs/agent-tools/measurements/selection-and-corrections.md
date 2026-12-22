# Замеры: выбор ролей и приборные поправки (MES-06 / MES-07)

**Статус:** будущая карточка; runtime AI-адаптер и HTTP API не реализованы (Application/Infrastructure GET-чтения MES-09 реализованы в [`actual-results.md`](actual-results.md)).
Контракты Application и Infrastructure реализованы в Slice 8B (MES-06/07) и дополнены в 8C атомарным автопересчётом `ActualResult` в той же транзакции; явная роль `PreBoilGravity` поддержана существующими командами 8B/8A.
Контракты чтения списка ([`brew_measurement_list`](list.md)) и карточки ([`brew_measurement_get`](detail.md)) не изменяются.

---

## brew_measurement_change_selection

**Application:** [`IBrewMeasurementSelectionCommands.ChangeSelectionAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Commands/IBrewMeasurementSelectionCommands.cs)
принимает [`ChangeBrewMeasurementSelectionCommand`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/ChangeBrewMeasurementSelectionCommand.cs)
и `CancellationToken`, возвращает `CommandResult<BrewMeasurementSelectionResult>`.

### Когда вызывать

Для явного назначения (`Set`) или снятия (`Clear`) роли наблюдения (`OG`, `FG`, `PreBoilGravity`, `PreBoilVolume`, `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`) в принадлежащей пользователю варке (`Brewing`, `Fermenting`, `Packaging`, `Completed`).
- Первичное назначение (`Set`) свободной роли выполняется сразу без предпросмотра.
- Замена существующего выбора (`Set` на другое наблюдение) и снятие (`Clear`) возвращают предпросмотр последствий (`Committed = false`, без изменений в БД) и требуют повторного вызова с тем же `idempotencyKey`, `confirmedPreviewHash` и доверенным серверным подтверждением владельца в течение **30 минут**.
- При `Set` автоматически вычисляется и сохраняется поправка для выбранной ревизии. При назначении, замене или снятии `OG` также автоматически пересчитывается поправка выбранной зависимой `FG` (рефрактометр с `AlcoholPresent`), включая переходы в/из `Unavailable`.
- Изменение выбранных входов (`Set` или `Clear`) в той же транзакции атомарно пересчитывает `ActualResult` и обновляет `BrewSession.CurrentCalculationId` (история расчётов и прошлых поправок сохраняется; формат хеша `BrewMeasurementSelectionPreview:v2` сохраняется, а коды последствий preview отражают автоматическое создание `ActualResult` через `CurrentCalculationReplaced`/`ActualResultCreated` вместо `CurrentCalculationCleared`, поэтому старый незавершённый preview нужно перевыпустить; при сбое пересчёта вся транзакция откатывается).

Для OG подходит Density на PostBoil или IntoFermenter с BeforeAlcohol.
Для FG подходит Density на Fermentation или Packaging с AlcoholPresent либо явным BeforeAlcohol.
Для PreBoilGravity подходит только Density на PreBoil с BeforeAlcohol; совместимость не зависит от возможности вычислить поправку. Эта роль не является OG, источником поправки FG, объёмом или показателем эффективности и никогда не выбирается автоматически.
У объёмных ролей стадия совпадает с названием точки. Для PackagedVolume это Packaging.
Роль и действие принимаются без учёта регистра с удалением крайних пробелов.

### Аргументы

| Имя | Тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязателен. После `Trim()` не пустой, без `\0`, до 256 байт UTF-8. |
| `brewSessionId` | `string` (UUID) | Обязателен (`Guid.Empty` → `InvalidRequest`, `BrewSessionId`). |
| `expectedSessionConcurrencyVersion` | `long` | Обязателен, `>= 1`. |
| `role` | `string` | Обязателен: `OG`, `FG`, `PreBoilGravity`, `PreBoilVolume`, `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`. Совместимость проверяется через `BrewMeasurementRoleRules.IsCompatible` (единая матрица для команд, проверки данных и `BrewActualResultCalculator`). |
| `action` | `string` | Обязателен: `Set` или `Clear`. Для `Clear` `measurementId` должен совпадать с текущим выбранным наблюдением. |
| `measurementId` | `string` (UUID) | Обязателен (`Guid.Empty` → `InvalidRequest`, `MeasurementId`). |
| `expectedCurrentRevisionId` | `string` (UUID) | Обязателен (`Guid.Empty` → `InvalidRequest`, `ExpectedCurrentRevisionId`). |
| `confirmedPreviewHash` | `string?` | `null` при первичном `Set` или на шаге preview; 64 строчных hex (`^[0-9a-f]{64}$`) на шаге подтверждения. |

---

## brew_measurement_correct

**Application:** [`IBrewMeasurementSelectionCommands.CorrectAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Commands/IBrewMeasurementSelectionCommands.cs)
принимает [`CorrectBrewMeasurementCommand`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/CorrectBrewMeasurementCommand.cs)
и `CancellationToken`, возвращает `CommandResult<BrewMeasurementCorrectionResult>`.

### Когда вызывать

Для явного вычисления и сохранения приборной поправки (`MeasurementCorrectionRow`) для указанной текущей ревизии наблюдения (включая невыбранное наблюдение) без изменения ролей. Для невыбранного замера `ActualResult` не пересчитывается и `BrewSession.CurrentCalculationId` не изменяется. Для **выбранного** замера `ActualResult` и `CurrentCalculationId` атомарно пересчитываются в той же транзакции **только** если текущий `ActualResult` отсутствует (либо указывает на `ActualForecast`) или содержимое связанной поправки хотя бы одной выбранной роли этого замера отличается от свежевычисленной; если текущий `ActualResult` уже ссылается на поправку с совпадающим содержимым для каждой выбранной роли, повторный пересчёт не создаётся и `CurrentCalculationId` сохраняется.

Обязательные аргументы `idempotencyKey`, `brewSessionId`, `expectedSessionConcurrencyVersion`,
`measurementId` и `expectedCurrentRevisionId` проверяются по тем же правилам, что и у назначения роли.
Команда не принимает роль, действие и подтверждение. Для обеих команд владелец определяется
сервером. Требуется право на запись в свою неархивную варку в одном из указанных выше состояний.
Отменённые варки доступны только для чтения истории.

### Правила и границы применимости поправок

Сервис [IBrewMeasurementCorrectionService](../../../server/src/BrewBotApp.Application/BrewMeasurements/IBrewMeasurementCorrectionService.cs)
использует только исторический снимок ревизии, а не текущие настройки, прибор или план.
Правила одинаковы для `Set`, `Correct` и пересчёта после [Revise](record-and-revise.md#brew_measurement_revise).

Для ареометра и рефрактометра единицу `InstrumentOffsetUnit` проверяют даже без числа
`InstrumentOffset`. Несовместимая единица или число (включая `0`) без единицы дают
`Unavailable` (`UnsupportedInstrumentOffsetUnit`). Единицу не подставляют из `RawUnit`.
Допустимы `null`/`null` и поддерживаемая единица без числа. Отсутствие числа не означает ноль.

- **Ареометр (`Density`, `Hydrometer`):** `hydrometer_temp_lyons` `1.0.0`, результат в `SG`.
  Для смещения допустимы точные коды `SG`, `Brix`, `Plato`. Обязательны температуры
  образца и калибровки. Без любой из них поправка недоступна.
- **Рефрактометр (`Density`, `Refractometer`):** и исходное показание, и единица
  смещения допускают только `Brix`.
  - `BeforeAlcohol` → `refractometer_wcf` `1.0.0`, результат в `Brix` (для `PreBoilGravity` поправка независима от `OG` и не превращается в `OG`).
  - `AlcoholPresent` → `refractometer_terrill_cubic` `1.0.0`, результат в `SG`; начальный экстракт (`OriginalExtractBrix`, `OriginalExtractRevisionId`) берётся строго из текущей выбранной `OG` этой варки (без повторного деления на WCF). Сначала выполняются ранние проверки самой `FG`: исходная единица, отличная от `Brix` (`RefractometerRequiresRawBrix`), и несовместимая либо отсутствующая единица смещения (`UnsupportedInstrumentOffsetUnit`) сразу дают `Unavailable` без ссылки на `OG`. Только после этих ранних проверок для `AlcoholPresent` различаются отсутствие выбранной `OG` (`MissingSelectedOriginalGravity`) и её непригодность (`UnavailableOriginalGravity`, в том числе из-за несовместимой единицы смещения `OG`), а прочие расчётные проверки формулы (включая WCF) выполняются далее; прямой перевод raw `Brix` в `FG` запрещён.
  - `Unknown` контекст → `Unavailable` с ключом политики `measurement_correction_unavailable` `1.0.0`.
- **Объём (`Volume`):** `unit_conversion_volume` `1.0.0`, результат в `ml` (`L`, `ml`, `US_fl_oz`, `US_qt`, `US_gal`, включая явный `0`).
- **Прочие виды (`PH`, `Temperature`, неподдерживаемые методы):** `Unavailable` с ключом политики `measurement_correction_unavailable` `1.0.0`.

---

Объём со смещением прибора даёт `Unavailable`. Пересчёт округляет ml до сотых.
Значение 0.001 ml останется в raw, даже если результат равен нулю.

## Ответы обеих команд

Общие поля — `BrewSessionId`, `SessionConcurrencyVersion`, `MeasurementId`, `RevisionId`,
`Committed`, `WasReplayed`, `OperationId?`, `CommittedAt?` (UTC) и массив `Corrections`.
Запись продвигает версию сессии на единицу. Повтор возвращает исходные ID, время и версию.

- Назначение также возвращает `Role`, `Action`, `PreviousSelection?`, `CurrentSelection?` и `Preview?`.
  У первого назначения нет предыдущего выбора, при снятии текущий выбор становится пустым.
  Снимок включает ID наблюдения, ID и номер ревизии, вид, значение с единицей, метод, стадию и контекст брожения.
- При предпросмотре текущий выбор остаётся прежним. В `Preview` есть роль, действие, `CurrentSelection`,
  `ProposedSelection?` (пусто при снятии), `CurrentCalculationId?`, `Consequences`,
  `IssuedAtUtc`, `ExpiresAtUtc` и `PreviewHash`. Версия прежняя, операция и время записи отсутствуют,
  массив поправок пуст. После записи `Preview` отсутствует.
- Явная поправка возвращает одну запись. При Set добавляется поправка цели, при Clear её нет.
  При изменении OG возможна дополнительная запись для зависимой FG. Каждая содержит
  `CorrectionId`, `MeasurementRevisionId`, `FormulaKey`, `FormulaVersion`, `State`, `CreatedAt` (UTC),
  `OriginalExtractRevisionId?` и `OriginalExtractBrix?`. Для `Calculated` заполнены
  `CorrectedValue` и `CorrectedUnit`, для `Unavailable` оба пусты и указана `UnavailableReason`.
  В истории могут быть поправки одной FG для разных OG. Применимость зависит от точных
  ревизий, использованных входов и версии формулы. Одной даты записи недостаточно.

## Доверие, ошибки и replay

- **Доступ:** `ICommandAccessService.CheckMutationAccess` проверяется до валидации и replay.
- **Граница доверия (30 минут):** для замены и снятия роли действуют те же правила доверенного подтверждения `IBrewMeasurementConfirmationContext` (fail-closed `UnavailableBrewMeasurementConfirmationContext` по умолчанию, `SourceMessageId` или 32-байтовый `CallbackDigest`, дайджест никогда не попадает в tool/логи/JSON-аудит). Предпросмотр `BrewMeasurementSelectionPreview:v2` включает в хеш внутренние коды последствий (отдельным строковым полем DTO они не выдаются) и формирует читаемые `Consequences`: автоматическое создание `ActualResult` отражается в хеше кодами `CurrentCalculationReplaced` (при наличии прежнего расчёта) либо `ActualResultCreated` (при его отсутствии) вместо `CurrentCalculationCleared`; по `OG`/`FG` и методу замера коды различаются по роли — при `Set` самой зависимой `FG` рефрактометра с `AlcoholPresent` при выбранной `OG` в хеш включается `FgCorrectionAttemptsSelectedOg` (без выбранной `OG` — `FgCorrectionUnavailableWithoutOg`), при замене `OG` (`Set`) при выбранной зависимой `FG` — `DependentFgCorrectionRecalculated` (причём в обоих случаях текст `Consequences` формулируется условно: попытка расчёта по выбранной/новой `OG`, либо `Unavailable` при недоступных входах `FG` или `OG`, без обещания готового расчёта при непригодных входах `FG` или одном лишь наличии `OG`), при снятии `OG` (`Clear`) при выбранной зависимой `FG` отдельно включается `DependentFgBecomesUnavailableOnOgClear` (зависимая `FG` переходит в `Unavailable`), а независимая `FG` не пересчитывается (`SelectedFgIndependentNotRecalculated`); по входам Tinseth IBU: для `PreBoilGravity` в хеш включается `RolePreBoilGravityAffectsIbu` (при `Clear` также `IbuUnavailableWithoutPreBoilGravity` с текстом о недоступности Tinseth IBU без выбранной `PreBoilGravity`, без влияния на ABV/эффективность); для `PostBoilVolume` сохраняется `RoleVolumeCheckpointAffected:PostBoilVolume` и включается `RolePostBoilVolumeAffectsIbu` (при `Clear` также `IbuUnavailableWithoutPostBoilVolume` с текстом о недоступности Tinseth IBU без положительного `PostBoilVolume`). Изменившийся набор последствий инвалидирует только незавершённые preview (требуется перевыпуск preview), не уже записанные операции. Поставщик свидетельства обязан передавать `IssuedAtUtc`, `ExpiresAtUtc` и `ConfirmedAtUtc` в UTC с точностью **1 мкс** (кратно `10` тикам, отбросив остаток `100 нс` до передачи); субмикросекундное подтверждение не округляется и отклоняется (`Conflict`, `ConfirmedPreviewHash`). Проверка `IssuedAtUtc <= ConfirmedAtUtc <= now < ExpiresAtUtc` выполняется по серверному `TimeProvider` UTC (усечённому до 1 мкс) **после** чтения зависимостей и доверенного сообщения; этим же моментом `now` датируется запись (без замены `ConfirmedAtUtc`).
- **Идемпотентность (replay) и неизменяемые связи аудита:** порядок блокировок `idempotency → Session` (при replay только `idempotency`, без чтения текущего `CurrentRevisionId`, роли, настроек, прибора, сессии и провайдера подтверждения). Повтор возвращает исходный ответ (`WasReplayed = true`) после последующих изменений и после истечения 30-минутного окна.
  - Новые `ChangeSelection` и `Correct` записывают основной аудит `BrewMeasurement` со `schemaVersion = 2` и обязательным целым `createdCorrectionCount` (`0..2`, по фактически вставленным строкам), а также в той же транзакции отдельную связь `DomainAudit` на каждую созданную поправку (`EntityKind = "MeasurementCorrection"`, `EntityId = CorrectionId`, `Action = "Created"`, `Details = null`, тот же `UserId`/`OperationId`/`CreatedAt`). При нуле поправок пустая связь не создаётся.
  - Replay проверяет точное множество записей аудита операции (один главный аудит + точная биекция связей без пропусков, дублей, лишних записей, неверных `Action`/`CreatedAt` и непустого `Details`), исторические ревизии (включая `OriginalExtractRevisionId`, владельца/сессию/замер, номер `> 0`, не `void`, точное совпадение `PreviousSelection`/`CurrentSelection`), строки `MeasurementCorrection` (все поля без пропусков nullable, точные десятичные значения, UTC `CreatedAt == CommittedAt`) и семантические инварианты даже при одинаковом искажении JSON и строки (`Volume → ml`, `Hydrometer → SG`, `Refractometer BeforeAlcohol → Brix`, `AlcoholPresent → SG` с обязательными OG ID/Brix; для `Calculated` у известных формул `refractometer_wcf` и `refractometer_terrill_cubic` `1.0.0` обязательна исходная единица `Brix`, сохраняя `Unavailable` и неизвестные исторические версии; при `Set OG` с двумя поправками `Calculated` зависимой FG требует `Calculated` OG, совпадающий ID и точное числовое равенство `OriginalExtractBrix == OG.CorrectedValue` для OG в `Brix`; зависимая поправка после `Clear OG` строго `Unavailable` без OG ID/Brix).
  - **Граница доказательства прежнего выбора при замене (v1 и v2):** совпадение снимка `PreviousSelection` с существующей исторической ревизией подтверждает её факты и владельца, но не доказывает, что до замены была выбрана именно она.
  - Свидетельство подтверждения на `domain_operation` проверяется строго без вызова провайдера и **без** исключения старой `Revise` (для замены и снятия обязательны совпадающий `ConfirmedPreviewHash`, `0 <= CommittedAt - ConfirmedAt < 30 минут` без проверки по текущим часам — `0` и `29:59.999999` допустимы даже спустя месяц, а ровно `30 минут`, больше и будущее отклоняются — и ровно один источник: непустой `ConfirmationSourceMessageId` либо 32-байтовый `ConfirmationCallbackDigest`; для первого `Set` и `Correct` все 4 поля пусты; обычный `SourceMessageId` независим).
  - Исторический `schemaVersion = 1` читается без `createdCorrectionCount` и без связей (с теми же проверками истории, фактов и подтверждения); `v1` со связями/новым счётчиком и неизвестная версия отклоняются. **Ограничение v1:** без связей невозможно доказать отсутствие потери необязательной второй поправки или подмены на идентичную строку с той же датой; история не переписывается.
  - Повтор не вызывает калькулятор и провайдер подтверждения и не имеет побочных эффектов в БД; обнаруженное несоответствие фактов, связей, подтверждения или аудита → `InvalidData` (`IdempotencyKey`) с чистым откатом без записи, flush и commit. Другое намерение → `Conflict` (`IdempotencyKey`).
- **Ошибки:** `AuthenticationRequired`, `PermissionDenied`, `InvalidRequest`, `NotFound` (`BrewSessionId`, `MeasurementId`), `Conflict` (`BrewSessionId`, `ExpectedSessionConcurrencyVersion`, `ExpectedCurrentRevisionId`, `MeasurementId` для совместимого дубликата `Set`, `Role` для новой несовместимой цели `Set`, `ConfirmedPreviewHash`, `IdempotencyKey`, а при автопересчёте `ActualResult` также `SessionConcurrencyVersion` с полным откатом транзакции), `InvalidData` (`CurrentRevisionId`, `Selections` — в том числе для повторного `Set` на уже сохранённую несовместимую привязку, как при `Clear`, `IdempotencyKey`, а при сбое автопересчёта `ActualResult` также поля стадии расчёта с полным откатом транзакции).

### Пример вызова (`brew_measurement_change_selection`)

```json
{
  "idempotencyKey": "sel-og-2026-12-14-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 5,
  "role": "OG",
  "action": "Set",
  "measurementId": "00000036-0000-0000-0000-000000000001",
  "expectedCurrentRevisionId": "00000037-0000-0000-0000-000000000001",
  "confirmedPreviewHash": null
}
```

### Пример вызова (`brew_measurement_correct`)

```json
{
  "idempotencyKey": "cor-vol-2026-12-14-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 6,
  "measurementId": "00000036-0000-0000-0000-000000000002",
  "expectedCurrentRevisionId": "00000037-0000-0000-0000-000000000002"
}
```

Связанные сценарии: [`brew_measurement_record`](record-and-revise.md#brew_measurement_record), [`brew_measurement_revise`](record-and-revise.md#brew_measurement_revise), [`brew_measurement_list`](list.md), [`brew_measurement_get`](detail.md).
