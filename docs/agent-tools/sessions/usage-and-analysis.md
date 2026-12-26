# Варки: фактический расход ингредиентов, исправления, привязка списаний, прогноз и хронология

Статус на 2026-12-21: Application (`IBrewSessionUsageCommands`, `IBrewSessionAnalysisQueries`) и Infrastructure (`BrewSessionUsageWriteRepository`, `BrewSessionAnalysisReadRepository`) реализованы и покрыты модульными, SQL-трансляционными, replay-тестами и целевой PostgreSQL GET-проверкой (`sessions.forecast`). Все команды записи фактического расхода (`RecordIngredientUsage`, `CorrectIngredientUsage` — ревизия/отмена/замена упаковки, `AssociateStandaloneTransaction`) автоматически атомарно пересчитывают `ActualResult` и обновляют `CurrentCalculationId` в той же транзакции с сохранением предпочтений поправок замеров (для `Cancelled` сессий очищают `CurrentCalculationId = null` без создания нового расчёта). Целевая GET-проверка `sessions.timeline` отложена до выдачи `GRANT SELECT` на `brew_event` для read-only роли `inventory-history-v1`. Мутирующие PostgreSQL-тесты (`BrewSessionSlice7BDatabaseTests`) скомпилированы и отложены по [политике целевых интеграционных тестов](../../decisions/2026-10-11-targeted-integration-tests.md). Runtime AI-адаптеры ещё не реализованы.

Основание: [спецификация дизайна](../../superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md).
Контракты находятся в каталоге `server/src/BrewBotApp.Application/BrewSessions/`.

## Общие границы

- Все команды и запросы получают доверенного пользователя из `IApplicationActorContext`; аргументы tool не принимают и не переопределяют `UserId` или права доступа.
- Все write-команды проверяют `ICommandAccessService.CheckMutationAccess()`: при `CanMutateDomain == false` возвращают `CommandFailureKind.PermissionDenied` (`Field = null`) сразу после `AuthenticationRequired`.
- Read-only запросы (`brew_session_forecast_actual`, `brew_session_list_timeline`) используют `IQueryAccessService.CheckAccess()` и доступны в viewer-сессиях.
- Физический остаток, резервы других планов и терминальные сессии (`Completed`/`Cancelled`) защищены явными шлюзами подтверждения с нулевой записью при отказе/ожидании.

---

## `brew_session_record_usage`

