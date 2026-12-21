# Отчёт: APP-MES-08C-ROLES — явная плотность до кипячения

- **Task ID:** `APP-MES-08C-ROLES`
- **Executor:** `antigravity` (Gemini)
- **Session ID:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Sequence:** claim `READY #372` → `RUNNING #373` → `RESULT #374` (`correction_round: 0`)
- **Worktree / Branch / Base HEAD:** `D:\Projects\brewbotappfromscratch` / `feat/application` / `4eacf447e5db3abeac04874999471113350cec5b`
- **Plan:** `docs/superpowers/plans/2026-12-21-brew-actual-results-roles.md`
- **CPU / Concurrency:** `16` логических процессоров; сборка `dotnet build -c Release --no-restore -m`; VSTest/xUnit `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `Infrastructure.Tests` и `Application.Tests` запущены параллельно через `System.Diagnostics.Process` на единой сборке (`--no-build`).

## 1. Изменённые и добавленные файлы

**Application (3 файла):**
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementSelectionValidation.cs` — добавлена роль `["PreBoilGravity"] = "PreBoilGravity"` в `allowedRoles` (trim + `OrdinalIgnoreCase` → каноническое `"PreBoilGravity"`).
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs` —
  - в `IsCompatible` добавлено правило: `"PreBoilGravity"` совместима **только** с `Kind == "Density" && Stage == "PreBoil" && FermentationContext == "BeforeAlcohol"`;
  - в `BuildRevisionConsequences` / `BuildRevisionConsequenceCodes` добавлены:
    - `PreBoilGravity`: текст влияния на Tinseth IBU + код `RolePreBoilGravityAffectsIbu` (без обещаний по ABV, эффективности или готовому пересчёту);
    - `PostBoilVolume`: сохранён `RoleVolumeCheckpointAffected:PostBoilVolume` и текст объёмной точки, добавлены текст влияния на Tinseth IBU + код `RolePostBoilVolumeAffectsIbu`;
  - в `BuildSelectionChangeConsequences` / `BuildSelectionChangeConsequenceCodes` добавлены:
    - `PreBoilGravity`: `RolePreBoilGravityAffectsIbu`; при `Clear` — явное объяснение недоступности Tinseth IBU без выбранной `PreBoilGravity` + `IbuUnavailableWithoutPreBoilGravity`;
    - `PostBoilVolume`: сохранён `RoleVolumeCheckpointAffected:PostBoilVolume`, добавлен `RolePostBoilVolumeAffectsIbu`; при `Clear` — явное объяснение недоступности Tinseth IBU без положительного `PostBoilVolume` + `IbuUnavailableWithoutPostBoilVolume`.
- `server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.cs` — удалена временная особая ветка для `PreBoilGravity` в `IsCompatibleRole`; теперь делегирует напрямую в `BrewMeasurementRoleRules.IsCompatible`.

**Infrastructure:** изменения исходников не потребовались (`BrewMeasurementWriteRepository.Selections.cs` и `BrewMeasurementWriteRepository.Revisions.cs` уже используют `BrewMeasurementSelectionValidation` и `BrewMeasurementRoleRules`, а конфигурация/схема `20261215090725_ActualResultInputs` уже допускает роль `PreBoilGravity`).

**Тесты (2 новых файла; существующие тесты не ослаблялись и не изменялись):**
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreBoilGravityTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreBoilGravityTests.cs`

**Карточки инструментов (4 файла):**
- `docs/agent-tools/measurements/list.md`
- `docs/agent-tools/measurements/detail.md`
- `docs/agent-tools/measurements/record-and-revise.md`
- `docs/agent-tools/measurements/selection-and-corrections.md`

Во всех карточках согласован перечень из семи ролей (`OG`, `FG`, `PreBoilGravity`, `PreBoilVolume`, `PostBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`), матрица совместимости, независимость поправки `PreBoilGravity` от `OG`, тексты/коды последствий Tinseth IBU и недоступность IBU при снятии; автоматический выбор роли, сохранение 8C-результатов и будущие API не объявляются готовыми.

**Вне изменений:** схема/миграции, GET-запросы, SQL-проекции, формулы, контракты подтверждения/аудита (`v2`), версии хешей (`BrewMeasurementRevisePreview:v3`, `BrewMeasurementSelectionPreview:v2`), алгоритм replay, план задания, `.artifacts/codex-8c-boil/` и все несвязанные файлы репозитория.

## 2. Покрытие сценариев и переиспользование существующих тестов

