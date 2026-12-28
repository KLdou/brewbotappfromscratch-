# Дизайн-спецификация: Slice 7C — Брожение, переливы, розлив, завершение и отмена варки (`BRE-13`..`BRE-18`)

Статус: Утверждена к реализации (2026-12-14).
Основание: [дорожная карта](../../planning/2026-10-07-roadmap.md), [каталог команд и запросов](../../planning/2026-10-09-user-command-catalog.md), [уточнения поведения продукта](../../decisions/2026-10-07-product-clarifications.md), [схема БД `06-brewing.md`](../../architecture/schema/modules/06-brewing.md), [схема БД `05-inventory.md`](../../architecture/schema/modules/05-inventory.md).

## 1. Область и границы

Slice 7C завершает жизненный цикл сессии варки (`BrewSession`) после варки сусла:
- `BRE-13`: перевод в `Brewing -> Fermenting` и фиксация этапов брожения.
- `BRE-14`: фиксация этапов `ColdCrash`, `Conditioning`, `PackagingPrep`, перевод в `Packaging` (из `Brewing` или `Fermenting`).
- `BRE-15`: полный или частичный перелив/заполнение/освобождение ёмкостей (`BrewEquipmentUseRow`), с неблокирующими предупреждениями о занятости, неисправности или превышении ёмкости.
- `BRE-16`: запись фактических партий розлива (`PackagingEntryRow`, несколько записей на одну сессию, включая дозапись в `Completed` при `TransitionToPackaging == false`) и опциональное освобождение ферментеров.
- `BRE-17`: завершение варки (`Completed`) с разрешением отсутствующих финальных замеров (`FG`, `PackagedVolume`), освобождением неиспользованных активных резервов плана и переводом `BrewPlanRow` в `Completed`.
- `BRE-18`: отмена начатой варки (`Cancelled`) с обязательным двухшаговым подтверждением обзора фактического расхода (`ConfirmCancellation == false` -> read-only preview + `RollbackCleanAsync`; `ConfirmCancellation == true` -> отмена сессии и плана, освобождение неиспользованных резервов без изменения физического остатка и без автоосвобождения занятого оборудования).
- Чтение для UI/агента: списки интервалов использования оборудования (`IBrewSessionPostBrewQueries.ListEquipmentUsesAsync`) и записей розлива (`ListPackagingEntriesAsync`).

Все команды и запросы используют доверенный `IApplicationActorContext.UserId`, проверяют `ICommandAccessService` / `IQueryAccessService` и не принимают `UserId` в аргументах.

## 2. Машина состояний `BrewSession`

- Допустимые переходы в `TransitionStageAsync`:
  - `Brewing -> Fermenting`
  - `Brewing -> Packaging`
  - `Fermenting -> Packaging`
  - Оставаться в текущем статусе `Fermenting -> Fermenting` или `Packaging -> Packaging` допустимо **только** при указании `StageKind != null` (подэтапы: `PrimaryFermentation`, `SecondaryFermentation`, `DiacetylRest`, `DryHopping`, `ColdCrash`, `Conditioning`, `PackagingPrep`, `Custom`).
  - Регресс `Packaging -> Fermenting` и изменения из `Completed` / `Cancelled` запрещены (`Conflict("Status")`).
- `RecordEquipmentTransferAsync`:
  - `Fill`, `FullTransfer`, `PartialTransfer` допустимы только для активных статусов (`Brewing`, `Fermenting`, `Packaging`).
  - `Release` допустим для `Brewing`, `Fermenting`, `Packaging`, `Completed` и `Cancelled` (так как отмена или завершение не освобождают ферментер автоматически).
- `RecordPackagingAsync`:
  - Допустим для `Brewing`, `Fermenting`, `Packaging`, а также для `Completed` при `TransitionToPackaging == false`. На `Completed` с `TransitionToPackaging == true` возвращается `Conflict("Status")`. На `Cancelled` всегда `Conflict("Status")`.
- `CompleteSessionAsync` и `CancelSessionAsync`:
  - Допустимы только для `Brewing`, `Fermenting`, `Packaging`.
  - Оба финальных статуса (`Completed`, `Cancelled`) необратимы.

## 3. Занятость оборудования и предупреждения

