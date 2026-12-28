# Варки: запуск сессии, шаги, тайминги, прогресс и метаданные

Статус на 2026-12-22: Application (`IBrewSessionProgressQueries`, `IBrewSessionLifecycleCommands`, `IBrewSessionStepCommands`) и Infrastructure (`BrewSessionProgressReadRepository`, `BrewSessionWriteRepository`) реализованы и покрыты модульными, SQL-трансляционными, replay-тестами и целевой PostgreSQL-проверкой. Команды шагов (`StartStep`, `CompleteStep`, `ReportTemperatureReached`, `CorrectStepTiming`) автоматически атомарно пересчитывают `ActualResult` и обновляют `CurrentCalculationId`, если затронут выбранный `BoilStepId` сессии (для `Cancelled` сессий очищают `CurrentCalculationId = null` без создания нового расчёта; для прочих шагов, `StartSession` и `UpdateSessionMetadata` пересчёт не выполняется; ошибки целостности автопересчёта `InvalidData` откатывают транзакцию целиком). Предпросмотр нехватки запасов (`StartSession`) и идемпотентный повтор всех команд выполняются без записи в БД и без повторного автопересчёта. Runtime AI-адаптеры ещё не реализованы.

Основание: [спецификация дизайна](../../superpowers/specs/2026-12-11-brew-session-start-steps-and-progress-design.md), [план реализации](../../superpowers/plans/2026-12-11-brew-session-start-steps-and-progress.md).
Контракты находятся в каталоге `server/src/BrewBotApp.Application/BrewSessions/`.

## Выбор инструмента

| Запрос / намерение | Tool | Назначение |
| --- | --- | --- |
| «Начинаем варку по этому плану» (`BRE-01`) | `brew_session_start` | Старт сессии (`Brewing`) из `Draft`/`Planned` плана с проверкой нехватки, подтверждением при дефиците, заморозкой плана и клонированием шагов |
| «Какой сейчас этап и что дальше?» (`BRE-11`) | `brew_session_get_progress` | Read-only текущий/следующий шаг, плановые цели, прошедшее/оставшееся время и признак просрочки |
| «Переименуй варку / добавь заметки» (`BRE-20`) | `brew_session_update_metadata` | Обновление `Name`, `InternalNotes` и/или `PublicNotes` сессии с аудитом |
| «Начал затирание» (`BRE-07`) | `brew_session_start_step` | Перевод шага `Pending -> Active`, фиксация фактического старта и пересчёт зависимых шагов |
| «Завершил этап» (`BRE-08`) | `brew_session_complete_step` | Явное завершение шага (`Active`/`Pending` -> `Completed`) с пересчётом последующих шагов |
| «72 градуса было минуту назад» (`BRE-09`) | `brew_session_report_temperature_reached` | Завершение шага нагрева/ожидания в момент достижения цели и опциональный запуск следующего шага (Example D / §30) |
| «На самом деле затирание началось в 10:42» (`BRE-10`) | `brew_session_correct_step_timing` | Исправление фактического времени шага (`SYS-04`) с каскадом зависимых оценок на активной сессии |

Все сценарии строго привязаны к доверенному идентификатору пользователя из серверного контекста (`IApplicationActorContext.UserId`) и **никогда** не принимают `userId` или произвольный SQL. Все команды изменения дополнительно проверяют право мутации через `ICommandAccessService` (`IApplicationActorContext.CanMutateDomain == false` возвращает `PermissionDenied` с `Field = null`), идемпотентны по `(UserId, IdempotencyKey)` и защищены оптимистической блокировкой. Отмена через `CancellationToken` порождает `OperationCanceledException`.

---

## brew_session_start

**Область:** sessions. **Когда вызывать:** пользователь запускает фактическую варку по выбранному плану в статусе `Draft` или `Planned`.

