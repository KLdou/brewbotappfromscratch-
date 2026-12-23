# Планы варки: жизненный цикл, расписание, резервы и обеспеченность

Статус на 2026-12-11: Application (`IBrewPlanReservationQueries`, `IBrewPlanLifecycleCommands`) и Infrastructure (`BrewPlanReservationReadRepository`, `BrewPlanLifecycleWriteRepository`) реализованы и покрыты модульными, SQL-трансляционными, replay-тестами и целевой PostgreSQL GET-проверкой (`plans.coverage`, `plans.reservations` с `IncludeEvents = false`; ветка `IncludeEvents = true` для `reservation_event` проверена через fake-UoW и `.ToQueryString()`, так как в persistent-фикстуре `inventory-history-v1` отсутствует `GRANT SELECT` на `brew.reservation_event`). Runtime AI-адаптеры ещё не реализованы.

Основание: [спецификация дизайна](../../superpowers/specs/2026-12-09-brew-plan-lifecycle-and-reservations-design.md), [план реализации](../../superpowers/plans/2026-12-09-brew-plan-lifecycle-and-reservations.md).
Контракты находятся в каталоге `server/src/BrewBotApp.Application/BrewPlans/`.

## Выбор инструмента

| Запрос / намерение | Tool | Назначение |
| --- | --- | --- |
| «Хватит ли ингредиентов для этого плана? Где нехватка?» (`PLN-11`) | `brew_plan_get_coverage` | Read-only расчёт потребности, физического остатка, резервов этого/других планов, свободного остатка и нехватки по каждой строке плана |
| «Покажи резервы этого плана» (`PLN-13`) | `brew_plan_get_reservations` | Read-only список записей `inventory_reservation` конкретного плана с дефицитом и опциональной историей событий `reservation_event` |
| «Назначь / перенеси дату варки» (`PLN-05`, `PLN-16`) | `brew_plan_schedule` | Назначение или перенос расписания (`Unscheduled` / `Date` / `Instant`) для плана в статусе `Draft` или `Planned` (включая просроченные планы) без потери резервов |
| «Подтверди план и зарезервируй ингредиенты» (`PLN-12`) | `brew_plan_confirm` | Атомарный перевод `Draft -> Planned` с созданием `inventory_reservation` и `reservation_event` для всех `Tracked` строк (нехватка не блокирует подтверждение) |
| «Отмени ещё не начатый план» (`PLN-15`, `PLN-16`) | `brew_plan_cancel` | Отмена не начатого плана (`Draft` / `Planned` -> `Cancelled`) с освобождением активных резервов (`ReservedAmount = 0`, отрицательная дельта в `reservation_event`) |
| «Повтори отменённую варку как новый план» (`PLN-17`) | `brew_plan_retry` | Создание нового плана `Draft` (`ConcurrencyVersion = 1`) на основе `Cancelled` плана без изменения исходного плана и без резервирования |
| «Архивируй план варки» | `brew_plan_archive` | Установка `ArchivedAt` для плана в статусе `Draft`, `Cancelled` или `Completed` (`Planned` требует предварительной отмены) |

Все сценарии строго привязаны к доверенному идентификатору пользователя из серверного контекста (`IApplicationActorContext.UserId`) и **никогда** не принимают `userId` или произвольный SQL. Все команды изменения идемпотентны по `(UserId, IdempotencyKey)` и (кроме `brew_plan_retry`) защищены оптимистической блокировкой `ExpectedConcurrencyVersion` (`ConcurrencyVersion` увеличивается на `+1`). Отмена через `CancellationToken` до/во время выполнения порождает `OperationCanceledException`.

---

## brew_plan_get_coverage

**Область:** plans. **Когда вызывать:** пользователь хочет узнать обеспеченность ингредиентами, активные резервы, свободный остаток склада и нехватку по каждой строке конкретного плана (в любом статусе: `Draft`, `Planned`, `Started`, `Cancelled`, `Completed`).