**Новые тесты:**
- `BrewMeasurementPreBoilGravityTests`:
  - нормализация `Set`/`Clear` с пробелами и разным регистром для `PreBoilGravity` и шести прежних ролей; отказ пустым, пробельным, содержащим `\0` и неизвестным ролям;
  - полная матрица `BrewMeasurementRoleRules.IsCompatible` (положительный кейс `Density + PreBoil + BeforeAlcohol`; отрицательные `Volume`, `PostBoil`, `IntoFermenter`, `Fermentation`, `AlcoholPresent`, `Unknown` и обратная подмена `OG` на `PreBoil`);
  - последствия и коды для `PreBoilGravity` и `PostBoilVolume` в `BuildRevision*` и `BuildSelectionChange*` (сохранение `RoleVolumeCheckpointAffected:PostBoilVolume`, добавление `RolePreBoilGravityAffectsIbu` / `RolePostBoilVolumeAffectsIbu` / `IbuUnavailableWithout*`, отсутствие обещаний по ABV/эффективности);
  - `BrewActualResultCalculator`: расчёт IBU (0-мин внесение = `0`), независимость ABV от `PreBoilGravity`, `null` IBU при отсутствии `PreBoilGravity` (даже с `OG`), при `Unavailable`-поправке `PreBoilGravity` (без подстановки сырого значения), при отсутствии `PostBoilVolume` (даже с `PreBoilVolume`), при `PostBoilVolume = 0` (`POST_BOIL_VOLUME_NOT_POSITIVE`), при неизвестном виде расхода (`USAGE_INGREDIENT_KIND_UNKNOWN:<id>` с `null` IBU/метод/версия) и отказ несовместимой роли `PreBoilGravity` (`InvalidData`, `Role`).
- `BrewMeasurementWritePreBoilGravityTests` (на реальных `BrewMeasurementWriteRepository`, `BrewMeasurementCorrectionService`, `MeasurementCapturingUnitOfWork`):
  - два замера за один день, первый явный `Set` без подтверждения выбирает именно указанный `MeasurementId`; независимая поправка рефрактометра (`13 Brix`, `WCF 1.04` → `12.5 Brix`), ареометра (`20/20 °C`, `1.050`, смещение `-0.002 SG` → `1.048 SG`) и совместимый замер с `Unavailable`-поправкой (отсутствует температура образца);
  - отказы без записей (`SaveChangesCallCount == 0`): `Conflict(Role)` для `PostBoil`, `NotFound(MeasurementId)` для чужой сессии, `NotFound(BrewSessionId)` для чужого владельца, `Conflict(ExpectedSessionConcurrencyVersion)`, `Conflict(ExpectedCurrentRevisionId)`, `Conflict(Selections)` при несовместимом `Revise`, `InvalidData(Selections)` при повреждённой текущей привязке;
  - замена, `Revise` `R1 → R2` (роль сохраняется на том же `MeasurementId`, без связей `MeasurementCorrection` в аудите `Revise`), снятие `Clear` (0 связей `MeasurementCorrection`), предпросмотры без записей, `Conflict(ConfirmedPreviewHash)` ровно на границе 30:00, `PermissionDenied` без доверенного подтверждения, очистка `CurrentCalculationId`, продвижение версий сессии (`6 → 7 → 8 → 9`), чистый идемпотентный replay всех трёх операций спустя 5 дней без новых записей (`SaveChangesCallCount` неизменен);
  - `PostBoilVolume_previews_explain_Tinseth_IBU_and_PreBoilGravity_does_not_touch_OG_or_FG`: выбор `PreBoilGravity` при уже выбранных `OG` и зависимой `FG` не создаёт лишних поправок `FG`/`OG`; preview для `PostBoilVolume` (замена, снятие, `Revise`) объясняет Tinseth IBU (и недоступность IBU при `Clear`).

**Переиспользованное покрытие общих правил (без дублирования):**
- `BrewMeasurementSelectionCommandsTests`: отмена, проверка права записи (`PermissionDenied`) до валидации и репозитория.
- `BrewMeasurementSelectionHashTests`: request/preview-хеши и привязка всех полей/версий/последствий.
- `BrewActualResultBitternessTests`: детальная математика Tinseth для всех форм хмеля, 0 мин / 0% AA, неполные шаги кипячения, несовместимые формулы.
- `BrewMeasurementWriteSelectionTests`, `BrewMeasurementWriteDependencyTests`, `BrewMeasurementWriteSelectionReplayTests`, `BrewMeasurementWriteRepositoryTests`: общие проверки блокировок, жизненного цикла, `OG`/`FG` зависимостей, 1µs границ подтверждения и строгого `v1`/`v2` replay.

## 3. Команды и результаты проверок

База и восстановление пакетов (из корня репозитория):
- `git status --short --branch` — `feat/application...origin/feat/application [ahead 7]` (exit `0`).
- `git rev-parse HEAD` — `4eacf447e5db3abeac04874999471113350cec5b` (exit `0`).
- `[Environment]::ProcessorCount` — `16`.
- `dotnet restore server/BrewBotApp.slnx --locked-mode` → `.artifacts/APP-MES-08C-ROLES/restore.log` (exit `0`).