**Application:**
[`IBrewSessionLifecycleCommands.StartSessionAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionLifecycleCommands.cs)
принимает [`StartBrewSessionCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/StartBrewSessionCommand.cs)
и `CancellationToken`; возвращает `CommandResult<StartBrewSessionResult>`. Отмена порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Начать фактическую сессию варки (`BrewSession`, статус `Brewing`) по плану `Draft` или `Planned`. Сначала проверяет живую обеспеченность (`Coverage`) и предупреждения по оборудованию (`EquipmentWarnings`): если обнаружена нехватка и `confirmStartWithShortfalls == false`, возвращает `Started = false, RequiresShortfallConfirmation = true` без изменений в БД. При подтверждённом старте замораживает план (`Status = "Started"`, `FrozenRevisionId = CurrentRevisionId`), создаёт сессию и клонирует иерархию шагов с начальными оценками времени, не списывая складские остатки и не изменяя резервы».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8, без `\0`. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID плана владельца. |
| `expectedPlanConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `confirmStartWithShortfalls` | `bool` | Необязательный, по умолчанию `false`. Должен быть `true` только после явного подтверждения пользователем при нехватке. |
| `name` | `string?` | Необязательный, до `200` символов после `Trim()`, без `\0` (пустая/пробельная строка нормализуется в `null`). |
| `startedAt` | `string?` (`DateTimeOffset`) | Необязательный; не `default`, диапазон UTC `1970-01-01..2999-12-31`, нормализуется к UTC с точностью до микросекунд; при `null` используется текущее UTC-время. |
| `internalNotes` | `string?` | Необязательный, до `4000` символов после `Trim()`, без `\0`. |
| `publicNotes` | `string?` | Необязательный, до `4000` символов после `Trim()`, без `\0`. |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewPlanId`, `ExpectedPlanConcurrencyVersion`, `Name`, `StartedAt`, `InternalNotes`, `PublicNotes`), `NotFound` (`BrewPlanId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedPlanConcurrencyVersion`, `BrewPlanId`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `CurrentRevisionId`, `BrewPlanId`, `RevisionId`, `FrozenRevisionId`, `PlanSteps`, `ParentStepId`).

