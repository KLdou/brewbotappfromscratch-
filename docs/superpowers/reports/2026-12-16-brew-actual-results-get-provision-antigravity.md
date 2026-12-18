# Отчёт Antigravity · APP-MES-08C-GET-PROVISION

- **Задача:** `APP-MES-08C-GET-PROVISION` (round 0, sequence 287 → 288 → 289)
- **Сессия:** `c1b7ca9e-eaa9-4883-96be-0de1769e4742` (`antigravity/file`)
- **Checkout и ветка:** `D:\Projects\brewbotappfromscratch`, `feat/application`, `HEAD = 6dc9e7b5c2e51f52982775dda9cc50897ade8136`
- **План:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-16-brew-actual-results-get-provision.md` (реализованы разделы 1–4; раздел 5 не запускался)
- **Итог передачи:** `incomplete` — реализация разделов 1–4, 57/57 новых модульных тестов, 2615/2615 всех тестов `BrewBotApp.Infrastructure.Tests`, все проверки стиля/форматирования/сборки и 6/6 `fixture.profile` прошли успешно; однако 4 из 5 назначенных GET-сценариев (`plans.detail`, `inventory.history`, `inventory.freshness`, `inventory.matching`) заблокированы предсуществующим дефектом DI вне разрешённого списка файлов в `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`.

## 1. Изменённые и созданные файлы (строго в allowlist)

### `server/tests/BrewBotApp.TestSupport/`
- `Program.cs` — добавлена маршрутизация `prepare-actual-results-get` и `select-actual-results-get`, обновлена справка Usage с сохранением всех прежних команд.
- `Postgres/Reads/ReadSettingsPublisher.cs` — добавлен защищённый метод побайтной публикации `PublishExactBytesAsync` с проверкой отсутствия целевого файла или совпадения SHA-256 перед заменой.
- `Postgres/Reads/ReadTestDatabaseProvisioner.cs` — сохранён прежний публичный контракт; добавлен внутренний конструктор с явным `fixtureProfileId`, изолированным `seedAction`, проверкой `expectedServerIdentity` до первого изменения, проверкой миграций сборки и применённых миграций, флагами `skipBroadRecovery` и `acquireLifecycleLock` (исключающим рекурсивный захват `ReadLifecycleLock`), передачей `fixtureProfileId` в `ReadTestDatabaseSettings.Create` и `ReadSettingsPublisher.PublishAsync`, а также callback `onReadyBeforePublish`.
- `Postgres/Reads/IActualResultGetSeed.cs`
- `Postgres/Reads/IActualResultGetReader.cs`
- `Postgres/Reads/IActualResultGetSelection.cs`
- `Postgres/Reads/ActualResultGetSnapshot.cs` — закреплённые константы профилей `inventory-history-v1` (30 таблиц, 1 миграция, schema `599756...`, fixture `164d77...`) и `actual-results-v1` (33 таблицы, 2 миграции, schema `3cce01...`, fixture `0a60ea...`), проверка манифестов и безопасное исключение `ActualResultGetOperationException` (`operation=... stage=... failure=... sqlstate=...`).
- `Postgres/Reads/ActualResultGetPaths.cs` — фиксированные пути A, B, R, `.env`, реестр и `operation-state.json`, проверка корня checkout, коллизий, reparse points и Git ignore/untracked.
- `Postgres/Reads/ActualResultGetGuard.cs` — проверка отсутствия конфликтующих process/user env overrides (`BREWBOT_TEST_READ_*`, `BREWBOT_TEST_GET_ENV_FILE`), загрузка через `ReadTestDatabaseSettings.FromSources(null, null, path)`, сверка эффективного `Load(path)`, поиск по точному `ReadDatabaseRegistry.FindEntry` (без отождествления с `GetLatestReady`), проверка живой идентичности, перекрёстная проверка общего сервера и различных DB/role/OID/nonce, отказ при незавершённых стадиях реестра.
- `Postgres/Reads/ActualResultGetSeed.cs` — проверка ровно двух миграций сборки, переиспользование всех 5 batch-фабрик (`BrewPlan`, `BrewPlanResources`, `BrewSessionDetail`, `BrewMeasurement`, `InventoryHistory`) + параметризованный batch OwnerC (7 расчётов, 7 входов замеров, 1 вход расхода) с сохранением порядка немедленных FK (`recipe.current_version_id`, `brew_plan.frozen_revision_id`, `brew_session.boil_step_id`, `brew_ingredient_usage.current_revision_id`, `brew_measurement.current_revision_id`, `brew_session.current_calculation_id`) и `SET CONSTRAINTS ALL IMMEDIATE` в конце транзакции.
- `Postgres/Reads/ActualResultGetReader.cs` — обёртка над `ReadTestDatabase.ValidateAsync`.
- `Postgres/Reads/ActualResultGetRecovery.cs` — атомарное хранение состояния фаз в `.artifacts/persistent-get-databases/actual-results-v1/operation-state.json` (без секретов/nonce), блокировка дубликата при `PrepareReadyUnpublished`, безопасное распознавание прерываний `activate`/`rollback` и fail-closed при повреждении/несоответствии.
- `Postgres/Reads/ActualResultGetSelection.cs` — reader-only `activate` (резерв A→R без перезаписи чужого R, валидация R тем же reader, защищённая замена A точными байтами B, откат A из R при сбое финальной проверки только если A всё ещё принадлежит операции, идемпотентный повтор без изменения R) и `rollback` (обязательная живая валидация R, проверка A==B без затрагивания третьей генерации, допуск недоступности B при точном совпадении A с B + Ready записях B и R + живой R с отчётом `targetBAvailabilityVerified=False`, сохранение B).
- `Postgres/Reads/ActualResultGetCommands.cs` — строгий разбор аргументов до обращений к файлам/БД, безопасная диагностика без утечки аргументов/секретов/`exception.ToString()`, использование исключительно `TestDatabaseSettings.FromSources(null, null, path)` для `./.env`.
- `Postgres/Reads/ActualResultGetMaintenance.md` — инструкция по проверке до, подготовке, проверке B, активации, проверке после, возврату и границам восстановления.

### `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/`
- `ActualResultGetCommandTests.cs`
- `ActualResultGetGuardTests.cs`
- `ActualResultGetSeedTests.cs`
- `ActualResultGetSelectionTests.cs`
- `ActualResultGetRecoveryTests.cs`

### `server/tests/BrewBotApp.Get.IntegrationTests/Queries/`
- `ActualResultFixtureIdentity.cs` — строгая привязка `(Profile, SchemaSha256, FixtureSha256)` для `inventory-history-v1` и `actual-results-v1` без wildcard/автопринятия.
- `BrewPlanDetailReadTests.cs` — добавлена явная проверка `ActualResultFixtureIdentity.IsVerifiedActualResultsProfile`.
- `InventoryPackageHistoryReadTests.cs`, `InventoryFreshnessReadTests.cs`, `InventoryMatchingReadTests.cs` — обновлена проверка `AssertInventoryHistoryProfileActive()` через `ActualResultFixtureIdentity.AssertInventoryHistoryOrActualResultsProfileActive`.

### Прочее
- `artifacts/reusable/README.md` — добавлена ссылка на `ActualResultGetMaintenance.md`.

## 2. TDD (RED → GREEN) и результаты проверок

- **Логических процессоров (CPU):** `16`
- **Параллельность:** сборка `-m`, тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; финальные `BrewBotApp.Infrastructure.Tests` и GET-сценарии запускались параллельно против одной сборки Release.

| Шаг / команда | Код выхода | Время | Результат |
| --- | --- | --- | --- |
| `dotnet restore server/BrewBotApp.slnx --locked-mode` | `0` | ~3 s | Все пакеты актуальны |
| **RED:** `dotnet test ...BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultGet" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | `16.77 s` | Компилируемый RED: **56 Failed, 1 Passed, 0 Skipped (57 Total)** (`NotImplementedException` + отсутствующий Usage в `Program.Main`). Лог: `.artifacts/APP-MES-08C-GET-PROVISION/red-tests.log` |
| **Narrow GREEN:** тот же фильтр после реализации | `0` | `25.29 s` | **57 Passed, 0 Failed, 0 Skipped (57 Total)**. Лог: `.artifacts/APP-MES-08C-GET-PROVISION/narrow-green-tests.log` |
| `dotnet tool restore` | `0` | `0.38 s` | `dotnet-ef 10.0.12`, `csharpier 1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `28.42 s` | OK |
| `dotnet csharpier format .` | `0` | `1.45 s` | 1478 файлов |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | `34.25 s` | 1478 файлов, OK |
| `powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-test-selection.ps1` | `0` | `49.64 s` | 18/18 PASS (0 подключений к БД) |
| `powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-log-redaction.ps1` | `0` | `1.79 s` | 24/24 PASS (0 подключений к БД) |
| `git diff --check` | `0` | `0.09 s` | OK |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | `0` | `17.84 s` | **0 Warning(s), 0 Error(s)** |
| **Parallel 1:** `dotnet test ...BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `168.34 s` | **2615 Passed, 0 Failed, 0 Skipped (2615 Total)**. TRX/лог: `.artifacts/APP-MES-08C-GET-PROVISION/infrastructure-unit.{trx,log}` |
| **Parallel 2:** `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching` | `1` | `23.91 s` | Упал на `InventoryMatchingReadTests.Magnum_hop_recalculates_mass_for_recipe_aa_and_handles_missing_reference_aa` из-за предсуществующей ошибки DI в `PersistentGetFixture.cs` (подробности ниже). Лог: `.artifacts/APP-MES-08C-GET-PROVISION/get-queries.log`, evidence: `.artifacts/get-verification/14a23c1d99454c53894ab3be72ebfb4f` |
| **Точечная диагностика:** `dotnet test ...BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --filter "FullyQualifiedName~Magnum_hop_recalculates_mass_for_recipe_aa_and_handles_missing_reference_aa"` | `1` | ~7.4 s | Подтверждено: `ActualResultFixtureIdentity` прошла, падение внутри `PersistentGetFixture.CreateSession` (`ValidateOnBuild = true`) |
| **Отдельный GET-сценарий:** `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile` | `0` | `15.24 s` | **6 Passed, 0 Failed** (13.17 s внутри runner). Лог: `.artifacts/APP-MES-08C-GET-PROVISION/get-fixture-profile.log`, evidence: `.artifacts/get-verification/ca7d1258b8204980951f6afafab3d9a2` |

