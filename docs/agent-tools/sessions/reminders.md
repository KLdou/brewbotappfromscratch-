# Варки: настройки напоминаний и явный выбор шагов-чекпоинтов

**Статус на 2026-12-29:** будущие карточки; runtime AI-адаптер, HTTP API, планировщик/доставка напоминаний и подтверждение получения (`acknowledgement`) не реализованы (не объявлять их готовыми).
Контракты Application и Infrastructure реализованы в задаче `P2-NTF-COMMANDS` поверх принятой схемы `20261229113734_SessionReminderSteps`; покрыты модульными, SQL-трансляционными, DI и replay-тестами без сервера БД; мутирующая проверка PostgreSQL отложена.

Основание: [решение по напоминаниям](../../decisions/2026-12-23-phase2-usage-and-reminders.md), [план событий напоминаний](../../superpowers/plans/2026-12-29-ntf-events.md), [план схемы](../../superpowers/plans/2026-12-29-ntf-schema.md), [план команд](../../superpowers/plans/2026-12-29-ntf-commands.md).

---

## brew_session_set_reminders

**Область:** sessions.
**Application:** [`ISessionReminderCommands.SetSessionRemindersAsync`](../../../server/src/BrewBotApp.Application/Notifications/ISessionReminderCommands.cs)
принимает [`SetSessionRemindersCommand`](../../../server/src/BrewBotApp.Application/Notifications/SessionReminderCommandModels.cs)
и `CancellationToken`; возвращает `CommandResult<SessionReminderSettingsResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

### Когда вызывать

Когда владелец явно включает или выключает напоминания для конкретной активной варки (`BrewSession.RemindersEnabled`).
- Переключатель варки независим от глобальных настроек напоминаний пользователя и не изменяет их.
- Допустим только для неархивированной сессии владельца в статусе `Brewing`, `Fermenting` или `Packaging`. Терминальные (`Completed`, `Cancelled`) и архивные сессии отклоняются (`Conflict`, `BrewSessionId`).
- Подтверждение не требуется (обратимая настройка). Повторная запись того же значения отклоняется как избыточная (`Conflict`, `RemindersEnabled`) без создания операции и без сдвига версии.
- Команда не создаёт и не доставляет уведомления, не изменяет шаги, план, склад, замеры, расчёты или другие указатели шагов (`BoilStepId`, `MashInStepId`, `MashOutStepId`, `GravityCheckStepId`).

### Аргументы

`UserId` берётся строго из доверенного серверного контекста (`IApplicationActorContext`) и **никогда** не передаётся в аргументах.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный. После `Trim()` `1..256` байт UTF-8, без `\0`. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `BrewSessionId`). |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `remindersEnabled` | `boolean` | Обязательный (пропуск/`null` запрещён, значения по умолчанию нет → `InvalidRequest`, `RemindersEnabled`). |

### Доверие, идемпотентность и replay

- **Доступ:** `ICommandAccessService.CheckMutationAccess` проверяется до валидации и replay. Сессии с `CanMutateDomain == false` получают `PermissionDenied` (`Field = null`).
- **Блокировки и атомарность:** порядок блокировок `idempotency → OwnerSession` (при replay — только `idempotency`). Запись обновляет только `RemindersEnabled`, `UpdatedAt`, `ConcurrencyVersion + 1`, и в одном flush атомарно сохраняет `DomainOperation` (`SessionRemindersToggle`), `DomainAudit` (`schemaVersion = 1`, снимки `before`/`after`) и `BrewEvent` (`SessionRemindersChanged`).
- **Replay:** повтор с тем же `idempotencyKey` и тем же нормализованным хешем (`session-reminders-toggle:v1`) возвращает зафиксированный снимок с `WasReplayed = true` даже после последующих изменений или завершения/архивации сессии. Иное намерение → `Conflict` (`IdempotencyKey`); повреждённый аудит → `InvalidData` (`IdempotencyKey`).

### Успешный ответ

[`SessionReminderSettingsResult`](../../../server/src/BrewBotApp.Application/Notifications/SessionReminderCommandModels.cs):
`BrewSessionId`, `SessionConcurrencyVersion`, `RemindersEnabled`, `BoilStepId?`, `MashInStepId?`, `MashOutStepId?`, `GravityCheckStepId?`, `WasReplayed`, `OperationId`, `CommittedAt` (UTC).

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Отсутствует доверенный пользователь (`UserId == Guid.Empty`). |
| `PermissionDenied` | `Field = null` при запрете мутаций (`CanMutateDomain == false`). |
| `InvalidRequest` | `command`, `IdempotencyKey`, `BrewSessionId`, `ExpectedSessionConcurrencyVersion`, `RemindersEnabled`. |
| `NotFound` | `BrewSessionId` (отсутствует или чужая сессия). |
| `Conflict` | `BrewSessionId` (`Completed`, `Cancelled` или архивная сессия), `ExpectedSessionConcurrencyVersion` (несовпадение или `long.MaxValue`), `RemindersEnabled` (значение уже установлено), `IdempotencyKey` (иное намерение или конкурентный конфликт). |
| `InvalidData` | `PlanRevisionId`, `BrewSessionId`, `BoilStepId`/`MashInStepId`/`MashOutStepId`/`GravityCheckStepId` (повреждённые данные строки), `IdempotencyKey` (повреждённый аудит при replay). |

### Пример вызова

```json
{
  "idempotencyKey": "rem-toggle-2026-12-29-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 4,
  "remindersEnabled": false
}
```
→ `SessionConcurrencyVersion = 5`, `RemindersEnabled = false`, `WasReplayed = false`.

---

## brew_session_change_reminder_step

**Область:** sessions.
**Application:** [`ISessionReminderCommands.ChangeReminderStepAsync`](../../../server/src/BrewBotApp.Application/Notifications/ISessionReminderCommands.cs)
принимает [`ChangeSessionReminderStepCommand`](../../../server/src/BrewBotApp.Application/Notifications/SessionReminderCommandModels.cs)
и `CancellationToken`; возвращает `CommandResult<SessionReminderSettingsResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