**Успешный ответ:** [`StartBrewSessionResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/StartBrewSessionResult.cs):
`Started`, `RequiresShortfallConfirmation`, `OperationId`, `SessionDetails`, `SessionConcurrencyVersion`, `PlanConcurrencyVersion`, `Coverage`, `EquipmentWarnings`, `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Начинаем варить Czech Pilsner»* (при нехватке хмеля).
- 1-й вызов: `brew_session_start({ "idempotencyKey": "start-01", "brewPlanId": "77777777-7777-7777-7777-777777777701", "expectedPlanConcurrencyVersion": 2, "confirmStartWithShortfalls": false })` -> `Started = false, RequiresShortfallConfirmation = true, Coverage.ShortfallLineCount = 1`.
- 2-й вызов (после «Да, всё равно варим»): `brew_session_start({ "idempotencyKey": "start-02", "brewPlanId": "77777777-7777-7777-7777-777777777701", "expectedPlanConcurrencyVersion": 2, "confirmStartWithShortfalls": true })` -> `Started = true, PlanConcurrencyVersion = 3, SessionConcurrencyVersion = 1`.

---

## brew_session_get_progress

**Область:** sessions. **Когда вызывать:** пользователь спрашивает, какой этап сейчас идёт, сколько времени прошло/осталось и что нужно делать дальше.

**Application:**
[`IBrewSessionProgressQueries.GetSessionProgressAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Queries/IBrewSessionProgressQueries.cs)
принимает [`BrewSessionProgressQuery`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionProgressQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewSessionProgress>`. Отмена порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Выполнить read-only расчёт текущего прогресса варки: активные шаги (`CurrentSteps` — шаги в сыром статусе `Active`, согласованном с `ActiveStepCount`, включая незавершённые шаги на отменённых сессиях), ближайшие предстоящие шаги (`NextSteps` — дочерние проверки активного шага и следующий шаг; пусто на терминальных сессиях `Completed`/`Cancelled`), счётчики статусов, плановые целевые диапазоны и расчёт `ElapsedSeconds`/`RemainingSeconds` (`>= 0`, `0` при просрочке с `IsOverdue = true`; для терминальных сессий живые таймеры не тикают) относительно `asOf` или текущего времени без изменения БД».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID сессии владельца. |
| `asOf` | `string?` (`DateTimeOffset`) | Необязательный; не `default`, диапазон UTC `1970-01-01..2999-12-31`, нормализуется к UTC; по умолчанию текущее время. |
| `includeArchived` | `bool` | Необязательный, по умолчанию `false`. |

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `BrewSessionId`, `AsOf`), `NotFound` (`BrewSessionId`), `InvalidData` (`PlanRevisionId`).

**Успешный ответ:** [`BrewSessionProgress`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionProgress.cs) и [`BrewSessionStepProgressItem`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionStepProgressItem.cs):
- `BrewSessionId`, `BrewPlanId`, `PlanRevisionId`, `SessionName`, `FrozenPlanNameSnapshot`, `Status`, `SessionConcurrencyVersion`, `StartedAt`, `AsOf`
- Сводные счётчики: `TotalStepCount`, `CompletedStepCount`, `ActiveStepCount`, `PendingStepCount`, `SkippedStepCount`, `CancelledStepCount`
- `CurrentSteps`, `NextSteps`, `Steps` (`StepId`, `PlanStepId`, `ParentStepId`, `Kind`, `NameSnapshot`, `Position`, `Status`, `ConcurrencyVersion`, `EstimatedStartAt`, `EstimatedEndAt`, `ActualStartAt`, `ActualEndAt`, `ConfirmedAt`, `Notes`, `PlannedDurationSeconds`, `PlannedRelativeOffsetSeconds`, `PlannedTemperatureMinC`, `PlannedTemperatureMaxC`, `PlannedPhMin`, `PlannedPhMax`, `ExpectedMeasurement`, `PlannedDescription`, `ElapsedSeconds`, `RemainingSeconds`, `IsOverdue`).
- **Единицы измерения и `null`:** длительности, относительные смещения, `ElapsedSeconds` и `RemainingSeconds` — в секундах (`s`); температуры — в `°C`; `pH` — безразмерная величина; `null` означает «неизвестно / не применимо» (не равно нулю). Для непросроченной дробной последней секунды (`asOf < EstimatedEndAt`) `RemainingSeconds` округляется вверх (`Math.Ceiling`).

**Пример:**
- Запрос пользователя: *«Что сейчас происходит и сколько ещё осталось греть?»*
- Вызов: `brew_session_get_progress({ "brewSessionId": "88888888-8888-8888-8888-888888888801" })`
- Ответ (сокращённо): `Status = "Brewing"`, `CurrentSteps = [{ NameSnapshot: "Heat to 72C", ElapsedSeconds: 120, RemainingSeconds: 180, IsOverdue: false }]`, `NextSteps = [{ NameSnapshot: "Rest 72C" }]`.

---

## brew_session_update_metadata

**Область:** sessions. **Когда вызывать:** пользователь задаёт или меняет название варки, внутренние или публичные заметки (включая завершённые и отменённые сессии).

**Application:**
[`IBrewSessionLifecycleCommands.UpdateSessionMetadataAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionLifecycleCommands.cs)
принимает [`UpdateBrewSessionMetadataCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/UpdateBrewSessionMetadataCommand.cs)
и `CancellationToken`; возвращает `CommandResult<UpdateBrewSessionMetadataResult>`.

**Проектное описание для модели:**
«Обновить название (`Name`), личные заметки (`InternalNotes`) и/или публичные заметки (`PublicNotes`) неархивированной сессии варки (`Brewing`..`Cancelled`) через `BrewSessionFieldPatch<string?>`, увеличив `ConcurrencyVersion + 1` и добавив запись `SessionMetadataUpdated` в `brew_event`. Пустые/пробельные значения очищают соответствующее поле в `null`».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `name` | `BrewSessionFieldPatch<string?>` | Необязательный патч (если указан: до `200` символов, без `\0`; пустое -> `null`). |
| `internalNotes` | `BrewSessionFieldPatch<string?>` | Необязательный патч (если указан: до `4000` символов, без `\0`; пустое -> `null`). |
| `publicNotes` | `BrewSessionFieldPatch<string?>` | Необязательный патч (если указан: до `4000` символов, без `\0`; пустое -> `null`). Хотя бы одно поле из трёх должно быть передано. |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewSessionId`, `ExpectedConcurrencyVersion`, `Name`, `InternalNotes`, `PublicNotes`), `NotFound` (`BrewSessionId`), `Conflict` (`ArchivedAt`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `PlanRevisionId`, `CurrentRevisionId`).

**Успешный ответ:** [`UpdateBrewSessionMetadataResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/UpdateBrewSessionMetadataResult.cs):
`OperationId`, `SessionDetails`, `SessionConcurrencyVersion`, `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Назови эту варку “Зимний пилснер #4” и запиши в заметки, что сусло прозрачное»*
- Вызов: `brew_session_update_metadata({ "idempotencyKey": "meta-01", "brewSessionId": "88888888-8888-8888-8888-888888888801", "expectedConcurrencyVersion": 1, "name": { "isSpecified": true, "value": "Зимний пилснер #4" }, "publicNotes": { "isSpecified": true, "value": "Сусло прозрачное" } })` -> `SessionConcurrencyVersion = 2`.

---

## brew_session_start_step

**Область:** sessions. **Когда вызывать:** пользователь сообщает о фактическом начале ожидающего шага (`Pending -> Active`).

**Application:**
[`IBrewSessionStepCommands.StartStepAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionStepCommands.cs)
принимает [`StartBrewSessionStepCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/StartBrewSessionStepCommand.cs)
и `CancellationToken`; возвращает `CommandResult<BrewSessionStepTransitionResult>`.

**Проектное описание для модели:**
«Отметить фактическое начало шага (`Pending -> Active`) на активной сессии (`Brewing`/`Fermenting`/`Packaging`), записать `ActualStartAt` и `EstimatedEndAt`, каскадно пересчитать оценки ожидающих зависимых шагов (`SYS-04`), увеличить версии сессии и затронутых шагов и добавить событие `StepStarted`. Если начатый шаг является выбранным `BoilStepId` сессии, в той же транзакции автоматически пересчитывается `ActualResult` и обновляется `CurrentCalculationId` без повторного продвижения версии».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `stepId` | `string` (UUID) | Обязательный, не пустой GUID шага в статусе `Pending`. |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `expectedStepConcurrencyVersion` | `long?` | Необязательный, при задании `>= 1`. |
| `occurredAt` | `string?` (`DateTimeOffset`) | Необязательный; не `default`, диапазон UTC `1970-01-01..2999-12-31`; при `null` используется текущее UTC-время. |
| `notes` | `string?` | Необязательный, до `4000` символов, без `\0`. Непустое значение перезаписывает `Notes` шага; `null`/пробелы оставляют существующее значение без изменений. |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewSessionId`, `StepId`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `OccurredAt`, `Notes`), `NotFound` (`BrewSessionId`, `StepId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`).

