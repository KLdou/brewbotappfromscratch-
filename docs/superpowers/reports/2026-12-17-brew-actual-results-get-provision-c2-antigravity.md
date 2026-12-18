# APP-MES-08C-GET-PROVISION-C2 — Отчёт исполнения (Antigravity / Gemini)

## 1. Метаданные задания

- **Task ID:** `APP-MES-08C-GET-PROVISION-C2` (Correction round 2 of 3)
- **Session ID:** `86dd064f-5395-455a-bdc4-83aee2b08ca8` (`antigravity/file`)
- **Worktree:** `D:\Projects\brewbotappfromscratch`
- **Branch:** `feat/application`
- **HEAD:** `5e3dd14c6e36a69d72ae4b1bbe6ac00e77a8f68c` (без staging, commit, push, merge)
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-17-brew-actual-results-get-provision-c2.md`
- **Original Contract:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-16-brew-actual-results-get-provision.md`
- **Environment:** Windows, 16 logical processors (`[Environment]::ProcessorCount = 16`), .NET SDK 10.0.401, Npgsql 10.0.3, xUnit 2.9.3
- **Context7 MCP note:** Context7 MCP tool is not exposed in this session's toolset; exception hierarchy (`NpgsqlException`, `PostgresException`, `SocketException`, `TimeoutException`, `EndOfStreamException`, `OperationCanceledException`, `AuthenticationException`) was verified directly against the pinned .NET 10 / Npgsql 10.0.3 assemblies compiled in the repository.

## 2. Изменённые файлы (строго в пределах allowlist C2)

Все незакоммиченные изменения предыдущих шагов сохранены без сброса. В рамках C2 изменены только следующие разрешённые файлы:

1. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetSelection.cs`
   - В `ValidateReaderFileAsync` добавлены проверки путей/reparse points (`ValidateAll`) и сравнение SHA-256 байтов файла до чтения, после чтения настроек и **после живой валидации `reader.ValidateAsync`** (`SettingsFileChangedDuringValidation`).
   - В `ActivateAsync` и `RollbackAsync` (включая идемпотентные повторы) добавлены проверки неизменности путей и байтов A, B и R после финальной проверки и до очистки маркера/возврата успеха. При внешней подмене A во время финальной проверки (`verify-a`) конфликт обнаруживается даже при положительном ответе reader, чужие байты A сохраняются без перезаписи, фиксируется `PhaseActivateRestoreFailed` / `PhaseRollbackRestoreFailed` и выбрасывается `ActiveModifiedExternally`. При потере/изменении R или B во время финальной проверки возвращается отказ (`BackupChangedDuringVerification` / `TargetChangedDuringVerification`) без очистки маркера. Восстановление собственных байтов A при сбое/отмене сохранено с `CancellationToken.None` и повторной проверкой `ValidateAll`.
   - В `RollbackAsync` (`IsAvailabilityFailure`) исправлена классификация недоступности B: выполнен обход всего графа исключений (`InnerException` и `AggregateException.InnerExceptions`). Любое `PostgresException` (включая SQLSTATE `42501`, `28P01`, `42P01`), `OperationCanceledException`, `ActualResultGetOperationException`, `AuthenticationException`, `UnauthorizedAccessException` — на верхнем уровне или вложенное — **всегда блокирует** замену A и пробрасывает `ActualResultGetOperationException` (`LiveValidationFailed` с извлечённым SQLSTATE). Голые `NpgsqlException` и `IOException` без реальной транспортной причины больше не считаются доказательством недоступности. Недоступность признаётся только при наличии транспортной причины (`SocketException`, `TimeoutException`, либо `EndOfStreamException` в контексте `NpgsqlException`) при отсутствии блокирующих исключений.
2. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetRecovery.cs`
   - В `HasMatchingSelectionRecoveryFiles` усилена проверка согласованности маркера:
     - `OldGeneration != NewGeneration` и `TargetBSha256 != BackupRSha256`;
     - для фаз активации `SourceASha256 == BackupRSha256`, для фаз возврата `SourceASha256 == TargetBSha256` (отвергается подмена `SourceASha256` нулями или чужим хешем);
     - точное соответствие фактического A фазе: `ActivateBackupSaved` требует `A == R`; `ActivateReplacingA` допускает `A == R` или `A == B`; `ActivateVerifyingA` требует `A == B`; `RollbackReplacingA` допускает `A == B` или `A == R`; `RollbackVerifyingA` требует `A == R`;
     - проверка распарсенных поколений для R (`OldGeneration`), B (`NewGeneration`) и A (соответствующее поколение).
     - При любом расхождении выбрасывается `UnresolvedRecoveryState`, маркер и файлы A/B/R сохраняются нетронутыми.
3. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetCommands.cs`
   - В `ExecutePrepareAsync` (для валидации A, повторного использования существующего B и верификации нового опубликованного B) добавлены проверки `ValidateAll`, сравнение SHA-256 байтов A и B до и после чтения, после живой проверки и перед очисткой маркера/возвратом успеха (`TargetSettingsChangedDuringPrepare`, `ActiveSettingsChangedDuringPrepare`), а также проверка неизменности/отсутствия конфликта R (`EnsureBackupConsistentDuringPrepare`).
4. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md`
   - Документированы строгие критерии транспортной недоступности B при rollback, пошаговые проверки файлов до/после чтения/живой валидации/до очистки маркера (без обещания атомарной транзакции на несколько файлов), фазовые инварианты автоматического безопасного повтора и процедура ручной проверки неоднозначных состояний (`UnresolvedRecoveryState`, `ActivateRestoreFailed`, `RollbackRestoreFailed`).
5. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetSelectionTests.cs`
   - Добавлены регрессии на внешнюю подмену A при финальной проверке (`activate` и `rollback`), изменение/удаление B или R при валидации/финальной проверке, и блокировку rollback при `PostgresException` (`42501`, `28P01`, вложенный `42501` в `NpgsqlException`, вложенный `42P01` в `IOException`), `OperationCanceledException` (прямой и вложенный), голых `NpgsqlException` и `IOException`.
   - **Обоснование уточнения заглушки `FakeReader.UnavailableGeneration`:** прежняя заглушка выбрасывала `new NpgsqlException("Simulated reader connection unavailable.")` без внутренней причины, что противоречит новому контракту (голый `NpgsqlException` не доказывает сетевую недоступность, так как может быть порождён протокольной/конфигурационной ошибкой или быть базовым классом `PostgresException`). Заглушка уточнена до `new NpgsqlException("Simulated reader connection unavailable.", new SocketException((int)SocketError.ConnectionRefused))`, моделирующего реальный транспортный отказ соединения; все прежние утверждения теста `Rollback_succeeds_when_B_is_unavailable_if_A_matches_B_both_are_Ready_and_R_is_live_valid` (результат, проверки R, Ready и байты A/B) полностью сохранены.
6. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetRecoveryTests.cs`
   - Добавлены регрессии на несогласованные маркеры восстановления (включая `RollbackReplacingA` с `SourceASha256` из 64 нулей при `A=B`, несоответствие фаз `BackupSaved`/`VerifyingA`, перепутанный `SourceA`), подтверждающие сохранение маркера и всех файлов A/B/R.
   - Добавлены регрессии `ExecutePrepareAsync` на изменение B во время валидации при reuse и при новой публикации (с сохранением маркера).
   - Добавлена позитивная теория `Recovery_allows_safe_retry_for_consistent_interrupted_selection_phases` (6 кейсов), подтверждающая безопасный повтор всех допустимых прерванных фаз.

## 3. Проверенные команды, RED → GREEN и результаты

| Шаг | Команда | Exit | Длительность | Результат |
| --- | --- | --- | --- | --- |
| Pre-check | `git status --short --branch`, `git rev-parse HEAD`, `[Environment]::ProcessorCount`, `dotnet restore server/BrewBotApp.slnx --locked-mode` | `0` | ~5 s | `feat/application`, HEAD `5e3dd14c6e36a69d72ae4b1bbe6ac00e77a8f68c`, 16 CPU, restore up-to-date |
| **RED** (на коде C1) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultGet" --logger "trx;LogFileName=.artifacts\APP-MES-08C-GET-PROVISION-C2\red-actual-result-get.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `56.49 s` (test: 17 s) | **Failed: 24, Passed: 72, Skipped: 0, Total: 96** (0 ошибок компиляции, 0 `NotImplementedException`; все 24 новых поведенческих кейса C2 упали на коде C1) |
| **GREEN** (после правок C2) | Та же команда с `green-actual-result-get.trx` | `0` | `36.82 s` (test: 18 s) | **Failed: 0, Passed: 102, Skipped: 0, Total: 102** |
| Tool restore | `dotnet tool restore` | `0` | `0.41 s` | `dotnet-ef` 10.0.12, `csharpier` 1.3.0 restored |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `31.70 s` | Passed |
| CSharpier | `dotnet csharpier format .` | `0` | `1.59 s` | Formatted 1478 files in 1118ms |
| Code style | `powershell -NoProfile -File scripts/check-code-style.ps1` | `0` | `36.82 s` | Checked 1478 files, passed |
| GET selection guard | `powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1` | `0` | `53.81 s` | 18/18 passed, zero DB connections |
| GET log redaction | `powershell -NoProfile -File artifacts/reusable/check-get-log-redaction.ps1` | `0` | `1.78 s` | 24/24 passed, zero DB connections |
| Git diff check | `git diff --check` | `0` | `0.09 s` | Clean |
| **Final Build** | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | `0` | `20.55 s` | Build succeeded: 0 Warnings, 0 Errors |
| **Parallel 1: Unit** | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=.artifacts\APP-MES-08C-GET-PROVISION-C2\infrastructure-tests.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `157.00 s` (test: 2 m 32 s) | **Failed: 0, Passed: 2660, Skipped: 0, Total: 2660** (код дочернего процесса зафиксирован напрямую) |
| **Parallel 2: GET (5 scenarios on A)** | `powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching` | `0` | `31.07 s` (internal: 28.678 s; discovery 3.606 s, test 24.907 s) | **Tests executed: 29; Passed: 29; Skipped: 0** на существующем reader A (только SELECT, 16 CPU, код дочернего процесса зафиксирован напрямую) |

