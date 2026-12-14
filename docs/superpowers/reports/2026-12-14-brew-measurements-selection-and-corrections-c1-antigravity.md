# APP-MES-08B-C1 — Отчёт исправлений round 1 (Antigravity / Gemini)

- **Task ID:** `APP-MES-08B-C1` (round 1, claimed at `sequence 268`)
- **Worktree:** `D:\Projects\brewbotappfromscratch`
- **Branch / HEAD:** `feat/application` at `69e27540cb8b733ed305ebdf5b7e0c70426c5b8b`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-14-brew-measurements-selection-and-corrections-c1.md`
- **CPU / Concurrency:** `16` logical processors; single Release build with bare `-m --no-restore`; parallel `--no-build` tests with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Confirmation of stop:** All task commands and writes have stopped prior to publishing `RESULT`. Original round-0 report and `.artifacts/APP-MES-08B/` RED logs were kept untouched. No `git add`, `git commit`, or `git push` was performed.

---

## 1. Исправления по пунктам 1–5 плана C1

1. **Целостность зависимых выборов и пакетная узкая проекция:**
   - В `BrewMeasurementWriteRepository.Projections.cs` добавлена пакетная узкая проекция `BuildOwnedMeasurementCurrentRevisionBatchQueryable` (`OwnedMeasurementCurrentRevisionProjection`) с точным join по `{ UserId, BrewSessionId, MeasurementId, CurrentRevisionId }` и отбором только нужных колонок (без лишних полей вроде `notes`).
   - В `BrewMeasurementWriteRepository.Corrections.cs`, `Selections.cs` и `Revisions.cs` добавлена единая проверка `LoadValidatedSelectedProjectionsAsync` для всех загружаемых выбранных ролей (`OG`, `FG`, прежний выбор): отсутствие роли допустимо (`null`), но битая связь, чужой владелец/сессия, `IsVoid = true` или несовместимость по `BrewMeasurementRoleRules.IsCompatible` немедленно возвращают `InvalidData(Selections)` до записи. `OG` не читается для объёма или независимых поправок.
   - В `BrewMeasurementWriteSqlTranslationTests.cs` добавлена проверка генерации SQL `BuildOwnedMeasurementCurrentRevisionBatchQueryable` через Npgsql `ToQueryString()`.

2. **Связывание зависимой FG-ревизии и ID/версий выбора в `ComputeSelectionPreviewHash`:**
   - В `BrewMeasurementSelectionHash.cs` (`BrewMeasurementSelectionPreview:v2`), `BrewMeasurementWriteRepository.Selections.cs` и `Confirmation.cs` хеш предпросмотра теперь связывает `currentSelectionId`, версии целевого и прежнего наблюдений, а при изменении/снятии `OG` также ID и версии строки выбора, наблюдения и ревизии зависимой `FG` (загружаются до preview и заново под блокировкой при подтверждении). Формат хеша запроса и replay 8A не менялись.
   - Добавлен тест смены ревизии зависимой `FG` между preview и подтверждением замены `OG` при неизменной версии сессии → `Conflict(ConfirmedPreviewHash)`.

3. **Строгая семантическая проверка replay в `BrewMeasurementSelectionAuditSnapshots` и `SelectionReplay`:**
   - Проверяется отсутствие пустых GUID и дубликатов `CorrectionId`, допустимость `State ∈ {"Calculated", "Unavailable"}`, согласованность `CorrectedValue`/`CorrectedUnit`/`UnavailableReason` и `OriginalExtractRevisionId`/`OriginalExtractBrix`.
   - `Correct` требует ровно 1 поправку цели; `Set` требует non-null `CurrentSelection` с целевыми ID, согласованность `PreviousSelection` с `WasConfirmed`, ровно 1 поправку цели (и при `OG` опционально 1 зависимую поправку с `OriginalExtractRevisionId == targetRevisionId`); `Clear` требует `WasConfirmed = true`, `CurrentSelection = null`, `PreviousSelection` цели, отсутствие поправки цели (и при `OG` опционально 1 зависимую поправку без ссылок на `OG`).
   - Подмена вложенных полей (`corrections=[]`, `currentSelection=null`, чужой `measurementRevisionId`) возвращает `InvalidData(IdempotencyKey)` без повторных записей.

4. **Смещение у объёма и устранение дублирующих регистраций DI:**
   - В `BrewMeasurementCorrectionService.ComputeVolumeCorrection` при наличии `InstrumentOffset` или `InstrumentOffsetUnit` возвращается `Unavailable` (`unit_conversion_volume` `1.0.0`, `UnsupportedVolumeInstrumentOffset`).
   - В `DependencyInjection.cs` удалены дублирующие регистрации `IMeasurementCorrectionCalculator`, `IUnitConversionCalculator` и `IBrewMeasurementCorrectionService` внутри `AddBrewBotApplication`, при сохранении автономности обеих точек (`AddBrewBotApplication` и `AddBrewBotPersistence`).

5. **Расширенные проверки и компилируемые PostgreSQL-тесты 8B:**
   - В `BrewMeasurementWriteSelectionTests.cs` и `BrewMeasurementWriteCorrectionTests.cs` добавлены тесты замены `OG` при зависимой и независимой `FG` (гидрометр), отказов при неверной стадии объёма/FG `Unknown`, stale версии/ревизии, void, архива, `Cancelled`, разрешения `Completed`, переполнения версии (`long.MaxValue`), 30-минутного истечения и replay после истечения.
   - В `BrewMeasurementSlice8BDatabaseTests.cs` добавлены компилируемые сценарии замены/снятия `OG` с preview и подтверждением, cross-owner изоляции на реальных ID, гонки с `Barrier(timeout 10s)` и проверки атомарности/rollback через свежий `DbContext` (тесты не запускались).

---

## 2. Команды проверки, C1 RED → GREEN и результаты

| Этап / Команда | Exit | Время | Результат |
| --- | --- | --- | --- |
| **Application C1 RED:** `dotnet test .../BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurement" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `6.34s` | Failed: `1`, Passed: `148`, Total: `149` (`Volume_with_incompatible_instrument_offset_returns_Unavailable_with_reason`: Expected `"Unavailable"`, Actual `"Calculated"`; вывод сохранён в `.artifacts/APP-MES-08B-C1/application-red.txt`) |
| **Infrastructure C1 RED:** `dotnet test .../BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `14.58s` | Failed: `3`, Passed: `33`, Total: `36` (зависимая `FG` после preview, подмена аудита `currentSelection=null`, void/несовместимая зависимая `OG`; вывод сохранён в `.artifacts/APP-MES-08B-C1/infrastructure-red.txt`) |
| **Application C1 GREEN** | `0` | `7.75s` | Passed: `149`, Failed: `0`, Skipped: `0` |
| **Infrastructure C1 GREEN** | `0` | `19.60s` | Passed: `38`, Failed: `0`, Skipped: `0` |
| Style gates: `dotnet tool restore`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check` | `0` | `~6s` | `Formatted/Checked 1444 files`, без замечаний |
| Финальная сборка: `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` | `0` | `7.60s` | `0 Warning(s), 0 Error(s)` (включая `BrewBotApp.Postgres.IntegrationTests`) |
| Параллельно (`--no-build`): `BrewBotApp.Application.Tests` | `0` | `3.36s` | Passed: `1042`, Failed: `0`, Skipped: `0` |
| Параллельно (`--no-build`): `BrewBotApp.Infrastructure.Tests` | `0` | `118.38s` | Passed: `2369`, Failed: `0`, Skipped: `0` |
| Параллельно (`--no-build`): `BrewBotApp.BrewingCalculations.Tests` | `0` | `2.56s` | Passed: `188`, Failed: `0`, Skipped: `0` |

---

## 3. Ограничения, сохранённые артефакты и очистка

- **Интеграционные тесты PostgreSQL / GET:** не запускались по политике целевых интеграционных проверок (`BrewBotApp.Postgres.IntegrationTests` проверены компиляцией в Release).
- **Сохранённые RED-артефакты (до независимой приёмки Codex):**
  - `.artifacts/APP-MES-08B/application-red.txt`, `.artifacts/APP-MES-08B/infrastructure-red.txt` (сохранены без изменений).
  - `.artifacts/APP-MES-08B-C1/application-red.txt`, `.artifacts/APP-MES-08B-C1/infrastructure-red.txt` (сохранены для приёмки C1).
- **Очистка:** лишних временных файлов нет; ошибок очистки нет; карточки инструментов сверены и соответствуют контрактам.
