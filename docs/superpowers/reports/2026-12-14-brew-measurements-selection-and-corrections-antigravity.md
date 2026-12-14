# APP-MES-08B — Отчёт реализации (Antigravity / Gemini)

- **Task ID:** `APP-MES-08B` (round 0, claimed at `sequence 264`)
- **Worktree:** `D:\Projects\brewbotappfromscratch`
- **Branch / HEAD:** `feat/application` at `69e27540cb8b733ed305ebdf5b7e0c70426c5b8b`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-14-brew-measurements-selection-and-corrections.md`
- **CPU / Concurrency:** `16` logical processors; single Release build with bare `-m --no-restore`; parallel `--no-build` tests with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Confirmation of stop:** All task commands and writes have stopped prior to publishing `RESULT`. No `git add`, `git commit`, or `git push` was performed.

---

## 1. Выполненные изменения

### Раздел 1 — Команды, валидация, хеширование и модели Application
- Добавлены `IBrewMeasurementSelectionCommands` (`ChangeSelectionAsync`, `CorrectAsync`), `BrewMeasurementSelectionCommands`, `IBrewMeasurementSelectionWriteRepository`, `BrewMeasurementSelectionValidation`, `BrewMeasurementSelectionHash`.
- Добавлены команды и подготовленные запросы: `ChangeBrewMeasurementSelectionCommand`, `CorrectBrewMeasurementCommand`, `PreparedChangeBrewMeasurementSelection`, `PreparedCorrectBrewMeasurement`.
- Добавлены результаты: `BrewMeasurementSelectionResult`, `BrewMeasurementSelectionPreview`, `BrewMeasurementSelectionSnapshot`, `BrewMeasurementCorrectionResult`, `BrewMeasurementCorrectionOutcome`, `BrewMeasurementCorrectionInput` (поправки возвращаются в существующем DTO `BrewMeasurementCorrection`).
- В `BrewMeasurementSelectionCommands` сохранена строгая последовательность: отмена (`CancellationToken`) → `ICommandAccessService.CheckMutationAccess` → валидация → хеширование → репозиторий.
- В `BrewMeasurementRoleRules` добавлены `BuildSelectionChangeConsequences` и `BuildSelectionChangeConsequenceCodes` для замены и снятия ролей.

### Раздел 2 — Чистый сервис приборных поправок (`BrewMeasurementCorrectionService`)
- Реализован `IBrewMeasurementCorrectionService` / `BrewMeasurementCorrectionService`, зависящий через DI от `IMeasurementCorrectionCalculator` и `IUnitConversionCalculator`, работающий строго по историческому снимку ревизии:
  - **Ареометр (`Density`, `Hydrometer`):** `CorrectHydrometerReading` → `hydrometer_temp_lyons` `1.0.0`, `SG` (1.050 SG @ 20 °C / 20 °C со смещением −0.002 SG → `1.04800 SG`; отсутствие любой температуры/несовместимая единица смещения → `Unavailable` с настоящим ключом формулы).
  - **Рефрактометр (`Density`, `Refractometer`, только raw `Brix`):**
    - `BeforeAlcohol` → `refractometer_wcf` `1.0.0`, `Brix` (`13.0 / 1.04 = 12.500 Brix`).
    - `AlcoholPresent` → `refractometer_terrill_cubic` `1.0.0`, `SG` (`TerrillCubic`; `12.500 Brix` OG + `6.24 Brix` raw, `WCF 1.04` → `1.01117 SG`). Начальный экстракт берётся строго из текущей выбранной `OG` (3 знака после запятой из калькулятора, передаётся в `OriginalExtractBrix` с `OriginalGravitySg = null` без повторного деления на WCF). При отсутствии OG → `Unavailable` с пустыми ссылками; прямой перевод 7 Brix в FG запрещён.
    - `Unknown` контекст → `Unavailable` с версионированным ключом политики `measurement_correction_unavailable` `1.0.0`.
  - **Объём (`Volume`):** `ConvertVolume` → `unit_conversion_volume` `1.0.0`, `ml` (`21.45 L → 21450.00`, `1 US_fl_oz → 29.57`, `1 US_qt → 946.35`, `5 US_gal → 18927.06`, `0 ml → 0.00`, `0.001 ml → 0.00`).
  - **Прочие виды (`PH`, `Temperature`, неподдерживаемые методы):** `Unavailable` с ключом политики `measurement_correction_unavailable` `1.0.0`.
  - Проверяется переполнение и представимость в `numeric(28,12)` / `numeric(18,6)` до сохранения.

### Раздел 3 — Инфраструктура: выбор, подтверждение, автопересчёт поправок и replay
- `BrewMeasurementWriteRepository` реализует оба интерфейса (`IBrewMeasurementWriteRepository` и `IBrewMeasurementSelectionWriteRepository`) как один scoped сервис в `DependencyInjection.cs` и `PostgresCommandTestServiceCollectionExtensions.cs`. В `AddBrewBotPersistence` добавлены `TryAddSingleton`/`TryAddScoped` для калькуляторов и `IBrewMeasurementCorrectionService` (сохранена автономность `AddBrewBotPersistence` без `AddBrewBotApplication`).
- В `BrewMeasurementWriteRepository.Confirmation.cs` выделен общий `ValidateTrustedConfirmationCoreAsync` для `BrewMeasurementRevise` и `BrewMeasurementSelectionChange` (30-минутное окно, fail-closed `UnavailableBrewMeasurementConfirmationContext`, `SourceMessageId` или 32-байтовый defensive copy `CallbackDigest`, без сохранения дайджеста в JSON-аудите).
- В `BrewMeasurementWriteRepository.Selections.cs`, `BrewMeasurementWriteRepository.Corrections.cs`, `BrewMeasurementWriteRepository.SelectionReplay.cs`, `BrewMeasurementSelectionAuditSnapshots.cs` и `BrewMeasurementWriteRepository.Revisions.cs` реализованы:
  - порядок блокировок `idempotency → replay → Session` (при replay только `idempotency`);
  - первичное `Set` свободной роли без предпросмотра; замена и снятие (`Clear`) с чистым preview (`RollbackCleanAsync`, без `SaveChanges` и потребления ключа) и доверенным 30-минутным подтверждением;
  - автоматическое вычисление поправки при `Set` и подтверждённом `Revise` выбранного наблюдения; автоматический пересчёт выбранной зависимой `FG` (рефрактометр с `AlcoholPresent`) при `Set`, замене, `Clear` и подтверждённом `Revise` (`R1 → R2`) выбранной `OG` с сохранением всех исторических поправок и сбросом `CurrentCalculationId`;
  - явная команда `CorrectAsync` (`BrewMeasurementCorrect`) для любого наблюдения без изменения ролей и без сброса `CurrentCalculationId`;
  - компилируемые PostgreSQL-тесты в `BrewMeasurementSlice8BDatabaseTests.cs` (не запускались).

### Раздел 4 — Документация каталога tools
- Создана карточка `docs/agent-tools/measurements/selection-and-corrections.md` (`brew_measurement_change_selection`, `brew_measurement_correct`), обновлены `docs/agent-tools/measurements/record-and-revise.md` и `docs/agent-tools/README.md`.

---

## 2. Изменённые и созданные файлы

### Изменённые
- `docs/agent-tools/README.md`
- `docs/agent-tools/measurements/record-and-revise.md`
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs`
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Confirmation.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteConfirmationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteLockTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRegistrationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteTransactionTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`

### Созданные
- `docs/agent-tools/measurements/selection-and-corrections.md`
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementCorrectionService.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementSelectionValidation.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Commands/BrewMeasurementSelectionCommands.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Commands/BrewMeasurementSelectionHash.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Commands/IBrewMeasurementSelectionCommands.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/IBrewMeasurementCorrectionService.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/IBrewMeasurementSelectionWriteRepository.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/ChangeBrewMeasurementSelectionCommand.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/CorrectBrewMeasurementCommand.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/PreparedChangeBrewMeasurementSelection.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/PreparedCorrectBrewMeasurement.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementCorrectionInput.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementCorrectionOutcome.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementCorrectionResult.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementSelectionPreview.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementSelectionResult.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementSelectionSnapshot.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementSelectionAuditSnapshots.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Corrections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.SelectionReplay.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Selections.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementCorrectionServiceTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementSelectionCommandsTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementSelectionHashTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementSelectionValidationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteCorrectionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionTransactionTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8BDatabaseTests.cs`
- `docs/superpowers/reports/2026-12-14-brew-measurements-selection-and-corrections-antigravity.md`

