# Напоминания: подтверждение получения одного доставленного напоминания

**Статус на 2026-12-29:** будущая карточка; runtime AI-адаптер, HTTP API и фоновый планировщик/доставка напоминаний не реализованы (не объявлять их готовыми).
Контракты Application и Infrastructure реализованы в задаче `P2-NTF-ACK` поверх принятой схемы напоминаний; покрыты модульными, SQL-трансляционными, DI и replay-тестами без сервера БД; мутирующая проверка PostgreSQL отложена.

Основание: [решение по напоминаниям](../../decisions/2026-12-23-phase2-usage-and-reminders.md), [план подтверждения напоминания](../../superpowers/plans/2026-12-29-ntf-ack.md).

---

## reminder_acknowledge

**Область:** reminders (цели как планов `BrewPlan`, так и варок `BrewSession`).
**Application:** [`IReminderAcknowledgementCommands.AcknowledgeReminderAsync`](../../../server/src/BrewBotApp.Application/Notifications/IReminderAcknowledgementCommands.cs)
принимает [`AcknowledgeReminderCommand`](../../../server/src/BrewBotApp.Application/Notifications/ReminderAcknowledgementModels.cs)
и `CancellationToken`; возвращает `CommandResult<ReminderAcknowledgementResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

### Когда вызывать

Когда владелец подтверждает получение одного конкретного уже доставленного управляемого напоминания — как для плана варки (`PlanOverdue`), так и для активной варки (`StepDue`, `MashPh`, `WaterSalts`, `BoilGravity`, `FinalWortGravity`, `IodineTest`).

Правила:
- Подтверждается **строго один** экземпляр уведомления по его точному `notificationId` и `expectedNotificationConcurrencyVersion`. Цель никогда не угадывается по ID сводного конверта (`NotificationDelivery`) или по последнему логическому ключу.
- Принимаются только управляемые напоминания владельца в статусе `Sent`, для которых есть подтверждённый факт успешной доставки (`NotificationDelivery.Status == "Sent"` и `SentAt != null`, связанный с этим `notificationId`).
- Отклоняются: чужие или неизвестные цели (`NotFound`), пользовательские уведомления `Custom`, статусы `Pending`, `Cancelled`, `Superseded`, `Failed`, уже подтверждённые `Acknowledged` (на новом `idempotencyKey` — типизированный `Conflict` без повторных эффектов), устаревшая версия и уведомления без факта успешной доставки (`Conflict`).
- Команда **не** требует подтверждения (inline confirmation) и **не** завершает шаг, **не** создаёт синтетических событий варки (`BrewEvent`), **не** изменяет шаги, резервы, сессии, планы, настройки или соседние напоминания.
- Неотправленные конверты (`Pending`, `Retry`, `InFlight`), включающие это уведомление (включая смешанные сводки), переводятся в `Cancelled` со сбросом lease (`LeaseOwner = null`, `LeaseUntil = null`), тогда как история `Sent` сохраняется, а статусы соседних напоминаний не меняются. Они остаются доступны для отправки, повтора или подтверждения по собственным правилам.

### Аргументы

`UserId` берётся строго из доверенного серверного контекста (`IApplicationActorContext`) и **никогда** не передаётся в аргументах.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный. После `Trim()` `1..256` байт UTF-8, без `\0`. |
| `notificationId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `NotificationId`). |
| `expectedNotificationConcurrencyVersion` | `long` | Обязательный, `>= 1`. |

### Доверие, идемпотентность и replay

- **Доступ:** `ICommandAccessService.CheckMutationAccess` проверяется до валидации и replay. Сессии с `CanMutateDomain == false` получают `PermissionDenied` (`Field = null`).
- **Блокировки и атомарность:** одна чистая транзакция `IUnitOfWork`; порядок блокировок `idempotency → Account → Plan` (для напоминаний плана) или `idempotency → Account → Plan → Session` (для напоминаний варки; область определяется проекцией до блокировки и перепроверяется после). При replay берётся только `idempotency`. В одном flush атомарно обновляются только выбранное `NotificationRow` (`Status = "Acknowledged"`, `AcknowledgedAt`, `UpdatedAt`, `ConcurrencyVersion + 1`), затронутые неотправленные конверты (`Cancelled`), `DomainOperation` (`ReminderAcknowledgement`, `TargetPlanId`, `TargetSessionId`) и `DomainAudit` (`EntityKind = "Notification"`, `schemaVersion = 1`, снимки `before`/`after` и `invalidatedDeliveryIds`).
- **Replay:** повтор с тем же `idempotencyKey` и тем же нормализованным хешем (`reminder-acknowledgement:v1`) возвращает зафиксированный снимок с `WasReplayed = true` даже после последующих изменений уведомления. Иное намерение → `Conflict` (`IdempotencyKey`); повреждённый или несогласованный аудит → `InvalidData` (`IdempotencyKey`, fail-closed).

### Успешный ответ

[`ReminderAcknowledgementResult`](../../../server/src/BrewBotApp.Application/Notifications/ReminderAcknowledgementModels.cs):
`NotificationId`, `Status` (`"Acknowledged"`), `AcknowledgedAtUtc` (UTC с точностью до микросекунд), `NotificationConcurrencyVersion`, `WasReplayed`, `OperationId`, `CommittedAt` (UTC).

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Отсутствует доверенный пользователь (`UserId == Guid.Empty`). |
| `PermissionDenied` | `Field = null` при запрете мутаций (`CanMutateDomain == false`). |
| `InvalidRequest` | `command`, `IdempotencyKey`, `NotificationId`, `ExpectedNotificationConcurrencyVersion`. |
| `NotFound` | `NotificationId` (отсутствует или чужое уведомление). |
| `Conflict` | `NotificationId` (`Custom`, `Pending`/`Cancelled`/`Superseded`/`Failed`, уже `Acknowledged` на новом ключе, отсутствует факт успешной доставки `Sent`, либо смена области под блокировкой), `ExpectedNotificationConcurrencyVersion` (несовпадение, `long.MaxValue` или конкурентный конфликт), `IdempotencyKey` (иное намерение или конкурентный конфликт). |
| `InvalidData` | `NotificationId` (неизвестный `Kind`/`Status` или отсутствует `BrewPlanId`), `ExpectedNotificationConcurrencyVersion` (`< 1`), `DeliveryConcurrencyVersion` (повреждённая версия конверта), `IdempotencyKey` (повреждённый аудит при replay). |

### Пример вызова

```json
{
  "idempotencyKey": "rem-ack-2026-12-29-1",
  "notificationId": "22222222-2222-2222-2222-222222222222",
  "expectedNotificationConcurrencyVersion": 2
}
```
→ `Status = "Acknowledged"`, `NotificationConcurrencyVersion = 3`, `WasReplayed = false`.

Связанные сценарии: [`brew_session_set_reminders`](reminders.md#brew_session_set_reminders), [`brew_session_change_reminder_step`](reminders.md#brew_session_change_reminder_step).
