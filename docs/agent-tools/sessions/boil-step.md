# Варки: выбор фактического шага кипячения

**Статус на 2026-12-22:** будущая карточка; runtime AI-адаптер, HTTP API и выдача текущего `BoilStepId` в GET сессии не реализованы (не объявлять их готовыми); Application/Infrastructure GET-чтения MES-09 реализованы в [`actual-results.md`](../measurements/actual-results.md).
Контракты Application и Infrastructure реализованы в задаче `APP-MES-08C-BOIL`, а атомарный автопересчёт `ActualResult` в той же транзакции подключён в `APP-MES-08C-TRIGGERS-A`; всё покрыто модульными, SQL-трансляционными и replay-тестами без сервера БД; мутирующая проверка PostgreSQL отложена.

Основание: [спецификация 8A–8C](../../superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md), [план 8C](../../superpowers/plans/2026-12-15-brew-actual-results.md), [план этапа выбора шага](../../superpowers/plans/2026-12-21-brew-actual-results-boil.md), [план этапа авто-триггеров A](../../superpowers/plans/2026-12-21-brew-actual-results-triggers-a.md).

---

## brew_session_change_boil_step

**Область:** sessions.
**Application:** [`IBrewSessionBoilStepCommands.ChangeBoilStepAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionBoilStepCommands.cs)
принимает [`ChangeBrewSessionBoilStepCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/ChangeBrewSessionBoilStepCommand.cs)
и `CancellationToken`; возвращает `CommandResult<BrewSessionBoilStepResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

### Когда вызывать

Когда владелец явно указывает фактический шаг варки для определения интервала кипячения при расчёте Tinseth IBU (`Set`), заменяет ранее выбранный шаг (`Set`) или снимает текущий выбор (`Clear`).
- Шаг никогда не угадывается по названию, позиции в плане или длительности. Актуальный `StepId` и `ConcurrencyVersion` шага доступны через [`brew_session_get_progress`](lifecycle-and-steps.md#brew_session_get_progress).
- Выбор допустим на неархивированной сессии владельца в статусе `Brewing`, `Fermenting`, `Packaging` или `Completed` (`Cancelled` и архивные сессии закрыты).
- Новый выбор (`Set`) допускает только шаг вида `Timed` в статусе `Pending`, `Active` или `Completed`. Ранее выбранный `Timed`-шаг, перешедший в `Skipped` или `Cancelled`, можно снять или заменить с подтверждением (без автоматического «исправления» его статуса). Неполные или равные фактические границы (`ActualStartAt == ActualEndAt`) не запрещают выбор, но не дадут IBU до завершения с положительным интервалом.
- Первое назначение (`Set`, когда `BoilStepId == null`) выполняется сразу (передача `confirmedPreviewHash` на этом шаге даёт `Conflict`).
- Замена существующего выбора (`Set` на другой шаг) и снятие (`Clear`) сначала возвращают предпросмотр последствий (`Committed = false`, без записи в БД) и требуют повторного вызова с тем же `idempotencyKey`, `confirmedPreviewHash` и доверенным серверным подтверждением владельца в течение **30 минут**.
- При успешной записи обновляется `BrewSession.BoilStepId`, продвигается `SessionConcurrencyVersion + 1`, и в той же транзакции атомарно пересчитывается `ActualResult` (`BrewCalculation` + входы + обновление `BrewSession.CurrentCalculationId` без второго сдвига версии сессии; история прежних расчётов и их ссылки сохраняются). Шаг, его версия, статус варки, план, график, замеры, расходы и склад не изменяются; формат хеша `brew-session-boil-step-preview:v1` и replay `v1` сохраняются, но внутренние коды последствий preview (участвующие в хеше и не выдаваемые отдельным полем DTO) отражают автоматическое создание `ActualResult` (`CurrentCalculationReplaced` при наличии прежнего расчёта либо `ActualResultCreated` при его отсутствии). Старый незавершённый preview необходимо перевыпустить (`Conflict`, `ConfirmedPreviewHash`), тогда как уже зафиксированные операции в предыдущем формате последствий (с `CurrentCalculationCleared` при `PreviousCurrentCalculationId != null` и без кода расчёта при `PreviousCurrentCalculationId == null`, включая операции после подключения автопересчёта) продолжают воспроизводиться через replay; при сбое пересчёта вся транзакция откатывается.

### Аргументы

`UserId` берётся строго из доверенного серверного контекста (`IApplicationActorContext`) и **никогда** не передаётся в аргументах.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный. После `Trim()` `1..256` байт UTF-8, без `\0`. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `BrewSessionId`). |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |
| `action` | `string` | Обязательный: `Set` или `Clear` (без учёта регистра с `Trim()`). Для `Clear` `stepId` должен совпадать с текущим выбранным шагом и его фактической версией. |
| `stepId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `StepId`). |
| `expectedStepConcurrencyVersion` | `long` | Обязательный, `>= 1`. Сравнивается с текущей версией шага (версия шага при записи не продвигается и допускает `long.MaxValue`). |
| `confirmedPreviewHash` | `string?` | `null` при первичном `Set` или на шаге предпросмотра; после `Trim()` ровно 64 строчных hex-символа `^[0-9a-f]{64}$` на шаге подтверждения. |

