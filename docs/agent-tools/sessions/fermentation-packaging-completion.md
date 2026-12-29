# Варки: брожение, переливы, розлив, завершение и отмена (`BRE-13`..`BRE-18`)

Статус на 2026-12-21: Application (`IBrewSessionPostBrewCommands`, `IBrewSessionPostBrewQueries`) и Infrastructure (`BrewSessionPostBrewWriteRepository`, `BrewSessionPostBrewReadRepository`) реализованы и покрыты модульными, SQL-трансляционными, replay-тестами и скомпилированными PostgreSQL-тестами (выполнение мутирующих и недоступных по правам GET PostgreSQL-проверок отложено согласно политике). `TransitionStageAsync` автоматически атомарно пересчитывает `ActualResult` и обновляет `CurrentCalculationId` в той же транзакции, если `CompleteStepId` или `StartStepId` совпадает с выбранным `BoilStepId` сессии (`RecordEquipmentTransfer`, `RecordPackaging`, `CompleteSession`, `CancelSession` не запускают пересчёт и сохраняют `CurrentCalculationId`). Runtime AI-адаптеры ещё не реализованы.

Основание: [спецификация дизайна](../../superpowers/specs/2026-12-14-brew-session-fermentation-packaging-completion-design.md).
Контракты находятся в каталоге `server/src/BrewBotApp.Application/BrewSessions/`.

## Выбор инструмента

| Запрос / намерение | Tool | Назначение |
| --- | --- | --- |
| «Перелил на брожение / включил cold crash» (`BRE-13`, `BRE-14`) | `brew_session_transition_stage` | Перевод стадии (`Brewing -> Fermenting -> Packaging`) и запись этапов брожения/выдержки с опциональным шагом и заполнением ёмкости |
| «Перелил в другой ферментер / освободил ЦКТ» (`BRE-15`) | `brew_session_transfer_equipment` | Заполнение (`Fill`), полный (`FullTransfer`) или частичный (`PartialTransfer`) перелив и явное освобождение (`Release`) с неблокирующими предупреждениями |
| «Разлил 38 бутылок по 0.5 л» (`BRE-16`) | `brew_session_record_packaging` | Запись одной или нескольких партий тары розлива (`PackagingEntry`), опциональный перевод в `Packaging` и освобождение ферментеров |
| «Заверши варку» (`BRE-17`) | `brew_session_complete` | Перевод сессии и плана в `Completed`, освобождение активных резервов без списания склада; разрешены отсутствующие `FG` / `PackagedVolume` |
| «Отмени варку» (`BRE-18`) | `brew_session_cancel` | Двухшаговая отмена (`ConfirmCancellation = false` preview -> `true` commit) с сохранением фактических списаний и без автоосвобождения ферментеров |
| «В каких ёмкостях сейчас варка?» | `brew_session_list_equipment_uses` | Read-only список интервалов использования оборудования для сессии (`ActiveOnly`, `IncludeArchivedSession`) |
| «Сколько и во что разлили?» | `brew_session_list_packaging` | Read-only список записей розлива сессии и суммарный объём/количество тары |

Все сценарии строго привязаны к доверенному идентификатору пользователя из серверного контекста (`IApplicationActorContext.UserId`) и **никогда** не принимают `userId` или произвольный SQL. Команды записи проверяют право мутации через `ICommandAccessService` (`CanMutateDomain == false` -> `PermissionDenied` с `Field = null`), идемпотентны по `(UserId, IdempotencyKey)` и защищены оптимистической блокировкой. Отмена через `CancellationToken` порождает `OperationCanceledException`.

---

## brew_session_transition_stage

**Область:** sessions. **Когда вызывать:** пользователь переводит варку в стадию `Fermenting` или `Packaging`, либо отмечает этап брожения/выдержки (`PrimaryFermentation`, `SecondaryFermentation`, `DiacetylRest`, `DryHopping`, `ColdCrash`, `Conditioning`, `PackagingPrep`, `Custom`).