**Успешный ответ:** [`BrewSessionStepTransitionResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionStepTransitionResult.cs):
`OperationId`, `BrewSessionId`, `SessionStatus`, `SessionConcurrencyVersion`, `UpdatedStep`, `StartedNextStep` (`null`), `Steps`, `Events`, `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Начал затирание»*
- Вызов: `brew_session_start_step({ "idempotencyKey": "step-start-01", "brewSessionId": "88888888-8888-8888-8888-888888888801", "stepId": "10000000-0000-0000-0000-000000000001", "expectedSessionConcurrencyVersion": 1 })` -> `UpdatedStep.Status = "Active"`, `SessionConcurrencyVersion = 2`.

---

## brew_session_complete_step

**Область:** sessions. **Когда вызывать:** пользователь сообщает о фактическом завершении активного или ожидающего шага (`Active`/`Pending` -> `Completed`).

**Application:**
[`IBrewSessionStepCommands.CompleteStepAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionStepCommands.cs)
принимает [`CompleteBrewSessionStepCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/CompleteBrewSessionStepCommand.cs)
и `CancellationToken`; возвращает `CommandResult<BrewSessionStepTransitionResult>`.

**Проектное описание для модели:**
«Явно завершить шаг (`Active` или `Pending` -> `Completed`) на активной сессии: зафиксировать `ActualEndAt`, при необходимости `ActualStartAt`, каскадно пересчитать зависимые шаги (`SYS-04`) и записать событие `StepCompleted`. Истечение таймера никогда не завершает шаг автоматически. Если завершённый шаг является выбранным `BoilStepId` сессии, в той же транзакции автоматически пересчитывается `ActualResult` и обновляется `CurrentCalculationId`».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `stepId` | `string` (UUID) | Обязательный, не пустой GUID шага в статусе `Active` или `Pending`. |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `expectedStepConcurrencyVersion` | `long?` | Необязательный, при задании `>= 1`. |
| `occurredAt` | `string?` (`DateTimeOffset`) | Необязательный момент завершения (не `default`, диапазон UTC `1970-01-01..2999-12-31`); по умолчанию текущее UTC-время. Не может быть раньше сохранённого начала шага или, если у шага `Pending` оно ещё не задано, переданного `actualStartAt`. |
| `actualStartAt` | `string?` (`DateTimeOffset`) | Необязательный (не `default`, диапазон UTC `1970-01-01..2999-12-31`; используется, если шаг ещё был `Pending` и не имел `ActualStartAt`; на уже `Active` шаге игнорируется, но остаётся частью хэша запроса для replay). |
| `notes` | `string?` | Необязательный, до `4000` символов, без `\0`. Непустое значение перезаписывает `Notes` шага; `null`/пробелы оставляют существующее значение без изменений. |

**Оценка времени:** при завершении отсутствующее `EstimatedStartAt` заполняется эффективным фактическим началом. Если сохранённый `EstimatedEndAt` оказался раньше этого нового начала, команда возвращает `InvalidData` (`Field = EstimatedEndAt`) без изменения данных; равные границы допустимы, сохранённый `EstimatedEndAt` не перезаписывается.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewSessionId`, `StepId`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `OccurredAt`, `ActualStartAt`, `Notes`), `NotFound` (`BrewSessionId`, `StepId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `EstimatedEndAt`).

