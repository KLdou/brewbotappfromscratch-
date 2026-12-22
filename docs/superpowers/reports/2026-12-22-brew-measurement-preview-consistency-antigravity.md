# Отчёт реализации: `APP-MES-08C-PREVIEW-CONSISTENCY` (Antigravity / Gemini)

- **Задача:** `APP-MES-08C-PREVIEW-CONSISTENCY` (mailbox `READY #392` → `RUNNING #393` → `RESULT #394`)
- **Сессия:** `dc5e0e3a-e749-439e-b5f1-af69f6d96139` (`executor = antigravity`, `transport = file`)
- **Ветка и базовый коммит:** `feat/application`, `88c44e1ecabd0f9d7bcfc2e297202d0ad0ce89ba`
- **План:** [`docs/superpowers/plans/2026-12-22-brew-measurement-preview-consistency.md`](../plans/2026-12-22-brew-measurement-preview-consistency.md)
- **Дата:** 2026-12-22
- **Логические CPU / настройки параллельности:** `16` логических процессоров; сборка `-m`; тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (два тестовых проекта параллельно через `System.Diagnostics.Process`).

---

## 1. Выполненные изменения

### Production-код (4 файла)
1. [`server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs)
   - Разделён единый цикл проверки `selectedRoles` на два последовательных цикла: сначала проверяется совместимость `currentSnapshot` со **всеми** назначенными ролями (`InvalidData("Selections")`), и только после этого проверяется совместимость `proposedSnapshot` со всеми назначенными ролями (`Conflict("Selections")`).
2. [`server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs`](../../../server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs)
   - В `BuildRevisionConsequences`, `BuildRevisionConsequenceCodes`, `BuildSelectionChangeConsequences` и `BuildSelectionChangeConsequenceCodes` код `CurrentCalculationCleared` заменён на `CurrentCalculationReplaced` (при `currentCalculationId != null`, с сохранением прежнего ID расчёта в тексте и указанием сохранения истории) и `ActualResultCreated` (при `currentCalculationId == null`).
   - Для зависимой `FG` рефрактометра (`AlcoholPresent`) код `FgCorrectionUsesSelectedOg` переименован в `FgCorrectionAttemptsSelectedOg`; тексты последствий для `Revise` (`OG`/`FG`) и `ChangeSelection` (`OG`/`FG`) переведены на условные формулировки (`attempt calculation using the selected OG` / `Unavailable` при недоступных входах `FG` или `OG`), без обещания готового расчёта при непригодных входах `FG` и без утверждения, что одного выбора `OG` достаточно.
3. [`server/src/BrewBotApp.Application/BrewSessions/BrewSessionBoilStepValidation.cs`](../../../server/src/BrewBotApp.Application/BrewSessions/BrewSessionBoilStepValidation.cs)
   - В `BuildConsequences` и `BuildConsequenceCodes` заменено сообщение/код `CurrentCalculationCleared` на `CurrentCalculationReplaced` (с прежним ID) либо `ActualResultCreated` (при `null`), и удалена устаревшая оговорка `(recalculation is not performed automatically by this action)`.
4. [`server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.Replay.cs`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.Replay.cs)
   - В `ValidateReplayAuditSemantics` для **уже зафиксированной** операции (`parsed.WasConfirmed`) разрешается точное совпадение `parsed.ConsequenceCodes` либо с актуальной последовательностью `BrewSessionBoilStepValidation.BuildConsequenceCodes(...)`, либо с точной до-автопересчётной последовательностью `BuildLegacyPreAutoRecalcConsequenceCodes(...)` (с сохранением перепроверки `ComputePreviewHash` и всех остальных проверок replay). Смешанные или подменённые коды по-прежнему отклоняются (`InvalidData("IdempotencyKey")`), а live-подтверждение принимает только новый хеш.

### Тесты (4 новых + 4 усиленных)
5. [`server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreviewConsequencesTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreviewConsequencesTests.cs) — модульные тесты `Revise` и `ChangeSelection` (`CurrentCalculationReplaced`/`ActualResultCreated`, отсутствие `CurrentCalculationCleared`, сохранение ID прежнего расчёта, `FgCorrectionAttemptsSelectedOg` и условные формулировки зависимой `FG`).
6. [`server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionBoilStepPreviewTests.cs`](../../../server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionBoilStepPreviewTests.cs) — модульные тесты `BrewSessionBoilStepValidation` (`Set`/`Clear`, `currentCalculationId` `null`/non-`null`, отсутствие устаревшего текста и `CurrentCalculationCleared`).
7. [`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreviewConsequencesTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreviewConsequencesTests.cs) — интеграционно-репозиторные тесты:
   - приоритет `InvalidData("Selections")` перед `Conflict("Selections")` при мультиролевом несоответствии в `ReviseAsync` (даже если конфликтная роль стоит раньше по алфавиту);
   - end-to-end цепочки preview → confirm с независимыми ожиданиями, приоритетом `Unavailable` на `FG` и сохранением прежнего `ActualResult`.
8. [`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepHistoricalPreviewTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepHistoricalPreviewTests.cs) — матрица `(Set/Clear) x (currentCalculationId null/non-null)` с независимо собранными `legacyCodes` и `currentCodes`: отказ на незавершённый старый preview (`Conflict("ConfirmedPreviewHash")`), успешный новый commit, replay ранее зафиксированной операции с точными legacy-кодами и отказ на фальсификацию одного кода даже при пересчитанном хеше (`InvalidData("IdempotencyKey")`).
9. [`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoricalPreviewTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoricalPreviewTests.cs) — сохранены независимые исторические списки `4eacf44` и `50fb8b2`, добавлен актуальный набор с `CurrentCalculationReplaced`, проверен отказ обоих устаревших незавершённых preview, успешное новое подтверждение и replay ранее зафиксированной операции.
10. [`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreBoilGravityTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreBoilGravityTests.cs) — убрана фиктивная перезапись `ActualForecast`, тест переименован и проверяет сохранность реального `ActualResult`, `CalculationMeasurementInputRow` и прежней поправки через `Replace` → `Revise` → `Clear`.
11. [`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteDependencyTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteDependencyTests.cs) — добавлена обёртка `PostReadClockAdvancingAsyncEnumerable` (сдвиг часов происходит при завершении асинхронного чтения сообщения, а не до выполнения запроса) и усилена проверка зависимой `FG` при позитивном `Clear OG`.
12. [`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs) — добавлен тест с общей identity map, где scope B меняет только зависимую роль, а scope A повторяет preview и подтверждает с сохранением посторонней отслеживаемой сущности.