**Application:**
[`IBrewPlanReservationQueries.GetPlanCoverageAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Queries/IBrewPlanReservationQueries.cs)
принимает [`BrewPlanCoverageQuery`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Queries/BrewPlanCoverageQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewPlanCoverage>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Выполнить read-only расчёт обеспеченности ингредиентами для выбранного плана варки и ревизии (`CurrentRevisionId` по умолчанию). Возвращает по каждой строке потребность, физический остаток, активные резервы этого и других планов (с учётом связывания ранее несопоставленных упаковок через `INV-13`), свободный остаток, последовательную оценку нехватки для `Draft` (включая целочисленное усечение для `each`) и совокупный физический дефицит под активными бронями (`PhysicalBackingShortfallAmount`) без изменения базы данных».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID плана владельца. |
| `revisionId` | `string?` (UUID) | Необязательный; `null` означает `CurrentRevisionId`, пустой GUID недопустим. |
| `includeArchived` | `bool` | Необязательный, по умолчанию `false`. |

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `BrewPlanId`, `RevisionId`), `NotFound` (`BrewPlanId`, `RevisionId`), `InvalidData` (`CurrentRevisionId`, `FrozenRevisionId`, `RevisionId`).

**Успешный ответ:** [`BrewPlanCoverage`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanCoverage.cs):
- `BrewPlanId`, `PlanStatus`, `SelectedRevisionId`, `SelectedRevisionNumber`, `IsCurrentRevision`, `IsFrozen`
- Сводные счётчики: `SufficientLineCount`, `ShortfallLineCount`, `AssumedAvailableLineCount`, `UnmappedLineCount`
- `Lines`: список [`BrewPlanIngredientCoverageLine`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanIngredientCoverageLine.cs) с полями:
  - `PlanIngredientId`, `Position`, `OriginalName`, `Identity` (`IngredientKind`, `CanonicalIngredientId`), `CanonicalName`, `UnmappedPackageId`, `Stage`, `StockMode`
  - `RequiredAmount`, `Unit`, `TotalPhysicalAmount`, `ReservedByThisPlanAmount`, `FulfilledByThisPlanAmount`, `ReservedByOtherPlansAmount`, `FreeStockAmount` (по единому правилу канонического пула от 2026-12-23: закреплённые активные резервы относятся строго к фактической неархивной упаковке владельца с совпадающей единицей и текущим `CanonicalIngredientId`, включая неархивные упаковки с нулевым остатком; привязки к архивным упаковкам и устаревшие канонические ID не уменьшают пул; незакреплённые активные резервы учитываются по `CanonicalIngredientId`)
  - `ShortfallAmount` (для `Draft` вычисляется последовательно по `Position` с учётом `INV-13` без двойного учёта одного остатка; для активной брони = `max(0, RequiredAmount - FulfilledByThisPlanAmount - ReservedByThisPlanAmount)`; для `Fulfilled` = `0`)
  - `PhysicalBackingShortfallAmount` (ненулевое значение, рассчитывается накопительно по строкам плана, если физический остаток упал ниже уже выделенных активных резервов)
  - `ReservationId`, `ReservationStatus`, `ReservationInventoryItemId`, `CoverageStatus` (`AssumedAvailable`, `Fulfilled`, `Sufficient`, `PackageMissingOrArchived`, `PartialShortfall`, `OutOfStock`).

**Пример:**
- Запрос пользователя: *«Хватит ли солода и хмеля на мой план “Czech Pilsner”?”*
- Вызов: `brew_plan_get_coverage({ "brewPlanId": "22222222-2222-2222-2222-222222222201" })`
- Ответ (сокращённо): `PlanStatus = "Draft"`, `SufficientLineCount = 2`, `ShortfallLineCount = 1`, `Lines[2] = { OriginalName: "Saaz", RequiredAmount: 80, Unit: "g", FreeStockAmount: 0, ShortfallAmount: 30, CoverageStatus: "PartialShortfall" }`.

---

## brew_plan_get_reservations

**Область:** plans. **Когда вызывать:** пользователь спрашивает, какие именно складские резервы (и с какими событиями) привязаны к выбранному плану варки.

**Application:**
[`IBrewPlanReservationQueries.GetPlanReservationsAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Queries/IBrewPlanReservationQueries.cs)
принимает [`BrewPlanReservationsQuery`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Queries/BrewPlanReservationsQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewPlanReservationsDetails>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Получить список складских резервов (`inventory_reservation`) выбранного плана варки с названием ингредиента/упаковки, зарезервированным и выполненным объёмом, текущим дефицитом (`DeficitAmount`) и опциональной историей событий (`Events` из `reservation_event`). Read-only».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID плана владельца. |
| `includeInactive` | `bool` | Необязательный, по умолчанию `true` (включает `Fulfilled`, `Released`, `Cancelled` вместе с `Active`). |
| `includeArchivedPlan` | `bool` | Необязательный, по умолчанию `false`. |
| `includeEvents` | `bool` | Необязательный, по умолчанию `false` (при `true` загружает события `reservation_event`). |

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `BrewPlanId`), `NotFound` (`BrewPlanId`), `InvalidData` (`CurrentRevisionId`, `FrozenRevisionId`).

