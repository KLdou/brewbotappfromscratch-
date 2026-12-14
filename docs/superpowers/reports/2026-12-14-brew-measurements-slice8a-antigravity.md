# Отчёт исполнителя: APP-MES-08A (Slice 8A — запись и исправление замеров варки)

- **Задача:** `APP-MES-08A`, round `0` (MES-01…05)
- **Исполнитель:** Antigravity / Gemini (file mode)
- **Рабочая сессия:** `064e2849-37e0-443e-913e-7e0d36159558`
- **Корень и ветка:** `D:\Projects\brewbotappfromscratch`, ветка `feat/application`, базовый `HEAD = 9177f6df36edef088fcdaa4a1688f868c4579b71`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-14-brew-measurements-and-actual-results.md`
- **Спецификация:** `D:\Projects\brewbotappfromscratch\docs\superpowers\specs\2026-12-14-brew-measurements-and-actual-results-design.md`
- **Среда:** Windows, логических процессоров: `16`, .NET SDK `10.0.401`, конфигурация `Release`, TFM `net10.0`

## Итог и статус чек-листа

- [x] **Срез Application (контракты, валидация, правила ролей, хеширование, команды):** реализованы `IBrewMeasurementCommands`, `BrewMeasurementCommands`, `BrewMeasurementRequestHash`, `IBrewMeasurementWriteRepository`, `BrewMeasurementWriteValidation`, `BrewMeasurementRoleRules` и все DTO команд/результатов. Пройден честный цикл TDD `RED → GREEN`.
- [x] **Срез Infrastructure (репозиторий, двухфазный FK-коммит, аудит-снимки, preview/подтверждение, replay, DI):** реализованы `BrewMeasurementWriteRepository` (+ `.Revisions`, `.Projections`), `BrewMeasurementAuditSnapshots`, добавлена scoped-регистрация в `DependencyInjection.cs` и `PostgresCommandTestServiceCollectionExtensions.cs`. Пройден честный цикл TDD `RED → GREEN`.
- [x] **PostgreSQL интеграционные тесты (компиляция в 8A):** добавлен `BrewMeasurementSlice8ADatabaseTests.cs` (цикл record → list/detail → selected OG preview/confirm → история ревизий → replay → cross-owner → конкурирующая гонка версий), успешно скомпилирован в Release-сборке. Живой запуск против PostgreSQL не выполнялся согласно политике плана 8A.
- [x] **Каталог будущих tools:** создана карточка `docs/agent-tools/measurements/record-and-revise.md` с якорями `#brew_measurement_record` и `#brew_measurement_revise`, добавлены ссылки в `docs/agent-tools/README.md`. Статус runtime-адаптера честно указан как отложенный.
- [x] **Решения пользователя от 14 декабря:**
  - Достаточность даты (`ObservedOn`) для всех видов (`Density`, `PH`, `Temperature`, `Volume`), сохранение точного времени (`Instant`, UTC до микросекунд, отказ на доли микросекунды, проверка календарной даты в IANA-зоне), множественные наблюдения за сутки.
  - Полный запрет записи/исправления замеров в `Cancelled` (и архивных) сессиях; поздний ввод в `Completed` разрешён без выведения стадии/контекста из статуса.
  - Предварительный просмотр (`Committed = false`, чистый `RollbackCleanAsync`, 0 записей в БД) и подтверждение по `PreviewHash` для выбранных ролей (`OG`, `FG`, 4 объёмные точки), сохранение совместимой роли за тем же `MeasurementId`, очистка `BrewSession.CurrentCalculationId` с сохранением истории, отказ `Conflict(Selections)` при несовместимой правке.
  - `DomainOperationRow` не нарушает `ck_domain_operation_confirmation_evidence` (поля подтверждения в `domain_operation` остаются `null`, факт подтверждения и `confirmedPreviewHash` сохраняются в `DomainAuditRow.Details`).

## Изменённые и созданные файлы

