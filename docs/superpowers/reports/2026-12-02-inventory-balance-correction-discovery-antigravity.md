# Контракт и план реализации корректировки остатка упаковки (`APP-INV-BALANCE-CORRECT-01-DESIGN`)

- **Задача:** `APP-INV-BALANCE-CORRECT-01-DESIGN`
- **Основание:** [2026-12-02-inventory-balance-correction-discovery.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-inventory-balance-correction-discovery.md)
- **Базовый коммит:** `11776ddc489beec9e198b1c83dd3374a5e895d8c` (ветка `feat/application`)
- **Сессия:** `39b201f6-e502-4ed4-9f74-b86db894306c` (`executor = antigravity`, `transport = file`)
- **Ограничение Context7 MCP:** инструменты Context7 MCP недоступны в текущей IDE-сессии Gemini; все технические выводы ниже основаны на непосредственном анализе исходного кода EF Core 10 / Npgsql, миграций/конфигураций БД и документации схем/требований этого репозитория, с опорой на первичную документацию PostgreSQL 18 (транзакционные advisory locks и CHECK/FK) и EF Core 10 (concurrency tokens).

---

## 1. Предлагаемый минимальный контракт команды (`CorrectInventoryPackageBalance`)

### 1.1. Интерфейсы и DTO (`BrewBotApp.Application`)

```csharp
public interface IInventoryBalanceCommands
{
    Task<CommandResult<CorrectInventoryPackageBalanceResult>> CorrectPackageBalanceAsync(
        CorrectInventoryPackageBalanceCommand command,
        CancellationToken cancellationToken = default
    );
}

public sealed record CorrectInventoryPackageBalanceCommand(
    string IdempotencyKey,
    Guid PackageId,
    decimal RemainingAmount,
    string Unit,
    long ExpectedConcurrencyVersion,
    string? Reason = null,
    DateTimeOffset? OccurredAt = null
);

public sealed record PreparedInventoryBalanceCorrection(
    string IdempotencyKey,
    string RequestHash,
    Guid PackageId,
    decimal RemainingAmount,
    string Unit,
    long ExpectedConcurrencyVersion,
    string Reason,
    DateTimeOffset? OccurredAt
);

public sealed record CorrectInventoryPackageBalanceResult(
    Guid OperationId,
    Guid PackageId,
    Guid InventoryTransactionId,
    decimal PreviousAmount,
    decimal CorrectedAmount,
    decimal DeltaAmount,
    string Unit,
    long ResultingConcurrencyVersion,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
```

Внутренний порт репозитория:

```csharp
public interface IInventoryBalanceRepository
{
    Task<CommandResult<CorrectInventoryPackageBalanceResult>> CorrectPackageBalanceAsync(
        Guid ownerId,
        PreparedInventoryBalanceCorrection correction,
        CancellationToken cancellationToken = default
    );
}
```

### 1.2. Выбор ключевых параметров и инвариантов