**Application:**
[`IBrewSessionPostBrewCommands.TransitionStageAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionPostBrewCommands.cs)
принимает [`TransitionBrewSessionStageCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/TransitionBrewSessionStageCommand.cs)
и `CancellationToken`; возвращает `CommandResult<TransitionBrewSessionStageResult>`.

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8, без `\0`. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID сессии. |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `targetStatus` | `string` | Обязательный: `"Fermenting"` или `"Packaging"`. |
| `stageKind` | `string?` | Необязательный: `"PrimaryFermentation"`, `"SecondaryFermentation"`, `"DiacetylRest"`, `"DryHopping"`, `"ColdCrash"`, `"Conditioning"`, `"PackagingPrep"`, `"Custom"`. Обязателен при повторе того же `targetStatus`. |
| `stageName` | `string?` | Необязательный, до `200` символов, без `\0`; обязателен при `stageKind == "Custom"`. |
| `occurredAt` | `string?` (`DateTimeOffset`) | Необязательный момент события UTC (`1970-01-01..2999-12-31`, `>= session.StartedAt`). |
| `targetTemperatureMinC` / `targetTemperatureMaxC` | `decimal?` | Необязательные, `-273.15..500` °C, `Min <= Max`. |
| `startStepId` / `completeStepId` | `string?` (UUID) | Необязательные непустые GUID шагов; не могут совпадать. |
| `fillEquipmentId` / `fillPlanEquipmentId` / `fillRole` | `string?` | Опциональное заполнение ёмкости (`fillRole` по умолчанию `"Fermenter"`, до `100` символов; `fillPlanEquipmentId` и `fillRole` требуют `fillEquipmentId`). |
| `notes` | `string?` | Необязательный, до `4000` символов, без `\0`. |

При `completeStepId` отсутствующее `EstimatedStartAt` заполняется эффективным фактическим началом. Если сохранённое `EstimatedEndAt` раньше нового начала, запрос отклоняется с `InvalidData` (`Field = EstimatedEndAt`) до изменений; равные границы допустимы, сохранённый `EstimatedEndAt` не перезаписывается.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied`, `InvalidRequest`, `NotFound`, `Conflict` (`ArchivedAt`, `Status`, `ExpectedSessionConcurrencyVersion`, `IdempotencyKey`, `FillEquipmentId`), а также `InvalidData` (`EstimatedEndAt` при противоречивой сохранённой оценке или ошибка целостности автопересчёта `ActualResult` с полным откатом транзакции при затрагивании выбранного `BoilStepId`).

**Успешный ответ:** [`TransitionBrewSessionStageResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/TransitionBrewSessionStageResult.cs).
`Warnings` содержит неблокирующие предупреждения (`EquipmentCurrentlyOccupied`, `EquipmentOperationalStatus`). При передаче `completeStepId` или `startStepId`, равного выбранному `BoilStepId` сессии, в той же транзакции автоматически пересчитывается `ActualResult` и обновляется `CurrentCalculationId` без повторного продвижения версии. Идемпотентный повтор возвращает сохранённый снимок без записи в БД и без повторного автопересчёта.

**Пример:**
- Запрос: *«Начал основное брожение в ЦКТ #1 при 18–20 °C»*
- Вызов: `brew_session_transition_stage({ "idempotencyKey": "tr-01", "brewSessionId": "...", "expectedSessionConcurrencyVersion": 1, "targetStatus": "Fermenting", "stageKind": "PrimaryFermentation", "targetTemperatureMinC": 18, "targetTemperatureMaxC": 20, "fillEquipmentId": "..." })` -> `SessionStatus = "Fermenting"`.

---

## brew_session_transfer_equipment

**Область:** sessions. **Когда вызывать:** заполнение ёмкости (`Fill`), полный (`FullTransfer`) или частичный (`PartialTransfer`) перелив между ёмкостями, либо явное освобождение (`Release`, в том числе на `Completed`/`Cancelled`).

**Application:**
[`IBrewSessionPostBrewCommands.RecordEquipmentTransferAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionPostBrewCommands.cs)
принимает [`RecordBrewEquipmentTransferCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/RecordBrewEquipmentTransferCommand.cs)
и `CancellationToken`; возвращает `CommandResult<RecordBrewEquipmentTransferResult>`.

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `transferKind` | `string` | Обязательный: `"Fill"`, `"FullTransfer"`, `"PartialTransfer"`, `"Release"`. |
| `sourceEquipmentUseId` | `string?` (UUID) | Обязательный для `FullTransfer`, `PartialTransfer`, `Release`; должен быть `null` для `Fill`. |
| `targetEquipmentId` | `string?` (UUID) | Обязательный для `Fill`, `FullTransfer`, `PartialTransfer`; должен быть `null` для `Release`. |
| `targetPlanEquipmentId` | `string?` (UUID) | Необязательный (только при `targetEquipmentId`). |
| `targetRole` | `string?` | Необязательный, до `100` символов, по умолчанию `"Fermenter"` при наличии `targetEquipmentId`. |
| `transferredVolumeMl` | `decimal?` | Необязательный, `> 0` и `<= 1_000_000_000` мл; должен быть `null` для `Release`. |
| `occurredAt` | `string?` (`DateTimeOffset`) | Необязательный момент перелива/освобождения (`>= session.StartedAt` и `>= sourceUse.StartedAt`). |
| `notes` | `string?` | Необязательный, до `4000` символов. |

