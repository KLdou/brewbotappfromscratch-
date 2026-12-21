# APP-MES-08C-HARDEN · Усиление инвариантов BrewActualResultCalculator и BrewActualResultWriter

База `b8a9d74d7ede56cdb03e1523e3289d965e60be9e`, `feat/application`, первичная рабочая копия.
[План 8C](2026-12-15-brew-actual-results.md),
[CALC](2026-12-18-brew-actual-results-calculation.md),
[WRITE](2026-12-21-brew-actual-results-write.md),
[спецификация 8A–8C](../specs/2026-12-14-brew-measurements-and-actual-results-design.md) (включая решение пользователя от 21 декабря: неизвестный вид расхода **ВСЕГДА** требует уточнения — **НЕ** менять это поведение!),
`AGENTS.md`, `GEMINI.md` и
[политика целевых интеграций](../../decisions/2026-10-11-targeted-integration-tests.md).
Исполнитель Antigravity, без коммита.

Цель: закрыть подтверждённые замечания внешнего ревью (`brewbot-review-89258e4f9282.md` P2 #2 и `brewbot-review-c7b7fcad30d3.md` P2 #1, P2 #2, P3 #1) в калькуляторе и внутреннем writer до подключения автоматических триггеров пересчёта во всех 5 репозиториях записи. Не менять поведение для неизвестного вида расхода, не менять публичные контракты команд или карточки tools.

## 1. Разрешённые файлы

Под `server/src/BrewBotApp.Application/BrewMeasurements/`:
- `BrewActualResultCalculator.Bitterness.cs`
- `BrewActualResultCalculator.Corrections.cs` (только если нужно вынести/открыть internal-помощник точного сравнения поправки через существующий `InternalsVisibleTo`)

Под `server/src/BrewBotApp.Infrastructure/Repositories/`:
- `BrewActualResultWriter.Inputs.cs`
- `BrewActualResultWriter.Measurements.cs`
- `BrewActualResultWriter.Projections.cs`
- `BrewActualResultWriter.Usages.cs`

Тесты:
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultBoilInputTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultBitternessTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterInputsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterSqlTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTestData.cs`

Отчёт и временные свидетельства:
- `docs/superpowers/reports/2026-12-21-brew-actual-results-harden-antigravity.md`
- `.artifacts/APP-MES-08C-HARDEN/`

**Исключения:** не изменять `BrewActualResultWriteRepository*.cs`, `BrewMeasurementWriteRepository*.cs`, `BrewSession*WriteRepository*.cs`, `DependencyInjection.cs`, схему/миграции, GET-запросы, `docs/agent-tools/`, `docs/development/external-reviews.csv`, `.agent-exchange/mailbox.json`, `ExternalReview/` и любые несвязанные файлы. Не менять поведение для неизвестного вида расхода (решение пользователя от 21 декабря).

## 2. Точные изменения поведения

### 1. Активный/незавершённый шаг кипячения сохраняет явно привязанный хмель и причину отсутствия времени (`BrewActualResultCalculator.Bitterness.cs`)
- Когда `boilStep is not null && !boilStepEligible` (например, `Active` с `ActualStartAt` и `ActualEndAt == null`, `Pending`, либо `Completed` с `ActualStartAt == ActualEndAt`), для любого действующего (`!usage.IsVoid`) расхода `Hop`, у которого `usage.EventStepId == boilStep.StepId`:
  - по-прежнему добавлять `usageInputs.Add(CreateUsageInput(usage))` (сохраняя `UsageId`, `UsageRevisionId`, `CanonicalAtCalculationId`, `EffectiveAlphaAcidPercent`, `EffectiveAlphaAcidPercentSource`);
  - если `!usage.OccurredAt.HasValue`, добавлять `missingCodes.Add($"USAGE_OCCURRED_AT_MISSING:{usage.UsageId:D}")`;
  - **не** придумывать длительность кипячения и **не** вычислять IBU (`Ibu`, `IbuMethod`, `IbuFormulaVersion` остаются `null`).
- Хмель, **не** привязанный к `boilStep.StepId` при `!boilStepEligible`, остаётся исключённым; при `boilStep is null` порции хмеля не включаются.
- Поведение для неизвестного вида расхода (`IngredientKind` не из известных) остаётся **без изменений** (всегда сохраняется с `USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId>` по решению пользователя от 21 декабря).
- Проверить существующие `BrewActualResultBoilInputTests` / `BrewActualResultBitternessTests` на отсутствие противоречий и добавить отдельные тесты для `Active` шага + явно привязанного хмеля с `OccurredAt == null` и с `OccurredAt != null` (проверяют наличие ревизии и AA в `UsageInputs`, `USAGE_OCCURRED_AT_MISSING:<id>` при `null` и `Ibu == null`).

### 2. Проверка содержимого существующего кандидата поправки на границе заменяемого `IBrewActualResultCalculator` (`BrewActualResultWriter.Measurements.cs`, `BrewActualResultWriter.Inputs.cs`)
- Сохранять загруженные `BrewMeasurementCorrection` по `(MeasurementRevisionId, CorrectionId)` (или по ревизии) в `LoadedMeasurementsResult`.
- В `ValidateSnapshotAndStage`, когда `mi.CorrectionId.HasValue`: проверять не только существование `CorrectionId` у `mi.MeasurementRevisionId`, но и **точное совпадение** всех полей загруженной поправки (`FormulaKey`, `FormulaVersion`, `State`, `CorrectedValue`, `CorrectedUnit`, `OriginalExtractRevisionId`, `OriginalExtractBrix`, `UnavailableReason`) с `mi.CorrectionOutcome`!
- При любом несовпадении (например, старая попытка `Unavailable` той же ревизии, спаренная с `Calculated` outcome, или старая поправка FG для другой ревизии OG с тем же числом) возвращать `InvalidData("MeasurementInputs")` **до** постановки любых строк в `IUnitOfWork`.
- Добавить регрессионные тесты с заменяемым `IBrewActualResultCalculator`, возвращающим существующий старый ID поправки **той же** ревизии с отличающимся состоянием/значением/OG-зависимостью → `InvalidData("MeasurementInputs")`, 0 добавленных строк.

### 3. Строгий контракт снимка `ActualResult` до постановки в `IUnitOfWork` (`BrewActualResultWriter.Inputs.cs`)
- В `ValidateSnapshotAndStage` отклонять любой снимок, нарушающий контракт `ActualResult`:
  - `snapshot.PredictedIntoFermenterMl.HasValue`
  - `snapshot.ColorEbc.HasValue`
  - `snapshot.EffectiveEfficiencyPercent.HasValue`
  - `snapshot.EffectiveEfficiencyBasis is not null`
  - `!string.Equals(snapshot.EfficiencySource, "Unknown", StringComparison.Ordinal)`
  → возвращать `InvalidData("CalculationSnapshot")` **до** постановки любых строк.
- Добавить регрессионные тесты с заменяемым `IBrewActualResultCalculator` на пустой варке, возвращающим `PredictedIntoFermenterMl = 21000m`, `ColorEbc = 16m`, либо `EfficiencySource = "Policy"` / `EffectiveEfficiencyPercent = 75m` / `EffectiveEfficiencyBasis = "IntoFermenter"` → `InvalidData("CalculationSnapshot")`, 0 добавленных строк.

### 4. Точная фильтрация пар `(UsageId, OperationId)` при загрузке событий расхода (`BrewActualResultWriter.Projections.cs`, `BrewActualResultWriter.Usages.cs`)
- Исключить загрузку и ложный `InvalidData` от исторических перекрёстных пар `(U1, opB)` (когда `U1` сейчас имеет `opA`, а `U2` имеет `opB`):
  - В `BuildUsageEventsBatchQueryable`: принимать `IQueryable<BrewUsageRevisionRow>` и `activeRevisionIds` и выполнять `JOIN` `events` с `revisions` (`r.UserId == ownerId && r.BrewSessionId == sessionId && activeRevisionIds.Contains(r.Id)`) по точному ключу `(UserId, BrewSessionId, UsageId, OperationId)`, чтобы PostgreSQL отбирал точные пары одним SQL-запросом.
  - В `BrewActualResultWriter.Usages.cs`: дополнительно построить `activePairs = HashSet<(Guid UsageId, Guid OperationId)>` и пропускать любые строки вне `activePairs` **до** проверки `ev.Id` / `ev.StepId`.
- Обновить `BrewActualResultWriterSqlTests` для проверки `JOIN` в Npgsql `.ToQueryString()` без N+1 и добавить регрессионный тест с двумя действующими расходами `(U1, opA)` и `(U2, opB)` плюс повреждёнными историческими перекрёстными событиями `(U1, opB)` (`Id = Guid.Empty` и `StepId = Guid.Empty`), подтверждающий чистый успех расчёта без ложного `InvalidData`.

## 3. Проверки и отчёт

Строгий TDD: поведенческий RED (`red.trx`, `red-app.trx`) → реализация → целевой GREEN (`green.trx`, `green-app.trx`) → стиль, форматирование, diff-check, единая сборка `Release -m` → параллельные полные `Infrastructure.Tests` и `Application.Tests` через `System.Diagnostics.Process` (`--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `infra.trx`, `app.trx`).

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
$app = 'server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultWriter" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test $app -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResult" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
git diff --check
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $infra -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test $app -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Клиентские GET-пути и схема БД не затрагиваются; интеграционных запусков PostgreSQL нет. Сохранить логи и TRX в `.artifacts/APP-MES-08C-HARDEN/` до приёмки.
Остановить все команды и записи, вернуть краткий статус, Task ID, абсолютный путь к отчёту, однострочные сводки по тестовым прогонам и подтверждение остановки всех команд и записей. Не изменять `.agent-exchange/mailbox.json` и не делать `git commit`/`push`/`merge`.