1. **Идентификатор упаковки (`Guid PackageId`):**
   - Согласуется с существующими контрактами чтения [InventoryPackageQuery.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryPackageQuery.cs) (`PackageId`) и проекциями [InventoryPackageSummary.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageSummary.cs) / [InventoryRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs#L103-L117).
   - Упаковки с одинаковым названием или одним `CanonicalIngredientId` никогда не объединяются при корректировке ([2026-10-07-product-clarifications.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-product-clarifications.md#L96-L100), [05-inventory.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md#L179-L180)).
2. **Абсолютный остаток и размерность (`RemainingAmount`, `Unit`):**
   - Пользователь формулирует фактический остаток как абсолютное число («На самом деле осталось 73 г, а не 173 г» — [ai_first_homebrewing_architecture_spec.md](file:///d:/Projects/brewbotappfromscratch/docs/requirements/ai_first_homebrewing_architecture_spec.md#L691-L698), `INV-07` в [2026-10-09-user-command-catalog.md](file:///d:/Projects/brewbotappfromscratch/docs/planning/2026-10-09-user-command-catalog.md#L173)).
   - Используется та же нормализация единиц, что и в `InventoryReceiptQuantity` (`g`/`kg`/`oz`/`lb` -> `g`; `ml`/`l`/`fl_oz`/`qt`/`gal` -> `ml`; `each` -> `each`, только целые), с округлением `MidpointRounding.AwayFromZero` до 6 знаков для массы/объёма и верхней границей `999999999999.999999m` (`numeric(18,6)`).
   - В отличие от прихода (`> 0`), корректировка **допускает `RemainingAmount == 0m`** (упаковка фактически пуста), что согласуется с `ck_inventory_item_value_current_amount` (`current_amount >= 0`).
   - Проверка размерности выполняется **в репозитории** после загрузки упаковки: нормализованная `Unit` обязана совпадать с `InventoryItemRow.InitialUnit` (`'g'`, `'ml'` или `'each'`). Пересчёт между массой и объёмом запрещён на этом уровне ([05-inventory.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md#L180)).
3. **Защита от устаревшего состояния (`long ExpectedConcurrencyVersion`):**
   - Оба существующих экрана/API чтения (`InventoryPackageSummary` и `InventoryPackageDetails`) уже возвращают `ConcurrencyVersion` (`bigint >= 1`).
   - Оптимально использовать именно `ExpectedConcurrencyVersion` (`>= 1`) вместо опциональной проверки одного только старого `CurrentAmount`: версия защищает от конкурентных изменений не только количества, но и архивации/состояния пачки (и в частности от ABA-изменений `173 -> 100 -> 173`).
   - На уровне `Application` отклоняем `ExpectedConcurrencyVersion < 1` с `InvalidRequest("ExpectedConcurrencyVersion")`.
4. **Доверенное владение (`IApplicationActorContext`):**
   - `ownerId` извлекается исключительно из `IApplicationActorContext.UserId`. Команда и будущий tool не принимают `UserId`.
   - Порядок начальной проверки совпадает с `InventoryReceiptCommands`: `cancellationToken.ThrowIfCancellationRequested()` -> `ownerId == Guid.Empty` (`AuthenticationRequired`, `Field = null`) -> `command is null` (`InvalidRequest`, `Field = "command"`).
5. **Опциональные поля (`Reason`, `OccurredAt`):**
   - `Reason`: `string?`. Пробельные строки считаются не заданными и подставляют дефолт `"Manual balance correction"`; непустое значение проверяется на отсутствие `'\0'` и обрезается (`Trim()`), удовлетворяя `ck_inventory_transaction_value_reason` (`btrim(reason) <> ''`).
   - `OccurredAt`: `DateTimeOffset?`. `null` означает «время физического пересчёта отдельно от записи не указано» (как в standalone receipt); при наличии приводится к UTC с усечением до микросекунд (в `RequestHash` включается в стабильном UTC ISO-формате).
   - Никакой флаг вроде `IsConfirmed` или обхода проверок в команду не добавляется ([2026-10-07-product-clarifications.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-product-clarifications.md#L25-L26)).

### 1.3. Порядок валидации, матрица ошибок и граничных сценариев

**Порядок валидации в `Application` (без обращений к БД):**
1. `cancellationToken.ThrowIfCancellationRequested()`
2. `actorContext.UserId == Guid.Empty` -> `AuthenticationRequired` (`Field = null`)
3. `command is null` -> `InvalidRequest("command")`
4. `IdempotencyKey` (trim, непустая, без `\0`, `<= 256` байт UTF-8) -> `InvalidRequest("IdempotencyKey")`
5. `PackageId == Guid.Empty` -> `InvalidRequest("PackageId")`
6. `Unit` (trim, регистронезависимо одна из поддерживаемых единиц) -> `InvalidRequest("Unit")` *(до `RemainingAmount`)*
7. `RemainingAmount` (`< 0`, дробная для `each`, переполнение, округление к `> 999999999999.999999m`) -> `InvalidRequest("RemainingAmount")`
8. `ExpectedConcurrencyVersion < 1` -> `InvalidRequest("ExpectedConcurrencyVersion")`
9. `Reason` (`Contains('\0')`, или превышает разумный предел, если задаётся; `null`/whitespace нормализуются в дефолт) -> `InvalidRequest("Reason")`

**Сценарии в `Infrastructure` (`IInventoryBalanceRepository`) и точное поведение:**

| Сценарий | Решение и код результата (`CommandResult`) | Обоснование |
| --- | --- | --- |
| **Повтор с тем же `IdempotencyKey` и тем же `RequestHash`** (в т.ч. при изменившемся после первой записи `CurrentAmount` или `ConcurrencyVersion`) | `Success(..., WasReplayed = true)` | Проверка идемпотентности выполняется **первой** (после advisory lock), до проверки `PackageId`, `ExpectedConcurrencyVersion`, `ArchivedAt` и резервов. Возвращает исторические идентификаторы, `PreviousAmount`, `CorrectedAmount`, `DeltaAmount`, `Unit`, `ResultingConcurrencyVersion` (`expectedVersion + 1`) и `CommittedAt`. |
| **Конфликт ключа (`IdempotencyKey` использован другим `Kind`, `Status != "Committed"` или с другим `RequestHash`)** | `Failure(Conflict, "IdempotencyKey")` | Совпадает с контрактом `RecordInventoryReceipt`. |
| **Повреждённая историческая операция реплея** (`CommittedAt == null` или не ровно 1 валидная строка корректировки с `LineNumber == 0` и `AmountDelta != 0`) | `Failure(InvalidData, "IdempotencyKey")` | Не допускает подмены или догадки по неполной истории. |
| **Неизвестный или чужой `PackageId`** (`UserId != ownerId` или нет строки) | `Failure(NotFound, "PackageId")` | Полная изоляция владельцев: не раскрывает наличие чужой упаковки. |
| **Архивная упаковка (`ArchivedAt != null`)** | `Failure(Conflict, "PackageId")` | Владелец найденной упаковки не может менять остаток архивной карточки до явного восстановления (`INV-17`); архивная карточка скрыта в активных экранах. |
| **Несовместимая размерность** (`normalizedUnit != package.InitialUnit`, например `ml` для `g`) | `Failure(InvalidRequest, "Unit")` | `initial_unit` неизменяем; запрещено складывать/приводить массу и объём без явной модели плотности. |
| **Устаревшая версия (`package.ConcurrencyVersion != ExpectedConcurrencyVersion`) или гонка на `SaveChangesAsync` (`DbUpdateConcurrencyException`)** | `Failure(Conflict, "ExpectedConcurrencyVersion")` | Заставляет вызывающую сторону перечитать актуальный пакет/баланс и не перезаписать параллельный расход/коррекцию. |
| **Тот же остаток (`RemainingAmount == package.CurrentAmount`, `delta == 0`)** | `Failure(InvalidRequest, "RemainingAmount")` *(см. §1.4 об альтернативе)* | Таблица `inventory_transaction` запрещает `amount_delta = 0` ограничением `ck_inventory_transaction_nonzero`. При неизменном остатке дельта отсутствует и транзакцию журнала создать нельзя. |
| **Остаток стал 0 (`RemainingAmount == 0`, `oldCurrentAmount > 0`)** | `Success`, `CorrectedAmount = 0m`, `DeltaAmount = -oldCurrentAmount`, `ArchivedAt` остаётся `null` | `ck_inventory_item_value_current_amount` разрешает `0`; автоархивация запрещена без решения пользователя ([user-command-catalog.md](file:///d:/Projects/brewbotappfromscratch/docs/planning/2026-10-09-user-command-catalog.md#L193)). Позиция остаётся видимой с `IncludeEmpty = true`. |
| **Изменение на положительную/отрицательную дельту без нарушения резервов** | `Success`, `InventoryItem.CurrentAmount = newAmount`, `ConcurrencyVersion += 1`, `InventoryTransaction` с подписанным `AmountDelta = newAmount - oldAmount` | История прежних приходов (`initial_amount`, строки `Receipt`, старые операции) полностью сохраняется. |

### 1.4. Явно нерешённые продуктовые вопросы (на решение Codex / пользователя)

1. **Сокращение остатка ниже активных резервов (`newAmount < reserved`):** блок `Conflict` в первом срезе (рекомендуется до появления подтверждений) **против** обновления физического остатка с фиксацией предупреждения/нехватки без `InventoryReservation`-мутаций (подробно разобрано в §2).
2. **Поведение при `RemainingAmount == CurrentAmount` (`delta == 0`):** отклонять через `InvalidRequest("RemainingAmount")` (строгий табличный журнал `ck_inventory_transaction_nonzero`) **или** разрешить идемпотентный «подтверждённый пересчёт» без строки `inventory_transaction` (только `domain_operation` + `domain_audit`, тогда `InventoryTransactionId` становится `Guid?`). Рекомендуется отклонять `delta == 0` на первом этапе ради простоты и недвусмысленности `Record`/`Result`.
3. **Архивная упаковка (`ArchivedAt != null`):** возвращать `Conflict("PackageId")` (рекомендуется: упаковка принадлежит владельцу, но её жизненный цикл требует `INV-17`) **или** `NotFound("PackageId")` (по аналогии с `GetPackageAsync(includeArchived: false)`).
4. **Выбор `inventory_transaction.kind`:** `'ManualAdjustment'` (рекомендуется: напрямую соответствует `ai_first_homebrewing_architecture_spec.md` §11 «create a manual adjustment record explaining the difference» для сценария `73 g instead of 173 g`) **или** `'Correction'` (лучше зарезервировать за исправлением конкретной исторической транзакции `INV-16` с заполненным `correction_of_id`).
5. **Ограничения на `OccurredAt`:** принимать любую UTC-метку **или** запрещать явное будущее (`> timeProvider.GetUtcNow() + grace`) как `InvalidRequest("OccurredAt")`.

---

## 2. Граница области при пересечении с активными резервами

### 2.1. Авторитетные правила и факты схемы

- **Продуктовые правила ([2026-10-07-product-clarifications.md](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-product-clarifications.md#L68-L77), [ai_first_homebrewing_architecture_spec.md](file:///d:/Projects/brewbotappfromscratch/docs/requirements/ai_first_homebrewing_architecture_spec.md#L704-L731), [ui-read-models.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/2026-10-07-ui-read-models.md#L54-L60)):**
  - Резервы привязаны к потребностям планов `BrewPlan` (чаще через `CanonicalIngredientId`, реже — напрямую к `InventoryItemId`, если ингредиент несопоставлен или явно закреплён).
  - Срок варки сам по себе не освобождает резерв (`expires_at` в первом выпуске `NULL`, освобождение только явной операцией — [05-inventory.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md#L347), [clarifications](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-07-product-clarifications.md#L143-L145)).
  - Деструктивное/конфликтное действие, создающее нехватку в запланированной варке, в целевой архитектуре требует показа затронутых планов и подтверждения (`AwaitingConfirmation`, `operation_plan_impact`, [01-identity.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/01-identity.md#L352-L372), [494-530](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/01-identity.md#L494-L530)).
- **Точные факты схемы `inventory_reservation` ([05-inventory.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md#L279-L348), [InventoryReservationConfiguration.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryReservationConfiguration.cs)):**
  - Допустимые статусы: `'Active'`, `'Fulfilled'`, `'Released'`, `'Cancelled'` (`ck_inventory_reservation_value_status`).
  - Неактивный резерв всегда имеет `reserved_amount = 0` (`ck_inventory_reservation_inactive`: `status = 'Active' OR reserved_amount = 0`).
  - Идентификация резерва: `canonical_ingredient_id IS NOT NULL OR inventory_item_id IS NOT NULL`.
  - Целевые частичные индексы:
    - `ix_inventory_reservation_active_package`: `(user_id, inventory_item_id)` WHERE `status = 'Active' AND inventory_item_id IS NOT NULL` (прямые резервы конкретной пачки);
    - `ix_inventory_reservation_active_requirement`: `(user_id, canonical_ingredient_id, required_unit, brew_plan_id)` WHERE `status = 'Active'` (резервы по канонику и размерности);
    - `ix_inventory_item_active_canonical`: `(user_id, canonical_ingredient_id, initial_unit, id)` WHERE `archived_at IS NULL`.

### 2.2. Актуальные предикаты чтения и проверки конфликта

Если корректировка **увеличивает** остаток (`newAmount > oldAmount`), резервы не затрагиваются.
Если корректировка **уменьшает** остаток (`newAmount < oldAmount`), необходимо проверить два уровня:

1. **Прямые активные резервы пачки (покрывает индекс `ix_inventory_reservation_active_package`):**
   ```csharp
   var pinnedReservedOnPackage = await this.unitOfWork
       .GetTable<InventoryReservationRow>()
       .AsNoTracking()
       .Where(r =>
           r.UserId == ownerId
           && r.Status == "Active"
           && r.InventoryItemId == package.Id
           && r.ReservedAmount > 0m
       )
       .Select(r => new { r.ReservedAmount, r.RequiredUnit })
       .ToListAsync(cancellationToken);
   ```
   - Если у любого найденного резерва `RequiredUnit != package.InitialUnit` -> `InvalidData`.
   - Если `newAmount < pinnedReservedOnPackage.Sum(r => r.ReservedAmount)` -> сокращение напрямую урезает резерв, закреплённый за этой упаковкой.

2. **Общий канонический пул активных резервов (если `package.CanonicalIngredientId is Guid canonicalId`, покрывается индексами `ix_inventory_item_active_canonical` и `ix_inventory_reservation_active_requirement`):**
   ```csharp
   var otherPackagesPhysicalTotal = await this.unitOfWork
       .GetTable<InventoryItemRow>()
       .AsNoTracking()
       .Where(i =>
           i.UserId == ownerId
           && i.ArchivedAt == null
           && i.CanonicalIngredientId == canonicalId
           && i.InitialUnit == package.InitialUnit
           && i.Id != package.Id
       )
       .SumAsync(i => (decimal?)i.CurrentAmount, cancellationToken) ?? 0m;

   var activeCanonicalReservedTotal = await this.unitOfWork
       .GetTable<InventoryReservationRow>()
       .AsNoTracking()
       .Where(r =>
           r.UserId == ownerId
           && r.Status == "Active"
           && r.CanonicalIngredientId == canonicalId
           && r.RequiredUnit == package.InitialUnit
           && r.ReservedAmount > 0m
       )
       .SumAsync(r => (decimal?)r.ReservedAmount, cancellationToken) ?? 0m;
   ```
   - Новый совокупный остаток канонического ингредиента в данной размерности: `totalAfter = otherPackagesPhysicalTotal + newAmount`.
   - Если `totalAfter < activeCanonicalReservedTotal`, уменьшение пачки создаёт (или углубляет) нехватку в активных резервах планов варки!
   - *(Замечание по сериализации гонок)*: в `READ COMMITTED` две одновременные корректировки **разных** упаковок `P1` и `P2` одного `canonicalId` могут обе видеть свободный запас другой пачки и вместе опустить `totalAfter` ниже `activeCanonicalReservedTotal`. Поэтому транзакционный advisory lock на этапе `Infrastructure` надёжнее брать либо по `canonicalId` (при `CanonicalIngredientId != null`, в каноническом порядке локов, чтобы исключить дедлок с ключом идемпотентности), либо сериализовать на `(ownerId, "inv-balance")` / `(ownerId, canonicalId)` после idempotency-проверки! (Детали блокировок — см. §3.2).

### 2.3. Минимальное безопасное поведение и границы первого среза

- **Рекомендуемое поведение в первом срезе:** при обнаружении `newAmount < pinnedReservedOnPackage` **или** `(canonicalId != null && totalAfter < activeCanonicalReservedTotal)` возвращать `CommandResult.Failure(new CommandError(CommandFailureKind.Conflict, "RemainingAmount"))` (или `"ActiveReservations"` — единое решение с Codex), не изменяя ни `InventoryItemRow`, ни `InventoryReservationRow`.
  - **Почему это минимально и безопасно:** не требует `AwaitingConfirmation`, не оставляет тихую «рассинхронизацию» между `InventoryItem.CurrentAmount` и `InventoryReservation.ReservedAmount` в отчётах `BrewPlanResources` / `InventoryQueries`, и полностью совместимо с добавлением `AwaitingConfirmation` + `operation_plan_impact` на следующем этапе (где при подтверждении пользователя или перераспределении планов такая операция сможет завершиться через confirmation-workflow).
- **Жёстко за скоупом первого среза корректировки (если Codex отдельно не расширит задачу):**
  - перераспределение (`reassignment`), снижение или снятие `InventoryReservation` и запись `reservation_event`;
  - изменение `BrewPlan`, `BrewPlanIngredient` и `BrewPlanRevision`;
  - confirmed-workflow пересечения резервов (`AwaitingConfirmation`, `operation_plan_impact`, `operation_stock_line`, Telegram callback digest);
  - изменение фактического состава `BrewSession` / `BrewUsageRevision` или переписывание старых `InventoryTransaction` (`Receipt`, `BrewUsage`).

---

## 3. Архитектурный маппинг, БД-ограничения и план тестирования

### 3.1. Переиспользование компонентов прихода (`APP-INV-RECEIPT-01`)

- **Напрямую переиспользуются без изменений:**
  - `CommandFailureKind`, `CommandError`, `CommandResult<T>` ([CommandResult.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Common/Commands/CommandResult.cs)).
  - Паттерн scoped-транзакции (`this.unitOfWork.BeginTransactionAsync`, `this.unitOfWork.GetTable<T>().AsNoTracking()`, `this.unitOfWork.Add(...)`, `this.unitOfWork.SaveChangesAsync()`, `transaction.CommitAsync()`) + точечный `pg_catalog.pg_advisory_xact_lock` через `this.dbContext.Database.ExecuteSqlAsync` в том же контексте (`InventoryReceiptRepository.cs` после C1-исправления).
  - Усечение `TimeProvider.GetUtcNow().ToUniversalTime()` до микросекунд (`utcNow.UtcTicks - (utcNow.UtcTicks % 10L)`).
  - Перехват `DbUpdateException` (`PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_domain_operation_idempotency" }`) с мгновенным `Conflict("IdempotencyKey")` без повторных запросов к повреждённому `IUnitOfWork`.
- **Выделяются в общие внутренние хелперы (`BrewBotApp.Application.Inventory`):**
  - Нормализатор единиц из [InventoryReceiptQuantity.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptQuantity.cs) -> вынести общую таблицу коэффициентов и конвертацию в общий internal-хелпер (например `InventoryQuantityNormalizer`) с параметром `bool allowZero`: `Receipt` требует `> 0`, `BalanceCorrection` разрешает `>= 0`. Логика пересчёта не дублируется.
  - Хелпер length-prefixed UTF-8 SHA-256 из [InventoryReceiptRequestHash.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptRequestHash.cs) -> переиспользовать бинарную кодировку строк/чисел с новым тегом версии `"CorrectInventoryPackageBalance:v1"`, включив: `PackageId`, нормализованный `RemainingAmount`, канонический `Unit`, `ExpectedConcurrencyVersion`, канонизированный `Reason` и nullable `OccurredAt` (исключив `IdempotencyKey`, `ownerId`, серверные timestamp-ы).

### 3.2. Верификация реальных ограничений PostgreSQL (`correction_of_id`, `line_number`, `ConcurrencyVersion`)

Проверено по [InventoryTransactionConfiguration.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryTransactionConfiguration.cs), [InventoryItemConfiguration.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/Configurations/Inventory/InventoryItemConfiguration.cs), [BrewBotDbContext.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs#L90-L114) и [05-inventory.md](file:///d:/Projects/brewbotappfromscratch/docs/architecture/schema/modules/05-inventory.md):

1. **`inventory_transaction.correction_of_id`:**
   - Nullable `uuid` (`IsRequired(false)`).
   - Составной self-FK `fk_inventory_transaction_user_id_inventory_item_id_d11e0dfda39b`: `(user_id, inventory_item_id, correction_of_id)` -> `(user_id, inventory_item_id, id)` (`ON DELETE RESTRICT`, `NOT DEFERRABLE`), поддержанный альтернативным ключом `uq_inventory_transaction_anchor_user_id_inventory_item_id_id` и индексом `ix_inventory_transaction_ref_user_id_inventory_ite_6a8e7e40f0c5`.
   - **Вывод:** `correction_of_id` предназначен для исправления **конкретной прежней транзакции той же упаковки и того же владельца** (сценарий `INV-16` / `BRE-05`). При самостоятельной инвентаризации остатка упаковки (`INV-07`: «осталось 73 г, а не 173 г» против текущего баланса после произвольной истории приходов/расходов) целевой старой транзакции не существует, поэтому **`correction_of_id = null`**, `LineNumber = 0`, `Kind = "ManualAdjustment"`.
2. **`inventory_transaction.line_number`:**
   - `integer NOT NULL`, `ck_inventory_transaction_value_line_number`: `line_number >= 0`.
   - Уникальный индекс `uq_inventory_transaction_operation_line`: `(user_id, operation_id, line_number)`.
   - **Вывод:** единственная строка операции корректировки использует `LineNumber = 0`. Также `ck_inventory_transaction_nonzero` жёстко требует `amount_delta <> 0`.
3. **`inventory_item.concurrency_version`:**
   - `bigint NOT NULL DEFAULT 1`, `ck_inventory_item_value_concurrency_version`: `concurrency_version >= 1`, EF Core `.IsConcurrencyToken()`.
   - [BrewBotDbContext.AdvanceConcurrencyVersions()](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs#L90-L114) автоматически перебирает `ChangeTracker.Entries().Where(e => e.State == EntityState.Modified)`, устанавливает `ConcurrencyVersion = Convert.ToInt64(OriginalValue) + 1` и `UpdatedAt = this.timeProvider.GetUtcNow()`.
   - **Критическая деталь EF Core + `IUnitOfWork`:**
     - Чтобы EF Core включил `AND concurrency_version = @OriginalValue` в SQL `UPDATE` и автоматически инкрементировал `ConcurrencyVersion`, `InventoryItemRow` необходимо загружать **отслеживаемым** запросом через `this.unitOfWork.GetTable<InventoryItemRow>().Where(x => x.UserId == ownerId && x.Id == correction.PackageId).SingleOrDefaultAsync(cancellationToken)` (**без** `.AsNoTracking()`). (Все остальные проверки — replay, архивные/резервные чтения — остаются `.AsNoTracking()` с явными проекциями!).
     - При проверке `loaded.ConcurrencyVersion != correction.ExpectedConcurrencyVersion` сразу возвращаем `Conflict("ExpectedConcurrencyVersion")` без `SaveChangesAsync`.
     - Если же конкурентный писатель обновил строку между нашим `SELECT` и `UPDATE`, PostgreSQL обновит `0` строк -> EF Core бросит `DbUpdateConcurrencyException` -> `EfUnitOfWork.SaveChangesAsync` отравит (`poisoned`) и откатит транзакцию, а репозиторий вернёт `Conflict("ExpectedConcurrencyVersion")` без дальнейших обращений к `IUnitOfWork`!
4. **Advisory locks (идемпотентность + опционально владелец/каноник):**
   - Первый лок на `("brewbot:inv-balance-correct:v1", ownerId, IdempotencyKey)` гарантирует сериализацию повторов с одним ключом (как в `InventoryReceiptRepository`).
   - Для предотвращения дедлока при захвате двух локов с разным ключом (если добавляется второй лок на `(ownerId, PackageId)` или `(ownerId, CanonicalIngredientId)`): безопаснее **сначала** проверять идемпотентность под ключом `(ownerId, IdempotencyKey)`, либо использовать канонически упорядоченный `pg_advisory_xact_lock`, либо опираться на `pg_advisory_xact_lock` для `(ownerId, IdempotencyKey)` + `SELECT ... FOR UPDATE` / `DbUpdateConcurrencyException` для строки `inventory_item`. При этом для гонки на **общем пуле канонических резервов** между двумя разными упаковками `P1` и `P2` одного `canonicalId` блокировка `SELECT 1 FROM brew.inventory_item WHERE user_id = @owner AND canonical_ingredient_id = @cid AND archived_at IS NULL FOR UPDATE` (или второй упорядоченный `pg_advisory_xact_lock` по `canonicalId` после проверки идемпотентности — с условием фиксированного глобального порядка `idempotencyLock` -> `canonicalLock` никогда не даёт цикла если ни один другой сценарий не берёт локи в обратном порядке; альтернативно — сначала проверить/применить `InventoryItem` под optimistic concurrency, а при редукции взять `FOR SHARE` / advisory lock на `(ownerId, canonicalId)`). Рекомендуется явно обсудить порядок локов на ревью.

### 3.3. Сохранность реплея прежних приходов (`RecordInventoryReceipt`) и читаемость

- В [InventoryReceiptRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs#L106-L148) реплей прихода читает:
  - `DomainOperationRow` (`Id`, `CommittedAt`, `RequestHash`, `Kind == "RecordInventoryReceipt"`, `Status == "Committed"`);
  - `InventoryTransactionRow` (`LineNumber == 0`, `Kind == "Receipt"`) -> `tx.AmountDelta` и `tx.InventoryItemId`, `tx.Id`;
  - `InventoryItemRow` -> только `item.InitialUnit`.
- Поскольку корректировка баланса меняет **только** `item.CurrentAmount`, `item.UpdatedAt`, `item.ConcurrencyVersion` и добавляет новую `DomainOperationRow` (`Kind = "CorrectInventoryPackageBalance"`) + новую `InventoryTransactionRow` (`Kind = "ManualAdjustment"`), ранее зафиксированные `Receipt`-операции и `InitialAmount`/`InitialUnit` не затрагиваются, а их реплей по старому `IdempotencyKey` остаётся побитово неизменным.
- Проекции чтения для будущих/текущих экранов ([InventoryQueries.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs), [InventoryPackageQueries.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/Inventory/Packages/InventoryPackageQueries.cs)):
  - `GetCommonAsync`, `GetDetailedAsync`, `ListPackagesAsync` и `GetPackageAsync` читают `InventoryItemRow.CurrentAmount` и `ConcurrencyVersion`. После коммита корректировки новое количество (включая `0m` при `IncludeEmpty = true`) и новая `ConcurrencyVersion` видны немедленно без какой-либо доработки read-моделей.

### 3.4. Предлагаемый allowlist файлов для реализации

**Исходный код (`Application` + `Infrastructure`):**
- `server/src/BrewBotApp.Application/Inventory/Receipts/InventoryReceiptQuantity.cs` (или выделение `server/src/BrewBotApp.Application/Inventory/Common/InventoryQuantityNormalizer.cs` с обновлением `InventoryReceiptQuantity.cs` — предпочтительно `InventoryQuantityNormalizer.cs` без дублирования).
- `server/src/BrewBotApp.Application/Inventory/Models/Commands/CorrectInventoryPackageBalanceCommand.cs`
- `server/src/BrewBotApp.Application/Inventory/Models/Commands/PreparedInventoryBalanceCorrection.cs`
- `server/src/BrewBotApp.Application/Inventory/Models/Results/CorrectInventoryPackageBalanceResult.cs`
- `server/src/BrewBotApp.Application/Inventory/IInventoryBalanceRepository.cs`
- `server/src/BrewBotApp.Application/Inventory/Balances/IInventoryBalanceCommands.cs`
- `server/src/BrewBotApp.Application/Inventory/Balances/InventoryBalanceCommands.cs`
- `server/src/BrewBotApp.Application/Inventory/Balances/InventoryBalanceRequestHash.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryBalanceRepository.cs`
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` (scoped-регистрации `IInventoryBalanceCommands` и `IInventoryBalanceRepository`).

**Документация проектных tools (`AGENTS.md` требование синхронности):**
- `docs/agent-tools/inventory/balance-correction.md` (будущая карточка tool `inventory_correct_package_balance`)
- `docs/agent-tools/README.md` (ссылка в таблице «Склад»)

**Тесты:**
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryBalanceCommandsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/InventoryBalanceRegistrationTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/InventoryBalanceDatabaseTests.cs`

### 3.5. Независимо выведенные RED-кейсы (по спецификации)

**Модульные (`Application.Tests`):**
1. Предварительно отменённый `CancellationToken` выбрасывает `OperationCanceledException` **до** проверки аутентификации, валидации и вызова репозитория (`0` вызовов репозитория).
2. `UserId == Guid.Empty` возвращает `AuthenticationRequired` (`Field = null`) раньше любой валидации команды (`command == null` и некорректных полей) и при `0` вызовов репозитория.
3. Точный порядок валидации (`command == null` -> `IdempotencyKey` пустой / `\0` / `> 256` UTF-8 байт после trim -> `PackageId == Guid.Empty` -> `Unit` пустой / неизвестный раньше `RemainingAmount` -> `RemainingAmount < 0` / дробная для `each` / overflow / выход за `numeric(18,6)` -> `ExpectedConcurrencyVersion <= 0` -> `Reason` с `\0`).
4. Допустимость `RemainingAmount == 0m` (`g`, `ml`, `each`), а также `173 -> 73` и дробного округления `MidpointRounding.AwayFromZero` до 6 знаков (напр. `1` `oz` -> `28.349523`, `1` `fl_oz` -> `29.57353`), `Reason = "  \t "` -> `"Manual balance correction"`.
5. Детерминированность и чувствительность `RequestHash`: одинаковый хэш для эквивалентных единиц/формата (`73` `g` == `0.073` `kg` == `73.00` `g`), независимость от `IdempotencyKey` и `ownerId`, и различный хэш при смене `PackageId`, `RemainingAmount`, `Unit`, `ExpectedConcurrencyVersion`, `Reason`, `OccurredAt`.

**Интеграционные на выделенной PostgreSQL (`InventoryBalanceDatabaseTests` на `OwnedPersistenceFixture`):**
1. **Снижение и обнуление с подписанной дельтой + чтение проекций:**
   - Приход `173 g` -> корректировка до `73 g` (`ManualAdjustment`, `AmountDelta = -100m`, `LineNumber = 0`, `CorrectionOfId = null`, `ConcurrencyVersion` выросла на `+1`, `InitialAmount = 173` и строка `Receipt` не изменились); последующее обнуление до `0 g` с новой версией (`AmountDelta = -73m`, `ArchivedAt = null`), `GetCommonAsync`/`GetPackageAsync` сразу возвращают `73` -> `0` (с `IncludeEmpty = true`).
   - Увеличение остатка (напр., `73 g` -> `120.5 g`, `AmountDelta = +47.5m`), а также отказ при неизменном остатке `delta == 0`.
2. **Изоляция владельцев и отказ по размерности/архиву:**
   - Чужой `PackageId` -> `NotFound("PackageId")` без изменения чужих строк и версий.
   - Неверная размерность (`ml` / `each` для пачки в `g`) -> `InvalidRequest("Unit")`.
   - Архивная пачка владельца (`ArchivedAt != null`) -> `Conflict("PackageId")`.
3. **Защита от пересечения с активными резервами:**
   - Прямой резерв на пачку (`InventoryItemId = P`, `ReservedAmount = 100 g`): снижение `173 -> 110` разрешено, снижение `173 -> 73` отклоняется с `Conflict`, `CurrentAmount` и `ConcurrencyVersion` не меняются.
   - Канонический пул (`Canonical = C`, пачки `P1 = 100 g`, `P2 = 100 g`, активный резерв по канонику `150 g`): снижение `P1` до `70 g` разрешено (`170 >= 150`), снижение `P1` до `40 g` отклоняется с `Conflict` (`140 < 150`), тогда как увеличение `P1` с `100 g` до `150 g` при существующем дефиците/резерве разрешено.
   - Неактивные резервы (`Released` / `Cancelled` / `Fulfilled` с `ReservedAmount = 0`) не блокируют уменьшение; `ExpiresAt = null` при прошедшей дате варки остаётся активным и блокирует.
4. **Оптимистическая конкуренция (`ExpectedConcurrencyVersion`), гонки и `IdempotencyKey` replay/conflict:**
   - Конкурентная запись с тем же `ExpectedConcurrencyVersion` под разными ключами (`DbUpdateConcurrencyException` / барьер): ровно одна побеждает (`ConcurrencyVersion` +1), вторая получает `Conflict("ExpectedConcurrencyVersion")`.
   - Повтор с тем же `IdempotencyKey` **после** успешного коммита (когда `CurrentAmount` и `ConcurrencyVersion` уже изменились) возвращает точный исторический результат (`WasReplayed = true`) без ошибки версии.
   - Другой payload на том же `IdempotencyKey` -> `Conflict("IdempotencyKey")`.
5. **Сохранность реплея прежнего прихода:**
   - Записать приход `key-receipt-1` (`173 g`) -> скорректировать до `73 g` (`key-correct-1`) -> повторить `RecordReceiptAsync("key-receipt-1", ...)` -> возвращается исходный `173 g` (`WasReplayed = true`) и исторический `OperationId`/`InventoryTransactionId`.
6. **Откат между flush и commit + пред-отмена:**
   - Сбой в `TransactionCommittingAsync` (`FailBeforeCommitInterceptor` после наблюдения `UPDATE` и `INSERT`) оставляет прежний `CurrentAmount`, прежнюю `ConcurrencyVersion`, `0` новых `DomainOperation` / `InventoryTransaction` / `DomainAudit`, а последующий retry проходит чисто.
   - Пред-отменённый `CancellationToken` выполняет `0` SQL-команд.

### 3.6. Область проверки по политике целевых интеграционных тестов

Согласно [targeted integration policy](file:///d:/Projects/brewbotappfromscratch/docs/decisions/2026-10-11-targeted-integration-tests.md):
- Последующая реализация **не добавляет миграций/изменений схемы** (все таблицы, FK, CHECK и индексы уже в `20261007192548_InitialFullSchema`), но **добавляет новый мутирующий сценарий на PostgreSQL**.
- **Авторизация для шага реализации (как в `APP-INV-RECEIPT-01`):**
  - В постоянной GET-БД `0` сценариев затронуто — постоянную GET-БД **не запускать, не мигрировать и не изменять**.
  - Для реального PostgreSQL-доказательства мутаций/конкуренции/оптимистических блокировок требуется явное разрешение в задании от Codex/пользователя на скоупленный класс **`InventoryBalanceDatabaseTests`** на **`OwnedPersistenceFixture`** с изолированным реестром аренд (`BREWBOT_TEST_OWNERSHIP_DIR`) и последующей очисткой через `BrewBotApp.TestSupport.dll cleanup`.
  - Широкие мутационные наборы (`RoundTrip.IntegrationTests`, остальные классы `Postgres.IntegrationTests`, полный `scripts/verify-persistence.ps1`) остаются вне скоупа без отдельной авторизации пользователя или изменения схемы БД.

---

## 4. Состояние рабочего дерева и верификация путей

- Предшествующий статус рабочего дерева (`git status --short`) до создания отчёта: `M AGENTS.md`, `M GEMINI.md`, `M docs/agent-collaboration.md`, `?? Calculators/`, `?? docs/architecture/2026-10-09-infrastructure-review.md`, `?? docs/superpowers/plans/2026-12-02-inventory-balance-correction-discovery.md`, `?? "external knowledge/"`, `?? transcriber/`.
- Статус рабочего дерева после создания отчёта (`git status --short`): добавлен единственный новый файл `?? docs/superpowers/reports/2026-12-02-inventory-balance-correction-discovery-antigravity.md`; исходный код, тесты, `.env` и тестовые фикстуры не изменялись; сборки, тесты и подключения к БД не выполнялись.
- Автоматически проверено существование всех процитированных в отчёте путей репозитория (`Test-Path`) и выполнена проверка `git diff --check` (код выхода `0`).
- Все команды и записи по задаче `APP-INV-BALANCE-CORRECT-01-DESIGN` полностью остановлены до публикации `RESULT`.
