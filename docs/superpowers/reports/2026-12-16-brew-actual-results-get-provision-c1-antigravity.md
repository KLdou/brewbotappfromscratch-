# Отчёт Antigravity · APP-MES-08C-GET-PROVISION-C1

- **Задача:** `APP-MES-08C-GET-PROVISION-C1` (correction round 1, sequence 291 → 292 → 293)
- **Сессия:** `c1b7ca9e-eaa9-4883-96be-0de1769e4742` (`antigravity/file`)
- **Checkout и ветка:** `D:\Projects\brewbotappfromscratch`, `feat/application`, `HEAD = 5f38bb559f7eefac2323772d4f04b9173b5b59b6`
- **План исправлений:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-16-brew-actual-results-get-provision-c1.md` (поверх сохранённого diff round 0; старый отчёт и свидетельства сохранены)
- **Итог передачи:** `completed` — все 6 проверенных дефектов C1 воспроизведены в компилируемом RED (11 фактических поведенческих падений, без `NotImplementedException`), исправлены в рамках разрешённого списка файлов и подтверждены всеми проверками раздела 4, включая 2630/2630 модульных тестов и 29/29 выбранных SELECT-only GET-сценариев.

## 1. Исправления по пунктам плана C1

1. **`PersistentGetFixture.cs` (DI):**
   В `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` (`CreateSession`) добавлены ровно три scoped-регистрации `BrewMeasurementWriteRepository` (и его интерфейсов `IBrewMeasurementWriteRepository`, `IBrewMeasurementSelectionWriteRepository`), идентичные `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` (строки 210–216). Сохранены `ValidateOnBuild = true`, `ValidateScopes = true`, `ReadCommandRecorder`, роль чтения и существующие GET-сценарии; запись не вызывается.
2. **UTF-8 BOM, публикация профиля и редакция stdout (`ReadSettingsPublisher.cs`, `ActualResultGetCommands.cs`):**
   - В `ReadSettingsPublisher.PublishExactBytesAsync` валидация декодирует байты строгим `new UTF8Encoding(false, throwOnInvalidBytes: true)` (отклоняя повреждённый UTF-8), пропускает не более одного начального `U+FEFF` (BOM) только для проверки ключей и публикует исходные байты побайтно без изменений.
   - Добавлен тест фактической публикации синтетического файла через `ReadSettingsPublisher.PublishAsync` с обратным чтением профиля `actual-results-v1` (под временным каталогом `.artifacts/APP-MES-08C-GET-PROVISION-C1/` с удалением в `finally`).
   - В `ActualResultGetCommands.RunPrepareAsync` и `RunSelectAsync` из успешного stdout полностью убраны имена БД, ролей и generation; выводятся только `operation`, `stage=completed`, профили, публичные хеши `schema`/`fixture`, флаги и `verified=true`.
3. **TOCTOU, `requireAbsent` без перезаписи и очистка temp-файлов (`ReadSettingsPublisher.cs`, `ReadTestDatabaseProvisioner.cs`, `ActualResultGetCommands.cs`, `ActualResultGetSelection.cs`):**
   - В `ReadSettingsPublisher.PublishAsync` добавлен параметр `requireAbsent` (передаётся `true` из изолированной ветки `ReadTestDatabaseProvisioner` для создания B после `Ready`), используется атомарный `File.Move(temp, target, overwrite: false)` без перезаписи.
   - В `PublishAsync` и `PublishExactBytesAsync` запись temp-файла и замена/перемещение заключены в `try/finally` с обязательной очисткой временных файлов без молчаливого подавления ошибок удаления.
   - В `ExecutePrepareAsync` неизменность A и путей перепроверяется до/после чтения, перед `provisionNewGeneration`, после `provisionNewGeneration` и перед очисткой маркера (`ActiveSettingsChangedDuringPrepare`).
   - В `ActivateAsync` и `RollbackAsync` непосредственно перед заменой A повторно проверяются пути/reparse points и байты B и R на диске (`TargetChangedBeforeReplace`, `BackupChangedBeforeReplace`).
4. **Разрыв Ready/публикации и сверка личности (`ReadTestDatabaseProvisioner.cs`, `ActualResultGetCommands.cs`):**
   - В `ReadTestDatabaseProvisioner` маркер `PrepareReadyUnpublished` сохраняется до `ReadDatabaseRegistry.SaveEntry(Ready)`, исключая потерю связи при прерывании между `SaveEntry(Ready)` и публикацией B.
   - В `ExecutePrepareAsync` при отсутствии B выполняется проверка реестра на наличие любой `Ready`-записи с хешами целевого профиля; при обнаружении возвращается `ExistingReadyTargetWithoutSettings` без создания дубликата и без удаления `Ready`.
   - После `provisionNewGeneration` возвращённая личность сверяется по всем полям с опубликованным файлом B, записью реестра и живой проверкой (`VerifyProvisionedMatchesPublished`) до очистки маркера; при подмене на другую `Ready` того же профиля маркер и свидетельства сохраняются (`ProvisionedIdentityMismatch`). Идемпотентное повторное использование валидной B сохранено.
5. **Незавершённые стадии в `select`, проверка recovery и независимый токен отмены (`ActualResultGetSelection.cs`, `ActualResultGetRecovery.cs`):**
   - В обеих командах `ActivateAsync` и `RollbackAsync` добавлена проверка `ActualResultGetGuard.EnsureNoUnfinishedRegistryStages`.
   - В `ActualResultGetRecovery` для `ValidateCanProceedForActivate` и `ValidateCanProceedForRollback` проверяются `Operation`, `Phase`, `SourceASha256`, `TargetBSha256`, `BackupRSha256` и совпадение поколений `OldGeneration`/`NewGeneration` с файлами R и B (блокируя подмену A и B одинаковой третьей генерацией).
   - При ошибке или отмене во время финальной проверки в обоих направлениях (`activate` и `rollback`) восстановление читает текущую A и откатывает только свои байты с `CancellationToken.None`, не перезаписывая сторонние изменения.
   - Подтверждено тестом, что несовпадение личности B (`LiveIdentityMismatch`) блокирует `rollback`, а не трактуется как транспортная недоступность.
6. **Покомандная проверка строк и `DisposeAsync` у `NpgsqlBatch` (`ActualResultGetSeed.cs`, `ActualResultGetMaintenance.md`):**
   - `ActualResultGetSeed.ValidateAffectedRows` проверяет, что каждая команда затронула ровно `1` строку и число команд совпадает с ожидаемым (отклоняя `[0, 2]`).
   - В `SeedExtensionsAsync` все созданные `NpgsqlBatch` гарантированно освобождаются в `finally` (`DisposeAsync`), а после выполнения каждого batch собираются `command.RecordsAffected` по каждой команде.
   - В `ActualResultGetMaintenance.md` задокументированы безопасное распознавание промежуточных состояний, защита от дубликата и сохранение готовых баз.

## 2. Поведенческий RED (до исправлений C1) и GREEN (после исправлений)

- **Логических процессоров (CPU):** `16`
- **Параллельность:** сборка `-m`, тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `BrewBotApp.Infrastructure.Tests` и 5 GET-сценариев запускались параллельно против одной сборки Release.

### Зафиксированные поведенческие падения RED C1 (`red-c1-tests.log`, 11 Failed / 61 Passed / 72 Total, `39.54 s`)
1. `ActualResultGetCommandTests.Prepare_and_select_success_output_redacts_database_role_and_generation_while_reporting_stage_profile_and_hashes` — stdout содержал имя БД `bbget_...`.
2. `ActualResultGetSelectionTests.Activate_and_rollback_preserve_exact_bytes_with_and_without_utf8_bom(includeBom: True)` — `PublishExactBytesAsync` отклонял файл с UTF-8 BOM.
3. `ActualResultGetSelectionTests.PublishExactBytesAsync_rejects_corrupt_utf8_and_invalid_keys_and_leaves_no_temp_files` — некорректный UTF-8 не отклонялся.
4. `ActualResultGetSelectionTests.Activate_rejects_target_B_modified_after_validation_before_replace` — изменение B перед заменой A не перехватывалось.
5. `ActualResultGetSelectionTests.Rollback_rejects_backup_R_modified_after_validation_before_replace` — изменение R перед заменой A не перехватывалось.
6. `ActualResultGetSelectionTests.Activate_and_rollback_reject_unfinished_registry_stages` — незавершённая стадия реестра не блокировала `activate`/`rollback`.
7. `ActualResultGetSelectionTests.Cancellation_during_final_verification_restores_own_bytes_with_independent_token_for_both_directions` — отменённый `CancellationToken` срывал восстановление (`TaskCanceledException`).
8. `ActualResultGetRecoveryTests.Prepare_refuses_duplicate_when_Ready_target_exists_in_registry_without_B_and_without_marker` — вызывался `provisionNewGeneration` вместо отказа `ExistingReadyTargetWithoutSettings`.
9. `ActualResultGetRecoveryTests.Prepare_fails_and_preserves_recovery_state_when_published_B_points_to_different_Ready_generation` — подмена опубликованной B другой `Ready` не обнаруживалась.
10. `ActualResultGetRecoveryTests.Prepare_fails_closed_if_A_changes_during_preparation` — изменение A во время подготовки не обнаруживалось.
11. `ActualResultGetRecoveryTests.Rollback_recovery_rejects_substituted_A_and_B_with_identical_third_generation` — `ValidateCanProceedForRollback` не сверял `TargetBSha256`.
12. `ActualResultGetSeedTests.ValidateAffectedRows_rejects_zero_and_two_even_when_sum_matches_command_count` — суммовая проверка пропускала `[0, 2]`.
*(Итого 11 падений в одном прогоне с учётом фактических срабатываний; плюс ранее зафиксированный RED `14a23c1d99454c53894ab3be72ebfb4f` с 23 падениями GET в `PersistentGetFixture.cs`.)*

### Итоговые команды и результаты C1

| Команда | Код выхода | Время | Результат |
| --- | --- | --- | --- |
| **C1 Narrow RED:** `dotnet test ...BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultGet" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `39.54 s` | 11 Failed, 61 Passed, 0 Skipped (72 Total). Лог: `.artifacts/APP-MES-08C-GET-PROVISION-C1/red-c1-tests.log` |
| **C1 Narrow GREEN:** тот же фильтр после исправлений | `0` | `27.05 s` | **72 Passed, 0 Failed, 0 Skipped (72 Total)**. Лог: `.artifacts/APP-MES-08C-GET-PROVISION-C1/narrow-green-c1-tests.log` |
| `dotnet tool restore` | `0` | `0.37 s` | `dotnet-ef 10.0.12`, `csharpier 1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `28.83 s` | OK |
| `dotnet csharpier format .` | `0` | `1.38 s` | 1478 файлов |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | `35.24 s` | 1478 файлов, OK |
| `powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-test-selection.ps1` | `0` | `49.53 s` | 18/18 PASS |
| `powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-log-redaction.ps1` | `0` | `1.76 s` | 24/24 PASS |
| `git diff --check` | `0` | `0.08 s` | OK |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | `0` | `17.52 s` | **0 Warning(s), 0 Error(s)** |
| **Parallel 1:** `dotnet test ...BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=infrastructure-unit-c1.trx" --results-directory .artifacts/APP-MES-08C-GET-PROVISION-C1 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `157.55 s` | **2630 Passed, 0 Failed, 0 Skipped (2630 Total)** (`Duration: 2 m 33 s`) |
| **Parallel 2:** `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching` | `0` | `23.61 s` | **29 Passed, 0 Failed, 0 Skipped (29 Total)** (`Total seconds: 20.467`, `Worker processor count: 16`, evidence: `.artifacts/get-verification/bcdea712518c4ac9a5bccf0f328c297e`) |