- **Область:** Варки (фактический расход)
- **Состояние:** Application и Infrastructure реализованы; адаптер отложен
- **Application:** `IBrewSessionUsageCommands.RecordIngredientUsageAsync`
- **Вход:** [`RecordBrewIngredientUsageCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/RecordBrewIngredientUsageCommand.cs)
- **Выход:** `CommandResult<BrewIngredientUsageOperationResult>`

**Когда вызывать:**
Пользователь сообщает о фактическом внесении ингредиента в варку (из конкретной складской упаковки `StockMode = "Tracked"` или по политике `StockMode = "AssumedAvailable"`).

**Ключевые аргументы:**
- `idempotencyKey` (`string`, обязательный, 1..256 байт UTF-8, без `\0`)
- `brewSessionId` (`string` UUID, обязательный)
- `expectedSessionConcurrencyVersion` (`long`, обязательный, `>= 1`)
- `stockMode` (`"Tracked" | "AssumedAvailable"`, обязательный)
- `inventoryItemId` (`string?` UUID — обязателен для `"Tracked"`, должен быть `null` для `"AssumedAvailable"`)
- `expectedPackageConcurrencyVersion` (`long?`, необязательный, запрещён для `"AssumedAvailable"`)
- `canonicalIngredientId` (`string?` UUID — допускается только для `"AssumedAvailable"`; для `"Tracked"` берётся из упаковки)
- `originalName` (`string?`, обязателен для `"AssumedAvailable"`, до `200` символов)
- `planIngredientId` (`string?` UUID, необязательный; несовместим с `outsidePlan = true`)
- `outsidePlan` (`bool`, по умолчанию `false`; пропуск поля означает `outsidePlan = false`. Для Tracked, если `planIngredientId` не задан и `outsidePlan = false`, выполняется автоматическое разрешение строки из замороженного плана. Явный `outsidePlan = true` запрещает привязку к строке плана и выполнение собственного резерва; при `false` сохраняется совместимый хеш идемпотентности `v1`, при `true` используется отдельный хеш `v2`; для `AssumedAvailable` не даёт разрешения без явной политики владельца)
- `amount` (`decimal`, `> 0`, scale `<= 6`, целое при `unit == "each"`), `unit` (`"g" | "ml" | "each"`)
- Свойства снимка (`ingredientKind`, `manufacturerName`, `countryOfOrigin`, `form`, `cropYear`, `alphaAcidPercent`, `colorEbc`, `extractPercent` + `extractBasis`, `moisturePercent`, `concentrationPercent` + `concentrationBasis`, `densityGPerMl`, `grainState`)
- `occurredAt` (`string?` `DateTimeOffset`, необязательный, `1970-01-01..2999-12-31`; при `null` фактическое время не выдумывается)
- `notes` (`string?`, до `4000` символов)
- `confirmCrossPlanReservationImpact` (`bool`, по умолчанию `false` — отдельное согласие на сокращение резервов других планов), `confirmSiblingReservationImpact` (`bool`, по умолчанию `false` — отдельное согласие на сокращение резервов соседних строк той же варки), `targetAffectedPlanId` (`string?` UUID — устаревший единичный выбор, несовместим с `explicitAffectedPlanChoices`), `explicitAffectedPlanChoices` (`ScopedPlanChoice[]?` — упорядоченный список `{ poolKey: { scope: "Package" | "CanonicalPool", targetId: UUID, unit: "g" | "ml" | "each" }, brewPlanId: UUID }`, без дублей), `confirmedPreviewHash` (`string?` — 64 lower-hex символа SHA-256 предпросмотра), `confirmTerminalSessionMutation` (`bool`, по умолчанию `false`)

- **Ошибки и исходы:**
  - Ошибки: `AuthenticationRequired`, `PermissionDenied` (включая отсутствие/недоверенность `IBrewSessionUsageConfirmationContext`, несовпадение актёра или невалидный источник сообщения/дайджеста при подтверждении сокращения резервов), `InvalidRequest` (в том числе `OutsidePlan` при одновременной передаче `outsidePlan = true` и `planIngredientId`, несовпадение явно переданного `canonicalIngredientId` с каноническим ингредиентом выбранной строки `planIngredientId`, некорректные/дублирующиеся `explicitAffectedPlanChoices`, смешение `targetAffectedPlanId` и `explicitAffectedPlanChoices`, невалидный формат `confirmedPreviewHash`, недопустимый/неприменимый `targetAffectedPlanId`), `NotFound` (`BrewSessionId`, `InventoryItemId`, `PlanIngredientId`, `CanonicalIngredientId` — если явно переданный или определённый по строке плана канонический ингредиент не существует в глобальном справочнике), `Conflict` (`ArchivedAt`, `ExpectedSessionConcurrencyVersion`, `ExpectedPackageConcurrencyVersion`, `StockMode`, `IdempotencyKey`, `InventoryReservation`, а также `ConfirmedPreviewHash` при несовпадении привязки/ключа/сессии, истечении срока `issuedAt + 30 мин` включая проверку сразу после асинхронного пересчёта перед `Commit`, либо исчезновении ожидаемых сокращений при переданном устаревшем хеше), а также ошибки целостности автопересчёта `ActualResult` и проекции (`InvalidData`, включая противоречивый активный собственный резерв на терминальной сессии, неиспользованные/невалидные `explicitAffectedPlanChoices`, с полным откатом транзакции).
  - Для `StockMode = "AssumedAvailable"` канонический ингредиент определяется из явного `canonicalIngredientId` либо из принадлежащей владельцу текущей замороженной строки плана (`planIngredientId`); разрешение строки плана не переносится на другой канонический ингредиент (и строка плана без канонического ID не даёт разрешения для указанного ID). Политика владельца (`IngredientStockPolicy`) проверяется по определённому каноническому ID даже если аргумент не был передан: `Tracked` запрещает, `AssumedAvailable` разрешает, иначе требуется разрешение от совпадающей строки плана с `AssumedAvailable` (иначе `Conflict StockMode`). Определённый канонический ID сохраняется в расходе и его неизменяемой ревизии без складских транзакций и аллокаций. `outsidePlan = true` не даёт разрешения `AssumedAvailable` без явной политики владельца; `confirmedPreviewHash`, `targetAffectedPlanId` и `explicitAffectedPlanChoices` для `AssumedAvailable` не применяются и отклоняются.
  - Разрешение строки плана для `StockMode = "Tracked"` при отсутствии `planIngredientId` и `outsidePlan = false` выполняется по строкам `BrewPlanIngredient` владельца для текущей замороженной ревизии плана с `StockMode = "Tracked"`, точным `unit` и совпадением `UnmappedPackageId` либо (если строка не закреплена за упаковкой) непустого `CanonicalIngredientId`: `0` совпадений — расход вне плана (`null`, без выполнения резерва); `1` совпадение — строка сохраняется на расходе, возвращается в ответе/повторе и используется при выполнении активного собственного резерва; `>1` совпадений — до любых записей, списаний, пересчётов и подтверждений (даже при `confirmCrossPlanReservationImpact = true` / `confirmSiblingReservationImpact = true` / `confirmTerminalSessionMutation = true`) возвращается `PlanIngredientChoiceRequired` с упорядоченным списком `planIngredientChoices` (`position`, затем `planIngredientId`; массив объектов: `planIngredientId: UUID`, `originalName: string`, `position: int`, `stage: string`, `amount: decimal`, `unit: string`). На повторном запросе пользователь передаёт выбранный `planIngredientId` либо `outsidePlan = true`.
  - Для `StockMode = "Tracked"` расчёт влияния на резервы выполняется через `BuildUsageProjectionAsync` и `ApplyProjectedReservationEffectsAsync` по свежим снимкам под блокировками:
    - Сначала проверяются неоднозначная строка плана, терминальный шлюз и физический остаток (включая при `outsidePlan = true`).
    - При ничьей/неизвестных датах планов даже с включёнными флагами согласия возвращается `ConfirmationRequired` с `requiresTargetPlanClarification = true` и `targetPlanClarification` (`poolKey`, `remainingShortageAmount`, `candidatePlanIds`, `resolvedChoicePrefix`, `isSiblingPool`), без `reservationImpactPreview`, без хеша и с нулём записей.
    - При наличии сокращений других планов и/или соседних строк варки требуются **отдельные** флаги (`confirmCrossPlanReservationImpact` и `confirmSiblingReservationImpact`), `confirmedPreviewHash` **и** доверенное доказательство из scoped `IBrewSessionUsageConfirmationContext` (`UserId == actor`, XOR: принадлежащее владельцу `ConversationMessage` типа `User` `Text`/`VoiceTranscript` по той же сессии либо 32-байтный `CallbackDigest`, срок `issuedAt + 30 мин` exclusive, привязка к операции, `idempotencyKey`, сессии и точному снимку упаковок/резервов/расписаний/версий). Если хеш не передан или не хватает согласия хотя бы одной затронутой категории, возвращается `ConfirmationRequired` с детерминированным `reservationImpactPreview` (`previewHash`, `issuedAtUtc`, `expiresAtUtc`, `unit`, `requiresOtherPlanConfirmation`, `requiresSiblingConfirmation`, `resolvedChoices`, `packages`, `changes`) и нулём записей. При изменении фактов после выдачи предпросмотра возвращается обновлённый `reservationImpactPreview` без записи; при исчезновении сокращений и переданном хеше — `Conflict ConfirmedPreviewHash`.
    - Перед коммитом (после асинхронного автопересчёта `ActualResult`) повторно проверяется срок действия подтверждения; при истечении транзакция откатывается с `Conflict ConfirmedPreviewHash`. Доказательство записывается в `DomainOperation` (`confirmed_at`, `confirmed_preview_hash`, `confirmation_source_message_id` / `confirmation_callback_digest`).
  - Версионирование хеша идемпотентности для `brew_session_record_usage`: по умолчанию сохраняется `v1`, при `outsidePlan = true` без новых опций — `v2`, при `confirmSiblingReservationImpact = true` или непустом `explicitAffectedPlanChoices` — `v3`. `confirmedPreviewHash` не входит в хеш идемпотентности: доказательство не является идентичностью операции, поэтому повтор уже зафиксированной операции (`schemaVersion = 2`) работает после истечения 30 минут и без повторного `IBrewSessionUsageConfirmationContext`, возвращая сгруппированный по планам `AffectedPlans` (включая сокращения соседних строк собственной варки с итоговыми дефицитами) и `reservationImpactPreview = null`, `targetPlanClarification = null`.
  - Поиск собственного резерва для выполнения использует **только** точный/разрешённый `planIngredientId`, точные `owner`, `plan`, `planRevision`, `unit` и `Status = "Active"` (без подстановки другой строки и никогда на терминальных сессиях; активный положительный собственный резерв на терминальной сессии отклоняется как `InvalidData`).
  - При `Committed` на не-`Cancelled` сессиях атомарно создаётся новый `ActualResult` (с сохранением предпочтений поправок из предыдущего расчёта и единственным продвижением версии сессии); на `Cancelled` сессиях `CurrentCalculationId` сбрасывается в `null` без создания нового расчёта.
  - Статусы `BrewIngredientUsageOperationResult`: `Committed`, `InsufficientPhysicalStock`, `ConfirmationRequired` (`requiresTerminalSessionConfirmation`, `requiresCrossPlanConfirmation`, `requiresSiblingConfirmation`, `requiresTargetPlanClarification`, `proposedAffectedPlanId`, `affectedPlans`, `reservationImpactPreview`, `targetPlanClarification`), `PlanIngredientChoiceRequired`.
  - **Пример (100 г: 20 г своя строка, 40 г соседняя, 40 г будущая варка):**
    - Расход `30 g`: сначала `ConfirmationRequired` (`requiresCrossPlanConfirmation = true`, `requiresSiblingConfirmation = false`, `affectedPlans = [{ future: -10g, deficit 10g }]`, `reservationImpactPreview` с хешем и сроком +30 мин, нуль записей). После подтверждения с `confirmCrossPlanReservationImpact = true`, `confirmedPreviewHash` и доверенным `IBrewSessionUsageConfirmationContext` фиксируется `Committed` (`70 g` на складе, `20 g` выполнено, `30 g` осталось у будущего плана, 1 `OperationPlanImpactRow`).
    - Расход `70 g`: требуются **оба** флага (`confirmCrossPlanReservationImpact = true` и `confirmSiblingReservationImpact = true`) и доверенное доказательство (`future: -40g`, `own sibling: -10g`, `30 g` остаётся на складе, 2 `OperationPlanImpactRow`). При передаче только одного флага или без доказательства возвращается `ConfirmationRequired` с нулём записей.
    - *Граница текущего среза:* изменение реализовано только для `brew_session_record_usage` (адаптер отсутствует). Поведение `brew_session_correct_usage` и `brew_session_associate_transaction` в этом срезе не менялось.

---

## `brew_session_correct_usage`

- **Область:** Варки (исправление / отмена расхода, Пример E)
- **Состояние:** Application и Infrastructure реализованы; адаптер отложен
- **Application:** `IBrewSessionUsageCommands.CorrectIngredientUsageAsync`
- **Вход:** [`CorrectBrewIngredientUsageCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/CorrectBrewIngredientUsageCommand.cs)
- **Выход:** `CommandResult<BrewIngredientUsageOperationResult>`

