# APP-MES-08A-INPUT — Отчёт реализации (Antigravity / Gemini)

- **Task ID:** `APP-MES-08A-INPUT` (round 0, resumed at `sequence 260` after PAUSED `sequence 259`)
- **Worktree:** `D:\Projects\brewbotappfromscratch`
- **Branch / HEAD:** `feat/application` at `9ce6e3405665672848cff2a985eaafdfbebf45c1`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-14-brew-measurements-input-consistency.md`
- **CPU / Concurrency:** `16` logical processors; single Release build with bare `-m --no-restore`; parallel `--no-build` tests with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Confirmation of stop:** All task commands and writes have stopped prior to publishing `RESULT`. No `git add`, `git commit`, or `git push` was performed.

---

## 1. Выполненные изменения

### Раздел 1 — Полная 13-польная замена наблюдения и границы валидации
- Добавлен positional record `BrewObservationReplacement` (без default-значений ни у одного параметра; все 13 ключей отмечены `[property: JsonRequired]`; `RawUnit`, `Method`, `ObservedTimeZone` обязательны и non-nullable; nullable-поля допускают явный `null`, но пропуск ключа вызывает `JsonException`).
- На `BrewObservationInput` добавлены `[property: JsonRequired]` на `Kind`, `RawValue` и `ObservedOn` (пропуск `rawValue` на входе `Record` вызывает `JsonException` и не превращается в `0m`; явный `0` допустим).
- `ReviseBrewMeasurementCommand.Observation` переведён на `BrewObservationReplacement` без публичных перегрузок и без implicit conversion.
- В `BrewMeasurementWriteValidation` и `BrewMeasurementRequestHash` сохранено общее внутреннее отображение и прежний алгоритм `BrewMeasurementRevise:v1` (обратная совместимость хешей и чтения аудита 8A).
- Добавлены/расширены тесты в `BrewMeasurementReplacementTests.cs`, `BrewMeasurementValidationTests.cs`, `BrewMeasurementRequestHashTests.cs`, `BrewMeasurementCommandsTests.cs` и `BrewMeasurementWriteRepositoryTests.cs`:
  - пропуск каждого из 13 ключей в `Revise` и каждого из 3 обязательных ключей в `Record` → `JsonException`;
  - явный `null` для nullable-полей, отказ Application при пустых обязательных значениях;
  - границы `numeric(28,12)` (`9999999999999999.999999999999` vs `10000000000000000`) и `numeric(18,6)` (`999999999999.999999` vs `1000000000000`);
  - эквивалентность хвостовых нулей и моментов `2026-12-13T22:30:00.123456Z` / `2026-12-14T01:30:00.123456+03:00` в `Europe/Minsk` (14 декабря), отказ `.1234561`;
  - полная матрица `FG` (`Fermentation`/`Packaging` × `AlcoholPresent`/`BeforeAlcohol`/`Unknown`);
  - сохранение исторического снимка прибора и всех полей при правке только `RawValue` после переименования/перенастройки прибора, и очистка только полей прибора при явном `DeviceId = null`.

### Раздел 2 — Согласованный снимок и порядок блокировок
- В `BrewMeasurementWriteRepository.cs` и `BrewMeasurementWriteRepository.Revisions.cs` реализован единый порядок блокировок внутри транзакции:
  `idempotency` → проверка replay → (при необходимости) `AccountWriteLocks.AcquireOwnerAccountLockAsync` → (при необходимости) `EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync` → `BrewSessionWriteLocks.AcquireOwnerSessionLockAsync`.
- `RecordAsync` берёт `Account` при использовании настроек зоны, единицы или метода, и `Equipment` при явном `DeviceId` либо `Density` без `Method` и `DeviceId`. Полностью явный `Record` без прибора берёт только `idempotency → Session`.
- `ReviseAsync` не подставляет defaults, берёт `Equipment` при указанном `DeviceId` до `Session` (даже если `DeviceId` не изменился, не перечитывая калибровку). При replay берётся только `idempotency`.
- В `BrewMeasurementWriteReplayTests.cs` обновлена проверка порядка блокировок при чтении зоны из настроек (3 ключа: `idempotency → Account → Session`, при replay только `idempotency`) в соответствии с пунктом 3 ревью.
- В `BrewMeasurementWriteLockTests.cs` проверены все комбинации ключей (контрольные SHA-256 big-endian), сохранение исторического снимка и обнаружение смены калибровки нового прибора после preview (`Conflict(ConfirmedPreviewHash)` без записи, затем свежий preview с новой калибровкой).
- В `BrewMeasurementSlice8ADatabaseTests.cs` добавлены компилируемые конкурентные PostgreSQL-тесты с двумя контекстами и управляемой синхронизацией (`Barrier` / `TaskCompletionSource`, без произвольных пауз): одновременное изменение настроек/калибровки с записью и две конкурирующие идентичные команды с одним ключом. Тесты не запускались.

### Раздел 3 — Доверенное 30-минутное подтверждение выбранной правки
- Добавлены `IBrewMeasurementConfirmationContext`, `BrewMeasurementConfirmation`, `UnavailableBrewMeasurementConfirmationContext` (зарегистрирован через `TryAddScoped` в `DependencyInjection.cs`; fail-closed по умолчанию).
- В `BrewMeasurementChangePreview` добавлены `IssuedAtUtc` и `ExpiresAtUtc` (UTC до микросекунд, ровно `+30 минут`); `BrewMeasurementRoleRules.BuildRevisionConsequenceCodes` и `BrewMeasurementRequestHash.ComputeRevisePreviewHash` (`BrewMeasurementRevisePreview:v2`) включают однозначные коды последствий, `IssuedAtUtc` и `ExpiresAtUtc`.
- В `BrewMeasurementWriteRepository.Confirmation.cs` и `BrewMeasurementWriteRepository.Projections.cs` реализована проверка доверенного подтверждения под блокировками:
  - отсутствие контекста / неверный `UserId` / отсутствие или одновременное наличие обоих свидетельств / `CallbackDigest.Length != 32` / чужое, не-`User`, не-`Text|VoiceTranscript` или противоречащее `BrewSessionId` сообщение → `PermissionDenied` без записей;
  - несовпадение `OperationKind`, `IdempotencyKey`, `BrewSessionId`, `MeasurementId`, `PreviewHash`, нарушение границ `IssuedAtUtc <= ConfirmedAtUtc <= now < ExpiresAtUtc` или срока ровно 30 минут (без переполнения), пересчёт хеша по `IssuedAtUtc`/`ExpiresAtUtc` из доверенного контекста → `Conflict(ConfirmedPreviewHash)`;
  - в `DomainOperationRow` переносятся `ConfirmedAt`, `ConfirmedPreviewHash` и ровно одно из `ConfirmationSourceMessageId` / defensive copy `ConfirmationCallbackDigest`; в JSON-аудит и tool-результаты токены/дайджесты не попадают; для обычной записи поля остаются `null`.
  - доступ проверяется до replay, committed replay возвращается до проверки свежести согласия.
- Обновлены `BrewMeasurementWriteConfirmationTests.cs`, `BrewMeasurementWriteRegistrationTests.cs`, `BrewMeasurementWriteSqlTranslationTests.cs`, `BrewMeasurementWriteTransactionTests.cs`, `PostgresCommandTestServiceCollectionExtensions.cs`, `BrewMeasurementSlice8ADatabaseTests.cs` и добавлен `TestBrewMeasurementConfirmationContext.cs`.
- Обновлены `docs/agent-tools/measurements/record-and-revise.md` (пример `Revise` со всеми 13 ключами, пояснение nullable и запрета пропуска, граница доверия и 30-минутный срок) и `docs/agent-tools/README.md`.

---

## 2. Изменённые и созданные файлы

### Изменённые
- `docs/agent-tools/README.md`
- `docs/agent-tools/measurements/record-and-revise.md`
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementWriteValidation.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Commands/BrewMeasurementRequestHash.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/BrewObservationInput.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/ReviseBrewMeasurementCommand.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementChangePreview.cs`
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Projections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementCommandsTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementRequestHashTests.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementValidationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRegistrationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteReplayTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteTransactionTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8ADatabaseTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`

### Созданные
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementConfirmation.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/IBrewMeasurementConfirmationContext.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Commands/BrewObservationReplacement.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/UnavailableBrewMeasurementConfirmationContext.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Confirmation.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementReplacementTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteConfirmationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteLockTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TestBrewMeasurementConfirmationContext.cs`
- `docs/superpowers/reports/2026-12-14-brew-measurements-input-consistency-antigravity.md`