## 3. Блокер вне allowlist и ограничения

1. **Блокер GET-сценариев (`PersistentGetFixture.cs` вне allowlist):**
   В `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs:155` (`BuildServiceProvider` с `ValidateOnBuild = true`) отсутствуют регистрации DI для:
   - `BrewBotApp.Application.BrewMeasurements.IBrewMeasurementWriteRepository` (требуется `BrewMeasurementCommands`),
   - `BrewBotApp.Application.BrewMeasurements.IBrewMeasurementSelectionWriteRepository` (требуется `BrewMeasurementSelectionCommands`).
   Из-за этого любой GET-тест, вызывающий `PersistentGetFixture.CreateSession(...)` (`plans.detail`, `inventory.history`, `inventory.freshness`, `inventory.matching`), падает при построении `ServiceProvider` уже после успешного прохождения `PersistentGetFixture.InitializeAsync()` и `ActualResultFixtureIdentity`. Поскольку `PersistentGetFixture.cs` не входит в allowlist этой задачи, файл не изменялся; решение остаётся за Codex.
2. **Ограничения проверки БД:**
   - В соответствии с планом исполнитель не использовал административные права, не запускал `prepare-actual-results-get`, `select-actual-results-get activate/rollback`, миграции, мутационные наборы и раздел 5.
   - Существующий `.env.get-tests.local`, `.env`, реестр и живая БД `inventory-history-v1` не изменялись.
   - Модульные тесты `ActualResultGet*Tests` используют синтетические каталоги и поддельный reader; положительная проверка реальной SQL-загрузки и новой БД `actual-results-v1` ожидает выполнения раздела 5 со стороны Codex.
   - Учётные данные, пароли, строки подключения и nonce в отчёт и логи не включены.

## 4. Очистка и сохранённые артефакты

- Все временные тестовые каталоги `Path.GetTempPath()` удалены в `Dispose()` соответствующих тестовых классов.
- Для независимой проверки Codex сохранены (в игнорируемом `.artifacts/`):
  - `.artifacts/APP-MES-08C-GET-PROVISION/red-tests.log` (доказательство RED)
  - `.artifacts/APP-MES-08C-GET-PROVISION/narrow-green-tests.log`
  - `.artifacts/APP-MES-08C-GET-PROVISION/infrastructure-unit.trx` и `infrastructure-unit.log`
  - `.artifacts/APP-MES-08C-GET-PROVISION/get-queries.log` и `get-fixture-profile.log`
  - `.artifacts/get-verification/14a23c1d99454c53894ab3be72ebfb4f` и `.artifacts/get-verification/ca7d1258b8204980951f6afafab3d9a2`
- `.artifacts/codex-8c-calculation` не затрагивался. Ошибок очистки нет.

## 5. Подтверждение остановки

Все команды задачи, сборки, тесты и записи в файлы задачи полностью остановлены до публикации `RESULT`. Коммиты, `git add`, `push` и `merge` не выполнялись.