**Когда вызывать:**
Пользователь исправляет количество, свойства, время, примечания, заменяет упаковку или аннулирует (`voidUsage = true`) ранее записанный расход (включая в `Completed` и `Cancelled` сессиях).

**Ключевые аргументы:**
- `idempotencyKey`, `brewSessionId`, `usageId`, `expectedSessionConcurrencyVersion` (`>= 1`)
- `expectedUsageConcurrencyVersion`, `expectedPackageConcurrencyVersion`, `expectedReplacementPackageConcurrencyVersion` (необязательные, `>= 1`)
- `voidUsage` (`bool`, несовместим с `newAmount` и `replacementInventoryItemId`)
- `newAmount` (`decimal?`, `> 0`), `replacementInventoryItemId` (`string?` UUID)
- Патчи `BrewSessionFieldPatch<T>`: `planIngredientId`, `originalName`, `ingredientKind`, `manufacturerName`, `countryOfOrigin`, `form`, `cropYear`, `alphaAcidPercent`, `colorEbc`, `extractPercent`, `extractBasis`, `moisturePercent`, `concentrationPercent`, `concentrationBasis`, `densityGPerMl`, `grainState`, `occurredAt`, `notes`
- `reason` (`string?`, до `500` символов), `confirmCrossPlanReservationImpact` (`bool`, по умолчанию `false`), `confirmSiblingReservationImpact` (`bool`, по умолчанию `false`), `targetAffectedPlanId` (`string?` UUID — устаревший единичный выбор, несовместим с `explicitAffectedPlanChoices`), `explicitAffectedPlanChoices` (`ScopedPlanChoice[]?` — упорядоченный список без дублей), `confirmedPreviewHash` (`string?` — 64 lower-hex символа SHA-256 предпросмотра), `confirmTerminalSessionMutation` (`bool`, по умолчанию `false`)