**Успешный ответ:** [`RecordBrewEquipmentTransferResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/RecordBrewEquipmentTransferResult.cs).
Предупреждения (`EquipmentCurrentlyOccupied`, `EquipmentOperationalStatus`, `EquipmentCapacityExceeded`) не блокируют перелив.

**Пример:**
- Вызов: `brew_session_transfer_equipment({ "idempotencyKey": "xf-01", "brewSessionId": "...", "expectedSessionConcurrencyVersion": 2, "transferKind": "FullTransfer", "sourceEquipmentUseId": "...", "targetEquipmentId": "...", "transferredVolumeMl": 20000 })` -> исходное использование закрыто, новое открыто.

---

## brew_session_record_packaging

**Область:** sessions. **Когда вызывать:** пользователь записывает фактический розлив в тару (`Bottle`, `Keg`, `Can` и др.), включая дозапись в статусе `Completed` (при `transitionToPackaging = false`).

**Application:**
[`IBrewSessionPostBrewCommands.RecordPackagingAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionPostBrewCommands.cs)
принимает [`RecordBrewPackagingCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/RecordBrewPackagingCommand.cs)
и `CancellationToken`; возвращает `CommandResult<RecordBrewPackagingResult>`.

**Аргументы:** `idempotencyKey`, `brewSessionId`, `expectedSessionConcurrencyVersion`, `entries` (`1..50` элементов: `containerKind` 1..100 символов, `filledCount >= 1`, `nominalVolumeMl > 0 && <= 1_000_000_000` мл), `packagedOn` (`DateOnly?`, `1970-01-01..2999-12-31`; при `null` вычисляется в часовом поясе пользователя), `occurredAt`, `transitionToPackaging` (`bool`, по умолчанию `true`; на `Completed` должен быть `false`), `releaseEquipmentUseIds` (`0..20` уникальных UUID открытых использований), `notes`.

**Успешный ответ:** [`RecordBrewPackagingResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/RecordBrewPackagingResult.cs) (включает `TotalPackagedVolumeMl` в `ml` и `TotalFilledContainers` типа `long`; `AddedEntries[].FilledCount` остаётся `int`).

**Пример:**
- Вызов: `brew_session_record_packaging({ "idempotencyKey": "pkg-01", "brewSessionId": "...", "expectedSessionConcurrencyVersion": 3, "entries": [{ "containerKind": "Bottle", "filledCount": 38, "nominalVolumeMl": 500 }], "releaseEquipmentUseIds": ["..."] })` -> `TotalPackagedVolumeMl = 19000`.

---

## brew_session_complete

**Область:** sessions. **Когда вызывать:** пользователь завершает варку (`BRE-17`). Неизвестные `FG` и `PackagedVolume` не блокируют завершение.

**Application:**
[`IBrewSessionPostBrewCommands.CompleteSessionAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionPostBrewCommands.cs)
принимает [`CompleteBrewSessionCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/CompleteBrewSessionCommand.cs)
и `CancellationToken`; возвращает `CommandResult<CompleteBrewSessionResult>`.

**Аргументы:** `idempotencyKey`, `brewSessionId`, `expectedSessionConcurrencyVersion`, `completedAt` (`DateTimeOffset?`, `>= session.StartedAt`), `releaseEquipmentUseIds` (`0..20` UUID открытых использований), `notes`.