---

## 3. Команды проверки и результаты

| Команда / Этап | Exit | Время | Результат |
| --- | --- | --- | --- |
| `dotnet restore server/BrewBotApp.slnx --locked-mode` | `0` | — | Все проекты up-to-date |
| `dotnet test .../BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurement" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `15.43s` | Passed: `122`, Failed: `0`, Skipped: `0` |
| `dotnet test .../BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `33.42s` | Passed: `28`, Failed: `0`, Skipped: `0` |
| `dotnet tool restore` | `0` | — | `dotnet-ef 10.0.12`, `csharpier 1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | — | Успешно |
| `dotnet csharpier format .` | `0` | `1.02s` | `Formatted 1414 files in 1021ms` |
| `./scripts/check-code-style.ps1` | `0` | `4.62s` | `Checked 1414 files in 4621ms` |
| `git diff --check` | `0` | — | Без замечаний по пробелам/конфликтам |
| `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` | `0` | `22.48s` | `0 Warning(s), 0 Error(s)` (включая `BrewBotApp.Postgres.IntegrationTests`) |
| Параллельно (`--no-build`): `BrewBotApp.Application.Tests` | `0` | `3.83s` | Passed: `1015`, Failed: `0`, Skipped: `0` |
| Параллельно (`--no-build`): `BrewBotApp.Infrastructure.Tests` | `0` | `114.34s` | Passed: `2359`, Failed: `0`, Skipped: `0` |
| Параллельно (`--no-build`): `BrewBotApp.BrewingCalculations.Tests` | `0` | `3.15s` | Passed: `188`, Failed: `0`, Skipped: `0` |
| Проверка JSON-примеров в `docs/agent-tools/measurements/record-and-revise.md` | `0` | — | `JsonBlocks=2`, `JsonValid=True` |

---

## 4. Ограничения, пропущенные проверки и очистка

- **RED до паузы:** три RED-тестовых файла (`BrewMeasurementReplacementTests.cs`, `BrewMeasurementWriteLockTests.cs`, `BrewMeasurementWriteConfirmationTests.cs`) и правки слоя `Application` были выполнены до паузы (`PAUSED sequence 259`); вывод исходного RED-прогона до паузы не сохранялся в `.artifacts/APP-MES-08A-INPUT/`. При возобновлении (`sequence 260`) незакоммиченные изменения сохранены без отката и доведены до полного GREEN по всем 3 разделам.
- **Интеграционные тесты PostgreSQL / GET:** не запускались согласно политике целевых интеграционных проверок и плану (`GET` и схема БД не менялись; `BrewBotApp.Postgres.IntegrationTests` проверены компиляцией в Release).
- **Очистка артефактов:** временные файлы в `.artifacts/APP-MES-08A-INPUT/` не создавались (`Test-Path .artifacts/APP-MES-08A-INPUT == False`). Ошибок очистки нет. Чужие неотслеживаемые файлы (`ExternalReview/`, `Label.jpg`, `transcriber/` и др.) не изменялись.