**Побочные эффекты и инварианты:**
- Создаёт новую неизменяемую `BrewUsageRevision` (`RevisionNumber + 1`) или аннулирует расход (`IsVoid = true, Amount = 0`).
- Строго проверяет согласованность `UsageLedgerAllocation` перед расчётом дельт и мутациями (отклоняет `InvalidData` при осиротевших/дублирующихся ID, неверной упаковке/транзакции, неверном знаке, пере-откате ассоциаций, отрицательном физическом остатке или несовпадении tracked net с `currentRev.Amount`).
- Возврат/досписание склада идёт только по `StockEffect`-связям через `InventoryTransaction(Kind = "Correction")`; при уменьшении сначала возвращается физическая часть, затем создаётся `UsageLedgerAllocation(Kind = "ReverseAssociation")` **без** возврата физического остатка и **без** увеличения версии упаковки. При замене упаковки (`PackageSwap`) старая упаковка получает только физический возврат, заменяющая списывается полностью; при `Void` возвращается только физическая часть.
- Влияние на собственные, соседние и будущие резервы рассчитывается совместно через `BuildUsageProjectionAsync` (по старым и новым эффектам одновременно, с переиспользованием одного `LoadEffectiveOwnTrackedUsagesAsync`) и применяется один раз через `ApplyProjectedReservationEffectsAsync`. Замена упаковки внутри одного канонического пула не вызывает ложного сокращения будущих резервов; закреплённые резервы и разные пулы дают реальное сокращение.
- При пропущенном патче `planIngredientId` сохраняется эффективная строка (включая однозначное восстановление для `RevisionNumber = 1` из уникального положительного `SessionUsageFulfillment`, с записью восстановленной строки на ревизии 2). Явный `null` означает отвязку (вне плана) и не воскрешается на последующих ревизиях с пропущенным патчем; для `PackageSwap` с явным `null` новый расход не создаёт собственного события `SessionUsageFulfillment`. Переназначение `A -> B` или `A -> null` (включая без изменения количества) перепроектирует обе строки и записывает эффективную строку в результат, v2-аудит и replay (в одном сохранении указателей с `CurrentRevisionId`).
- Защита предпросмотра/подтверждения совпадает с `brew_session_record_usage`: отдельные флаги `confirmCrossPlanReservationImpact` и `confirmSiblingReservationImpact`, `confirmedPreviewHash`, доверенный scoped `IBrewSessionUsageConfirmationContext` (`UserId == actor`, XOR: `ConversationMessage` типа `User` `Text`/`VoiceTranscript` по той же сессии либо 32-байтный `CallbackDigest`, срок `issuedAt + 30 мин` exclusive, привязка к нормализованному намерению, старому/новому расходу, ревизии/версии, строкам, дельтам упаковок, упорядоченным аллокациям и всем затронутым резервам), повторная проверка срока после финального автопересчёта на всех 3 путях коммита (`Correct`, `Void`, `PackageSwap`). При ничьей/неизвестных датах даже со всеми флагами возвращается `RequiresTargetPlanClarification = true` без предпросмотра и хеша.
- Версионирование хеша идемпотентности для `brew_session_correct_usage`: по умолчанию сохраняется `v1`, при `confirmSiblingReservationImpact = true` или непустом `explicitAffectedPlanChoices` — `v2`. `confirmedPreviewHash` не входит в хеш идемпотентности, поэтому повтор зафиксированной операции работает после истечения 30 минут без повторного контекста подтверждения и возвращает сгруппированные `AffectedPlans` и первичный `StockDeltaAmount`. Для `AssumedAvailable` без замены упаковки проекция не запускается, а опции предпросмотра/выбора отклоняются.
- При замене упаковки (`replacementInventoryItemId`) все свойства, производные от упаковки (включая `originalName`, `ingredientKind`, `manufacturerName`, `countryOfOrigin`, `form`, `cropYear`, `alphaAcidPercent`, `colorEbc`, `extractPercent`/`extractBasis`, `moisturePercent`, `concentrationPercent`/`concentrationBasis`, `densityGPerMl`, `grainState`), берутся из явного патча (включая явный `null`, где допустимо), иначе из заменяющей упаковки — **включая `null`** (значения старой упаковки не наследуются; проверка парных `extractBasis`/`concentrationBasis` сохраняется). Общие поля события (`occurredAt`, `notes`) сохраняются из текущей ревизии, если не переопределены. При неизвестной альфа-кислоте у хмеля на заменяющей упаковке в результате и при идемпотентном повторе возвращается `alphaAcidPercent = null` и предупреждение `UnknownHopAlphaAcid`, а IBU не выдумывается. При обычном частичном редактировании той же упаковки прежние значения сохраняются.
- При замене упаковки создаёт ровно один новый `ActualResult` после установки и сохранения обоих указателей `CurrentRevisionId` (аннулирующей ревизии у старого расхода и первой ревизии у нового расхода). На `Cancelled` сессиях сбрасывает `CurrentCalculationId = null` без создания нового расчёта. Ошибки целостности автопересчёта (`InvalidData`) откатывают транзакцию целиком; идемпотентный повтор выполняется без записи в БД.
- Статус `Completed`/`Cancelled` и замороженный `BrewPlan` не меняются.
- События `IngredientUsageCorrected`, `IngredientUsageVoided` и `IngredientUsagePackageReplaced` записывают компактный JSON `brew_event.metadata` (`schemaVersion = 1`): `action` (`"Correct" | "Void" | "PackageSwap"`), `reason` (нормализованный `command.Reason` или `null`, без вывода из `notes`), `explicitPlanLineDetach` (`bool`), `before` и `after` (`usageId`, `revisionId`, `inventoryItemId`, эффективный `planIngredientId`; на `Void` `after = null`), `voidRevisionId` (для `Void`/`PackageSwap`), и `changes` только по фактически изменившимся значениям в устойчивом `camelCase` (`amount`, `unit`, `originalName`, `ingredientKind`, `canonicalAtUseId`, `manufacturerName`, `countryOfOrigin`, `form`, `cropYear`, `alphaAcidPercent`, `colorEbc`, `extractPercent`, `extractBasis`, `moisturePercent`, `concentrationPercent`, `concentrationBasis`, `densityGPerMl`, `grainState`, `occurredAt` в UTC ISO 8601, `notes` только маркером `{ "changed": true }`, `planIngredientId`). На `Void` `changes = {}`; числа сериализуются как инвариантные JSON-числа. Описание `IngredientUsageCorrected` при изменении только свойств перечисляет изменённые поля вместо вводящего в заблуждение текста об изменении количества. Исторические события с `metadata = null` остаются валидными (без backfill).
- *Граница текущего среза (BRE-06 / BRE-21):* `brew_session_associate_transaction` использует единый расчёт влияния на резервы с нулевой дельтой склада; фильтрация и типизированная история событий в read-запросе `brew_session_list_timeline` (GET) отложены на отдельный шаг (runtime-адаптеры отсутствуют).