### Application (`server/src/BrewBotApp.Application/BrewMeasurements/`)
- Создан `Commands/IBrewMeasurementCommands.cs`
- Создан `Commands/BrewMeasurementCommands.cs`
- Создан `Commands/BrewMeasurementRequestHash.cs`
- Создан `Models/Commands/BrewObservationInput.cs`
- Создан `Models/Commands/RecordBrewMeasurementCommand.cs`
- Создан `Models/Commands/ReviseBrewMeasurementCommand.cs`
- Создан `Models/Commands/PreparedRecordBrewMeasurement.cs`
- Создан `Models/Commands/PreparedReviseBrewMeasurement.cs`
- Создан `Models/Results/BrewMeasurementWriteResult.cs`
- Создан `Models/Results/BrewMeasurementChangePreview.cs`
- Создан `Models/Results/BrewObservationSnapshot.cs`
- Создан `IBrewMeasurementWriteRepository.cs`
- Создан `BrewMeasurementWriteValidation.cs`
- Создан `BrewMeasurementRoleRules.cs`

### Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- Создан `Repositories/BrewMeasurementWriteRepository.cs`
- Создан `Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- Создан `Repositories/BrewMeasurementWriteRepository.Projections.cs`
- Создан `Repositories/BrewMeasurementAuditSnapshots.cs`
- Изменён `DependencyInjection.cs` (добавлены scoped `IBrewMeasurementCommands` и `IBrewMeasurementWriteRepository`)

### Тесты (`server/tests/`)
- Создан `BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementCommandsTests.cs`
- Создан `BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementValidationTests.cs`
- Создан `BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementRequestHashTests.cs`
- Создан `BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRepositoryTests.cs`
- Создан `BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteReplayTests.cs`
- Создан `BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- Создан `BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteRegistrationTests.cs`
- Создан `BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8ADatabaseTests.cs`
- Изменён `BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs` (добавлен scoped `IBrewMeasurementWriteRepository`)

### Документация tools (`docs/agent-tools/`)
- Создан `docs/agent-tools/measurements/record-and-revise.md`
- Изменён `docs/agent-tools/README.md`

Никакие файлы вне allowlist, GET-фикстуры, SQL-схема, план, спецификация или чужие неотслеживаемые файлы (`Calculators/` и др.) не изменялись.

## Доказательства TDD (RED → GREEN)