**Успешный ответ:** [`BrewPlanReservationsDetails`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanReservationsDetails.cs):
- `BrewPlanId`, `PlanName`, `PlanStatus`, `CurrentRevisionId`
- `Items`: список [`BrewPlanReservationItem`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanReservationItem.cs):
  - `ReservationId`, `PlanRevisionId`, `PlanIngredientId`, `IngredientName`, `Identity`, `CanonicalName`, `InventoryItemId`, `PackageOriginalName`
  - `RequiredAmount`, `FulfilledAmount`, `ReservedAmount`, `DeficitAmount`, `RequiredUnit`, `Status`, `ExpiresAt`, `CreatedAt`, `UpdatedAt`, `ConcurrencyVersion`
  - `Events`: список [`BrewPlanReservationEventItem`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/BrewPlanReservationEventItem.cs) (`EventId`, `OperationId`, `ReservedDelta`, `FulfilledDelta`, `Reason`, `CreatedAt`; пустой, если `includeEvents == false`).

**Пример:**
- Запрос пользователя: *«Покажи активные резервы и события по этому плану»*
- Вызов: `brew_plan_get_reservations({ "brewPlanId": "22222222-2222-2222-2222-222222222201", "includeInactive": false, "includeEvents": true })`
- Ответ (сокращённо): `PlanStatus = "Planned"`, `Items = [{ IngredientName: "Pilsner", RequiredAmount: 5000, ReservedAmount: 5000, DeficitAmount: 0, Status: "Active", Events: [{ ReservedDelta: 5000, FulfilledDelta: 0, Reason: "PlanConfirmed" }] }]`.

---

## brew_plan_schedule

**Область:** plans. **Когда вызывать:** пользователь назначает, изменяет или снимает дату/время будущей варки (`Draft` или `Planned`, включая перенос просроченного `Planned`-плана по `PLN-16`).

**Application:**
[`IBrewPlanLifecycleCommands.SchedulePlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanLifecycleCommands.cs)
принимает [`ScheduleBrewPlanCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/ScheduleBrewPlanCommand.cs)
и `CancellationToken`; возвращает `CommandResult<ScheduleBrewPlanResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Назначить, перенести или очистить дату/время варки для неархивированного плана в статусе `Draft` или `Planned` (`FrozenRevisionId == null`), включая просроченные планы (`PLN-16`), без изменения складских резервов и физического остатка. Поддерживает точности `Unscheduled`, `Date` и `Instant` с IANA/UTC часовым поясом».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `schedulePrecision` | `string` | Обязательный: `Unscheduled`, `Date` или `Instant` (без учёта регистра). |
| `scheduledOn` | `string?` (`yyyy-MM-dd`) | Обязателен для `Date`; запрещён для `Unscheduled`; опционален для `Instant` (если опущен, вычисляется в целевом часовом поясе). |
| `scheduledAt` | `string?` (`DateTimeOffset`) | Обязателен для `Instant` (нормализуется к UTC); запрещён для `Unscheduled` и `Date`. |
| `scheduleTimeZone` | `string?` | Запрещён для `Unscheduled`; для `Date`/`Instant` — `"UTC"` или валидный IANA ID (не пустая строка после `Trim()`, до `100` символов); при `null` берётся из `UserSettings.TimeZone` (по умолчанию `"UTC"`). |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewPlanId`, `ExpectedConcurrencyVersion`, `SchedulePrecision`, `ScheduledOn`, `ScheduledAt`, `ScheduleTimeZone`), `NotFound` (`BrewPlanId`), `Conflict` (`ArchivedAt`, `Status` — только `Draft`/`Planned` с `FrozenRevisionId == null`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `CurrentRevisionId`).