---

## `brew_session_associate_transaction`

- **Область:** Варки (привязка самостоятельного списания)
- **Состояние:** Application и Infrastructure реализованы; адаптер отложен
- **Application:** `IBrewSessionUsageCommands.AssociateStandaloneTransactionAsync`
- **Вход:** [`AssociateBrewUsageTransactionCommand`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Commands/AssociateBrewUsageTransactionCommand.cs)
- **Выход:** `CommandResult<BrewIngredientUsageOperationResult>`

**Когда вызывать:**
Ингредиент уже был списан самостоятельной складской операцией (`ManualAdjustment`, `Waste`, `Correction`, `Other` с `AmountDelta < 0`) и должен быть привязан к варке без повторного списания со склада.

**Ключевые аргументы:**
- `idempotencyKey` (`string`, обязательный, 1..256 байт UTF-8, без `\0`), `brewSessionId` (`string` UUID, обязательный), `expectedSessionConcurrencyVersion` (`long`, обязательный, `>= 1`)
- `inventoryTransactionId` (`string` UUID, обязательный)
- `amount` (`decimal`, `> 0`, scale `<= 6`, целое при `unit == "each"`)
- `planIngredientId` (`string?` UUID, необязательный; несовместим с `outsidePlan = true`)
- `outsidePlan` (`bool`, по умолчанию `false`; пропуск поля означает `outsidePlan = false`. При `false` сохраняется совместимый хеш `v1`, при `true` используется отдельный хеш `v2`)
- `notes` (`string?`, до `4000` символов)
- `confirmAssociation` (`bool`, по умолчанию `false`; при `false` возвращает `ConfirmationRequired` с `AssociationPreview` и нулём записей)
- `confirmTerminalSessionMutation` (`bool`, по умолчанию `false`)
- **Ошибки и исходы:**
  - Ошибки: `AuthenticationRequired`, `PermissionDenied`, `InvalidRequest` (включая `OutsidePlan` при одновременной передаче `outsidePlan = true` и `planIngredientId`, а также `Amount`), `NotFound` (`BrewSessionId`, `PlanIngredientId`, `InventoryTransactionId`), `Conflict` (`ArchivedAt`, `ExpectedSessionConcurrencyVersion`, `InventoryTransactionId` включая попытку привязать уже `StockEffect`-связанную транзакцию, `Amount` при превышении остатка доступной ёмкости, `InventoryReservation` при неожиданных сокращениях чужих/соседних резервов под нулевой дельтой, `IdempotencyKey`), `InvalidData` (`InventoryTransactionId`, `UsageLedgerAllocation` при осиротевших/дублирующихся ID, неверном `UsageId`/упаковке/знаке, неизвестном `Kind`, пере-откате, пере-аллокации, переполнении или дробном `each`-леджере, `ProjectionResult`, `IdempotencyKey`, ошибки автопересчёта).
  - Ёмкость исходной транзакции вычисляется одним scoped-запросом по `UsageLedgerAllocation` с полной проверкой знаков, ссылок `ReversesId` (тот же `UsageId`, упаковка и транзакция) и `checked`-арифметики; при валидном превышении возвращается `Conflict Amount`, при повреждённом леджере — `InvalidData` без записей.
  - После шлюзов строки плана/подтверждения привязки/терминальности и до любых записей вызывается `BuildUsageProjectionAsync` с `OperationKind = Associate`, `ExistingUsageId = null`, точным `resolvedPlanIngredientId` (включая `null`), `ProposedAmount = amount` и ровно одной нулевой дельтой склада `(package.Id, 0m)`. Проекция опирается на фактическую отслеживаемую историю (а не на `FulfilledAmount + amount`), выполняет только активный собственный резерв точной строки в пределах `RequiredAmount`, не изменяет физический остаток/версию упаковки и не заимствует `confirmAssociation` как согласие на сокращение резервов; подтверждённая проекция применяется один раз через `ApplyProjectedReservationEffectsAsync` с теми же `operationId` и `now`.
  - При неоднозначной строке плана (если `planIngredientId` не задан и `outsidePlan = false`) до любых записей, изменений версий, пересчётов и подтверждений (даже при `confirmAssociation = true` и `confirmTerminalSessionMutation = true`) возвращается `PlanIngredientChoiceRequired` с упорядоченным списком `planIngredientChoices` (`planIngredientId`, `originalName`, `position`, `stage`, `amount`, `unit`) и чистым откатом. На зафиксированном результате и при идемпотентном повторе `planIngredientChoices = null`.
  - **Пример (две строки хмеля `Cascade`):** в плане две отслеживаемые строки `Cascade` (`g`): позиция 1 (`Boil`, `20 g`, `L1`) и позиция 2 (`Whirlpool`, `15 g`, `L2`). Вызов `brew_session_associate_transaction` для самостоятельного списания `50 g` упаковки `Cascade` с `amount = 10`, без `planIngredientId` и с `outsidePlan = false` (или опущенным) возвращает `status = "PlanIngredientChoiceRequired"`, `planIngredientChoices = [L1, L2]` и `associationPreview` (нуль записей, чистый откат). Повторный вызов с тем же `idempotencyKey` и либо `planIngredientId = L1`, либо `outsidePlan = true` после проверки предпросмотра с `confirmAssociation = true` и при выполнении остальных условий фиксирует привязку без изменения физического остатка (`status = "Committed"`, `planIngredientChoices = null`).