### 1. Application RED → GREEN
- **Команда:**
  `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurement" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **RED (с компилируемыми поведенческими заглушками, без `NotImplementedException`):**
  - Exit code: `1`, **Failed: 51, Passed: 39, Skipped: 0, Total: 90**, Duration: `141 ms`
  - Конкретные поведенческие расхождения:
    - `RecordAsync_and_ReviseAsync_enforce_access_before_validation_and_repository(AuthenticationRequired)`: Expected `AuthenticationRequired`, Actual `InvalidRequest`.
    - `ComputeRecordHash_normalizes_decimal_scale_and_equivalent_utc_instants`: Expected `64`, Actual `0`.
    - `BrewMeasurementRoleRules_checks_all_role_kind_stage_and_context_pairs(PostBoilVolume, ...)`: Expected `True`, Actual `False`.
    - `TryValidateRecord_checks_envelope_default_date_nul_key_length_and_notes_length`: Expected `"command"`, Actual `"UnimplementedBehavior"`.
    - `RecordAsync_forwards_normalized_command_with_owner_and_rejects_invalid_raw_value_without_repo_call`: Expected `True`, Actual `False`.
- **GREEN (после реализации Application):**
  - Exit code: `0`, **Failed: 0, Passed: 90, Skipped: 0, Total: 90**, Duration: `84 ms`.

### 2. Infrastructure RED → GREEN
- **Команда:**
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **RED (с компилируемыми поведенческими заглушками репозитория и аудит-снимков):**
  - Exit code: `1`, **Failed: 8, Passed: 2, Skipped: 0, Total: 10**, Duration: `5 s` (`RegistrationTests` и `SqlTranslationTests` прошли; все 8 поведенческих тестов записи/исправления/replay упали).
  - Конкретные поведенческие расхождения:
    - `Boundary_guards_reject_null_dependencies_empty_owner_null_command_and_cancellation`: Expected `typeof(System.OperationCanceledException)`, Actual no exception thrown.
    - `RecordAsync_rejects_cancelled_archived_other_owner_missing_timezone_and_missing_method`: Expected `Conflict`, Actual `InvalidRequest`.
    - `RecordAsync_maps_concurrency_exception_and_rolls_back_on_phase2_failure`: Expected `Conflict`, Actual `InvalidRequest`.
    - `RecordAsync_resolves_explicit_sg_and_hydrometer_over_brix_refractometer_settings_and_uses_two_phase_fk`: `CommandError { Kind = InvalidRequest, Field = UnimplementedBehavior }`.
    - `ReviseAsync_selected_OG_requires_preview_rolls_back_cleanly_then_commits_on_confirmed_hash_and_retains_role`: Expected `True`, Actual `False`.
- **GREEN (после реализации Infrastructure):**
  - Exit code: `0`, **Failed: 0, Passed: 10, Skipped: 0, Total: 10**, Duration: `5 s`.
  - Дополнительно добавлены проверки переключения/очистки прибора, битого `CurrentRevisionId` (`InvalidData`) и SQL-трансляции `BuildExistingOperationQueryable`.

## Финальные проверки (стиль, форматирование, сборка, параллельные тесты)

Все запуски выполнены при `ProcessorCount = 16`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.

| Проверка / команда | Код | Результат и время |
| --- | --- | --- |
| `dotnet tool restore` | `0` | Восстановлены `dotnet-ef 10.0.12`, `csharpier 1.3.0`. |
| `dotnet csharpier check Calculators` | `1` | Чужая неотслеживаемая папка `Calculators/` содержит неотформатированные файлы (161 файл проверен за 1033 ms). Согласно плану форматирование переключено на каталог `server` без изменения чужих файлов. |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Успешно. |
| `dotnet csharpier format .` (в каталоге `server`) | `0` | Отформатированы только файлы решения в `server/`. |
| `./scripts/check-code-style.ps1` | `1` | **Не пройден на корневом уровне** исключительно из-за `dotnet csharpier check .` по чужой неотслеживаемой папке `Calculators/` (1565 файлов проверено за 5163 ms; все сообщения относятся только к `.\Calculators\...`). Общий gate не заявляется пройденным. |
| `dotnet csharpier check server` | `0` | 1402 файла проверено за 4727 ms — 0 нарушений. |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | `0` | 0 нарушений `IDE0011`, `IDE0009`, `IDE1006`. |
| `git diff --check` | `0` | 0 проблем с пробелами/концами строк. |
| `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` | `0` | **0 Warning(s), 0 Error(s)**, время сборки `25.71 s` (включая `BrewBotApp.Postgres.IntegrationTests`). |
| Параллельный `--no-build` запуск `Application`, `Infrastructure`, `BrewingCalculations` | `0` | Общее настенное время `118.1 s`: |
| ↳ `BrewBotApp.Application.Tests` (`--no-build`) | `0` | **983 / 983 passed**, 0 failed, 0 skipped, `3.49 s` (xUnit `553 ms`). |
| ↳ `BrewBotApp.Infrastructure.Tests` (`--no-build`) | `0` | **2342 / 2342 passed**, 0 failed, 0 skipped, `115.27 s` (xUnit `1 m 51 s`). |
| ↳ `BrewBotApp.BrewingCalculations.Tests` (`--no-build`) | `0` | **188 / 188 passed**, 0 failed, 0 skipped, `2.95 s` (xUnit `176 ms`). |

## Ограничения, отложенные проверки и Context7

- **Целевые GET и мутирующие интеграционные тесты PostgreSQL:** не запускались согласно политике плана 8A (`BrewMeasurementSlice8ADatabaseTests` только скомпилирован; GET-пути, фикстуры и схема не изменялись). Тесты в памяти и SQL-трансляция не подменяют проверку реального PostgreSQL.
- **Корневой `scripts/check-code-style.ps1`:** завершился с кодом `1` из-за чужой неотслеживаемой папки `Calculators/`; все файлы решения в `server/` чисты (`dotnet csharpier check server` = `0`, `dotnet format style --verify-no-changes` = `0`).
- **Context7 MCP:** новых вопросов к внешним библиотекам сверх уже закреплённых и проверенных в репозитории контрактов EF Core 10.0.12 / Npgsql 10.0.3 / .NET 10.0.401 не потребовалось; вызовов Context7 не заявляется.
- **Runtime tool-адаптер:** не входит в 8A, отложен.

## Очистка и остановка

- Временный каталог `.artifacts/APP-MES-08A/` не создавался (`Test-Path .artifacts/APP-MES-08A` = `False`). Остатков временных артефактов и ошибок очистки нет.
- Staging, commit и push не выполнялись.
- **Подтверждение:** все команды задачи и записи файлов полностью остановлены до публикации `RESULT`.
