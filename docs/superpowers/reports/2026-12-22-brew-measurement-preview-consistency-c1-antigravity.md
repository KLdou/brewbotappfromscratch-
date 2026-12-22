# Отчёт коррекции C1: `APP-MES-08C-PREVIEW-CONSISTENCY-C1` (Antigravity / Gemini)

- **Задача:** `APP-MES-08C-PREVIEW-CONSISTENCY-C1` (коррекция 1 к `APP-MES-08C-PREVIEW-CONSISTENCY`, mailbox `READY #396` → `RUNNING #397` → `RESULT #398`)
- **Сессия:** `dc5e0e3a-e749-439e-b5f1-af69f6d96139` (`executor = antigravity`, `transport = file`)
- **Ветка и базовый коммит:** `feat/application`, `88c44e1ecabd0f9d7bcfc2e297202d0ad0ce89ba` + сохранённый WIP передачи `#394`
- **План коррекции:** [`docs/superpowers/plans/2026-12-22-brew-measurement-preview-consistency-c1.md`](../plans/2026-12-22-brew-measurement-preview-consistency-c1.md)
- **Исходный отчёт (сохранён):** [`docs/superpowers/reports/2026-12-22-brew-measurement-preview-consistency-antigravity.md`](2026-12-22-brew-measurement-preview-consistency-antigravity.md)
- **Дата:** 2026-12-22
- **Логические CPU / настройки параллельности:** `16` логических процессоров; сборка `-m`; тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (параллельно через `System.Diagnostics.Process`).

---

## 1. Выполненные правки C1 (строго в allowlist, без изменений production-кода)

1. **[`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreviewConsequencesTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreviewConsequencesTests.cs)** (п. 1 и п. 2 плана C1):
   - **П. 1 (подлинно зеркальный случай и полная проверка отсутствия записей):** во втором кейсе `ReviseAsync` использован сохранённый `PostBoil`/`BeforeAlcohol` с ролями `FG` (несовместима, сортируется первой) и `OG` (совместима, сортируется второй) и предлагаемым `Fermentation`/`AlcoholPresent`. Для всех трёх отказов (`Case 1`, `Case 2`, `Case 3`) через helper `AssertUnchangedNoWrites` проверено отсутствие изменений `Session.ConcurrencyVersion`, `Session.CurrentCalculationId`, `Measurement.ConcurrencyVersion`, `Measurement.CurrentRevisionId`, отсутствие новых `Revisions`, `Operations`, `Audits`, `Events`, `Corrections`, `Calculations`, `CalculationMeasurementInputs`, `SaveChangesCallCount == 0`, `LastTransaction.Committed == false` и `LastTransaction.RolledBackCleanly == true`.
   - **П. 2 (условность текста + отрицательный контроль + все ветки FG/OG):**
     - Введён предикат `IsConditionalDependentFgMessage`, требующий условную попытку (`attempt`), `Unavailable` и явное упоминание входов самой `FG` (`FG inputs`). Тем же предикатом в тесте проверен **отрицательный контроль**: все 4 точные прежние безусловные фразы из `git show 88c44e1:server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs` отвергаются (`Assert.False`).
     - Добавлен полноценный сценарий `ReviseAsync` выбранной `FG` в `1.012 SG` (`Refractometer`, `AlcoholPresent`) при пригодной выбранной `OG` (preview → confirm): проверены новая ревизия `RevisionNumber == 2`, `Unavailable`/`RefractometerRequiresRawBrix`, `OriginalExtractRevisionId == null`, `OriginalExtractBrix == null`, новая строка `ActualResult` по указателю и сохранность прежнего `ActualResult`.
     - В сценарии `ReviseAsync` `OG` (`wcf = null`) с зависимой `FG` (`offsetUnit = "SG"`) проверены условность текста preview, факт непригодности самой `OG` (`Unavailable`/`MissingWortCorrectionFactor`) и `Unavailable`/`UnsupportedInstrumentOffsetUnit` без ссылки и значения экстракта `OG` у `FG`.
     - Добавлен сценарий `ChangeSelectionAsync` замены выбранной `OG` на пригодную `OG` при выбранной зависимой `FG` (`offsetUnit = "SG"`): проверены условность текста preview, `Calculated` для новой `OG` и `Unavailable`/`UnsupportedInstrumentOffsetUnit` (без ссылки/экстракта `OG`) для `FG` с выборкой по `MeasurementRevisionId` (без привязки к порядку строк), а также новый `ActualResult` по указателю.
     - Положительный контроль (`corGoodFg` → `UnavailableOriginalGravity` при валидной `FG` и непригодной `OG`) сохранён.
2. **[`server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreviewConsequencesTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreviewConsequencesTests.cs)** (п. 2 плана C1):
   - Добавлен отрицательный контроль на все 6 точных прежних безусловных фраз из `88c44e1` (4 с `OG` и 2 без `OG`) через те же предикаты `IsConditionalDependentFgMessage` / `IsConditionalNoOgDependentFgMessage`.
   - Покрыты обе ветки `Revise` и `ChangeSelection` как при изменении `FG` (`FgCorrectionAttemptsSelectedOg`), так и при изменении `OG` (`DependentFgCorrectionRecalculated`), а также обе ветки без выбранной `OG`.
