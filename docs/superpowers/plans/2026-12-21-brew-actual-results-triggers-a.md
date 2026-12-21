# APP-MES-08C-TRIGGERS-A · Автопересчёт ActualResult для замеров и выбора шага кипячения

База `b198a916127126d419bb0b6f1e9994de060e3892`, `feat/application`, первичная рабочая копия.
[План 8C §3](2026-12-15-brew-actual-results.md),
[спецификация 8A–8C](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[WRITE](2026-12-21-brew-actual-results-write.md),
[BOIL](2026-12-21-brew-actual-results-boil.md),
[RECALC](2026-12-21-brew-actual-results-recalculate.md),
`AGENTS.md`, `GEMINI.md` и
[политика целевых интеграций](../../decisions/2026-10-11-targeted-integration-tests.md).
Исполнитель Antigravity, без коммита.

Цель: ввести общий внутренний сервис `IBrewActualResultAutoRecalculator` / `BrewActualResultAutoRecalculator` (для переиспользования всеми write-репозиториями 8C §3) и подключить автоматический атомарный пересчёт `ActualResult` в одной транзакции (с единственным продвижением `BrewSession.ConcurrencyVersion` и сохранением истории расчётов и поправок) для `BrewMeasurementWriteRepository` (`ChangeSelectionAsync`, `ReviseAsync` для выбранных замеров, `CorrectAsync` при смене значения/версии/состояния/зависимости выбранного входа) и `BrewSessionBoilStepWriteRepository` (`ChangeBoilStepAsync`).
Подключение триггеров для `BrewSessionWriteRepository.Steps`, `BrewSessionPostBrewWriteRepository` и `BrewSessionUsageWriteRepository` выделено в следующий шаг `APP-MES-08C-TRIGGERS-B`.

## 1. Разрешённые файлы

Под `server/src/BrewBotApp.Infrastructure/`:
- `DependencyInjection.cs`
- `Repositories/IBrewActualResultAutoRecalculator.cs` (new)
- `Repositories/BrewActualResultAutoRecalculator.cs` (new)
- `Repositories/BrewMeasurementWriteRepository.cs`
- `Repositories/BrewMeasurementWriteRepository.Selections.cs`
- `Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- `Repositories/BrewMeasurementWriteRepository.Corrections.cs`
- `Repositories/BrewMeasurementWriteRepository.Projections.cs`
- `Repositories/BrewSessionBoilStepWriteRepository.cs`

Тесты под `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/`:
- Новые:
  - `BrewActualResultAutoRecalculatorTests.cs`
  - `BrewMeasurementWriteAutoRecalculationTests.cs`
  - `BrewSessionBoilStepAutoRecalculationTests.cs`
- Существующие (ТОЛЬКО для передачи нового обязательного параметра `IBrewActualResultAutoRecalculator`, seed плана/ревизии плана там, где раньше их не было для `StageAsync`, и актуализации проверок `CurrentCalculationId`):
  - `BrewMeasurementWriteRepositoryTests.cs`
  - `BrewMeasurementWriteSelectionTests.cs`
  - `BrewMeasurementWriteCorrectionTests.cs`
  - `BrewMeasurementWriteDependencyTests.cs`
  - `BrewMeasurementWriteHistoryTests.cs`
  - `BrewMeasurementWriteScopeTests.cs`
  - `BrewMeasurementWriteSelectionHistoryTests.cs`
  - `BrewMeasurementWriteSelectionReplayTests.cs`
  - `BrewMeasurementWritePreBoilGravityTests.cs`
  - `BrewMeasurementWriteSqlTranslationTests.cs`
  - `BrewMeasurementWriteConfirmationTests.cs`
  - `BrewMeasurementWriteLockTests.cs`
  - `BrewMeasurementWriteReplayTests.cs`
  - `BrewMeasurementWriteSelectionTransactionTests.cs`
  - `BrewMeasurementWriteTransactionTests.cs`
  - `BrewSessionBoilStepTestData.cs`
  - `BrewSessionBoilStepTestSession.cs`
  - `BrewSessionBoilStepWriteTests.cs`
  - `BrewSessionBoilStepConfirmationTests.cs`
  - `BrewSessionBoilStepReplayTests.cs`
  - `BrewSessionBoilStepTransactionTests.cs`
  - `BrewSessionBoilStepRegistrationTests.cs`

Интеграционные DI-хелперы (ТОЛЬКО для регистрации `IBrewRecipeAndBatchCalculator` / `IBrewActualResultCalculator` / `IBrewActualResultWriter` / `IBrewActualResultAutoRecalculator`, чтобы сохранить `BuildServiceProvider(ValidateOnBuild = true)`; БЕЗ живых PostgreSQL-прогонов):
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`

Документация и отчёт:
- `docs/agent-tools/README.md`
- `docs/agent-tools/measurements/record-and-revise.md`
- `docs/agent-tools/measurements/selection-and-corrections.md`
- `docs/agent-tools/sessions/boil-step.md`
- `docs/superpowers/reports/2026-12-21-brew-actual-results-triggers-a-antigravity.md`
- `.artifacts/APP-MES-08C-TRIGGERS-A/`

**Исключения:** не изменять `BrewBotApp.Application`, `BrewActualResultWriter*.cs`, `BrewActualResultWriteRepository*.cs`, `BrewSessionWriteRepository*`, `BrewSessionPostBrewWriteRepository*`, `BrewSessionUsageWriteRepository*`, `EfUnitOfWork`, `BrewBotDbContext`, схему/миграции, GET-запросы, `docs/development/external-reviews.csv`, `.agent-exchange/mailbox.json`, `ExternalReview/` и несвязанные файлы. Не менять коды последствий preview, версии хешей (`BrewMeasurementRevisePreview:v3`, `BrewMeasurementSelectionPreview:v2`, `brew-session-boil-step-preview:v1`) и контракты replay `v1`/`v2`!

## 2. Точная архитектура и поведение

### 1. `IBrewActualResultAutoRecalculator` и `BrewActualResultAutoRecalculator`
- Зарегистрировать в `DependencyInjection.AddBrewBotPersistence`:
  `services.AddScoped<IBrewActualResultAutoRecalculator, BrewActualResultAutoRecalculator>();`
- Конструктор: `(IUnitOfWork unitOfWork, BrewBotDbContext dbContext, IBrewActualResultWriter actualResultWriter)`.
- Метод:
  ```csharp
  Task<CommandResult<BrewActualResultWriteReceipt?>> ApplyAfterDomainFlushAsync(
      BrewSessionRow session,
      BrewActualResultWriteContext context,
      CancellationToken cancellationToken = default
  );
  ```
- Вызывается внутри уже открытой транзакции вызывающего репозитория **ПОСЛЕ** его Фазы 1 flush (который уже записал доменные строки и **один раз** продвинул `session.ConcurrencyVersion` до `context.SessionConcurrencyVersion`, сохранив прежний `session.CurrentCalculationId`!):
  - `cancellationToken.ThrowIfCancellationRequested()`.
  - Если `string.Equals(session.Status, "Cancelled", StringComparison.Ordinal)`:
    - очистить `session.CurrentCalculationId = null`, выполнить flush под `using (this.dbContext.SuppressConcurrencyVersionAdvance()) { await this.unitOfWork.SaveChangesAsync(cancellationToken); }`, вернуть `Success(null)`.
  - Иначе:
    - вызвать `var stageResult = await this.actualResultWriter.StageAsync(context, cancellationToken);`
    - при неуспехе (`!stageResult.IsSuccess || stageResult.Value is null`): вернуть `Failure(stageResult.Error ?? new CommandError(CommandFailureKind.InvalidData, "Calculation"))`. Не делать `CommitAsync`; вызывающий репозиторий откатывает транзакцию через `await transaction.DisposeAsync()`.
    - **Фаза 2 flush:** `await this.unitOfWork.SaveChangesAsync(cancellationToken);` (сбрасывает новые `BrewCalculationRow`, входы и созданные writer-ом `MeasurementCorrectionRow` **до** обновления `session.CurrentCalculationId` для соблюдения FK).
    - **Фаза 3 flush:**
      ```csharp
      session.CurrentCalculationId = stageResult.Value.CalculationId;
      using (this.dbContext.SuppressConcurrencyVersionAdvance())
      {
          await this.unitOfWork.SaveChangesAsync(cancellationToken);
      }
      ```
    - вернуть `Success(stageResult.Value)`.
- **Важно:** `BrewActualResultAutoRecalculator` **не** добавляет лишние `DomainAuditRow` под `operationId` вызывающей команды (это сохраняет строгую проверку аудита при replay 8B и BOIL).

### 2. `BrewMeasurementWriteRepository`
- Добавить обязательный параметр конструктора `IBrewActualResultAutoRecalculator actualResultAutoRecalculator` (`TimeProvider? timeProvider = null` оставить последним).
- **`RecordAsync`:** невыбранный замер → без пересчёта (без изменений).
- **`ChangeSelectionAsync`:**
  - Не обнулять `session.CurrentCalculationId` перед Фазой 1 flush! Оставить прежний `CurrentCalculationId` на время Фазы 1 (изменение выбора + `correctionRows` + операция + событие + аудит + связи + одно продвижение версии сессии).
  - Собрать `operationCreatedCorrectionIdsByRevisionId` из `correctionRows` (`row.MeasurementRevisionId -> row.Id`).
  - После Фазы 1 flush и **до** `transaction.CommitAsync` вызвать `ApplyAfterDomainFlushAsync(session, new BrewActualResultWriteContext(ownerId, session.Id, nextSessionVersion, now, createdByRevId), cancellationToken)`.
  - При ошибке: освободить `audit.Details`, откатить через `await transaction.DisposeAsync()`, вернуть ошибку (0 commit).
  - При успехе: `await transaction.CommitAsync(cancellationToken)`.
  - Сохранить контракт `BrewMeasurementSelectionResult` и строгий replay `v2`.
- **`ReviseAsync`:**
  - При `selectedRoles.Count == 0` (невыбранный замер): без пересчёта, `session.CurrentCalculationId` не трогать.
  - При `selectedRoles.Count > 0`:
    - Не обнулять `session.CurrentCalculationId` до сброса ревизии! Сохранить прежний указатель через оба flush ревизии (Flush 1: `newRevision` + `autoCorrections` + операция + событие + аудит + одно продвижение версии сессии; Flush 2: `measurement.CurrentRevisionId = newRevisionId` + продвижение версии замера).
    - Сразу **после** Flush 2 (чтобы `StageAsync` увидел `measurement.CurrentRevisionId == newRevisionId` и новые `autoCorrections`) и **до** `transaction.CommitAsync` вызвать `ApplyAfterDomainFlushAsync(session, new BrewActualResultWriteContext(ownerId, session.Id, nextSessionVersion, now, createdByRevId), cancellationToken)`.
    - При ошибке: освободить `audit.Details`, откатить через `await transaction.DisposeAsync()`, вернуть ошибку.
    - При успехе: `await transaction.CommitAsync(cancellationToken)`.
- **`CorrectAsync`:**
  - Узким `AsNoTracking`-запросом проверить, есть ли у `target.MeasurementId` активные назначения `BrewMeasurementSelectionRow` для `(ownerId, session.Id)` (выбрать только `Role`).
  - Если `selectedRoles.Count == 0`: без пересчёта, `session.CurrentCalculationId` не трогать.
  - Если `selectedRoles.Count > 0`:
    - По плану 8C §3 («`Correct` с другим ключом и эквивалентным содержимым добавляет попытку, прежний результат и его ссылки сохраняются. При смене версии, значения, состояния или зависимости выбранного входа обновить связанные поправки и итог»):
      - Если `session.CurrentCalculationId.HasValue`, узким `AsNoTracking`-запросом прочитать `BrewCalculationRow.Scope` и строки `CalculationMeasurementInputRow` (c `LEFT JOIN` к `MeasurementCorrectionRow`) для `(ownerId, session.CurrentCalculationId.Value)` по `selectedRoles` и `target.RevisionId`.
      - Пересчёт **ПРОПУСКАЕТСЯ** (прежний `CurrentCalculationId` и его ссылки сохраняются), тогда и только тогда, когда:
        1. `session.CurrentCalculationId` указывает на `Scope == "ActualResult"`, И
        2. для **каждой** роли из `selectedRoles` есть строка `CalculationMeasurementInputRow` для `(role, target.RevisionId)`, связанная с `MeasurementCorrectionRow`, чьи 8 полей содержимого (`FormulaKey`, `FormulaVersion`, `State`, `CorrectedValue`, `CorrectedUnit`, `OriginalExtractRevisionId`, `OriginalExtractBrix`, `UnavailableReason`) точно совпадают с `outcome`.
      - В противном случае (`CurrentCalculationId == null`, `ActualForecast`, отсутствует/отличается содержимое поправки хотя бы для одной выбранной роли):
        - после Фазы 1 flush вызвать `ApplyAfterDomainFlushAsync(session, new BrewActualResultWriteContext(ownerId, session.Id, nextSessionVersion, now, new Dictionary<Guid, Guid> { [target.RevisionId] = correctionRow.Id }), cancellationToken)` до `transaction.CommitAsync`!
  - Новые queryables в `BrewMeasurementWriteRepository.Projections.cs` обязательно проверить в `BrewMeasurementWriteSqlTranslationTests.cs` через Npgsql `.ToQueryString()`.

### 3. `BrewSessionBoilStepWriteRepository`
- Добавить обязательный параметр конструктора `IBrewActualResultAutoRecalculator actualResultAutoRecalculator` (`TimeProvider? timeProvider = null` оставить последним).
- В `ChangeBoilStepAsync`:
  - Не обнулять `session.CurrentCalculationId` перед Фазой 1 flush! Сохранить прежний указатель во время Фазы 1 (`session.BoilStepId`, `session.UpdatedAt`, одно продвижение версии сессии, операция, событие, аудит).
  - После Фазы 1 flush и **до** `transaction.CommitAsync` вызвать `ApplyAfterDomainFlushAsync(session, new BrewActualResultWriteContext(ownerId, session.Id, nextSessionVersion, now, OperationCreatedCorrectionIdsByRevisionId: null), cancellationToken)`.
  - При ошибке: освободить `audit.Details`, откатить через `await transaction.DisposeAsync()`, вернуть ошибку.
  - При успехе: `await transaction.CommitAsync(cancellationToken)`.
  - `BrewSessionBoilStepWriteRepository.Replay.cs` не менять!

### 4. Синхронизация карточек tools
- Обновить `docs/agent-tools/measurements/record-and-revise.md`, `docs/agent-tools/measurements/selection-and-corrections.md`, `docs/agent-tools/sessions/boil-step.md` и `docs/agent-tools/README.md`: указать, что `ChangeSelection`, `Revise` (выбранного замера), `Correct` (выбранного замера при изменении содержимого поправки) и `ChangeBoilStep` теперь атомарно пересчитывают `ActualResult` и обновляют `CurrentCalculationId` в той же транзакции (сохраняя историю и не меняя коды preview / версии хешей), при этом авто-триггеры для Steps/PostBrew/Usage и MES-09 GET ещё не реализованы.

## 3. Обязательные сценарии и проверки

Строгий TDD: поведенческий RED (`red.trx`) → реализация → целевой GREEN (`green.trx`) → стиль, форматирование, diff-check, единая сборка `Release -m` → параллельные полные `Infrastructure.Tests` (`infra.trx`) и `Application.Tests` (`app.trx`) через `System.Diagnostics.Process`.

1. `BrewActualResultAutoRecalculatorTests`: успешный `StageAsync` → Фаза 2 → Фаза 3 `CurrentCalculationId` под `SuppressConcurrencyVersionAdvance()` (проверено на реальном `BrewBotDbContext`: ровно одно продвижение версии при `UpdatedAt == now`); `Cancelled` сессия очищает `CurrentCalculationId = null` без вызова `StageAsync`; ошибка `StageAsync` возвращает отказ без Фаз 2/3 и без смены `CurrentCalculationId`.
2. `BrewMeasurementWriteAutoRecalculationTests`:
   - `RecordAsync` не создаёт `ActualResult` и не трогает `CurrentCalculationId`.
   - `ChangeSelectionAsync` (`Set` OG/FG/PreBoilGravity/PostBoilVolume → 5.32% ABV, 41.52 IBU, 20000 ml, одно продвижение версии, история сохраняется, replay возвращает исходный результат); `Clear` PreBoilGravity → новый `ActualResult` с `Ibu = null` + `PRE_BOIL_GRAVITY_MISSING`, ABV 5.32% сохранён.
   - `ReviseAsync`: выбранный замер пересчитывает `ActualResult` с `newRevisionId` и новой поправкой; невыбранный замер не создаёт `ActualResult`.
   - `CorrectAsync`: невыбранный замер не создаёт `ActualResult`; выбранный с эквивалентной поправкой добавляет попытку и сохраняет прежний `CurrentCalculationId` (0 новых расчётов); выбранный при изменившейся/отсутствующей/устаревшей поправке или `ActualForecast` создаёт новый `ActualResult` и обновляет `CurrentCalculationId`.
   - Отказ `StageAsync` внутри `ChangeSelection`/`Revise`/`Correct` откатывает всю транзакцию (0 commit, `RollbackCount == 1`).
3. `BrewSessionBoilStepAutoRecalculationTests`:
   - Первый `Set` (`Completed` 60m) → новый `ActualResult` с 41.52 IBU и снимком шага, одно продвижение версии.
   - Замена `A -> B` (подтверждённая) → новый `ActualResult` со снимком B, история сохранена.
   - `Clear` (подтверждённое) → новый `ActualResult` с `BoilStepId = null`, `Ibu = null`, `BOIL_STEP_MISSING`, ABV сохранён.
   - Отказ `StageAsync` откатывает транзакцию целиком; replay работает после последующих изменений.
4. `BrewMeasurementWriteSqlTranslationTests`: Npgsql `.ToQueryString()` для новых проекций `CorrectAsync`.
5. DI-регистрации: `IBrewActualResultAutoRecalculator`, `IBrewMeasurementCommands`, `IBrewMeasurementSelectionCommands`, `IBrewSessionBoilStepCommands` разрешаются при `ValidateScopes = true, ValidateOnBuild = true`.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
$app = 'server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultAutoRecalculator|FullyQualifiedName~BrewMeasurementWrite|FullyQualifiedName~BrewSessionBoilStep" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
git diff --check
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $infra -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test $app -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Клиентские GET-пути и схема БД не затрагиваются; интеграционных запусков PostgreSQL нет. Сохранить логи и TRX в `.artifacts/APP-MES-08C-TRIGGERS-A/` до приёмки.
Остановить все команды и записи, вернуть краткий статус, Task ID, абсолютный путь к отчёту, однострочные сводки по тестовым прогонам и подтверждение остановки всех команд и записей. Не изменять `.agent-exchange/mailbox.json` и не делать `git commit`/`push`/`merge`.
