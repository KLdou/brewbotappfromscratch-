# Варки: чтение актуального расписания напоминаний

**Статус на 2026-12-29:** будущая карточка; runtime AI-адаптер, HTTP API и фоновая доставка напоминаний не реализованы (не объявлять их готовыми).
Контракты Application и Infrastructure реализованы в задаче `P2-NTF-READ` без записей в БД; покрыты модульными, SQL-трансляционными, DI и офлайн-репозиторными тестами; живая PostgreSQL GET-проверка отложена.

Основание: [решение по напоминаниям](../../decisions/2026-12-23-phase2-usage-and-reminders.md), [план чтения напоминаний](../../superpowers/plans/2026-12-29-ntf-read.md).

---

## brew_session_get_reminders

**Область:** sessions.
**Application:** [`ISessionReminderReadQueries.GetSessionRemindersAsync`](../../../server/src/BrewBotApp.Application/Notifications/ISessionReminderReadQueries.cs)
принимает [`SessionRemindersQuery`](../../../server/src/BrewBotApp.Application/Notifications/ReminderReadModels.cs)
и `CancellationToken`; возвращает `QueryResult<SessionRemindersPage>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

### Когда вызывать

Когда нужно получить текущее эффективное расписание предстоящих и просроченных напоминаний для конкретной варки без выполнения записей и без обращения к фоновому воркеру:
- Вычисляется на лету поверх согласованного снимка чтения (`REPEATABLE READ`) через `ReminderStore.LoadReconciliationInputAsync` и чистую функцию `ReminderReconciliation.Reconcile`.
- Возвращает только актуальные действующие напоминания: устаревшие, подтверждённые (`Acknowledged`), пользовательские (`Custom`) и более не подходящие напоминания скрываются.
- Для завершённых (`Completed`), отменённых (`Cancelled`) и отключённых (глобально или на уровне варки) напоминаний возвращается пустая страница (`TotalCount = 0`).
- Для ещё не сохранённых прогнозных напоминаний (`NotificationId = null`, `ConcurrencyVersion = null`) фиктивные идентификаторы не генерируются.

### Аргументы

`UserId` берётся строго из доверенного серверного контекста (`IApplicationActorContext`) и **никогда** не передаётся в аргументах.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `BrewSessionId`). |
| `offset` | `integer` | Необязательный, по умолчанию `0`, `>= 0`. |
| `limit` | `integer` | Необязательный, по умолчанию `50`, диапазон `1..200`. |

### Доверие и изоляция

- **Доступ:** `IQueryAccessService.CheckAccess` проверяется до валидации аргументов и чтения БД.
- **Скрытие существования:** неизвестные, чужие и архивные сессии неразличимы (`NotFound`, `BrewSessionId`).
- **Снимок чтения:** все запросы к таблицам выполняются в одном read-only снимке `REPEATABLE READ` с единой меткой `AsOfUtc` (UTC микросекунды), без блокировок строк и без `SaveChanges`.

### Успешный ответ

[`SessionRemindersPage`](../../../server/src/BrewBotApp.Application/Notifications/ReminderReadModels.cs):
- `BrewSessionId`, `BrewPlanId`, `PlanRevisionId`, `AsOfUtc`, `TotalCount`, `Offset`, `Limit`.
- `Items`: стабильно отсортированы по `NextDueAtUtc`, `Kind` (ordinal), `StepId` и детерминированному tie-breaker.
- Каждый элемент [`SessionReminderItem`](../../../server/src/BrewBotApp.Application/Notifications/ReminderReadModels.cs) содержит: `Kind`, `StepId?`, `PlannedAtUtc`, `BasisActualStartAtUtc?`, `DelaySeconds?`, `NextDueAtUtc`, `IsDue`, `EffectiveRepeatSeconds?`, `ScheduleGeneration`, `Status`, `LastSuccessfulSentAtUtc?`, `NotificationId?`, `ConcurrencyVersion?`.
- Внутренние ключи дедупликации, идентификаторы актёров, тексты доставки и детали транспорта не возвращаются.

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Отсутствует доверенный пользователь (`UserId == Guid.Empty`). |
| `InvalidRequest` | `query`, `BrewSessionId`, `Offset`, `Limit`. |
| `NotFound` | `BrewSessionId` (неизвестная, чужая или архивная сессия). |
| `InvalidData` | `BrewPlanId`, `PlanRevisionId` (отсутствует замороженная ревизия), `UserSettings` (отсутствуют настройки пользователя), `Notifications` (некорректные сохранённые данные напоминаний). |