**Успешный ответ:** [`ScheduleBrewPlanResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/ScheduleBrewPlanResult.cs):
`OperationId`, `PlanDetails` (`Metadata.Schedule` обновлён, `Status` и резервы сохранены, `ConcurrencyVersion + 1`), `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Перенеси варку на 20 декабря в 09:00 по Москве»*
- Вызов: `brew_plan_schedule({ "idempotencyKey": "sched-20261211-01", "brewPlanId": "22222222-2222-2222-2222-222222222201", "expectedConcurrencyVersion": 2, "schedulePrecision": "Instant", "scheduledAt": "2026-12-20T06:00:00Z", "scheduleTimeZone": "Europe/Moscow" })`
- Ответ (сокращённо): `PlanDetails.Metadata.Schedule = { Precision: "Instant", ScheduledOn: "2026-12-20", ScheduledAt: "2026-12-20T06:00:00Z", TimeZone: "Europe/Moscow" }`, `PlanDetails.ConcurrencyVersion = 3`, `WasReplayed = false`.

---

## brew_plan_confirm

**Область:** plans. **Когда вызывать:** пользователь подтверждает черновик плана (`Draft -> Planned`) для постановки в план и выделения складских резервов.

**Application:**
[`IBrewPlanLifecycleCommands.ConfirmPlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanLifecycleCommands.cs)
принимает [`ConfirmBrewPlanCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/ConfirmBrewPlanCommand.cs)
и `CancellationToken`; возвращает `CommandResult<ConfirmBrewPlanResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Подтвердить черновик плана варки (`Draft -> Planned`) в одной транзакции: создать записи `inventory_reservation` (`Status = "Active"`) и `reservation_event` для всех `Tracked`-ингредиентов, выделив доступный нерезервированный остаток (включая `0` при нехватке, без блокировки подтверждения и без уменьшения физического `InventoryItem.CurrentAmount`)».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID плана в статусе `Draft`. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `>= 1`. |

**Правила и побочные эффекты:**
- Переводит статус `Draft -> Planned` (`FrozenRevisionId` остаётся `null`, физические остатки `InventoryItem.CurrentAmount` не уменьшаются).
- Для каждой строки `Tracked` создаёт `InventoryReservation` (`Status = "Active"`, `ExpiresAt = null`, `ConcurrencyVersion = 1`) и `ReservationEvent`:
  - Канонические строки получают не привязанную к упаковке бронь (`InventoryItemId = null`) из свободного пула `(CanonicalIngredientId, Unit)`, где свободный остаток вычисляется по единому правилу пула (2026-12-23): `max(0, сумма физического неархивного остатка − сумма активных закреплённых резервов по фактическим неархивным упаковкам владельца с совпадающей единицей и текущим CanonicalIngredientId, включая нулевой остаток − сумма активных незакреплённых резервов по CanonicalIngredientId)` (закреплённые резервы на архивных упаковках и устаревших канонических группах не уменьшают пул).
  - Несопоставленные строки получают бронь с привязкой к `UnmappedPackageId` (с учётом канонического пула, если упаковка позже была сопоставлена через `INV-13`).
  - Для единицы `"each"` выделяемое количество усекается до целого (`Math.Truncate`).
  - Недостаток свободного остатка **не блокирует** переход в `Planned`: выделяется доступная часть (включая `0`), а дефицит виден в `Coverage` и `DeficitAmount`.
  - Строки `AssumedAvailable` не создают записей `inventory_reservation`.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewPlanId`, `ExpectedConcurrencyVersion`), `NotFound` (`BrewPlanId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `CurrentRevisionId`, `Status` — при наличии сиротских резервов у `Draft`, `Ingredients`).

**Успешный ответ:** [`ConfirmBrewPlanResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/ConfirmBrewPlanResult.cs):
`OperationId`, `PlanDetails`, `Coverage`, `Reservations`, `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Подтверждай этот план, хмель докуплю позже»*
- Вызов: `brew_plan_confirm({ "idempotencyKey": "confirm-20261211-01", "brewPlanId": "22222222-2222-2222-2222-222222222201", "expectedConcurrencyVersion": 1 })`
- Ответ (сокращённо): `PlanDetails.Metadata.Status = "Planned"`, `PlanDetails.ConcurrencyVersion = 2`, `Coverage.ShortfallLineCount = 1`, `Reservations[1] = { ReservedAmount: 50, DeficitAmount: 30, Status: "Active" }`.

---

## brew_plan_cancel

**Область:** plans. **Когда вызывать:** пользователь отменяет ещё не начатый план варки (`Draft` или `Planned`, например, при отказе от просроченного плана `PLN-16`) с освобождением всех активных резервов.

**Application:**
[`IBrewPlanLifecycleCommands.CancelPlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanLifecycleCommands.cs)
принимает [`CancelBrewPlanCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/CancelBrewPlanCommand.cs)
и `CancellationToken`; возвращает `CommandResult<CancelBrewPlanResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Отменить ещё не начатый план варки (`Draft` или `Planned`, `FrozenRevisionId == null`) со сменой статуса на `Cancelled` и освобождением всех активных резервов склада (`Status = "Cancelled"`, `ReservedAmount = 0`, запись события `reservation_event` с отрицательной дельтой), не изменяя физические остатки `InventoryItem.CurrentAmount`».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `reason` | `string?` | Необязательный, до `500` символов (без `\0`; пустая/пробельная строка нормализуется в `null` и в событии резерва используется `"PlanCancelled"`). |

**Правила и побочные эффекты:**
- Разрешено только для `Draft` или `Planned` с `FrozenRevisionId == null` (отмена уже начатой варки выполняется отдельным сценарием `BRE-18`).
- Переводит план в `Cancelled` (`FrozenRevisionId` остаётся `null`), все активные `InventoryReservation` переводит в `Status = "Cancelled"` (`ReservedAmount = 0`, `ConcurrencyVersion + 1`) и добавляет `ReservationEvent` с `ReservedDelta <= 0`. Физический остаток на складе не меняется.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewPlanId`, `ExpectedConcurrencyVersion`, `Reason`), `NotFound` (`BrewPlanId`), `Conflict` (`ArchivedAt`, `Status`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `CurrentRevisionId`).

**Успешный ответ:** [`CancelBrewPlanResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/CancelBrewPlanResult.cs):
`OperationId`, `PlanDetails`, `ReleasedReservations`, `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Отмени варку в воскресенье, переносить не буду»*
- Вызов: `brew_plan_cancel({ "idempotencyKey": "cancel-20261211-01", "brewPlanId": "22222222-2222-2222-2222-222222222201", "expectedConcurrencyVersion": 2, "reason": "Передумал варить" })`
- Ответ (сокращённо): `PlanDetails.Metadata.Status = "Cancelled"`, `ReleasedReservations[0] = { Status: "Cancelled", ReservedAmount: 0, Events: [{ ReservedDelta: -5000, Reason: "Передумал варить" }] }`.

---

## brew_plan_retry

**Область:** plans. **Когда вызывать:** пользователь хочет повторить попытку после отменённой варки/плана (`Cancelled`), создав новый независимый план в статусе `Draft`.

**Application:**
[`IBrewPlanLifecycleCommands.RetryPlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanLifecycleCommands.cs)
принимает [`RetryBrewPlanCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/RetryBrewPlanCommand.cs)
и `CancellationToken`; возвращает `CommandResult<RetryBrewPlanResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Создать новый независимый план варки в статусе `Draft` (`SchedulePrecision = "Unscheduled"`, `ConcurrencyVersion = 1`, `RevisionNumber = 1`) на основе последней/замороженной ревизии отменённого плана (`Status == "Cancelled"`), скопировав цели, ингредиенты, шаги, оборудование (с оценкой живых предупреждений `EquipmentWarnings`) и воду, без изменения исходного плана и без резервирования ингредиентов».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `sourceBrewPlanId` | `string` (UUID) | Обязательный, не пустой GUID плана в статусе `Cancelled`. |
| `name` | `string?` | Необязательный (`1..200` символов после `Trim()`, без `\0`; по умолчанию `<SourceName> (Retry)` с усечением до `200` символов). |
| `notes` | `string?` | Необязательный (до `4000` символов после `Trim()`, без `\0`; `null` или пустая/пробельная строка нормализуется в `null` и наследует заметки исходного плана). |
| `allowArchivedSource` | `bool` | Необязательный, по умолчанию `false` (при `true` разрешает клонировать архивированный отменённый план). |

**Правила и побочные эффекты:**
- Создаёт новый план в статусе `Draft` (`SchedulePrecision = "Unscheduled"`, `ConcurrencyVersion = 1`, `RevisionNumber = 1`), копируя цели, ингредиенты, иерархию шагов, оборудование (с оценкой актуальных предупреждений `EquipmentWarnings`, включая `EquipmentArchived` и занятость) и водные группы из `CurrentRevisionId` (или `FrozenRevisionId`, если исходный план был заморожен при отмене сессии) исходного плана.
- Исходный план `Cancelled` остаётся неизменным; складские резервы не создаются.

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `SourceBrewPlanId`, `Name`, `Notes`), `NotFound` (`SourceBrewPlanId`), `Conflict` (`ArchivedAt`, `Status` — если исходный план не `Cancelled`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `CurrentRevisionId`).