**Успешный ответ:** [`BrewSessionStepTransitionResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionStepTransitionResult.cs).

**Пример:**
- Запрос пользователя: *«Затирание закончил»*
- Вызов: `brew_session_complete_step({ "idempotencyKey": "step-comp-01", "brewSessionId": "88888888-8888-8888-8888-888888888801", "stepId": "10000000-0000-0000-0000-000000000001", "expectedSessionConcurrencyVersion": 2 })` -> `UpdatedStep.Status = "Completed"`, `SessionConcurrencyVersion = 3`.

---

## brew_session_report_temperature_reached

**Область:** sessions. **Когда вызывать:** пользователь сообщает о достижении целевой температуры нагрева/перехода и его фактическом времени (например: *«72 градуса было минуту назад»* — Example D / §30).

**Application:**
[`IBrewSessionStepCommands.ReportTemperatureReachedAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionStepCommands.cs)
принимает [`ReportBrewTemperatureReachedCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/ReportBrewTemperatureReachedCommand.cs)
и `CancellationToken`; возвращает `CommandResult<BrewSessionStepTransitionResult>`.

**Проектное описание для модели:**
«Зафиксировать достижение целевой температуры на шаге (`Active`/`Pending` -> `Completed` в момент `reachedAt`) с записью `TemperatureReached` в `brew_event`; при `autoStartNextStep = true` (по умолчанию) сразу перевести следующий ожидающий соседний шаг в `Active` начиная с `reachedAt` и пересчитать все последующие тайминги. Если завершённый или автоматически запущенный шаг является выбранным `BoilStepId`, в той же транзакции пересчитывается `ActualResult` и обновляется `CurrentCalculationId`».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `stepId` | `string` (UUID) | Обязательный, не пустой GUID шага (`Active` или `Pending`). |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `expectedStepConcurrencyVersion` | `long?` | Необязательный, при задании `>= 1`. |
| `reachedAt` | `string?` (`DateTimeOffset`) | Необязательный фактический момент достижения (`>= ActualStartAt`, не `default`, диапазон UTC `1970-01-01..2999-12-31`); по умолчанию текущее UTC-время. |
| `reportedTemperatureC` | `decimal?` | Необязательный, `-273.15..500` °C; сохраняется в `Metadata` события. |
| `autoStartNextStep` | `bool` | Необязательный, по умолчанию `true`. |
| `notes` | `string?` | Необязательный, до `4000` символов, без `\0`. Непустое значение перезаписывает `Notes` шага; `null`/пробелы оставляют существующее значение без изменений. |

**Оценка времени:** при завершении отсутствующее `EstimatedStartAt` заполняется эффективным фактическим началом. Если сохранённый `EstimatedEndAt` раньше этого нового начала, команда возвращает `InvalidData` (`Field = EstimatedEndAt`) без изменения данных; равные границы допустимы, сохранённый `EstimatedEndAt` не перезаписывается.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewSessionId`, `StepId`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `ReachedAt`, `ReportedTemperatureC`, `Notes`), `NotFound` (`BrewSessionId`, `StepId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `EstimatedEndAt`).

**Успешный ответ:** [`BrewSessionStepTransitionResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionStepTransitionResult.cs):
`StartedNextStep` содержит следующий переведённый в `Active` шаг (если `autoStartNextStep == true` и такой шаг есть), а `Events` содержит `TemperatureReached` и (при автостарте) `StepStarted`.