### Когда вызывать

Когда владелец явно назначает (`Set`), заменяет (`Set`) или снимает (`Clear`) фактический шаг варки для одной из трёх ролей чекпоинтов напоминаний:
- `MashIn` (`mash_in_step_id`) — шаг затирания для напоминания о pH затора (`MashPh`).
- `MashOut` (`mash_out_step_id`) — шаг мэш-аута 78 °C для напоминания о йодной пробе (`IodineTest`).
- `GravityCheck` (`gravity_check_step_id`) — один явно выбранный шаг окончания охлаждения или перелива для контроля финальной плотности (`FinalWortGravity`).

Правила:
- Выбор шага кипячения (`BoilStepId`) остаётся отдельной командой [`brew_session_change_boil_step`](boil-step.md#brew_session_change_boil_step) и этой командой не затрагивается.
- Роль никогда не угадывается по названию или виду шага (`Kind`); шаги не создаются и не запускаются автоматически; множественные цели для `GravityCheck` не поддерживаются.
- Выбор допустим на неархивированной сессии владельца в статусе `Brewing`, `Fermenting` или `Packaging` — в том числе когда `RemindersEnabled == false`.
- `Set` принимает любой существующий шаг этой же сессии в статусе `Pending`, `Active` или `Completed` (без фильтра по `Kind`/названию). Повторный `Set` того же шага → `Conflict` (`StepId`).
- `Clear` требует совпадения `stepId` с текущим выбранным шагом для указанной роли и совпадения `expectedStepConcurrencyVersion`; разрешён даже если шаг перешёл в `Skipped` или `Cancelled`.
- Подтверждение не требуется (обратимая настройка). Команда не запускает доставку уведомлений, не меняет `BoilStepId`, другие роли, статус шага, план, расчёты или склад.

### Аргументы

`UserId` берётся строго из доверенного серверного контекста (`IApplicationActorContext`) и **никогда** не передаётся в аргументах.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный. После `Trim()` `1..256` байт UTF-8, без `\0`. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `BrewSessionId`). |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `role` | `string` (enum) | Обязательный: `MashIn`, `MashOut` или `GravityCheck` (значение по умолчанию запрещено → `InvalidRequest`, `Role`). |
| `action` | `string` (enum) | Обязательный: `Set` или `Clear` (значение по умолчанию запрещено → `InvalidRequest`, `Action`). |
| `stepId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `StepId`). |
| `expectedStepConcurrencyVersion` | `long` | Обязательный, `>= 1`. Версия шага при записи не продвигается. |

### Доверие, идемпотентность и replay

- **Доступ:** `ICommandAccessService.CheckMutationAccess` до валидации и replay.
- **Блокировки и атомарность:** `idempotency → OwnerSession` (при replay — только `idempotency`). Обновляется только поле выбранной роли + `UpdatedAt` + `ConcurrencyVersion + 1`, и в одном flush атомарно сохраняются `DomainOperation` (`SessionReminderStepChange`), `DomainAudit` (`schemaVersion = 1`, `before`/`after`) и `BrewEvent` (`SessionReminderStepChanged`, `StepId = stepId`).
- **Replay:** по хешу `session-reminder-step-change:v1` возвращает зафиксированный снимок с `WasReplayed = true` без обращения к текущей сессии/шагам.

### Успешный ответ

[`SessionReminderSettingsResult`](../../../server/src/BrewBotApp.Application/Notifications/SessionReminderCommandModels.cs) с обновлёнными `SessionConcurrencyVersion`, `RemindersEnabled`, всеми четырьмя указателями (`BoilStepId`, `MashInStepId`, `MashOutStepId`, `GravityCheckStepId`), `WasReplayed`, `OperationId`, `CommittedAt`.

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Отсутствует доверенный пользователь (`UserId == Guid.Empty`). |
| `PermissionDenied` | `Field = null` при запрете мутаций (`CanMutateDomain == false`). |
| `InvalidRequest` | `command`, `IdempotencyKey`, `BrewSessionId`, `ExpectedSessionConcurrencyVersion`, `Role`, `Action`, `StepId`, `ExpectedStepConcurrencyVersion`. |
| `NotFound` | `BrewSessionId` (отсутствует или чужая сессия) или `StepId` (шаг отсутствует или принадлежит другой сессии/владельцу). |
| `Conflict` | `BrewSessionId` (`Completed`, `Cancelled` или архивная сессия), `ExpectedSessionConcurrencyVersion`, `ExpectedStepConcurrencyVersion`, `StepId` (`Skipped`/`Cancelled` при `Set`, повторный `Set` того же шага, `Clear` при пустом или другом текущем выборе), `IdempotencyKey` (иное намерение или конкурентный конфликт). |
| `InvalidData` | `PlanRevisionId`, `BrewSessionId`, `MashInStepId`/`MashOutStepId`/`GravityCheckStepId` (висячая ссылка при `Clear` или повреждённые поля шага), `IdempotencyKey` (повреждённый аудит при replay). |

### Пример вызова

```json
{
  "idempotencyKey": "rem-step-2026-12-29-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 5,
  "role": "MashOut",
  "action": "Set",
  "stepId": "10000000-0000-0000-0000-000000000002",
  "expectedStepConcurrencyVersion": 3
}
```
→ `SessionConcurrencyVersion = 6`, `MashOutStepId = "10000000-0000-0000-0000-000000000002"`, остальные указатели (включая `BoilStepId`) не изменены.

Связанные сценарии: [`brew_session_change_boil_step`](boil-step.md#brew_session_change_boil_step), [`brew_session_get_progress`](lifecycle-and-steps.md#brew_session_get_progress).