- Занятость (`BrewEquipmentUseRow` с `EndedAt == null`) возникает только при явном заполнении/переливе (`TransitionStageAsync` с `FillEquipmentId` или `RecordEquipmentTransferAsync` с `Fill`/`FullTransfer`/`PartialTransfer`).
- Занятость завершается **только** явным `FullTransfer`, `Release` или передачей `ReleaseEquipmentUseIds` в `RecordPackagingAsync` / `CompleteSessionAsync`.
- `CancelSessionAsync` никогда не закрывает открытые `BrewEquipmentUseRow` (выдаёт предупреждение `OccupiedEquipmentWillNotBeAutoReleased` / `OccupiedEquipmentRemains`).
- Пересечение с другой активной занятостью (`EquipmentCurrentlyOccupied`), технический статус `Faulty`/`Maintenance` (`EquipmentOperationalStatus`) и превышение `CapacityMl`/`FermentationMaxMl` (`EquipmentCapacityExceeded`) являются **неблокирующими предупреждениями** (`BrewSessionPostBrewWarning`).

## 4. Резервы, склад и ограничения PostgreSQL

- **Завершение (`CompleteSessionAsync`):**
  - Проверяет `effectiveCompletedAt >= session.StartedAt` (`ck_brew_session_terminal_times`).
  - Переводит `BrewSessionRow.Status = "Completed"`, `CompletedAt = effectiveCompletedAt`.
  - Переводит связанный `BrewPlanRow.Status = "Completed"` (не меняя `FrozenAt` / `FrozenRevisionId`).
  - Закрывает все `Active` строки `InventoryReservationRow` для `session.BrewPlanId`: `ReservedAmount = 0m`, `Status = FulfilledAmount >= RequiredAmount ? "Fulfilled" : "Released"`, с добавлением `ReservationEventRow` (`ReservedDelta = -prevReserved`, `Reason = "SessionCompleted"`). Физические остатки склада не изменяются.
  - Отсутствие `FG`, `PackagedVolume`, незавершённые шаги или открытое оборудование формируют неблокирующие предупреждения (`MissingFinalGravity`, `MissingPackagedVolume`, `UnfinishedStepsRemain`, `OccupiedEquipmentRemains`).
- **Отмена (`CancelSessionAsync`):**
  - При `ConfirmCancellation == false` выполняется чистый read-only preview (с `RollbackCleanAsync`) с возвратом текущих не-void `BrewIngredientUsageRow`, активных резервов к освобождению и открытых `BrewEquipmentUseRow`.
  - При `ConfirmCancellation == true`: `BrewSessionRow.Status = "Cancelled"`, `CancelledAt = effectiveCancelledAt`, `BrewPlanRow.Status = "Cancelled"`, все `Active` резервы переходят в `Status = "Cancelled"`, `ReservedAmount = 0m` (`ReservationEventRow` с `Reason = command.Reason ?? "SessionCancelled"`). Фактический расход и физические остатки не меняются.
- **Порядок блокировок:**
  - `TransitionStageAsync` (с `FillEquipmentId != null`), `RecordEquipmentTransferAsync` (с `TargetEquipmentId != null`: `Fill`, `FullTransfer`, `PartialTransfer`): `Idempotency -> OwnerEquipment -> OwnerSession` (новые команды после replay-проверки).
  - `TransitionStageAsync` (без `FillEquipmentId`), `RecordEquipmentTransferAsync` (`Release`), `RecordPackagingAsync`: `Idempotency -> OwnerSession`.
  - `CompleteSessionAsync`, `CancelSessionAsync` (при `ConfirmCancellation == true`): `Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession`.
- **Двухфазный flush для `NOT DEFERRABLE` FK (`fk_brew_equipment_use_user_id_brew_session_id_end_event_id`):**
  - Фаза 1: вставить `DomainOperationRow`, `BrewEventRow`, новые `BrewEquipmentUseRow`/`PackagingEntryRow`, `DomainAuditRow`, обновить `BrewSessionRow`/`BrewPlanRow`/`InventoryReservationRow` и вызвать `SaveChangesAsync()`.
  - Фаза 2: заполнить `EndedAt`, `EndEventId = brewEvent.Id`, `UpdatedAt = now` и увеличить `ConcurrencyVersion + 1` на закрываемых `BrewEquipmentUseRow` (не трогая повторно `BrewSessionRow`), затем вызвать `SaveChangesAsync()`.
