# Замеры и расчёты: фактический результат варки (MES-08 / MES-09)

**Статус на 2026-12-22:** будущая карточка; runtime AI-адаптер и HTTP API **не реализованы** (не объявлять их готовыми).
Контракты Application и Infrastructure для явного пересчёта (`APP-MES-08C-RECALC`), автоматических атомарных триггеров пересчёта во всех сценариях записи этапа 8C (`APP-MES-08C-TRIGGERS-A`, `APP-MES-08C-TRIGGERS-B`) и чтения текущего фактического результата, истории и деталей (`APP-MES-09-READ`) реализованы; чтения проверены модульными, SQL-трансляционными и целевыми PostgreSQL GET-тестами на профиле `actual-results-v1` (мутирующая проверка PostgreSQL для команд записи отложена).

Основание: [спецификация 8A–8C](../../superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md), [план 8C](../../superpowers/plans/2026-12-15-brew-actual-results.md), [план этапа](../../superpowers/plans/2026-12-21-brew-actual-results-recalculate.md), [триггеры B](../../superpowers/plans/2026-12-21-brew-actual-results-triggers-b.md), [чтение MES-09](../../superpowers/plans/2026-12-22-brew-actual-results-read.md).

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
- Автоматический пересчёт также встроен во все сценарии записи этапа 8C (`ChangeSelection`, `Revise`/`Correct` выбранного замера, `ChangeBoilStep`, команды шагов и `TransitionStage` при затрагивании выбранного `BoilStepId`, а также все 5 сценариев записи фактического расхода); идемпотентный повтор выполняется без записи в БД. Для чтения сохранённых результатов используйте [`brew_actual_result_current`](#brew_actual_result_current), [`brew_actual_result_history`](#brew_actual_result_history) и [`brew_actual_result_get`](#brew_actual_result_get).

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
  5. **Фаза 2 flush:** сохранение графа расчёта, `DomainOperation` (`Kind = "BrewActualResultRecalculate"`, все 4 колонки подтверждения `null`), `BrewEvent` (`Kind = "ActualResultCalculated"`), основного `DomainAudit` (`EntityKind = "BrewCalculation"`, `Action = "BrewActualResultRecalculate"`, `schemaVersion = 2`, включая полные значения исходов поправок с `DerivedExtractBrix` и эффективные параметры/источники/ссылки расходов) и связей `DomainAudit` (`EntityKind = "MeasurementCorrection"`, `Action = "Created"`, `Details = null` на каждую созданную поправку; 0 связей при пустом списке).
  6. **Фаза 3 flush:** обновление `BrewSession.CurrentCalculationId` под `SuppressConcurrencyVersionAdvance()` без второго продвижения версии.
- **Идемпотентность (replay):** при повторе берётся только idempotency-блокировка **без** чтения живой `BrewSession`, текущих ролей, шага кипячения или расходов и без пересчёта. Для новых операций (`schemaVersion = 2`) первый ответ и replay совпадают по всем полям и детерминированному порядку `MeasurementInputs` (`Role`) и `UsageInputs` (`UsageId`), включая сохранённые `CorrectionId` и известный `DerivedExtractBrix` (различается только `WasReplayed`). Проверяются неизменяемый граф `BrewCalculation`, пакетные проекции `CalculationMeasurementInput` (с `MeasurementRevision` и `MeasurementCorrection`) и `CalculationUsageInput` (с `BrewUsageRevision`), точное равенство `CreatedAt == CommittedAt` для поправок, созданных этой операцией (для переиспользованных поправок порядок часов между процессами не требуется), точная биекция связей аудита и отсутствие колонок подтверждения. В `schemaVersion = 2` все хранимые в строках БД значения поправок и расходов сверяются с аудитом, а `DerivedExtractBrix` (не имеющий отдельной колонки в БД) восстанавливается из аудита с проверкой границ `[0, 100]`, не более 6 значащих знаков после запятой и совместимости с типом/единицей исхода (не допускается для `ml`, `Unavailable` и спирто-скорректированного `SG` с зависимостью от исходного экстракта; для допустимого `Brix` обязан совпадать с `CorrectedValue`; для `SG` без собственной зависимости может быть `null` без повторного расчёта и не имеет второго независимого источника в БД, за исключением случая, когда в том же снимке у `FG` указана пара `OriginalExtractRevisionId` и ненулевой `OriginalExtractBrix` — тогда в `v2` проверяется совпадение ревизии `OG` того же снимка и точное десятичное равенство `OG.CorrectionOutcome.DerivedExtractBrix == FG.CorrectionOutcome.OriginalExtractBrix`, без чтения живых таблиц и без пересчёта; для `Unavailable`-исходов с отсутствующим `OriginalExtractBrix` и для `v1` эта сверка не применяется). Для исторических записей `schemaVersion = 1` сохраняется строгая обратная совместимость прежнего ключевого формата: проверяются только ключи и структурная форма состояния (без понижения `v2` до `v1` заменой версии; недоступный `DerivedExtractBrix` остаётся `null` без додумывания и пересчёта). Replay продолжает работать после последующих пересчётов, изменения замеров/шагов/расходов и отмены/архивирования варки. Любое повреждение данных → `InvalidData` (`IdempotencyKey`); иное намерение или незавершённая операция → `Conflict` (`IdempotencyKey`).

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
| `InvalidData` | `Status`, `BrewPlanId`, `SessionConcurrencyVersion`, ошибки целостности фактов и снимка в `StageAsync` (например `CurrentCalculationId`, `BoilStepId`, `Selections`, `Usages`, `CalculationSnapshot` — если `MissingInputCodes` равен `null`, содержит `null`, пустые или пробельные строки либо повторы по `Ordinal`. Проверка выполняется до записи; пустой список допустим, порядок и регистр сохраняются), `IdempotencyKey` (повреждение аудита/неизменяемого графа при replay). |

### Пример вызова

```json
{
  "idempotencyKey": "recalc-2026-12-21-1",
  "brewSessionId": "00000000-0000-0000-0000-000000000001",
  "expectedSessionConcurrencyVersion": 7
}
```

→ `SessionConcurrencyVersion = 8`, `WasReplayed = false`, `CalculationId = "<uuid>"`, `PreviousCalculationId = null`, `Snapshot.AbvPercent = 5.32`, `Snapshot.Ibu = 41.52`, `Snapshot.PostBoilMl = 20000`, `CreatedCorrectionIds = ["..."]`.

Связанные сценарии: [`brew_actual_result_current`](#brew_actual_result_current), [`brew_actual_result_history`](#brew_actual_result_history), [`brew_actual_result_get`](#brew_actual_result_get), [`brew_measurement_list`](list.md), [`brew_measurement_get`](detail.md), [`brew_measurement_change_selection`](selection-and-corrections.md#brew_measurement_change_selection), [`brew_measurement_correct`](selection-and-corrections.md#brew_measurement_correct), [`brew_session_change_boil_step`](../sessions/boil-step.md#brew_session_change_boil_step), [`brew_session_start_step`](../sessions/lifecycle-and-steps.md#brew_session_start_step), [`brew_session_transition_stage`](../sessions/fermentation-packaging-completion.md#brew_session_transition_stage), [`brew_session_record_usage`](../sessions/usage-and-analysis.md#brew_session_record_usage).

---

## brew_actual_result_current

**Область:** measurements (read-only, без побочных эффектов).
**Application:** [`IBrewActualResultQueries.GetCurrentAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Queries/IBrewActualResultQueries.cs)
принимает [`BrewActualResultCurrentQuery`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewActualResultCurrentQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewActualResultCurrent>`. Отмена через `CancellationToken` порождает `OperationCanceledException` до проверки доступа и валидации.

### Когда вызывать

Когда нужно получить текущий фактический результат (`Scope = "ActualResult"`) варки строго по указателю `BrewSession.CurrentCalculationId`, включая снимок шага кипячения и точные входные ревизии замеров и расходов:
- Работает для всех статусов варки владельца, включая `Cancelled`; архивные варки скрыты по умолчанию и открываются только при `includeArchived = true`.
- Указатель `CurrentCalculationId == null` или валидный указатель на `ActualForecast` той же варки/плана/замороженной ревизии возвращают успешную обёртку `{ brewSessionId, result: null }` без подстановки последнего `ActualResult` по дате.
- Никогда не запускает пересчёт, не меняет данные и не подменяет сохранённые исторические роли, поправки, границы кипячения или свойства сырья текущими значениями.

### Аргументы

`UserId` берётся строго из доверенного серверного контекста (`IApplicationActorContext`) и **никогда** не передаётся в аргументах. Доступно владельцу, в том числе в режиме read-only viewer (`IQueryAccessService.CheckAccess`).

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`Guid.Empty` → `InvalidRequest`, `BrewSessionId`). |
| `includeArchived` | `boolean` | Необязательный, по умолчанию `false`. |

### Успешный ответ

[`BrewActualResultCurrent`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultCurrent.cs):
- `BrewSessionId` — UUID варки.
- `Result` — `null` (если текущий указатель пуст или указывает на валидный `ActualForecast`), либо [`BrewActualResultDetails`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultDetails.cs):
  - Идентификация и контекст: `CalculationId`, `BrewSessionId`, `BrewPlanId`, `PlanRevisionId`, `PlanVersion`, `SessionVersion?`, `CalculationPolicyId?`, `IsCurrent` (`true`), `CreatedAt` (UTC), `EngineVersion`.
  - Расчётные метрики и единицы (nullable при недоступности, не выдумываются): `AbvPercent?` (`%`), `AbvMethod?`, `AbvFormulaVersion?`, `Ibu?` (расчётный IBU), `IbuMethod?`, `IbuFormulaVersion?`, `ColorEbc?` (`EBC`), `OgBrix?` (`Brix`), `FgBrix?` (`Brix`), объёмы в `ml` (`PreBoilMl?`, `PostBoilMl?`, `IntoFermenterMl?`, `PackagedMl?`), прогнозный объём `PredictedIntoFermenterMl?` (`ml`, отдельно от фактических объёмов), `EffectiveEfficiencyPercent?` (`%`), `EffectiveEfficiencyBasis?`, `EfficiencySource`.
  - Снимок шага кипячения (nullable для legacy или при отсутствии шага): `BoilStepId?`, `BoilStepVersion?`, `BoilStepStatus?`, `BoilStartedAt?` (UTC), `BoilEndedAt?` (UTC).
  - `MissingInputCodes` — массив устойчивых кодов недостающих/спорных входов.
  - `MeasurementInputs` — список [`BrewActualResultMeasurementDetails`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultMeasurementDetails.cs) в стабильном порядке `InputId ASC`: `InputId`, `Role?` (`null` допустим для legacy), `MeasurementId`, `MeasurementRevisionId`, `RevisionNumber`, исходное показание (`RawValue`, `RawUnit`, `Stage`, `StepId?`, `Method`, `DeviceId?`, `DeviceNameSnapshot?`, `TemperatureC?`, `ObservedOn`, `ObservedAt?`, `ObservedTimeZone`, `TimePrecision`, `FermentationContext`, калибровочные параметры, `IsVoid`, `Notes?`, `RevisionCreatedAt`) и именно связанная поправка `Correction?` ([`BrewMeasurementCorrection`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementCorrection.cs), с сохранением `State = "Unavailable"` и собственного `OriginalExtractBrix` отдельно от `OgBrix` сводки).
  - `UsageInputs` — список [`BrewActualResultUsageDetails`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultUsageDetails.cs) в стабильном порядке `InputId ASC`: `InputId`, `UsageId`, `UsageRevisionId`, `RevisionNumber`, `OriginalName`, `CanonicalAtUseId?`, `CanonicalAtCalculationId?`, `IngredientReferenceId?`, `Amount`, `Unit`, сохранённые свойства сырья из ревизии (`IngredientKind?`, `ManufacturerName?`, `CountryOfOrigin?`, `Form?`, `CropYear?`, `AlphaAcidPercent?`, `ColorEbc?`, `ExtractPercent?`, `ExtractBasis?`, `MoisturePercent?`, `ConcentrationPercent?`, `ConcentrationBasis?`, `DensityGPerMl?`, `GrainState?`, `OccurredAt?`, `IsVoid`, `Notes?`, `RevisionCreatedAt`) и эффективные параметры расчёта с источниками (`EffectiveExtractAsIsPercent*`, `EffectiveAlphaAcidPercent*`, `EffectiveColorEbc*`).
    Для расчёта IBU `CanonicalAtCalculationId` берётся из `CanonicalAtUseId` ревизии, включая `null`. Смена классификации корня расхода без новой ревизии не меняет историю и не требует пересчёта. При явном пересчёте той же ревизии классификация и AA остаются прежними: допустимая AA берётся из ревизии (`Snapshot`), иначе — `null/Unknown`. Справочник и текущая упаковка не используются: `IngredientReferenceId` равен `null`, цвет и экстракт — `null/Unknown`.

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Trusted actor отсутствует (`UserId == Guid.Empty`), без SQL. |
| `InvalidRequest` | `query` (`null`) или `BrewSessionId` (`Guid.Empty`), без SQL. |
| `NotFound` | `Field = null` — сессия не найдена, чужая или архивная без `includeArchived = true`. |
| `InvalidData` | `CurrentCalculationId` (повреждённый ненулевой указатель: пустой GUID, нет строки, чужая запись, другой план/ревизия/сессия, `Plan` или неизвестный scope; проверка контекста выполняется до обработки `ActualForecast`), `MeasurementInputs` или `UsageInputs` (повреждённые дочерние связи, без выдачи частичного снимка или чужих данных). Для `MeasurementInputs` ссылка зависимой поправки FG должна указывать на единственную ревизию OG в том же расчёте, а не на текущую OG сессии. Если явной роли OG нет, допускается одно совпадение по ID среди входов без роли. |

### Пример вызова

```json
{
  "brewSessionId": "00000044-0000-0000-0000-000000000001",
  "includeArchived": false
}
```

→ `result.calculationId = "0000004b-0000-0000-0000-000000000004"`, `result.isCurrent = true`, `result.abvPercent = 5.32`, `result.ibu = 41.52`, `result.ogBrix = 12.39`, `result.fgBrix = 2.56`, `result.postBoilMl = 20000`, `result.boilStartedAt = "2026-12-15T10:00:00Z"`, `result.boilEndedAt = "2026-12-15T11:10:00Z"`.

---

## brew_actual_result_history

**Область:** measurements (read-only, без побочных эффектов).
**Application:** [`IBrewActualResultQueries.ListHistoryAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Queries/IBrewActualResultQueries.cs)
принимает [`BrewActualResultHistoryQuery`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewActualResultHistoryQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewActualResultPage>`.

### Когда вызывать

Когда нужно получить историю сохранённых фактических результатов (`Scope = "ActualResult"`) для варки владельца в стабильном порядке `CreatedAt DESC, Id DESC` с пагинацией:
- Выборка строго ограничена `owner + brewSessionId + brewPlanId + frozen PlanRevisionId + Scope == "ActualResult"`. Записи `Plan` и `ActualForecast` исключены.
- Для видимой варки владельца без результатов возвращается успешная пустая страница (`items: []`, `totalRows: 0`, `hasMore: false`).
- `offset >= totalRows` возвращает пустую страницу с точным `totalRows` и `hasMore = false` (без переполнения).
- Флаг `isCurrent` вычисляется строго по указателю `BrewSession.CurrentCalculationId`.

### Аргументы

`UserId` берётся из доверенного серверного контекста и **никогда** не передаётся в аргументах.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`InvalidRequest`, `BrewSessionId`). |
| `includeArchived` | `boolean` | Необязательный, по умолчанию `false`. |
| `offset` | `integer` | Необязательный, по умолчанию `0`, `>= 0` (`InvalidRequest`, `Offset`). |
| `limit` | `integer` | Необязательный, по умолчанию `50`, диапазон `1..200` (`InvalidRequest`, `Limit`). |

### Успешный ответ

[`BrewActualResultPage`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultPage.cs):
- `Query` — принятые параметры запроса.
- `Items` — список [`BrewActualResultSummary`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultSummary.cs) (все заголовочные поля расчёта: ID, контекст/версии, `CalculationPolicyId?`, `IsCurrent`, `CreatedAt`, `EngineVersion`, `AbvPercent?`, `Ibu?`, методы/версии, `ColorEbc?`, `OgBrix?`, `FgBrix?`, объёмы в `ml`, `PredictedIntoFermenterMl?`, эффективность/источник, `MissingInputCodes`).
- `TotalRows` — общее число записей `ActualResult` до пагинации.
- `HasMore` — признак наличия последующих страниц (`(long)offset + items.Count < totalRows`).

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Trusted actor отсутствует (`UserId == Guid.Empty`), без SQL. |
| `InvalidRequest` | `query`, `BrewSessionId`, `Offset` (`< 0`), `Limit` (вне `1..200`), без SQL. |
| `NotFound` | `Field = null` — сессия не найдена, чужая или архивная без `includeArchived = true`. |

### Пример вызова

```json
{
  "brewSessionId": "00000044-0000-0000-0000-000000000001",
  "includeArchived": false,
  "offset": 0,
  "limit": 50
}
```

→ `totalRows = 3`, `hasMore = false`, `items` в порядке `CalcCurrentActualResult (isCurrent = true)` → `CalcHistoricalChanged (isCurrent = false)` → `CalcLegacyUnlabelled (isCurrent = false)`.

---

## brew_actual_result_get

**Область:** measurements (read-only, без побочных эффектов).
**Application:** [`IBrewActualResultQueries.GetDetailsAsync`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Queries/IBrewActualResultQueries.cs)
принимает [`BrewActualResultDetailsQuery`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewActualResultDetailsQuery.cs)
и `CancellationToken`; возвращает `QueryResult<BrewActualResultDetails>`.

### Когда вызывать

Когда нужно получить полную историческую или текущую карточку конкретного фактического результата по паре `(brewSessionId, calculationId)` с её собственным снимком шага кипячения и точными входными ревизиями замеров и расходов:
- Формат ответа идентичен `Result` из [`brew_actual_result_current`](#brew_actual_result_current).
- Недоступная/чужая/архивная (без opt-in) сессия, другая сессия/план/ревизия плана, `Scope = "Plan"` или `Scope = "ActualForecast"` возвращают одинаковый `NotFound` без утечек.

### Аргументы

`UserId` берётся из доверенного серверного контекста и **никогда** не передаётся в аргументах.

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewSessionId` | `string` (UUID) | Обязательный, не пустой GUID (`InvalidRequest`, `BrewSessionId`). |
| `calculationId` | `string` (UUID) | Обязательный, не пустой GUID (`InvalidRequest`, `CalculationId`). |
| `includeArchived` | `boolean` | Необязательный, по умолчанию `false`. |

### Успешный ответ

[`BrewActualResultDetails`](../../../server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewActualResultDetails.cs) — полный снимок конкретного `ActualResult` (заголовок, `IsCurrent`, снимок кипячения, `MissingInputCodes`, `MeasurementInputs` и `UsageInputs` в порядке `InputId ASC`).

### Ошибки

| Ошибка | Поле и условие |
| --- | --- |
| `AuthenticationRequired` | Trusted actor отсутствует (`UserId == Guid.Empty`), без SQL. |
| `InvalidRequest` | `query`, `BrewSessionId`, `CalculationId`, без SQL. |
| `NotFound` | `Field = null` — сессия или расчёт не найдены, чужие, архивные без opt-in, относятся к другой сессии/плану/ревизии или имеют scope отличный от `ActualResult`. |
| `InvalidData` | `MeasurementInputs` или `UsageInputs` (повреждённые дочерние связи, без выдачи частичного снимка или чужих данных). Для `MeasurementInputs` ссылка зависимой поправки FG должна указывать на единственную ревизию OG в том же расчёте, а не на текущую OG сессии. Если явной роли OG нет, допускается одно совпадение по ID среди входов без роли. |

### Пример вызова

```json
{
  "brewSessionId": "00000044-0000-0000-0000-000000000001",
  "calculationId": "0000004b-0000-0000-0000-000000000003",
  "includeArchived": false
}
```

→ `isCurrent = false`, `boilStartedAt = "2026-12-15T10:00:00Z"`, `boilEndedAt = "2026-12-15T11:00:00Z"`, `measurementInputs` с `RevFg1`/`CorrFg1` (`1.014 SG`) и `RevOldPreBoil1`/`CorrOldPreBoil1` (`1.044 SG`), `usageInputs = []`.

Связанные сценарии: [`brew_actual_result_recalculate`](#brew_actual_result_recalculate), [`brew_actual_result_current`](#brew_actual_result_current), [`brew_actual_result_history`](#brew_actual_result_history), [`brew_measurement_list`](list.md), [`brew_measurement_get`](detail.md).