- **Ошибки и повтор (replay):**
  - Идемпотентный повтор зафиксированной операции привязки (`schemaVersion = 2`) возвращает исходный `AssociationPreview` со всеми 9 полями (включая исходные `alreadyAllocatedAmount` и `remainingAllocatableAmount`), исходный `Usage` (включая разрешённый `planIngredientId`) и `planIngredientChoices = null` без записи в БД, изменения остатков или пересчёта `ActualResult` (для всех прочих v2-действий `associationPreview` явно сохраняется как `null`).
  - **Ограничение совместимости v1:** устаревшие аудиты `schemaVersion = 1` не содержат `associationPreview` и воспроизводятся с `AssociationPreview = null` без синтеза из текущего состояния БД.
  - Повреждённый аудит, не-объект, неподдерживаемая версия схемы, не-строковый/числовой/неизвестный/не-`Committed` статус, отсутствующий/неверный по типу или несогласованный `associationPreview` в v2 (проверка совпадения `inventoryItemId`/`unit` с результатом и `usage`, непустых идентификаторов, `totalOutgoingAmount > 0`, `0 <= alreadyAllocatedAmount <= totalOutgoingAmount`, `remainingAllocatableAmount == totalOutgoingAmount - alreadyAllocatedAmount`, наличие `usage` с `0 < amount <= remainingAllocatableAmount`) завершаются ошибкой `InvalidData` (`Field = "IdempotencyKey"`) без исключений и без записи.