## 3. Ограничения и очистка

- Никакие команды раздела 5, административные операции, изменения `.env`, `.env.get-tests.local`, реестра, живой БД `inventory-history-v1` или мутационные наборы не выполнялись. Живая проверка новой генерации `actual-results-v1` остаётся за Codex после независимой приёмки.
- Временные каталоги синтетических тестов (в `Path.GetTempPath()` и `.artifacts/APP-MES-08C-GET-PROVISION-C1/publish-profile-*`) удалены в `Dispose()` / `finally`.
- Сохранены для приёмки Codex:
  - прежний отчёт round 0 и `.artifacts/APP-MES-08C-GET-PROVISION/` (не изменялись);
  - `.artifacts/APP-MES-08C-GET-PROVISION-C1/` (`red-c1-tests.log`, `narrow-green-c1-tests.log`, `infrastructure-unit-c1.trx`, `infrastructure-unit-c1.log`, `get-queries-c1.log`);
  - `.artifacts/get-verification/bcdea712518c4ac9a5bccf0f328c297e`.
- `.artifacts/codex-8c-calculation/` не затрагивался. Секреты, пароли, строки подключения и nonce не выводились и не сохранялись. Ошибок очистки нет.

## 4. Подтверждение остановки

Все команды задачи, сборки, тесты и записи в файлы задачи полностью остановлены до публикации `RESULT`. Индекс Git, коммиты, merge и push не изменялись.