3. **[`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreBoilGravityTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreBoilGravityTests.cs)** (п. 3 плана C1):
   - Сохранены копии значимых полей (`value tuples`, без ссылок на объекты) после `Replace` и после `Revise`, включая `MeasurementRevisionId` и соответствие `input.CorrectionId == corr.Id`.
   - Сразу после `Clear` проверены новый `ActualResult` по `CurrentCalculationId` (`SessionVersion == 9L`, `Scope == "ActualResult"`), отсутствие `PreBoilGravity` во входах нового расчёта и полная сохранность обоих предыдущих расчётов (`Replace` и `Revise`), их `CalculationMeasurementInputRow` и `MeasurementCorrectionRow` через локальный helper `AssertActualResultPreserved`.
4. **[`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoricalPreviewTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoricalPreviewTests.cs)** (п. 4 плана C1):
   - Переименованы оба теста (`PostBoilVolume_ReviseAsync_rejects_unexpired_4eacf44_and_50fb8b2_previews_accepts_current_preview_and_replays_committed_4eacf44_operation` и аналогичный для `ChangeSelectionAsync`) и исправлены комментарии (`Current preview hash` вместо `Current 50fb8b2 preview hash`). Все проверки legacy `4eacf44` и `50fb8b2`, независимые списки, новый preview и replay сохранены.
5. **Карточки инструментов (3 файла, п. 5 плана C1):**
   - [`docs/agent-tools/measurements/record-and-revise.md`](../../agent-tools/measurements/record-and-revise.md): уточнён порядок проверок `BrewMeasurementCorrectionService.cs:216–298` (ранние проверки самой `FG` на не-`Brix` и `InstrumentOffsetUnit` идут до проверки `OG`, последующие расчётные проверки формулы включая WCF — после), разведены внутренние коды `FgCorrectionAttemptsSelectedOg` (правка `FG`) и `DependentFgCorrectionRecalculated` (правка `OG`) как участники хеша без отдельного строкового поля DTO, удалено устаревшее утверждение о нереализованных автотриггерах Steps/PostBrew/Usage (с сохранением статуса неготовности MES-09 GET, HTTP API и AI-адаптера).
   - [`docs/agent-tools/measurements/selection-and-corrections.md`](../../agent-tools/measurements/selection-and-corrections.md): те же уточнения порядка проверок `FG`/`OG` (без утверждения, что WCF предшествует `OG`), чёткое разделение кодов по роли и действию (`FgCorrectionAttemptsSelectedOg` для `Set FG`, `DependentFgCorrectionRecalculated` для `Set OG`, `DependentFgBecomesUnavailableOnOgClear` для `Clear OG`) как участников хеша без отдельного поля DTO, удалена устаревшая оговорка о Steps/PostBrew/Usage.
   - [`docs/agent-tools/sessions/boil-step.md`](../../agent-tools/sessions/boil-step.md): удалена устаревшая оговорка про Steps/PostBrew/Usage (сохранена неготовность AI-адаптера, HTTP API, `BoilStepId` в GET и MES-09 GET); для replay явно описан предыдущий формат последствий (`CurrentCalculationCleared` при `PreviousCurrentCalculationId != null` и отсутствие кода расчёта при `PreviousCurrentCalculationId == null`, в том числе у операций после появления автопересчёта).

---

## 2. Результаты верификации (`.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/`)

### 2.1. Целевой прогон (фильтр `FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewSessionBoilStep`)
- `App_C1_Targeted`: `Completed` | `passed=260 failed=0 skipped=0` (`total=260`) | `elapsed=4.92s` | `exit=0` | `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/targeted/app/App_C1_Targeted.trx`
- `Infra_C1_Targeted`: `Completed` | `passed=376 failed=0 skipped=0` (`total=376`) | `elapsed=35.37s` | `exit=0` | `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/targeted/infra/Infra_C1_Targeted.trx`

### 2.2. StyleGate (`.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/style/style.log`)
- `dotnet tool restore` → `exit=0` (`0.36s`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`31.74s`)
- `dotnet csharpier format .` → `exit=0` (`1.48s`)
- `./scripts/check-code-style.ps1` → `exit=0` (`39.13s`)
- `git diff --check` → `exit=0` (`0.07s`)

### 2.3. Финальная сборка и параллельный полный прогон модульных тестов
1. Единая сборка после всех правок (`dotnet build server/BrewBotApp.slnx -c Release -m`):
   - `exit=0`, `0 Warning(s)`, `0 Error(s)`, `elapsed=16.6s`, лог `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/build/build.log`.
2. Параллельный прогон (`--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `16` CPU, общее время `162.61s`):
   - `Application.Tests`: `Completed` | `passed=1153 failed=0 skipped=0` (`total=1153`) | `elapsed=3.79s` | `exit=0` | `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/app/Application.Tests.trx`
   - `Infrastructure.Tests`: `Completed` | `passed=2894 failed=0 skipped=0` (`total=2894`) | `elapsed=162.61s` | `exit=0` | `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/infra/Infrastructure.Tests.trx`

---

## 3. Ограничения, очистка и подтверждение остановки

- Production-код, схема БД, git index/HEAD, чужие файлы и прежние логи (`.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/`) не изменялись.
- Интеграционные тесты PostgreSQL не запускались (в соответствии с политикой целевых интеграционных тестов и планом C1).
- Все новые логи и TRX-файлы сохранены строго в игнорируемом каталоге `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY-C1/` для независимой приёмки Codex; посторонних временных файлов не создавалось.
- **Подтверждение:** все записи файлов и команды задачи полностью остановлены до публикации `RESULT #398`.