**Пример:**
- Запрос пользователя: *«72 градуса достигнуто минуту назад»* (в `10:45`).
- Вызов: `brew_session_report_temperature_reached({ "idempotencyKey": "temp-01", "brewSessionId": "88888888-8888-8888-8888-888888888801", "stepId": "10000000-0000-0000-0000-000000000002", "expectedSessionConcurrencyVersion": 4, "reachedAt": "2026-12-11T10:44:00Z", "reportedTemperatureC": 72, "autoStartNextStep": true })` -> шаг нагрева завершён на `10:44`, пауза 72°C стартовала с `10:44` до `11:04`, кипячение пересчитано от `11:04`.

---

## brew_session_correct_step_timing

**Область:** sessions. **Когда вызывать:** пользователь исправляет фактическое время начала или окончания уже начатого/завершённого шага (`BRE-10`, включая сессии `Completed`/`Cancelled`).

**Application:**
[`IBrewSessionStepCommands.CorrectStepTimingAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionStepCommands.cs)
принимает [`CorrectBrewSessionStepTimingCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/CorrectBrewSessionStepTimingCommand.cs)
и `CancellationToken`; возвращает `CommandResult<BrewSessionStepTransitionResult>`.

**Проектное описание для модели:**
«Исправить `ActualStartAt` и/или `ActualEndAt` шага в статусе `Active` (только `ActualStartAt`) или `Completed`, проверить `ActualEndAt >= ActualStartAt`, на активной сессии пересчитать зависимые оценки `Pending`-шагов (`SYS-04`) и зафиксировать событие `StepTimingCorrected` с прежними и новыми отметками времени. Никогда не возобновляет и не меняет терминальный статус `Completed`/`Cancelled`. Если исправляется выбранный `BoilStepId`, на `Brewing`/`Fermenting`/`Packaging`/`Completed` сессии в той же транзакции пересчитывается `ActualResult`, а на `Cancelled` очищается `CurrentCalculationId = null` без создания нового расчёта».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `stepId` | `string` (UUID) | Обязательный, не пустой GUID шага в статусе `Active` или `Completed`. |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `expectedStepConcurrencyVersion` | `long?` | Необязательный, при задании `>= 1`. |
| `actualStartAt` | `BrewSessionFieldPatch<DateTimeOffset>` | Необязательный патч фактического начала (хотя бы один из `actualStartAt`/`actualEndAt` должен быть задан; `default(DateTimeOffset)` и даты вне `1970-01-01..2999-12-31` отклоняются с `InvalidRequest("ActualStartAt")`; сдвиг `ActualStartAt` позже существующего `ActualEndAt` возвращает `InvalidRequest("ActualEndAt")`). |
| `actualEndAt` | `BrewSessionFieldPatch<DateTimeOffset>` | Необязательный патч фактического завершения (допустим только для шага `Completed`; должен быть `>= ActualStartAt`; `default(DateTimeOffset)` и даты вне `1970-01-01..2999-12-31` отклоняются с `InvalidRequest("ActualEndAt")`). |
| `reason` | `string?` | Необязательный, до `500` символов после `Trim()`, без `\0`. |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewSessionId`, `StepId`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `ActualStartAt`, `ActualEndAt`, `Reason`), `NotFound` (`BrewSessionId`, `StepId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`).

**Успешный ответ:** [`BrewSessionStepTransitionResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionStepTransitionResult.cs).

**Пример:**
- Запрос пользователя: *«Пауза 72 градуса началась не в 10:44, а в 10:42»*
- Вызов: `brew_session_correct_step_timing({ "idempotencyKey": "corr-01", "brewSessionId": "88888888-8888-8888-8888-888888888801", "stepId": "10000000-0000-0000-0000-000000000003", "expectedSessionConcurrencyVersion": 5, "actualStartAt": { "isSpecified": true, "value": "2026-12-11T10:42:00Z" }, "reason": "Уточнение времени" })` -> `UpdatedStep.EstimatedEndAt = 11:02`, последующее кипячение смещено на `11:02..12:02`.
