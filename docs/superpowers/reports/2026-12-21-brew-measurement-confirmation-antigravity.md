# APP-MES-08C-CONFIRM — Отчёт Antigravity/Gemini

- **Задача:** `APP-MES-08C-CONFIRM` (mailbox `#348` → `RUNNING #349`)
- **Сессия:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Ветка / HEAD:** `feat/application` @ `2ea129b38c04e8a25fe830ad34e78b3c3ff98fb9`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-21-brew-measurement-confirmation.md`
- **Исполнитель:** Antigravity/Gemini (файловый режим)
- **Логические процессоры (CPU):** `16` (`[Environment]::ProcessorCount`)

---

## 1. Изменённые и добавленные файлы (строго allowlist)

### Application (`server/src/BrewBotApp.Application/BrewMeasurements/`)
1. `Models/Commands/BrewMeasurementRevisionDependency.cs` (новый файл):
   - `BrewMeasurementSelectedRoleState(Role, SelectionId, SelectionConcurrencyVersion)` и `BrewMeasurementDependencyBinding(DependencyKind, Role, SelectionId, SelectionConcurrencyVersion, MeasurementId, MeasurementConcurrencyVersion, RevisionId, RevisionNumber, Method, FermentationContext)` с явным различением `None` / `Missing` / `Selected`.
2. `Commands/BrewMeasurementRequestHash.cs`:
   - `ComputeRevisePreviewHash` повышен до `BrewMeasurementRevisePreview:v3` с привязкой к `sortedRoleStates` и `BrewMeasurementDependencyBinding` в детерминированном порядке.
   - `ComputeRecordHash` (`BrewMeasurementRecord:v1`) и `ComputeReviseHash` (`BrewMeasurementRevise:v1`) сохранены без изменений (совместимость со старыми replay 8A).
3. `BrewMeasurementRoleRules.cs`:
   - `BuildRevisionConsequences`/`BuildRevisionConsequenceCodes` и `BuildSelectionChangeConsequences`/`BuildSelectionChangeConsequenceCodes` отражают фактические последствия по `OG`/`FG` и методу замера: `OG` влияет на `ABV` (без ложных утверждений об `IBU`/эффективности); пересчёт зависимой `FG` обещан только при фактически выбранной зависимой `FG` рефрактометра с `AlcoholPresent`; учтены независимая `FG`, отсутствие `OG`/`FG`, уход от зависимости и снятие `OG`.

### Infrastructure (`server/src/BrewBotApp.Infrastructure/Repositories/`)
1. `BrewMeasurementWriteRepository.Projections.cs`:
   - Добавлены узкие `AsNoTracking`-проекции `BuildTargetSelectionStatesQueryable` и `BuildRoleSelectionStateQueryable` (`OwnedSelectionStateProjection`).
2. `BrewMeasurementWriteRepository.Revisions.cs`:
   - До preview и повторно до проверки подтверждения загружает `OwnedSelectionStateProjection` цели, проверяет совместимость текущего снимка (`InvalidData(Selections)`) и предложенного (`Conflict(Selections)`), однократно разрешает фактическую зависимость `OG → FG` или зависимой `FG → OG` (`InvalidData(Selections)` на сломанной/чужой/void зависимости уже вместо preview; для объёмов и независимой `FG` `OG` не читается).
   - Удалено повторное позднее чтение `BrewMeasurementSelectionRow`; одни и те же проверенные проекции используются для последствий, `BrewMeasurementRevisePreview:v3` и реальных поправок (при уходе от зависимости старая `OG` не передаётся).
   - Сохранены `BeginCleanMeasurementTransactionAsync`, адресное отсоединение чистых объектов и `RollbackCleanAsync` для replay.
3. `BrewMeasurementWriteRepository.Selections.cs`:
   - В `BuildSelectionChangeConsequences`/`BuildSelectionChangeConsequenceCodes` передаются фактические флаги зависимости `OG`/`FG`.
   - Сохранена привязка `BrewMeasurementSelectionPreview:v2`; момент `now` берётся после всех чтений зависимостей и после чтения доверенного сообщения.
4. `BrewMeasurementWriteRepository.Confirmation.cs`:
   - В `ValidateTrustedConfirmationCoreAsync` серверное время `nowUtc = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow())` считывается **после** `await` чтения `ConversationMessageRow` (`SourceMessageId`).
   - Возвращает `VerifiedMeasurementConfirmation.VerifiedAtUtc = nowUtc`, которым датируются операция, поправки, аудит, событие и `CommittedAt` (без замены `ConfirmedAtUtc`). Субмикросекундное подтверждение (`Ticks % 10 != 0`) отклоняется с `Conflict(ConfirmedPreviewHash)` без округления.

### Тесты и карточки
1. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementRequestHashTests.cs` — проверки отсутствия ложных утверждений об `IBU`/эффективности для `OG` и проверки `BrewMeasurementRevisePreview:v3` (`Selected` / `Missing` / `None`, версии назначения, метод зависимости).
2. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteDependencyTests.cs` (новый файл) — RED→GREEN проверки: инвалидация `OG → FG` и зависимой `FG → OG` без роста версии сессии, изменение версии назначения цели/зависимости, `InvalidData(Selections)` на несовместимой существующей роли и сломанной/чужой зависимости уже на preview, сдвиг часов при чтении `SourceMessage` с `29:59.999999` до `30:00` (`Conflict(ConfirmedPreviewHash)` для обеих команд, 0 записей), успех за `1 мкс` до срока при субмикросекундных серверных часах с датировкой моментом после чтения.
3. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRepositoryTests.cs` — **объяснение корректировки существующего теста (строки 305–312):** прежний тест `ReviseAsync_selected_OG_...` ожидал упоминание `refractometer` в `Consequences` при отсутствии выбранной `FG`. Ожидание заменено на точное отрицательное (`DoesNotContain("refractometer" / "IBU" / "efficiency")` + `Contains("ABV")`), а положительная проверка упоминания `refractometer FG` при реально выбранной зависимой `FG` добавлена в `BrewMeasurementWriteDependencyTests`.
4. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs` — добавлены Npgsql `ToQueryString()` доказательства для `BuildTargetSelectionStatesQueryable` и `BuildRoleSelectionStateQueryable` без открытия соединения.
5. `docs/agent-tools/measurements/record-and-revise.md` и `docs/agent-tools/measurements/selection-and-corrections.md` — обновлены описание `BrewMeasurementRevisePreview:v3`, точные последствия `OG`/`FG`, проверка срока после чтения зависимостей и сообщения, а также контракт поставщика свидетельства (UTC `1 мкс` / кратно `10` тикам, отбрасывание `100 нс` до передачи, отказ без округления на субмикросекундном подтверждении). Статус будущих карточек без runtime-адаптера и без создания `ActualResult` сохранён.
6. `docs/superpowers/reports/2026-12-21-brew-measurement-confirmation-antigravity.md` — настоящий отчёт.

Посторонние файлы (план, `.artifacts/codex-8c-replay/`, DTO, схема, DI, GET, формулы, Git-индекс) не изменялись.

---

## 2. Граница согласия

- `BrewMeasurementRevisePreview:v3` привязан к ролям цели (`Role`, `SelectionId`, `SelectionConcurrencyVersion`) и к фактической зависимости (`DependencyKind ∈ {None, Missing, Selected}`, `Role`, `SelectionId`, `SelectionConcurrencyVersion`, `MeasurementId`, `MeasurementConcurrencyVersion`, `RevisionId`, `RevisionNumber`, `Method`, `FermentationContext`).
- Поставщик доверенного свидетельства обязан передавать `IssuedAtUtc`, `ExpiresAtUtc`, `ConfirmedAtUtc` в UTC с точностью `1 мкс` (`Ticks % 10 == 0`), отбрасывая остаток `100 нс` до передачи; сервер не округляет некорректное свидетельство.
- Проверка `IssuedAtUtc <= ConfirmedAtUtc <= now < ExpiresAtUtc` (`ExpiresAtUtc == IssuedAtUtc + 30 min`) выполняется по серверному `TimeProvider` UTC (усечённому до `1 мкс`) **после** последнего `await` чтения зависимостей и доверенного `ConversationMessageRow`; тем же `now` датируется запись, `ConfirmedAtUtc` сохраняется неизменным.

---

## 3. Доказательства RED → GREEN и полные проверки

Настройки параллельности: `CPU=16`, сборка `-m`, тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `Infrastructure.Tests` и `Application.Tests` выполнены **одновременно** поверх одной финальной Release-сборки.

| Шаг | Команда | Exit | Время | Результат / TRX |
| --- | --- | ---: | ---: | --- |
| Restore | `dotnet restore server/BrewBotApp.slnx --locked-mode` | 0 | 1.46s | OK (`restore.stdout.log`) |
| Narrow Infra RED | `dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-CONFIRM -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | 20.03s | `49 executed / 45 passed / 4 failed / 0 skipped` (`red.trx`) |
| Narrow App RED | `dotnet test $app -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementRequestHash" --logger "trx;LogFileName=red-app.trx" --results-directory .artifacts/APP-MES-08C-CONFIRM -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | 5.12s | `3 executed / 2 passed / 1 failed / 0 skipped` (`red-app.trx`) |
| Narrow Infra GREEN | та же команда с `LogFileName=green.trx` | 0 | 18.97s | **PASS** `49 executed / 49 passed / 0 failed / 0 skipped` (`green.trx`) |
| Narrow App GREEN | та же команда с `LogFileName=green-app.trx` | 0 | 5.06s | **PASS** `4 executed / 4 passed / 0 failed / 0 skipped` (`green-app.trx`) |
| Tool restore | `dotnet tool restore` | 0 | 0.67s | OK |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 30.03s | OK |
| CSharpier | `dotnet csharpier format .` | 0 | 1.31s | OK |
| Code style | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 36.05s | OK |
| Diff check | `git diff --check` | 0 | 0.08s | OK |
| Release build | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 5.50s | OK (одна финальная сборка) |
| Full Infra Tests (concurrent) | `dotnet test $infra -c Release -f net10.0 --no-build --logger "trx;LogFileName=infra.trx" --results-directory .artifacts/APP-MES-08C-CONFIRM -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 157.99s | **PASS** `2785 executed / 2785 passed / 0 failed / 0 skipped` (`infra.trx`) |
| Full App Tests (concurrent) | `dotnet test $app -c Release -f net10.0 --no-build --logger "trx;LogFileName=app.trx" --results-directory .artifacts/APP-MES-08C-CONFIRM -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.60s | **PASS** `1103 executed / 1103 passed / 0 failed / 0 skipped` (`app.trx`), wall `157.99s` |

---

## 4. Разграничение проверок без сервера, ограничения и очистка

- **SQL-трансляция vs реальное исполнение:** `BrewMeasurementWriteSqlTranslationTests` подтверждает Npgsql-трансляцию новых проекций (`BuildTargetSelectionStatesQueryable`, `BuildRoleSelectionStateQueryable`) через `ToQueryString` без подключения к БД; поведенческие тесты выполнены в памяти; живая БД и интеграционные тесты **не запускались** по политике `docs/decisions/2026-10-11-targeted-integration-tests.md`.
- **Context7 MCP:** внешние запросы не потребовались — использовались существующие контракты репозитория и стандартные API EF Core / .NET 10.
- **Очистка и сохранённые свидетельства:** лишние временные файлы отсутствуют; все логи и TRX (`red.trx`, `red-app.trx`, `green.trx`, `green-app.trx`, `infra.trx`, `app.trx`, `*.stdout.log`, `*.stderr.log`) сохранены в `.artifacts/APP-MES-08C-CONFIRM/` до независимой приёмки Codex. Ошибок очистки нет.
- **Подтверждение остановки:** все команды и записи задачи полностью остановлены до публикации `RESULT`.