### Сводка 24 поведенческих падений RED на реализации C1

1. `Activate_detects_external_replacement_of_A_during_final_verification_and_preserves_external_bytes_and_marker` — C1 не выбросил исключение и вернул успех после подмены A.
2. `Rollback_detects_external_replacement_of_A_during_final_verification_and_preserves_external_bytes_and_marker` — C1 не выбросил исключение и вернул успех после подмены A.
3. `Activate_fails_closed_when_B_or_R_changes_during_validation_or_final_verification` (3 кейса: `modify-b-during-validate-b` не был пойман на этапе валидации B; `delete-r-during-verify-a` и `modify-b-during-verify-a` вернули успех).
4. `Rollback_fails_closed_when_R_or_B_changes_during_final_verification` (2 кейса: `delete-r-during-verify-a` и `modify-b-during-verify-a` вернули успех).
5. `Rollback_blocks_on_server_errors_auth_errors_cancellation_and_non_transport_exceptions_on_B` (8 кейсов: `pg-42501`, `pg-28P01`, `nested-pg-42501-in-npgsql`, `nested-pg-42P01-in-io`, `cancel-top`, `cancel-in-npgsql`, `bare-npgsql`, `bare-io` — C1 либо выполнил замену A из R, либо пробросил необработанное исключение вместо контролируемого `ActualResultGetOperationException`).
6. `Recovery_rejects_corrupt_source_hash_and_phase_inconsistencies_while_preserving_marker_and_files` (7 кейсов: `RollbackReplacingA` с 64 нулями в `SourceASha256`, `ActivateBackupSaved` с нулями/с `A=B`, `ActivateVerifyingA` с `A=R`, `RollbackVerifyingA` с `A=B`, `ActivateReplacingA` с `SourceA=B`, `RollbackReplacingA` с `SourceA=R` — C1 принял все 7 несогласованных состояний).
7. `Prepare_detects_B_modified_during_reuse_validation_and_fails_closed` — C1 вернул успех при подмене B во время валидации reuse.
8. `Prepare_detects_B_modified_during_new_publication_verification_and_preserves_marker` — C1 вернул успех и очистил маркер при подмене B во время верификации новой публикации.

## 4. Ограничения и отложенные проверки

- Реальные операции раздела 5 (`prepare-actual-results-get`, 21 GET-сценарий на новой B, `select-actual-results-get activate`, `rollback`, любые административные/DDL/DML действия и правки реальных настроек/реестра) **не выполнялись** и остаются за Codex.
- Мутирующие/round-trip интеграционные наборы не выбирались в соответствии с политикой `docs/decisions/2026-10-11-targeted-integration-tests.md`.
- Внешние ревью, продукт, генератор, манифесты, скрипты, миграции, DI и файлы GET-тестов не изменялись.

## 5. Очистка и сохранённые свидетельства

- Все синтетические временные каталоги unit-тестов удалены в `IDisposable.Dispose()`.
- Секреты, пароли, строки подключения и реальные настройки отсутствуют в отчёте и сохранённых артефактах.
- До независимой приёмки Codex сохранены следующие свидетельства:
  - `.artifacts/APP-MES-08C-GET-PROVISION-C2/red-actual-result-get.trx` и `.log` (поведенческий RED 24/96)
  - `.artifacts/APP-MES-08C-GET-PROVISION-C2/green-actual-result-get.trx` и `.log` (узкий GREEN 102/102)
  - `.artifacts/APP-MES-08C-GET-PROVISION-C2/infrastructure-tests.trx` и `.log` (полный прогон `Infrastructure.Tests` 2660/2660)
  - `.artifacts/APP-MES-08C-GET-PROVISION-C2/get-queries-5-scenarios.log` и `.artifacts/get-verification/fa480cca0dfa4f5392de57d445ba5774` (5 SELECT-only GET-сценариев на A, 29/29)
- Ошибок очистки не зафиксировано.

## 6. Подтверждение остановки

Все команды и записи по задаче `APP-MES-08C-GET-PROVISION-C2` полностью остановлены до публикации `RESULT`. Staging, commit, push, merge и обслуживание БД не выполнялись.