**Побочные эффекты и ответ:** [`CompleteBrewSessionResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/CompleteBrewSessionResult.cs). Переводит сессию и план в `Completed`, освобождает оставшиеся `Active` резервы плана (`Released`/`Fulfilled`, без изменения физических остатков) и возвращает неблокирующие предупреждения (`MissingFinalGravity`, `MissingPackagedVolume`, `UnfinishedStepsRemain`, `OccupiedEquipmentRemains`).

**Пример:**
- Вызов: `brew_session_complete({ "idempotencyKey": "comp-01", "brewSessionId": "...", "expectedSessionConcurrencyVersion": 4 })` -> `SessionStatus = "Completed"`, `PlanStatus = "Completed"`.

---

## brew_session_cancel

**Область:** sessions. **Когда вызывать:** пользователь отменяет начатую варку (`BRE-18`).

**Application:**
[`IBrewSessionPostBrewCommands.CancelSessionAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionPostBrewCommands.cs)
принимает [`CancelBrewSessionCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/CancelBrewSessionCommand.cs)
и `CancellationToken`; возвращает `CommandResult<CancelBrewSessionResult>`.

**Аргументы:** `idempotencyKey`, `brewSessionId`, `expectedSessionConcurrencyVersion`, `confirmCancellation` (`bool`, по умолчанию `false`), `cancelledAt` (`DateTimeOffset?`, `>= session.StartedAt`), `reason` (`string?`, до `500` символов), `notes`, `confirmedPreviewHash` (`string?`, 64 символа lower-hex; запрещён при `confirmCancellation = false`, обязателен вместе с доверенным `IBrewSessionCancellationConfirmationContext` для новой отмены; `null` сохранён только для совместимого идемпотентного повтора ранее зафиксированных v1-операций).

**Двухшаговое подтверждение и доверенное доказательство:**
- При `confirmCancellation == false` выполняет чистый read-only обзор без трекинга (`Cancelled = false`, `RequiresUsageReviewConfirmation = true`), показывая `RecordedActualUsages`, `ReleasedReservations`, `RemainingOccupiedEquipmentUses`, предупреждение `OccupiedEquipmentWillNotBeAutoReleased` и метаданные `CancellationPreview` (`PreviewHash`, `IssuedAtUtc`, `ExpiresAtUtc`, срок действия 30 минут в микросекундах UTC), без записи в БД.
- При `confirmCancellation == true` (для новой отмены) после проверки идемпотентного повтора и версии сессии требуется совпадающий `confirmedPreviewHash` и доверенное подтверждение в `IBrewSessionCancellationConfirmationContext` (владелец, операция `"BrewSessionCancel"`, commit-ключ идемпотентности, сессия, ровно один валидный источник — сообщение пользователя `Text`/`VoiceTranscript` этой сессии или 32-байтовый `CallbackDigest`, срок действия 30 минут, совпадение пересчитанного `PreviewHash` по свежим фактам, повторная проверка срока перед `Commit`). Отсутствие/недоверенность контекста -> `PermissionDenied("ConfirmedPreviewHash")`; несовпадение, истечение срока или дрейф фактов (резервов, фактических списаний, открытого оборудования, плана или параметров) -> `Conflict("ConfirmedPreviewHash")`; невалидный формат или передача при preview -> `InvalidRequest("ConfirmedPreviewHash")`.
- При подтверждённом `confirmCancellation == true` сохраняет доказательство подтверждения на `domain_operation`, необратимо переводит сессию и план в `Cancelled`, освобождает только просмотренные неиспользованные резервы (`Status = "Cancelled"`), **не** возвращает фактически списанное сырьё и **не** освобождает занятые ферментеры автоматически. Идемпотентный повтор зафиксированной отмены (как новой, так и исторической v1) выполняется без живого контекста и возвращает `CancellationPreview = null`.

**Пример:**
- 1-й вызов (`confirmCancellation = false`) -> `RequiresUsageReviewConfirmation = true`, `CancellationPreview.PreviewHash`.
- 2-й вызов (`confirmCancellation = true`, новый `idempotencyKey`, `confirmedPreviewHash = preview.PreviewHash`, доверенный контекст подтверждения) -> `Cancelled = true, SessionStatus = "Cancelled"`.

---

## brew_session_list_equipment_uses

**Область:** sessions. **Когда вызывать:** показать, какие ёмкости/оборудование заняты или использовались в выбранной варке.

**Application:**
[`IBrewSessionPostBrewQueries.ListEquipmentUsesAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Queries/IBrewSessionPostBrewQueries.cs)
принимает [`BrewSessionEquipmentUsesQuery`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionEquipmentUsesQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewSessionEquipmentUsesResult>`.

**Аргументы:** `brewSessionId` (обязательный UUID), `activeOnly` (`bool = false`), `includeArchivedSession` (`bool = false`).

**Успешный ответ:** [`BrewSessionEquipmentUsesResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionEquipmentUsesResult.cs) (`CapacityMl` в `ml`, `Watts` в `W`, `EndedAt == null` означает текущую занятость).

---

## brew_session_list_packaging

**Область:** sessions. **Когда вызывать:** показать партии розлива выбранной варки и суммарный объём готового пива.

**Application:**
[`IBrewSessionPostBrewQueries.ListPackagingEntriesAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Queries/IBrewSessionPostBrewQueries.cs)
принимает [`BrewSessionPackagingQuery`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionPackagingQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewSessionPackagingSummary>`.

**Аргументы:** `brewSessionId` (обязательный UUID), `includeArchivedSession` (`bool = false`).

**Успешный ответ:** [`BrewSessionPackagingSummary`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionPackagingSummary.cs) (`NominalVolumeMl`, `LineTotalVolumeMl`, `TotalPackagedVolumeMl` в `ml`; `TotalFilledContainers` — суммарное количество тары типа `long`, отдельный `FilledCount` записи остаётся `int`).