---

## 3. Команды проверки, RED → GREEN и результаты

| Этап / Команда | Exit | Время | Результат |
| --- | --- | --- | --- |
| `dotnet restore server/BrewBotApp.slnx --locked-mode` | `0` | — | Up-to-date |
| **Application RED:** `dotnet test .../BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurement" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `18.01s` | Failed: `24`, Passed: `124`, Total: `148` (реальные поведенческие отказы новых тестов; вывод сохранён в `.artifacts/APP-MES-08B/application-red.txt`) |
| **Application GREEN:** тот же фильтр | `0` | `15.00s` | Passed: `148`, Failed: `0`, Skipped: `0` |
| **Infrastructure RED:** `dotnet test .../BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `30.41s` | Failed: `6`, Passed: `28`, Total: `34` (реальные поведенческие отказы всех 6 новых 8B-тестов; вывод сохранён в `.artifacts/APP-MES-08B/infrastructure-red.txt`) |
| **Infrastructure GREEN:** тот же фильтр | `0` | `30.66s` | Passed: `34`, Failed: `0`, Skipped: `0` |
| Финальные style gates: `dotnet tool restore`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check` | `0` | `~6s` | `Formatted/Checked 1444 files`, без ошибок |
| Финальная сборка: `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` | `0` | `6.76s` | `0 Warning(s), 0 Error(s)` (включая `BrewBotApp.Postgres.IntegrationTests`) |
| Параллельно (`--no-build`): `BrewBotApp.Application.Tests` | `0` | `3.38s` | Passed: `1041`, Failed: `0`, Skipped: `0` |
| Параллельно (`--no-build`): `BrewBotApp.Infrastructure.Tests` | `0` | `125.82s` | Passed: `2365`, Failed: `0`, Skipped: `0` |
| Параллельно (`--no-build`): `BrewBotApp.BrewingCalculations.Tests` | `0` | `2.54s` | Passed: `188`, Failed: `0`, Skipped: `0` |
| Проверка JSON-примеров в карточках (`selection-and-corrections.md`, `record-and-revise.md`) | `0` | — | `2 + 2` JSON blocks valid |

---

## 4. Ограничения, пропущенные проверки и очистка

- **Интеграционные тесты PostgreSQL / GET:** не запускались согласно политике целевых интеграционных проверок и плану (`GET` и схема БД не изменялись; `BrewBotApp.Postgres.IntegrationTests` проверены компиляцией в Release).
- **Сохранённые временные артефакты (для приёмки Codex):**
  - `.artifacts/APP-MES-08B/application-red.txt` (`59936` bytes) — вывод Application RED-прогона (сохраняется до независимой приёмки Codex по требованию плана).
  - `.artifacts/APP-MES-08B/infrastructure-red.txt` (`14662` bytes) — вывод Infrastructure RED-прогона (сохраняется до независимой приёмки Codex по требованию плана).
- **Очистка:** прочих временных файлов не создавалось; ошибок очистки нет; чужие неотслеживаемые файлы не затрагивались.