Поведенческий RED (до правок production-кода; после исправления начальных ошибок компиляции/анализатора в двух новых тестовых файлах — `BrewActualResultSelection`/`BoilStep`/`Usage` и `xUnit2029`/`xUnit2031`):
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-ROLES -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Результат: `red.trx` — total `74`, passed `70`, failed `4`, skipped `0`, `exit=1`, `24.5s` (все 4 новых теста `BrewMeasurementWritePreBoilGravityTests` упали поведенчески: `Conflict(Role)`).
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewActualResult" --logger "trx;LogFileName=red-app.trx" --results-directory .artifacts/APP-MES-08C-ROLES -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Результат: `red-app.trx` — total `233`, passed `228`, failed `5`, skipped `0`, `exit=1`, `7.9s` (все 5 кейсов `BrewMeasurementPreBoilGravityTests` упали поведенчески).

Целевой GREEN (после правок production-кода и карточек; в `BrewMeasurementPreBoilGravityTests` исправлен тестовый фикстурный `Kind: "Boil"` → `"Timed"` после диагностики `BOIL_STEP_NOT_TIMED`):
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" --logger "trx;LogFileName=green.trx" --results-directory .artifacts/APP-MES-08C-ROLES -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Результат: `green.trx` — total `74`, passed `74`, failed `0`, skipped `0`, `exit=0`, `19.4s`.
- `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewActualResult" --logger "trx;LogFileName=green-app.trx" --results-directory .artifacts/APP-MES-08C-ROLES -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Результат: `green-app.trx` — total `233`, passed `233`, failed `0`, skipped `0`, `exit=0`, `10.5s`.

Стиль, diff-check и единая сборка `Release`:
- `dotnet tool restore` → `tool-restore.log` (exit `0`).
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `format-style.log` (exit `0`).
- `dotnet csharpier format .` → `csharpier.log` (exit `0`).
- `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → `style-check.log` (exit `0`).
- `git diff --check` → `diff-check.log` (exit `0`).
- `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` → `build.log` (exit `0`, `0 Warning(s)`, `0 Error(s)`, `16.3s`).

Параллельные полные unit-наборы (`System.Diagnostics.Process`, `--no-build`, `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`):
- `Infrastructure.Tests` (`infra.trx`): total `2810`, passed `2810`, failed `0`, skipped `0`, `exit=0`, `153.0s` wall (`2 m 28 s` VSTest).
- `Application.Tests` (`app.trx`): total `1126`, passed `1126`, failed `0`, skipped `0`, `exit=0`, `152.9s` wall (`606 ms` VSTest).

`git diff --stat` (7 tracked файлов, без новых тестовых файлов): `76 insertions(+), 35 deletions(-)`.

## 4. Ограничения, историческая совместимость и целевые интеграции

- **Интеграционные тесты и БД:** клиентские GET-пути чтения не изменялись; согласно политике целевых интеграций интеграционные наборы не запускались, живая БД не использовалась.
- **Npgsql vs unit:** все проверки репозитория выполнялись без сервера на `MeasurementCapturingUnitOfWork`; Npgsql-трансляция и реальное исполнение PostgreSQL для новых путей в рамках этой задачи не запускались.
- **Историческая совместимость:** формат запросов, версии хешей (`BrewMeasurementRevisePreview:v3`, `BrewMeasurementSelectionPreview:v2`), аудит `v2` и алгоритм replay не изменялись. Расширение набора последствий для `PreBoilGravity` и `PostBoilVolume` инвалидирует только незавершённые неподтверждённые preview затронутых ролей, но не уже записанные операции.
- **Context7 MCP:** недоступен в текущем окружении; внешние библиотечные справки для этой задачи не потребовались.

## 5. Очистка и остановка

- Все логи и TRX текущей задачи сохранены под `.artifacts/APP-MES-08C-ROLES/` до приёмки Codex: `restore.log`, `red-infra.log`, `red.trx`, `red-app.log`, `red-app.trx`, `green-infra.log`, `green.trx`, `green-app.log`, `green-app.trx`, `tool-restore.log`, `format-style.log`, `csharpier.log`, `style-check.log`, `diff-check.log`, `build.log`, `infra.out.log`, `infra.err.log`, `infra.trx`, `app.out.log`, `app.err.log`, `app.trx`. Лишних временных файлов нет.
- Git index, `HEAD`, коммиты, push, merge и worktree не затрагивались.
- Подтверждаю: **все команды и записи по задаче `APP-MES-08C-ROLES` полностью остановлены**.