### Карточки инструментов (3 файла)
13. [`docs/agent-tools/sessions/boil-step.md`](../../agent-tools/sessions/boil-step.md) — описаны коды `CurrentCalculationReplaced`/`ActualResultCreated` в preview, требование перевыпустить устаревший незавершённый preview и совместимость replay для ранее зафиксированных операций с точными pre-auto-recalc кодами.
14. [`docs/agent-tools/measurements/record-and-revise.md`](../../agent-tools/measurements/record-and-revise.md) — описан приоритет проверки всех текущих ролей (`InvalidData("Selections")`) до проверки предлагаемого наблюдения (`Conflict("Selections")`), коды `CurrentCalculationReplaced`/`ActualResultCreated`, `FgCorrectionAttemptsSelectedOg` и требование перевыпустить старый preview.
15. [`docs/agent-tools/measurements/selection-and-corrections.md`](../../agent-tools/measurements/selection-and-corrections.md) — описаны `CurrentCalculationReplaced`/`ActualResultCreated`, `FgCorrectionAttemptsSelectedOg`, условная формулировка зависимой `FG` и требование перевыпустить старый preview.

---

## 2. Результаты верификации (TDD RED → GREEN → StyleGate → Build → Parallel Unit Tests)

### 2.1. TDD RED (до правок production-кода)
Команды:
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewSessionBoilStep" --logger "trx;LogFileName=App_RED.trx" --results-directory .artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/red/app -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewSessionBoilStep" --logger "trx;LogFileName=Infra_RED.trx" --results-directory .artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/red/infra -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