### Доверие, подтверждение и replay

- **Доступ:** `ICommandAccessService.CheckMutationAccess` проверяется сразу после отмены, до валидации и replay. Сессии с `CanMutateDomain == false` (viewer) получают `PermissionDenied` (`Field = null`).
- **Граница доверия (30 минут):** для замены и снятия действует отдельный scoped-контекст [`IBrewSessionBoilStepConfirmationContext`](../../../server/src/BrewBotApp.Application/BrewSessions/IBrewSessionBoilStepConfirmationContext.cs) с fail-closed реализацией по умолчанию [`UnavailableBrewSessionBoilStepConfirmationContext`](../../../server/src/BrewBotApp.Application/BrewSessions/UnavailableBrewSessionBoilStepConfirmationContext.cs). Принимает [`BrewSessionBoilStepConfirmation`](../../../server/src/BrewBotApp.Application/BrewSessions/BrewSessionBoilStepConfirmation.cs) (`OperationKind = "BrewSessionBoilStepChange"`, привязка к `UserId`, `IdempotencyKey`, `BrewSessionId`, `StepId`, `PreviewHash` и ровно одному из: `SourceMessageId` пользователя `Text`/`VoiceTranscript` по этой либо пустой сессии, либо 32-байтовый `CallbackDigest`). Свидетельство и дайджест никогда не попадают в `DomainAudit.Details`, `BrewEvent` и логи. Время сервера (`TimeProvider` UTC, усечённое до 1 мкс) проверяется **после** чтения фактов и сообщения по границе `IssuedAtUtc <= ConfirmedAtUtc <= now < ExpiresAtUtc = IssuedAtUtc + 30m` с точностью меток 1 мкс без переполнения; `PreviewHash` (`brew-session-boil-step-preview:v1`) пересчитывается по заново загруженным данным.
- **Идемпотентность (replay):** порядок блокировок `idempotency → OwnerSession` (при replay — только `idempotency`). Повтор читает исключительно факты владельца из `DomainOperation` (включая флаги/размер свидетельства без выборки байтов digest) и `DomainAudit` (`schemaVersion = 1`, с проверкой связи `PreviewHash` с обоими снимками и точной последовательностью кодов последствий — текущей с `CurrentCalculationReplaced`/`ActualResultCreated` либо предыдущего формата последствий: с `CurrentCalculationCleared` при `PreviousCurrentCalculationId != null` и без кода расчёта при `PreviousCurrentCalculationId == null`, в том числе у операций после подключения автопересчёта; смешивание или подмена кодов отклоняются). Для подтверждённых операций replay проверяет историческую границу UTC `IssuedAtUtc <= ConfirmedAtUtc <= CommittedAt < ExpiresAtUtc` строго по сохранённым меткам `DomainOperation` и `DomainAudit` (никогда не сравнивая с текущими часами повтора), не обращаясь к текущим шагам, сессии, настройкам и провайдеру подтверждения, даже если шаг изменён, сессия отменена или окно подтверждения истекло. Любое повреждение данных аудита/свидетельства → `InvalidData` (`IdempotencyKey`); другое намерение или незавершённая операция → `Conflict` (`IdempotencyKey`).

### Успешный ответ

