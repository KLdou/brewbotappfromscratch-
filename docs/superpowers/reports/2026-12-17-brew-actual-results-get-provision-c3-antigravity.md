# APP-MES-08C-GET-PROVISION-C3 — Отчёт исполнения (Antigravity / Gemini)

## 1. Метаданные задания

- **Task ID:** `APP-MES-08C-GET-PROVISION-C3` (Correction round 3 of 3)
- **Session ID:** `86dd064f-5395-455a-bdc4-83aee2b08ca8` (`antigravity/file`)
- **Worktree:** `D:\Projects\brewbotappfromscratch`
- **Branch:** `feat/application`
- **HEAD:** `722b93c25f430499612624d0836223d4571dc3bf` (без staging, commit, push, merge)
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-17-brew-actual-results-get-provision-c3.md`
- **Original Contract:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-16-brew-actual-results-get-provision.md`
- **Environment:** Windows, 16 logical processors (`[Environment]::ProcessorCount = 16`), .NET SDK 10.0.401, Npgsql 10.0.3, xUnit 2.9.3
- **Context7 MCP note:** Context7 MCP tool is not exposed in this session's toolset; no new external library APIs were introduced in C3 (only existing .NET 10 BCL and repository `TestSupport` primitives were used).

## 2. Изменённые файлы (строго в пределах allowlist C3)

Все незакоммиченные изменения предыдущих шагов сохранены без сброса. В рамках C3 изменены только следующие разрешённые файлы:

1. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetSelection.cs`
   - Дублированные блоки финальной проверки и восстановления в `ActivateAsync` и `RollbackAsync` объединены в единый вспомогательный метод `VerifyAndRestoreAfterReplaceAsync` (с помощниками `DetectAuxiliaryConflictKind` и `FileBytesMatch`).
   - Проверка вспомогательных файлов B и R включена внутрь `try` финальной проверки A и повторно оценивается в `catch` (в том числе при одновременном сбое reader и потере/изменении B или R).
   - Когда A всё ещё содержит опубликованные этой операцией байты (`currentASha == publishedBytesSha`) и пути проходят `ValidateAll` (запрет reparse points), выполняется защищённое восстановление **только A** через `PublishGuardedAsync` с `expectedCurrentSha256: publishedBytesSha` и `CancellationToken.None` из проверенного до замены снимка в памяти (`verifiedR.FileBytes` для activate, `targetBBytes` для rollback). Исчезнувшие или изменённые B/R никогда не читаются как источник восстановления, не пересоздаются и не перезаписываются.
   - При конфликте B или R (отдельно либо одновременно со сбоем reader) сохраняется исходный вид ошибки (`BackupChangedDuringVerification` / `TargetChangedDuringVerification`) и маркер восстановления на диске (`PhaseActivateVerifyingA` / `PhaseRollbackVerifyingA`), блокирующий автоматический повтор (`UnresolvedRecoveryState`) до ручной сверки.
   - При обычной ошибке reader или отмене с неизменными B и R сохранено поведение C1/C2: A восстанавливается, маркер очищается, выбрасывается `PostReplaceVerificationFailed`.
   - При внешнем изменении A (включая случай одновременной потери R или B) A никогда не перезаписывается, сохраняется `PhaseActivateRestoreFailed` / `PhaseRollbackRestoreFailed` и выбрасывается `ActiveModifiedExternally`.
2. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md`
   - Обновлён раздел `Recovery boundaries`: описано восстановление только A из проверенного снимка в памяти при потере/изменении B или R во время финальной проверки (отдельно или вместе со сбоем reader), сохранение отсутствия/состояния B/R, сохранение исходного вида конфликта и маркера для блокировки автоповтора.
3. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetSelectionTests.cs`
   - Усилены `Activate_fails_closed_when_B_or_R_changes_during_validation_or_final_verification` (5 кейсов: `modify-b-during-validate-b`, `delete-r-during-verify-a`, `modify-r-during-verify-a`, `modify-b-during-verify-a`, `delete-b-during-verify-a`) и `Rollback_fails_closed_when_R_or_B_changes_during_final_verification` (4 кейса: `delete-r-during-verify-a`, `modify-r-during-verify-a`, `delete-b-during-verify-a`, `modify-b-during-verify-a`): для каждого кейса проверяются восстановленные байты A, байты оставшихся файлов, сохранение отсутствия удалённого файла, наличие маркера, тип ошибки и отказ автоповтора в обоих направлениях (`UnresolvedRecoveryState`).
   - Добавлена теория `Simultaneous_auxiliary_file_loss_and_external_A_modification_preserves_external_A_and_blocks_retry` (`activate` и `rollback`): подтверждает сохранение чужих байтов A, сохранение отсутствия удалённого файла, маркер `RestoreFailed`, `ActiveModifiedExternally` и отказ автоповтора.
   - Добавлена теория `Simultaneous_reader_failure_and_auxiliary_file_loss_restores_owned_A_and_preserves_conflict_and_marker` (`activate` и `rollback`): подтверждает восстановление A из снимка в памяти, сохранение отсутствия удалённого файла, исходный тип конфликта (`BackupChangedDuringVerification` / `TargetChangedDuringVerification`), сохранение маркера и отказ автоповтора.

## 3. Проверенные команды, RED → GREEN и результаты

| Шаг | Команда | Exit | Длительность | Результат |
| --- | --- | --- | --- | --- |
| Pre-check | `git status --short --branch`, `git rev-parse HEAD`, `[Environment]::ProcessorCount`, `dotnet restore server/BrewBotApp.slnx --locked-mode` | `0` | ~3 s | `feat/application`, HEAD `722b93c25f430499612624d0836223d4571dc3bf`, 16 CPU, restore up-to-date |
| **RED** (на коде C2) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultGet" --logger "trx;LogFileName=.artifacts\APP-MES-08C-GET-PROVISION-C3\red-actual-result-get.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `55.35 s` (test: 22 s) | **Failed: 10, Passed: 100, Skipped: 0, Total: 110** (0 ошибок компиляции, 0 `NotImplementedException`; все 8 кейсов потери/изменения B/R в `verify-a` упали именно по **байтам A**, оба кейса одновременного сбоя reader + потери B/R упали по `PostReplaceVerificationFailed` вместо конфликта B/R) |
| **GREEN** (после правок C3) | Та же команда с `green-actual-result-get.trx` | `0` | `42.54 s` (test: 24 s) | **Failed: 0, Passed: 110, Skipped: 0, Total: 110** |
| Tool restore | `dotnet tool restore` | `0` | `0.39 s` | `dotnet-ef` 10.0.12, `csharpier` 1.3.0 restored |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `31.00 s` | Passed |
| CSharpier | `dotnet csharpier format .` | `0` | `1.56 s` | Formatted 1478 files in 1110ms |
| Code style | `powershell -NoProfile -File scripts/check-code-style.ps1` | `0` | `40.84 s` | Checked 1478 files, passed |
| GET selection guard | `powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1` | `0` | `51.55 s` | 18/18 passed, zero DB connections |
| GET log redaction | `powershell -NoProfile -File artifacts/reusable/check-get-log-redaction.ps1` | `0` | `1.81 s` | 24/24 passed, zero DB connections |
| Git diff check | `git diff --check` | `0` | `0.07 s` | Clean |
| **Final Build** | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | `0` | `12.77 s` | Build succeeded: 0 Warnings, 0 Errors |
| **Parallel 1: Unit** | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=.artifacts\APP-MES-08C-GET-PROVISION-C3\infrastructure-tests.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `164.14 s` (test: 2 m 39 s) | **Failed: 0, Passed: 2668, Skipped: 0, Total: 2668** (код дочернего процесса зафиксирован напрямую) |
| **Parallel 2: GET (5 scenarios on A)** | `powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching` | `0` | `24.38 s` (internal: 22.139 s; discovery 3.485 s, test 18.488 s) | **Tests executed: 29; Passed: 29; Skipped: 0** на существующем reader A (только SELECT, 16 CPU, код дочернего процесса зафиксирован напрямую) |

### Сводка 10 поведенческих падений RED на реализации C2

1. `Activate_fails_closed_when_B_or_R_changes_during_validation_or_final_verification` (`delete-r-during-verify-a`, `modify-r-during-verify-a`, `modify-b-during-verify-a`, `delete-b-during-verify-a`) — 4 падения по байтам A: C2 оставлял A равным B (`newBytes`) вместо восстановления исходных `oldBytes`.
2. `Rollback_fails_closed_when_R_or_B_changes_during_final_verification` (`delete-r-during-verify-a`, `modify-r-during-verify-a`, `delete-b-during-verify-a`, `modify-b-during-verify-a`) — 4 падения по байтам A: C2 оставлял A равным R (`oldBytes`) вместо восстановления `newBytes` (B до возврата).
3. `Simultaneous_reader_failure_and_auxiliary_file_loss_restores_owned_A_and_preserves_conflict_and_marker` (`activate` и `rollback`) — 2 падения: C2 очищал маркер и возвращал `PostReplaceVerificationFailed` вместо сохранения конфликта `BackupChangedDuringVerification` / `TargetChangedDuringVerification` и маркера.

## 4. Ограничения и отложенные проверки

- Реальные операции раздела 5 (`prepare-actual-results-get`, 21 GET-сценарий на новой B, `select-actual-results-get activate`, `rollback`, любые административные/DDL/DML действия и правки реальных настроек/реестра) **не выполнялись** и остаются за Codex.
- Мутирующие/round-trip интеграционные наборы не выбирались в соответствии с политикой `docs/decisions/2026-10-11-targeted-integration-tests.md`.
- Файлы за пределами allowlist C3 не изменялись.

## 5. Очистка и сохранённые свидетельства

- Все синтетические временные каталоги unit-тестов удалены в `IDisposable.Dispose()`.
- Секреты, пароли, строки подключения и реальные настройки отсутствуют в отчёте и сохранённых артефактах.
- До независимой приёмки Codex сохранены следующие свидетельства:
  - `.artifacts/APP-MES-08C-GET-PROVISION-C3/red-actual-result-get.trx` и `.log` (поведенческий RED 10/110)
  - `.artifacts/APP-MES-08C-GET-PROVISION-C3/green-actual-result-get.trx` и `.log` (узкий GREEN 110/110)
  - `.artifacts/APP-MES-08C-GET-PROVISION-C3/infrastructure-tests.trx` и `.log` (полный прогон `Infrastructure.Tests` 2668/2668)
  - `.artifacts/APP-MES-08C-GET-PROVISION-C3/get-queries-5-scenarios.log` и `.artifacts/get-verification/70760dd729c84d24b881c3bcf40421c9` (5 SELECT-only GET-сценариев на A, 29/29)
- Ошибок очистки не зафиксировано.

## 6. Подтверждение остановки

Все команды и записи по задаче `APP-MES-08C-GET-PROVISION-C3` полностью остановлены до публикации `RESULT`. Staging, commit, push, merge и обслуживание БД не выполнялись.