- При `Committed` на не-`Cancelled` сессиях атомарно создаётся новый `ActualResult`; на `Cancelled` сбрасывается `CurrentCalculationId = null` без создания нового расчёта. Ошибки целостности автопересчёта (`InvalidData`) откатывают транзакцию целиком; идемпотентный повтор выполняется без записи в БД.

---

## `brew_session_forecast_actual`

- **Область:** Варки (прогноз по фактическому составу)
- **Состояние:** Application и Infrastructure реализованы; адаптер отложен
- **Application:** `IBrewSessionAnalysisQueries.ForecastActualCompositionAsync`
- **Вход:** [`BrewSessionActualForecastQuery`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionActualForecastQuery.cs)
- **Выход:** `QueryResult<BrewSessionActualForecast>`

**Когда вызывать:**
Пользователь просит пересчитать/спрогнозировать объём, OG, FG, ABV, цвет (EBC) и горечь (IBU) по реально внесённым ингредиентам без изменения исходного `BrewPlan` или `RecipeVersion`.

**Ключевые аргументы:**
- `brewSessionId` (`string` UUID, обязательный)
- `efficiencyPercentOverride` (`decimal?`, `(0, 100]`), `efficiencyBasisOverride` (`"IntoFermenter" | "MashExtraction"`; ведущие/хвостовые пробелы и табуляции обрезаются один раз в query-слое с сохранением чувствительности к регистру `Ordinal` и семантики `null`, без мутации входного запроса; нормализованные значения передаются в расчёт и канонические поля ответа; пустые, состоящие только из пробелов, с неверным регистром и неподдерживаемые значения отклоняются до обращения к репозиторию)
- `kettleLossMlOverride` (`decimal?`, `>= 0`), `ibuMethod` (`"Tinseth" | "Rager"`; та же однократная `Trim()`-нормализация и `Ordinal`-проверка до обращения к репозиторию), `includeArchived` (`bool`)
- **Нормализация объёмной базы (`BRE-12`, finding 11):** исходные `plannedTargets` сохраняются без изменений; положительный целевой объём один раз приводится к базе `IntoFermenter`: `IntoFermenter` используется напрямую, `PostBoil` уменьшается на `kettleLossMlOverride` (включая явный `0`) либо `PlanKettleLossMl` только при известной неотрицательной величине строго меньше цели (с записью инвариантного допущения `TargetVolumeNormalizedToIntoFermenter`). Базы `PreBoil`, `Packaged`, отсутствующая/неизвестная база, неизвестные/отрицательные потери или потери `>= TargetVolumeMl` никогда не приравниваются к `IntoFermenter`: `volumeDeltaFromPlanMl` и `ogAtOriginalVolume*` возвращаются `null` с явной диагностикой, а независимый прогноз сохраняется. Для `MashExtraction` без известного `KettleLossMl` сохраняются `predictedPostBoilMl` и `targetOg*`, тогда как псевдоним post-boil → `IntoFermenter`, дельта, `ogAtOriginalVolume*` и сводный расчёт блокируются (`MashExtractionRequiresKettleLossForFermenterVolume`); нормальный расчёт `IntoFermenter` при отсутствии потерь не ограничивается. В запасном варианте расчёта сводки (например, только хмель) используется только валидный нормализованный `IntoFermenter`, иначе сводка пропускается (`SummaryVolumeUnavailable`). Пустой список внесений возвращает `NoActualIngredients`.

---

## `brew_session_list_timeline`

- **Область:** Варки (хронология событий и история расхода)
- **Состояние:** Application и Infrastructure реализованы; адаптер отложен
- **Application:** `IBrewSessionAnalysisQueries.ListSessionTimelineAsync`
- **Вход:** [`BrewSessionTimelineQuery`](../../../server/src/BrewBotApp.Application/BrewSessions/Models/Queries/BrewSessionTimelineQuery.cs)
- **Выход:** `QueryResult<BrewSessionTimelinePage>`

**Когда вызывать:**
Нужно посмотреть хронологию событий варки (`BrewEvent`), ревизии фактических внесений ингредиентов и связанные складские/ассоциативные аллокации (`UsageLedgerAllocation`).

**Ключевые аргументы:**
- `brewSessionId` (`string` UUID, обязательный)
- `eventKinds` (`string[]?`, без пустых элементов и `\0`), `usageId` (`string?` UUID), `stepId` (`string?` UUID)
- `includeVoidedUsages` (`bool`, по умолчанию `true`), `includeArchived` (`bool`, по умолчанию `false`)
- `offset` (`int`, `>= 0`), `limit` (`int`, `1..200`, по умолчанию `50`)