[`BrewSessionBoilStepResult`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionBoilStepResult.cs):
- `BrewSessionId`, `SessionConcurrencyVersion` (прежняя на preview; `+1` после commit), `Action`, `StepId`, `Committed`, `WasReplayed`, `OperationId?`, `CommittedAt?` (UTC, время записи, не `ConfirmedAtUtc` и не время кипячения).
- `PreviousSelection` и `CurrentSelection` — [`BrewSessionBoilStepSnapshot?`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionBoilStepSnapshot.cs): `StepId`, `ConcurrencyVersion`, `Kind`, `NameSnapshot`, `Status`, `ActualStartAt?`, `ActualEndAt?` (nullable UTC). На шаге preview `CurrentSelection` остаётся прежним выбранным шагом (предложенный шаг находится в `Preview.ProposedSelection`), `Committed = false`, `WasReplayed = false`, `OperationId = null`, `CommittedAt = null`.
- `Preview` — [`BrewSessionBoilStepPreview?`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionBoilStepPreview.cs) (`null` после commit): `CurrentSelection`, `ProposedSelection?` (`null` при `Clear`), `CurrentCalculationId?`, `Consequences` (предупреждения о замене/создании `ActualResult` с сохранением истории расчётов — коды `CurrentCalculationReplaced` / `ActualResultCreated`, смене фактического интервала, влиянии на порции хмеля и Tinseth IBU, отсутствии IBU при снятии либо без завершённого положительного интервала), `IssuedAtUtc`, `ExpiresAtUtc`, `PreviewHash`.

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Trusted actor отсутствует (`UserId == Guid.Empty`). |
| `PermissionDenied` | `Field = null` при запрете мутации (viewer); `Field = "ConfirmedPreviewHash"` при отсутствии/нарушении доверенного подтверждения (чужой владелец, неверный источник сообщения или длина digest). |
| `InvalidRequest` | `command`, `IdempotencyKey`, `BrewSessionId`, `ExpectedSessionConcurrencyVersion`, `Action`, `StepId`, `ExpectedStepConcurrencyVersion`, `ConfirmedPreviewHash`. |
| `NotFound` | `BrewSessionId` (отсутствует или чужая сессия) или `StepId` (произвольный отсутствующий/чужой шаг, а также отсутствующий целевой шаг при `Set`) без раскрытия. |
| `Conflict` | `BrewSessionId` (`Cancelled` или архивная сессия), `ExpectedSessionConcurrencyVersion` (несовпадение или `long.MaxValue`), `ExpectedStepConcurrencyVersion` (несовпадение), `StepId` (не-`Timed`, статус `Skipped`/`Cancelled` при `Set`, повторный `Set` того же шага, `Clear` без выбора или другого ID), `ConfirmedPreviewHash` (передан при первом `Set`, несовпадение намерения/снимков/версий, просроченное или субмикросекундное окно), `IdempotencyKey` (иное намерение или незавершённая операция), `SessionConcurrencyVersion` (при сбое автопересчёта `ActualResult` с полным откатом транзакции). |
| `InvalidData` | `PlanRevisionId` (пустые ID плана/ревизии на сессии), `CurrentCalculationId` (`Guid.Empty` на принадлежащей сессии — отклоняется до предпросмотра и записи после проверок владельца, статуса и версии), `BoilStepId` (висячая/чужая текущая ссылка — в том числе при `Clear`, когда запрошенный `StepId` совпадает с сохранённой висячей ссылкой `BoilStepId` и поиск по своей сессии не находит шаг, без раскрытия наличия в другой сессии/аккаунте; не-`Timed` в текущей ссылке; несовпадение `BrewPlanId`/`PlanRevisionId` с замороженной ревизией варки; некорректные версия/имя/статус/даты), `IdempotencyKey` (повреждение аудита/свидетельства или нарушение исторических границ `IssuedAtUtc <= ConfirmedAtUtc <= CommittedAt < ExpiresAtUtc` при replay), а также поля стадии автопересчёта `ActualResult` (`BrewPlanId`, `Measurements`, `Usages` и др.) с полным откатом транзакции. |

### Примеры вызова

1. **Первичное назначение (`Set`, без предпросмотра):**
```json
{
  "idempotencyKey": "boil-set-2026-12-21-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 4,
  "action": "Set",
  "stepId": "10000000-0000-0000-0000-000000000001",
  "expectedStepConcurrencyVersion": 2,
  "confirmedPreviewHash": null
}
```
→ `Committed = true`, `SessionConcurrencyVersion = 5`, `PreviousSelection = null`, `CurrentSelection = { StepId: "10000000-...", Status: "Completed" }`, `Preview = null`.

2. **Снятие выбора (`Clear`, предпросмотр → подтверждение):**
```json
{
  "idempotencyKey": "boil-clear-2026-12-21-1",
  "brewSessionId": "00000013-0000-0000-0000-000000000002",
  "expectedSessionConcurrencyVersion": 5,
  "action": "Clear",
  "stepId": "10000000-0000-0000-0000-000000000001",
  "expectedStepConcurrencyVersion": 2,
  "confirmedPreviewHash": null
}
```
→ `Committed = false`, `Preview.ProposedSelection = null`, `Preview.PreviewHash = "<64-hex>"`.
Повторный вызов с тем же `idempotencyKey`, полученным `confirmedPreviewHash` и доверенным серверным подтверждением → `Committed = true`, `SessionConcurrencyVersion = 6`, `PreviousSelection = { StepId: "10000000-..." }`, `CurrentSelection = null`, `Preview = null`.

Связанные сценарии: [`brew_session_get_progress`](lifecycle-and-steps.md#brew_session_get_progress), [`brew_session_complete_step`](lifecycle-and-steps.md#brew_session_complete_step), [`brew_session_correct_step_timing`](lifecycle-and-steps.md#brew_session_correct_step_timing).