Результаты:
- `App_RED`: `Failed` | `passed=256 failed=4 skipped=0` (`total=260`) | `exit=1` (4 ожидаемых поведенческих отказа в `BrewMeasurementPreviewConsequencesTests` и `BrewSessionBoilStepPreviewTests`).
- `Infra_RED`: `Failed` | `passed=368 failed=8 skipped=0` (`total=376`) | `elapsed=31.42s` | `exit=1` (8 ожидаемых поведенческих отказов: 1 приоритет `InvalidData` vs `Conflict`, 1 preview-цепочка `BrewMeasurementWritePreviewConsequencesTests`, 2 в `BrewMeasurementWriteHistoricalPreviewTests`, 4 в `BrewSessionBoilStepHistoricalPreviewTests`).

### 2.2. Целевой GREEN (после правок production-кода)
- `App_GREEN`: `Completed` | `passed=260 failed=0 skipped=0` (`total=260`) | `elapsed=11.14s` | `exit=0`
- `Infra_GREEN`: `Completed` | `passed=376 failed=0 skipped=0` (`total=376`) | `elapsed=35.33s` | `exit=0`

### 2.3. StyleGate (`.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/style/style.log`)
- `dotnet tool restore` → `exit=0` (`0.48s`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`31.83s`)
- `dotnet csharpier format .` → `exit=0` (`1.45s`)
- `./scripts/check-code-style.ps1` → `exit=0` (`36.87s`)
- `git diff --check` → `exit=0` (`0.07s`)

### 2.4. Финальная сборка и параллельный полный прогон модульных тестов
1. Единая сборка после всех правок (`dotnet build server/BrewBotApp.slnx -c Release -m`):
   - `exit=0`, `0 Warning(s)`, `0 Error(s)`, `elapsed=22.26s`, лог `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/build/build.log`.
2. Параллельный прогон (`--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `16` CPU, общее время `158.11s`):
   - `Application.Tests`: `Completed` | `passed=1153 failed=0 skipped=0` (`total=1153`) | `elapsed=4.49s` | `exit=0` | `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/app/Application.Tests.trx`
   - `Infrastructure.Tests`: `Completed` | `passed=2894 failed=0 skipped=0` (`total=2894`) | `elapsed=158.11s` | `exit=0` | `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/infra/Infrastructure.Tests.trx`

---

## 3. Ограничения и отложенные проверки

- Интеграционные тесты PostgreSQL (GET и мутирующие) **не запускались** в соответствии с политикой целевых интеграционных тестов и заданием (проекты `BrewBotApp.*.PostgresTests` скомпилированы в составе `server/BrewBotApp.slnx`).
- Фиксированный исторический вектор хеша в `BrewSessionBoilStepHashTests.cs:140` (`"CurrentCalculationCleared"`) не изменялся.
- Форматы request hash, preview hash (`v3`/`v2`/`v1`), аудита, подтверждения и DI/интерфейсов не изменялись.
- Git-индекс, коммиты и чужие/подготовительные файлы Codex (`docs/development/external-reviews.csv`, планы) не затрагивались.

---

## 4. Очистка и подтверждение остановки

- Все логи и TRX-файлы сохранены строго в игнорируемом каталоге `.artifacts/APP-MES-08C-PREVIEW-CONSISTENCY/` для независимой приёмки Codex (посторонних временных файлов вне этого каталога не создавалось).
- **Подтверждение:** все записи файлов и команды задачи полностью остановлены до публикации `RESULT #394`.
