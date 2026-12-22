# Замеры и расчёты: фактический результат варки (MES-08 / MES-09)

**Статус на 2026-12-22:** будущая карточка; runtime AI-адаптер, HTTP API и клиентские GET-запросы MES-09 (финальный шаг 8C) **не реализованы** (не объявлять их готовыми).
Контракты Application и Infrastructure для явного пересчёта (`APP-MES-08C-RECALC`) и автоматические атомарные триггеры пересчёта во всех сценариях записи этапа 8C (`APP-MES-08C-TRIGGERS-A` для замеров и выбора шага кипячения, `APP-MES-08C-TRIGGERS-B` для шагов кипячения, перехода стадии и фактических расходов) реализованы и покрыты модульными, SQL-трансляционными и replay-тестами без сервера БД; мутирующая проверка PostgreSQL отложена.

Основание: [спецификация 8A–8C](../../superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md), [план 8C](../../superpowers/plans/2026-12-15-brew-actual-results.md), [план этапа](../../superpowers/plans/2026-12-21-brew-actual-results-recalculate.md), [триггеры B](../../superpowers/plans/2026-12-21-brew-actual-results-triggers-b.md).

---

## brew_actual_result_recalculate

**Область:** measurements.
**Application:** [`IBrewActualResultCommands.RecalculateAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Commands/IBrewActualResultCommands.cs)
принимает [`RecalculateBrewActualResultCommand`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/RecalculateBrewActualResultCommand.cs)
и `CancellationToken`; возвращает `CommandResult<BrewActualResultCommandResult>`. Отмена через `CancellationToken` порождает `OperationCanceledException`.

### Когда вызывать

Когда владелец явно запрашивает расчёт и атомарное сохранение нового фактического результата (`ActualResult`) по текущим выбранным замерам, выбранному шагу кипячения и действующим расходам варки:
- Сервер сам загружает факты варки (`BrewSession`, замороженный `BrewPlan`/`BrewPlanRevision`, `BrewSessionStep` для `BoilStepId`, выбранные `BrewMeasurementSelection` / `BrewMeasurement` / `MeasurementRevision` / `MeasurementCorrection`, действующие `BrewIngredientUsage` / `BrewUsageRevision` / `BrewEvent`), вычисляет приборные поправки, объёмы, ABV (ASBC/Balling по измеренным OG/FG, без предсказанной FG и аттенюации) и расчётный Tinseth IBU, и сохраняет новую запись `BrewCalculation` (`Scope = "ActualResult"`).
- Допустимо для неархивированной варки владельца в статусе `Brewing`, `Fermenting`, `Packaging` или `Completed` (`Cancelled` и архивные варки закрыты для записи).
- 30-минутное подтверждение **не требуется** (пересчёт аддитивный, предыдущие расчёты и поправки сохраняются в истории).
- При повторном пересчёте переиспользуются подходящие поправки из предыдущего `ActualResult` (при совпадении содержимого), а несвязанные/неполные факты возвращают nullable-метрики с устойчивыми кодами `MissingInputCodes`.
- Автоматический пересчёт также встроен во все сценарии записи этапа 8C (`ChangeSelection`, `Revise`/`Correct` выбранного замера, `ChangeBoilStep`, команды шагов и `TransitionStage` при затрагивании выбранного `BoilStepId`, а также все 5 сценариев записи фактического расхода); идемпотентный повтор выполняется без записи в БД. GET-чтения результатов MES-09 остаются в следующей задаче этапа 8C.

### Аргументы

`UserId` берётся строго из доверенного серверного контекста (`IApplicationActorContext`) и **никогда** не передаётся в аргументах. Клиент не передаёт готовые результаты, поправки или границы кипячения.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `idempotencyKey` | `string` | Обязательный. После `Trim()` `1..256` байт UTF-8, без `\0`. |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `BrewSessionId`). |
| `expectedSessionConcurrencyVersion` | `long` | Обязательный, `>= 1`. |

### Доступ, транзакция и replay

- **Доступ:** `ICommandAccessService.CheckMutationAccess` проверяется сразу после отмены (`ThrowIfCancellationRequested`), до валидации аргументов и replay. Сессии с `CanMutateDomain == false` (viewer) получают `PermissionDenied` (`Field = null`).
- **Порядок блокировок и 3-фазный flush:**
  1. `InventoryWriteLocks.AcquireIdempotencyLockAsync` → поиск по `(ownerId, idempotencyKey)` в `DomainOperation`.
  2. Для новой операции — `BrewSessionWriteLocks.AcquireOwnerSessionLockAsync`, загрузка свежей `BrewSession` с отцеплением устаревшего `Unchanged` экземпляра, проверка статуса/владения/версии.
  3. **Фаза 1 flush:** обновление `UpdatedAt` и единственное продвижение `BrewSession.ConcurrencyVersion` (`+1`) с сохранением прежнего `CurrentCalculationId`.
  4. `IBrewActualResultWriter.StageAsync` (вычисляет `ActualResult` и ставит `MeasurementCorrection`, `BrewCalculation`, `CalculationMeasurementInput`, `CalculationUsageInput` в текущий UoW).
  5. **Фаза 2 flush:** сохранение графа расчёта, `DomainOperation` (`Kind = "BrewActualResultRecalculate"`, все 4 колонки подтверждения `null`), `BrewEvent` (`Kind = "ActualResultCalculated"`), основного `DomainAudit` (`EntityKind = "BrewCalculation"`, `Action = "BrewActualResultRecalculate"`, `schemaVersion = 1`) и связей `DomainAudit` (`EntityKind = "MeasurementCorrection"`, `Action = "Created"`, `Details = null` на каждую созданную поправку; 0 связей при пустом списке).
  6. **Фаза 3 flush:** обновление `BrewSession.CurrentCalculationId` под `SuppressConcurrencyVersionAdvance()` без второго продвижения версии.
- **Идемпотентность (replay):** при повторе берётся только idempotency-блокировка **без** чтения живой `BrewSession`, текущих ролей, шага кипячения или расходов. Проверяются неизменяемый граф `BrewCalculation`, пакетные проекции `CalculationMeasurementInput` (с `MeasurementRevision` и `MeasurementCorrection`) и `CalculationUsageInput` (с `BrewUsageRevision`), существование созданных поправок с `CreatedAt == CommittedAt`, точная биекция связей аудита и отсутствие колонок подтверждения. Replay продолжает работать после последующих пересчётов, изменения замеров/шагов/расходов и отмены/архивирования варки. Любое повреждение данных → `InvalidData` (`IdempotencyKey`); иное намерение или незавершённая операция → `Conflict` (`IdempotencyKey`).

### Успешный ответ

[`BrewActualResultCommandResult`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultCommandResult.cs):
- `BrewSessionId`, `SessionConcurrencyVersion` (`expected + 1`), `OperationId`, `CommittedAt` (UTC), `WasReplayed`, `CalculationId`, `PreviousCalculationId?`, `CreatedCorrectionIds`.
- `Snapshot` — [`BrewActualResultSnapshot`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultSnapshot.cs): `EngineVersion`, `EfficiencySource`, `EffectiveEfficiencyPercent?`, `EffectiveEfficiencyBasis?`, объёмы в `ml` (`PreBoilMl?`, `PostBoilMl?`, `IntoFermenterMl?`, `PackagedMl?`, `PredictedIntoFermenterMl?`), `Ibu?`, `IbuMethod?`, `IbuFormulaVersion?`, `ColorEbc?`, `OgBrix?`, `FgBrix?`, `AbvPercent?`, `AbvMethod?`, `AbvFormulaVersion?`, снимок выбранного шага кипячения (`BoilStepId?`, `BoilStepVersion?`, `BoilStepStatus?`, `BoilStartedAt?`, `BoilEndedAt?`), `MissingInputCodes`, `MeasurementInputs`, `UsageInputs`.

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Trusted actor отсутствует (`UserId == Guid.Empty`). |
| `PermissionDenied` | `Field = null` при запрете мутации (viewer). |
| `InvalidRequest` | `command`, `IdempotencyKey`, `BrewSessionId`, `ExpectedSessionConcurrencyVersion`. |
| `NotFound` | `BrewSessionId` (отсутствует или чужая варка). |
| `Conflict` | `BrewSessionId` (`Cancelled` или архивная варка), `ExpectedSessionConcurrencyVersion` (несовпадение или `long.MaxValue`), `IdempotencyKey` (иное намерение, незавершённая операция или конкурентный дубликат ключа). |
| `InvalidData` | `Status`, `BrewPlanId`, `SessionConcurrencyVersion`, ошибки целостности фактов в `StageAsync` (например `CurrentCalculationId`, `BoilStepId`, `Selections`, `Usages`), `IdempotencyKey` (повреждение аудита/неизменяемого графа при replay). |

### Пример вызова

```json
{
  "idempotencyKey": "recalc-2026-12-21-1",
  "brewSessionId": "00000000-0000-0000-0000-000000000001",
  "expectedSessionConcurrencyVersion": 7
}
```

→ `SessionConcurrencyVersion = 8`, `WasReplayed = false`, `CalculationId = "<uuid>"`, `PreviousCalculationId = null`, `Snapshot.AbvPercent = 5.32`, `Snapshot.Ibu = 41.52`, `Snapshot.PostBoilMl = 20000`, `CreatedCorrectionIds = ["..."]`.

Связанные сценарии: [`brew_measurement_change_selection`](selection-and-corrections.md#brew_measurement_change_selection), [`brew_measurement_correct`](selection-and-corrections.md#brew_measurement_correct), [`brew_session_change_boil_step`](../sessions/boil-step.md#brew_session_change_boil_step), [`brew_session_start_step`](../sessions/lifecycle-and-steps.md#brew_session_start_step), [`brew_session_transition_stage`](../sessions/fermentation-packaging-completion.md#brew_session_transition_stage), [`brew_session_record_usage`](../sessions/usage-and-analysis.md#brew_session_record_usage).