**Успешный ответ:** [`RetryBrewPlanResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/RetryBrewPlanResult.cs):
`OperationId`, `SourceBrewPlanId`, `PlanDetails`, `Resources`, `EquipmentWarnings`, `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Сделай новый черновик на основе отменённой варки Czech Pilsner»*
- Вызов: `brew_plan_retry({ "idempotencyKey": "retry-20261211-01", "sourceBrewPlanId": "22222222-2222-2222-2222-222222222201" })`
- Ответ (сокращённо): `PlanDetails.Metadata = { Name: "Czech Pilsner (Retry)", Status: "Draft", Schedule: { Precision: "Unscheduled" } }`, `PlanDetails.ConcurrencyVersion = 1`, `EquipmentWarnings = []`.

---

## brew_plan_archive

**Область:** plans. **Когда вызывать:** пользователь хочет скрыть завершённый (`Completed`), отменённый (`Cancelled`) или ненужный черновой (`Draft`) план в архив без удаления истории.

**Application:**
[`IBrewPlanLifecycleCommands.ArchivePlanAsync`](../../../server/src/BrewBotApp.Application/BrewPlans/Commands/IBrewPlanLifecycleCommands.cs)
принимает [`ArchiveBrewPlanCommand`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Commands/ArchiveBrewPlanCommand.cs)
и `CancellationToken`; возвращает `CommandResult<ArchiveBrewPlanResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

**Проектное описание для модели:**
«Архивировать план варки в статусе `Draft`, `Cancelled` или `Completed`, установив `ArchivedAt` и сохранив `SessionReference` при его наличии. Для планов `Planned` и `Started` архивация запрещена (требуется предварительная отмена)».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный, `1..256` байт UTF-8. |
| `brewPlanId` | `string` (UUID) | Обязательный, не пустой GUID плана владельца. |
| `expectedConcurrencyVersion` | `long` | Обязательный, `>= 1`. |

**Ошибки:** `AuthenticationRequired`, `PermissionDenied` (`CanMutateDomain == false`, `Field = null`), `InvalidRequest` (`command`, `IdempotencyKey`, `BrewPlanId`, `ExpectedConcurrencyVersion`), `NotFound` (`BrewPlanId`), `Conflict` (`ArchivedAt`, `Status` — запрещено для `Planned` и `Started`, `ExpectedConcurrencyVersion`, `IdempotencyKey`), `InvalidData` (`IdempotencyKey`, `CurrentRevisionId`).

**Успешный ответ:** [`ArchiveBrewPlanResult`](../../../server/src/BrewBotApp.Application/BrewPlans/Models/Results/ArchiveBrewPlanResult.cs):
`OperationId`, `PlanDetails` (`ArchivedAt` заполнен, `SessionReference` сохранён при наличии сессии, `ConcurrencyVersion + 1`), `CommittedAt`, `WasReplayed`.

**Пример:**
- Запрос пользователя: *«Убери завершённый план варки в архив»*
- Вызов: `brew_plan_archive({ "idempotencyKey": "arch-20261211-01", "brewPlanId": "22222222-2222-2222-2222-222222222201", "expectedConcurrencyVersion": 4 })`
- Ответ (сокращённо): `PlanDetails.Metadata.Status = "Completed"`, `PlanDetails.Metadata.ArchivedAt = "2026-12-11T09:55:00Z"`, `PlanDetails.ConcurrencyVersion = 5`.
