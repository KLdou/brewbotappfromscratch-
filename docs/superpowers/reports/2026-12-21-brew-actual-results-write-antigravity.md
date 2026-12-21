# APP-MES-08C-WRITE — Отчёт Antigravity/Gemini

- **Задача:** `APP-MES-08C-WRITE` (mailbox `#336` → `RUNNING #337`)
- **Сессия:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Ветка / HEAD:** `feat/application` @ `e3ca4901bcef19aec0fd0e32b018e6656e2c333e`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-21-brew-actual-results-write.md`
- **Исполнитель:** Antigravity/Gemini (файловый режим)
- **Логические процессоры (CPU):** `16` (`[Environment]::ProcessorCount`)

---

## 1. Изменённые и добавленные файлы (строго allowlist)

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
1. `Repositories/IBrewActualResultWriter.cs` — внутренний контракт `Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(BrewActualResultWriteContext context, CancellationToken cancellationToken = default)`.
2. `Repositories/BrewActualResultWriteContext.cs` — контекст вызова (`OwnerId`, `BrewSessionId`, `SessionConcurrencyVersion`, `OperationAtUtc`, `OperationCreatedCorrectionIdsByRevisionId?`).
3. `Repositories/BrewActualResultWriteReceipt.cs` — квитанция постановки (`CalculationId`, `Snapshot`, `CreatedCorrectionIds`, `MeasurementInputs`, `UsageInputs`).
4. `Repositories/BrewActualResultWriter.cs` — валидация контекста, проверка корня `BrewSessionRow` (`NotFound` / `Conflict` / `InvalidData`), замороженной цепочки `BrewPlanRow → BrewPlanRevisionRow` (`PlanVersion = BrewPlanRow.ConcurrencyVersion`), выбранного `BoilStepId` (`Timed`, без автоподбора), `CurrentCalculationId` (`ActualForecast` без предпочтения / `ActualResult` с точными входами / запрет `Plan` и неизвестных `Scope`), вызов `IBrewActualResultCalculator.Calculate`.
5. `Repositories/BrewActualResultWriter.Projections.cs` — 13 узких `internal static` `AsNoTracking` query builders (`Select`-проекции без `Notes`, `Metadata`, `Description`, без навигаций и без `OrderBy(CreatedAt)`).
6. `Repositories/BrewActualResultWriter.Measurements.cs` — пакетная загрузка `BrewMeasurementSelectionRow`, `BrewMeasurementRow`, `MeasurementRevisionRow` и `MeasurementCorrectionRow` без внутреннего JOIN, скрывающего сироты; проверка ключей, родителей, версий, `!IsVoid`, и ссылок `PreviousCalculationCorrectionId` / `OperationCreatedCorrectionIdsByRevisionId`.
7. `Repositories/BrewActualResultWriter.Usages.cs` — пакетная загрузка `BrewIngredientUsageRow`, `BrewUsageRevisionRow` (`CurrentRevisionId == null → InvalidData`, `IsVoid` исключает расход), `BrewEventRow` строго по `(UserId, BrewSessionId, UsageId, OperationId)` с дедупликацией одинаковых `StepId`, отказом на конфликтующих ненулевых `StepId` и пакетной проверкой принадлежности явных не-boil `StepId`.
8. `Repositories/BrewActualResultWriter.Inputs.cs` — сверка снимка `CALC` с загруженными фактами, финальная проверка отмены до постановки строк и атомарная постановка графа в `IUnitOfWork` без `SaveChanges`/`BeginTransaction`/мутации `BrewSessionRow`.
9. `DependencyInjection.cs` — `TryAddScoped<IBrewActualResultCalculator, BrewActualResultCalculator>` в обоих методах регистрации (`AddBrewBotApplication` и `AddBrewBotPersistence`), `TryAddSingleton<IBrewRecipeAndBatchCalculator, BrewRecipeAndBatchCalculator>` и `AddScoped<IBrewActualResultWriter, BrewActualResultWriter>` в `AddBrewBotPersistence`.

### Тесты (`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/`)
1. `BrewActualResultWriterTestData.cs` — детерминированные фикстуры, `RecordingActualResultCalculator` и локальный декоратор `CountingUnitOfWork` (считает реальные материализации/перечисления запросов).
2. `BrewActualResultWriterTests.cs` — сквозная постановка графа (OG `1.050 SG`, FG `1.010 SG`, `PreBoilGravity 1.050 SG`, `PostBoilVolume 20 L`, `30 g WholeLeaf 12% AA 60 мин` → `5.32% ABV`, `41.52 IBU`), все 4 статуса (`Brewing`/`Fermenting`/`Packaging`/`Completed`), пустой набор, отказы (`Cancelled`, архив, несовпадение версии, не-UTC / субмикросекундный `OperationAtUtc`, отсутствующий/не-`Timed` `BoilStepId`), отмена до чтения и перед постановкой, отказ `CALC`.
3. `BrewActualResultWriterOwnershipTests.cs` — `NotFound` для чужой/отсутствующей сессии, `InvalidData` на разрывах цепочки плана, сиротах замеров/ревизий, чужом `MeasurementId`, `IsVoid=true` у выбранного замера, неверном `Scope`/ссылке поправки `CurrentCalculationId`, `CurrentRevisionId=null` у расхода, конфликтующих/чужих `StepId` событий.
4. `BrewActualResultWriterCorrectionsTests.cs` — приоритет переиспользования поправок (`Previous ActualResult > OperationCreated > наименьший Guid` при равном `CreatedAt`), ошибка при неверной подсказке `OperationCreated`, смена ревизии OG при том же числе, регрессия `INPUTS` (`InstrumentOffsetUnit="SG"` при `InstrumentOffset=null` → `Unavailable` без связывания прежнего `Calculated`).
5. `BrewActualResultWriterInputsTests.cs` — регрессии `INPUTS` (`30g/12%` + `10g/6%` одновременно → `48.44 IBU` и две ссылки; активный расход неизвестного вида `+1 µs` после конца без `StepId` → обе ссылки, `USAGE_INGREDIENT_KIND_UNKNOWN:<UsageId D>`, `IBU=null`, `ABV=5.32%`; `IsVoid` исключён), точное сопоставление событий по `(UsageId, OperationId)` с дедупликацией и `OccurredAt` из ревизии, `C1` (отсутствие `OccurredAt` с `OtherStepId`).
6. `BrewActualResultWriterSqlTests.cs` — трансляция всех 13 проекций через `BrewBotDbContext` + `UseNpgsql` + `ToQueryString()` без открытия соединения + доказательство постоянства числа материализаций между `1` и `100` порциями и историей поправок через `CountingUnitOfWork`.
7. `BrewActualResultWriterRegistrationTests.cs` — проверка `AddBrewBotPersistence` отдельно, обоих порядков с `AddBrewBotApplication`, единственного дескриптора калькулятора, разрешения в `AsyncScope` без I/O и сохранения заранее зарегистрированных реализаций (`TryAdd*`).

### Отчёт
- `docs/superpowers/reports/2026-12-21-brew-actual-results-write-antigravity.md`

Посторонние файлы (план, `.artifacts/codex-8c-commands/`, существующие репозитории/тесты, `DbContext`, миграции, API, Git-индекс) не изменялись.

---

## 2. Контракт для вызывающих команд и порядок постановки строк

### Контракт вызывающей команды
- Вызывающая команда до вызова `IBrewActualResultWriter.StageAsync`:
  1. Проверяет право записи (`ICommandAccessService`) и берёт необходимые блокировки в текущей транзакции.
  2. Записывает/сбрасывает в текущую транзакцию все изменения ревизий, выборов, шагов, расходов и поправок операции; продвигает `BrewSession.ConcurrencyVersion` ровно один раз и передаёт её в `BrewActualResultWriteContext.SessionConcurrencyVersion`, а единый UTC-момент операции (с точностью до микросекунд, `Offset == TimeSpan.Zero`, `Ticks % 10 == 0`) — в `OperationAtUtc`.
  3. **Не обнуляет** `BrewSession.CurrentCalculationId` до `StageAsync`, чтобы `writer` мог прочитать предпочтения предыдущего `ActualResult`.
- `BrewActualResultWriter.StageAsync`:
  - Работает только в переданном scoped `IUnitOfWork` и `IBrewActualResultCalculator`; не вызывает `SaveChangesAsync`, `BeginTransactionAsync`, `CommitAsync`, `RollbackAsync` и не меняет `BrewSessionRow`.
  - При любой ошибке (`NotFound`, `Conflict`, `InvalidData`, отказе `CALC`) или отмене (`OperationCanceledException`) не ставит ни одной строки.
  - После успешного возврата `BrewActualResultWriteReceipt` вызывающая команда присваивает `BrewSession.CurrentCalculationId = receipt.CalculationId` в той же транзакции без повторного продвижения версии и сохраняет транзакцию.

### Порядок постановки строк в `IUnitOfWork` (FK-безопасный)
1. Новые `MeasurementCorrectionRow` (только для `MeasurementInput` с `CorrectionId == null`, в порядке `Role`; `CreatedAt = OperationAtUtc`).
2. Одна `BrewCalculationRow` (`Scope = "ActualResult"`, `PlanVersion = BrewPlanRow.ConcurrencyVersion`, `SessionVersion = context.SessionConcurrencyVersion`, `CreatedAt = OperationAtUtc`).
3. `CalculationMeasurementInputRow` (по одному на каждое выбранное назначение, с непустым `Role` и непустым `CorrectionId`; `CreatedAt = OperationAtUtc`).
4. `CalculationUsageInputRow` (ровно для возвращённых `CALC` активных входов расхода; `CreatedAt = OperationAtUtc`).

---

## 3. Доказательства RED → GREEN и полные проверки

Настройки параллельности: `CPU=16`, сборка `-m`, тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `Infrastructure.Tests` и `Application.Tests` выполнены **одновременно** на одной финальной Release-сборке.

| Шаг | Команда | Exit | Время | Результат / TRX |
| --- | --- | ---: | ---: | --- |
| Restore | `dotnet restore server/BrewBotApp.slnx --locked-mode` | 0 | 1.48s | OK (`restore.stdout.log`) |
| Narrow RED | `dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewActualResultWriter" --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-WRITE -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | 15.76s | `25 executed / 4 passed / 21 failed / 0 skipped` (`red.trx`, поведенческий RED без `NotImplementedException`) |
| Narrow GREEN | та же команда с `LogFileName=green.trx` | 0 | 21.85s | **PASS** `26 executed / 26 passed / 0 failed / 0 skipped` (`green.trx`) |
| Tool restore | `dotnet tool restore` | 0 | 0.64s | OK |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 30.34s | OK |
| CSharpier | `dotnet csharpier format .` | 0 | 1.35s | OK |
| Code style | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 36.76s | OK |
| Diff check | `git diff --check` | 0 | 0.06s | OK |
| Release build | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 23.11s | OK (одна финальная сборка) |
| Full Infra Tests (concurrent) | `dotnet test $infra -c Release -f net10.0 --no-build --logger "trx;LogFileName=infra.trx" --results-directory .artifacts/APP-MES-08C-WRITE -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 150.52s | **PASS** `2770 executed / 2770 passed / 0 failed / 0 skipped` (`infra.trx`) |
| Full App Tests (concurrent) | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=app.trx" --results-directory .artifacts/APP-MES-08C-WRITE -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 4.12s | **PASS** `1101 executed / 1101 passed / 0 failed / 0 skipped` (`app.trx`), wall `150.52s` |

---

## 4. Разграничение доказательств, ограничения и очистка

- **SQL-трансляция vs реальное исполнение:**
  - `BrewActualResultWriterSqlTests.All_writer_projection_queryables_translate_to_npgsql_sql_without_notes_navigation_or_created_at_ordering` доказывает трансляцию всех 13 реальных LINQ-проекций через `BrewBotDbContext` + `UseNpgsql` (`ToQueryString`) **без открытия соединения к БД**.
  - Поведенческие тесты и подсчёт числа материализаций (`CountingUnitOfWork`, 1 vs 100 порций и поправок) выполнены в памяти поверх `RepositoryTestUnitOfWork`; реальная PostgreSQL БД и интеграционные тесты **не запускались** согласно политике `docs/decisions/2026-10-11-targeted-integration-tests.md` и границам задания (клиентские GET и схема БД не затрагиваются).
- **Context7 MCP:** внешние запросы к Context7 не потребовались — использовались уже закреплённые в репозитории шаблоны EF Core 10.0.12 / Npgsql 10.0.3 / xUnit 2.9.3 (`BrewMeasurementWriteRepository.Projections.cs`, `RepositoryTestUnitOfWork`, `BrewActualResultRegistrationTests`).
- **Очистка и сохранённые свидетельства:** лишние временные файлы не создавались; все логи и TRX (`red.trx`, `green.trx`, `infra.trx`, `app.trx`, `*.stdout.log`, `*.stderr.log`) сохранены в `.artifacts/APP-MES-08C-WRITE/` до независимой приёмки Codex. Ошибок очистки нет.
- **Подтверждение остановки:** все команды и записи задачи полностью остановлены до публикации `RESULT`.
