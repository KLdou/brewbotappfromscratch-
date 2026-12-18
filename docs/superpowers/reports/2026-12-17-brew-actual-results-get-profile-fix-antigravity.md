# APP-MES-08C-GET-PROFILE-FIX · Отчёт Antigravity (Gemini)

- **Дата:** 2026-12-17
- **Ветка / HEAD:** `feat/application` / `e8eb984ebbcf9f86290acd6f1121f4e10c5901a9`
- **Рабочий корень:** `D:\Projects\brewbotappfromscratch`
- **Сессия:** `8cfdb4bb-fa2a-4471-b8b1-287fe7f60426` (`antigravity/file`)
- **Задание:** `APP-MES-08C-GET-PROFILE-FIX` (plan `docs/superpowers/plans/2026-12-17-brew-actual-results-get-profile-fix.md`, §§1–3)
- **Среда:** Windows, .NET SDK `10.0.401`, EF Core `10.0.12`, Npgsql `10.0.3`, xUnit `2.9.3`, логических процессоров: **16**, настройки параллельности: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, сборка `-m`.
- **Context7 MCP:** недоступен в данной сессии Antigravity (инструменты Context7 не подключены). Все использованные API .NET 10 / `System.Text.Json` (`JsonSerializerOptions.NewLine`) и EF Core `10.0.12` (`AsNoTracking`, явные проекции `Select`) сверены с закреплённым SDK `10.0.401` и фактическими тестами репозитория.

## 1. Проверка исходного состояния до правок

- `STOP=False` (на момент claim `sequence=314`; позже обнаружен `STOP=True` и получено указание пользователя завершить локальные шаги и зафиксировать `PAUSED`, не удаляя `STOP`).
- `HEAD=e8eb984ebbcf9f86290acd6f1121f4e10c5901a9`, ветка `feat/application`.
- Проверка 32 сохранённых файлов C4 по `.artifacts/APP-MES-08C-GET-PROVISION-C4-codex/files.csv`: `CSV_ROWS=32 MISMATCHES=0`.
- `dotnet restore server/BrewBotApp.slnx --locked-mode`: `exit=0`, `2.35s`.

## 2. Выполненные изменения (строго в allowlist §2)

### TestSupport (`server/tests/BrewBotApp.TestSupport/`)

1. `Fixtures/Reads/ActualResultFixtureEncoder.cs` — добавлен `EncodeAppUser(AppUserRow)` по всем 7 скалярным полям в порядке модели EF (`Id`, `DisplayName`, `IsAdmin`, `CreatedAt`, `UpdatedAt`, `ConcurrencyVersion`, `ArchivedAt`).
2. `Postgres/Reads/ActualResultFixtureQueries.cs` — добавлена явная untracked проекция `Users(BrewBotDbContext)` (`AsNoTracking`, без `JOIN`/`WHERE`/лишних полей) ровно по тем же 7 полям `AppUserRow`.
3. `Fixtures/Reads/ActualResultFixtureProfileData.cs`:
   - `recipe` (10) и `recipe_version` (12) вычисляются через `ComputeOuterEncodedManifest` (`RecipeReadFixtureData.EncodeRecipe` / `EncodeRecipeVersion`, сортировка `Ordinal`, внешнее `DeterministicRowEncoder.EncodeRow`, SHA-256 UTF-8 — идентично `ReadFixtureData.ComputeManifest`, без LF).
   - `Compose(...)` принимает `IEnumerable<AppUserRow> users`, заменяет и `app_user` (7 колонок, `Ordinal` + LF), и `brew_session` (18 колонок, `Ordinal` + LF), и требует точное множество 30 имён таблиц `inventory-history-v1` (отвергает замену `recipe` неизвестной таблицей при сохранении числа 30, дубли, потерю и лишние таблицы).
4. `Postgres/Reads/ActualResultReadFixtureProfile.cs` — добавлен пятый дополнительный SELECT (`ActualResultFixtureQueries.Users(context)`) и передача `users` в `Compose(...)`. Итого в `ComputeLiveTableManifestsAsync` выполняется **41 data SELECT** (36 из цепочки `inventory-history-v1` + 5 дополнительных: `app_user`, `brew_session`, `brew_calculation`, `calculation_measurement_input`, `calculation_usage_input`). Отмена, владение соединением (`contextOwnsConnection: false`) и лимиты клиентских запросов не изменены.
5. `Fixtures/Reads/ActualResultFixtureData.cs`:
   - Для всех гидрометрических ревизий (`Method == "Hydrometer"`) заданы `TemperatureC = 20m`, `CalibrationTemperatureC = 20m`, `InstrumentOffset = null`, `InstrumentOffsetUnit = null`.
   - Исправлены синтетические `MeasurementCorrectionRow` по контракту 8B: `hydrometer_temp_lyons` и `unit_conversion_volume` версии `1.0.0` (все 6 записей, `State = "Calculated"`).
   - Для `CalcInputLegacyNullRole` использована уже существовавшая `RevOg1` (`CreatedAt = 11:15 < 11:30`), чьё измерение `MeasOg` имеет нынешний явный выбор `SelOg` (`Role = "OG"`), при сохранении `Role = null` и `CorrectionId = null` (невыбранная `MeasLegacyUnlabelled` / `RevLegacy1` сохранена).
   - Для `StepHistoricalBoil` (v2) отделено время правки `UpdatedAt = 2026-12-15T11:35:00Z` (строго после снимка v1 `11:30` и до `11:45`) от исправленного `ActualEndAt = 11:20`; снимок v1 (`11:00`), историческая FG, прогноз (`12:00`), указатель и равные даты `11:30` не изменены.
6. `Postgres/Reads/ReadDatabaseManifest.cs` — добавлены изолированные `crlfJsonOptions` (`NewLine = "\r\n"`), `CrlfSerializerNewLine` и `ToCrlfJson()`. Старый `ToJson()` и старые профили не затронуты.
7. `Program.cs` — в `generate-manifest` для `actual-results-v1` запись выполняется через `manifest.ToCrlfJson()` в UTF-8 без BOM (`new UTF8Encoding(false)`).
8. `Postgres/Reads/ActualResultFixtureMismatch.cs` — добавлен чистый тестовый предикат `IsExpectedPairRefusal(...)` (не входит в генератор и отпечаток исходников), принимающий только точный `InvalidOperationException` для пары `inventory-history-v1` / `actual-results-v1` с точным несовпадением структурных SHA, отказом `SELECT=False` без DML на конкретной таблице разности или доказанным расхождением данных/миграций пары.
9. `Fixtures/Reads/actual-results-fixtures.manifest.json` — перегенерирован после форматирования исходников (`6103` байта, UTF-8 без BOM, стабильный CRLF, `LONE_LF=False`, `LONE_CR=False`). Ни один из 11 старых файлов манифестов не изменился ни на байт.
10. `Postgres/Reads/ActualResultGetSnapshot.cs`, `Postgres/Reads/ActualResultGetMaintenance.md`, `Postgres/Reads/ReadFixtureProfiles.md` — обновлены новый `FixtureSha256` и документация по 41 data SELECT и формату снимка.

### Тесты (`BrewBotApp.Infrastructure.Tests` и `BrewBotApp.Get.IntegrationTests`)

1. Новые: `ActualResultFixtureParityTests.cs`, `ActualResultFixtureCorrectionTests.cs`, `ActualResultFixtureMismatchTests.cs`.
2. Обновлённые: `ActualResultFixtureDataTests.cs`, `ActualResultFixtureEncoderTests.cs`, `ActualResultFixtureProfileDataTests.cs`, `ActualResultFixtureProjectionTests.cs`, `ActualResultReadFixtureProfileTests.cs`, `ReadFixtureProfileReadTests.cs` (уточнён только `Actual_results_and_inventory_history_profiles_are_not_interchangeable_on_the_active_store` с проверкой активного preflight и `ActualResultFixtureMismatch.IsExpectedPairRefusal`), `ActualResultFixtureIdentity.cs` (только новый SHA).

## 3. Сводка дельт нового снимка `actual-results-v1`

- **Schema SHA-256 (неизменен):** `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`
- **MigrationSourceSha256 (неизменен):** `6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919`
- **FixtureSha256:** `0a60ea2c7e6c084b62fb017e82ada13e0530d90ee43ef0950a16d1d8214f6434` → `7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7`
- **FixtureSourceSha256:** `cd9c997a3f8056f757a5814b782d92df10ab0f8efb049aed8fedf4bc697b86ad` → `5802ee010aee20cc016686d0e24efe0c148e8fb643e715c525d259f4574dc7d6`
- **SHA-256 файла `actual-results-fixtures.manifest.json`:** `08606333dec7ca83f8a60d945042190a395ee98e53113843da50f8448380203c` (6103 bytes, UTF-8 no-BOM, CRLF only)
- **Изменённые таблицы (7 из 33; остальные 26 без изменений):**
  - `app_user` (3→3): `a03e3ec695b0c902...` → `55b8f59330338f8e8fed0bad44b9086262abeae50b6eec4185a727c883e6a442` (переход на 7-колоночный SELECT с `archived_at`, Ordinal + LF)
  - `recipe` (10→10): `57f484451be8573f...` → `d63d2ae35535fce61b680bdb8eb4b6b39e9e1be627d32d720509d376661a11d1` (внешний `DeterministicRowEncoder.EncodeRow`, совпало с зондом Codex)
  - `recipe_version` (12→12): `33e376b253c4a5b0...` → `fa1c54bb3224a4e7e7fff32c77595ffa11ab73be458fdb0220f0c44ae3285a9a` (внешний `DeterministicRowEncoder.EncodeRow`, совпало с зондом Codex)
  - `brew_session_step` (5→5): `13c875eef6a6c4e5...` → `c438d7a39986477fd28266d1d74cec91f89b45ac877ef8a95c11195e5d045f1b` (`StepHistoricalBoil.UpdatedAt` 11:20 → 11:35)
  - `calculation_measurement_input` (7→7): `549e9f7b3837cd9e...` → `bb65b484c98bf6d2f672caf0fa01531d07c10b31cc0be669eb5e71a674d880f2` (`CalcInputLegacyNullRole` → `RevOg1`)
  - `measurement_revision` (18→18): `317b62d26c20dca6...` → `959b7d0139eac142f8222c7342e3da0f6805b00f82798dd176f3fb1c3d9cd741` (гидрометры 20 °C / 20 °C)
  - `measurement_correction` (10→10): `5450967a13de42e1...` → `f2403431a0a1bb4a0f173363f3cdafb4e594c5279bc7f2a034c72bdae09296c7` (ключи 8B `hydrometer_temp_lyons` / `unit_conversion_volume` v1.0.0)

## 4. Команды и результаты проверок (16 логических CPU, Release / net10.0)

### TDD RED → GREEN (узкий пакет `ActualResultFixture|ActualResultReadFixture|ActualResultGet`)

- **RED (до реализации, с минимальным каркасом):** `status=Failed passed=211 failed=104 skipped=0 total=315 trx=11.65s exit=1` (подтверждены поведенческие отказы во всех новых тестах `Correction`, `Data`, `Encoder`, `Mismatch`, `Parity`, `ProfileData`, `Projection` и детект устаревания снимка в `ReadFixtureProfile` / `ActualResultGet*`; зелёные контроли: `ActualResultFixtureContractTests` 32/32, `ActualResultGetCommandTests` 19/19, `ActualResultGetSeedTests` 6/6, 11 негативных случаев `Mismatch`). Логи/TRX: `.artifacts/APP-MES-08C-GET-PROFILE-FIX/red-narrow.{trx,log,err}`.
- **Генерация в изолированный путь:** `dotnet build server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c Release -m --no-restore` (`exit=0`) и `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile actual-results-v1 .artifacts/APP-MES-08C-GET-PROFILE-FIX/actual-results-fixtures.manifest.json` (`exit=0`).
- **GREEN (узкий пакет):** `status=Completed passed=315 failed=0 skipped=0 total=315 wall=48.99s trx=32.84s exit=0`. Логи/TRX: `.artifacts/APP-MES-08C-GET-PROFILE-FIX/green-narrow.{trx,log,err}`.

### Заключительный блок §4 (`GET-PROVISION`, после последней правки)

| Шаг | Команда | Exit | Время |
| --- | --- | ---: | ---: |
| 1 | `dotnet tool restore` | 0 | 0.70s |
| 2 | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 28.27s |
| 3 | `dotnet csharpier format .` | 0 | 1.42s |
| 4 | `powershell -NoProfile -File scripts/check-code-style.ps1` | 0 | 35.04s |
| 5 | `powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1` | 0 | 49.60s |
| 6 | `powershell -NoProfile -File artifacts/reusable/check-get-log-redaction.ps1` | 0 | 1.78s |
| 7 | `git diff --check` | 0 | 0.10s |
| 8 | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 16.97s |

Параллельно из одной Release-сборки (`--no-build` / `-NoBuild`, `MaxCpuCount=0`, `MaxParallelThreads=0`, с захватом точных кодов процессов через `System.Diagnostics.Process` до чтения TRX):

- `BrewBotApp.Infrastructure.Tests` (`--no-build`): `status=Completed passed=2715 failed=0 skipped=0 total=2715 wall=158.11s trx=156.26s exit=0` (TRX: `.artifacts/APP-MES-08C-GET-PROFILE-FIX/s4-infra-final.trx`).
- `verify-get-queries.ps1` (`-ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching`, SELECT-only на старой A): `status=Completed passed=29 failed=0 skipped=0 total=29 wall=22.58s trx=17.05s exit=0` (доказательства: `.artifacts/get-verification/094b53bf951b4dd1ad8862ef78f44727`).

## 5. Ограничения, очистка и статус остановки

- **Ограничения / отложенные проверки:** живая проверка `actual-results-v1` на новой базе B и весь §5 (`prepare-actual-results-get`, `select-actual-results-get`, 21 сценарий на B) не выполнялись и остаются за Codex. Запуск на Linux не выполнялся; независимость сериализации от разделителя ОС подтверждена явной настройкой `JsonSerializerOptions.NewLine = "\r\n"` и сравнением байт. Административные действия, обслуживание БД, мутирующие интеграционные наборы, `commit`, `push` и `merge` не выполнялись.
- **Очистка:** удалены промежуточные логи первого параллельного прогона (`s4-infra.{trx,log,err}`, `s4-get.{log,err}`, `tool-restore-1.*`, `csharpier-1.*`, пустой каталог `s4-get` и промежуточный каталог `.artifacts/get-verification/4e5bb0bc8d0944c899f2434008daeff6`). Сохранены итоговые доказательства для независимой приёмки Codex под `.artifacts/APP-MES-08C-GET-PROFILE-FIX/` и `.artifacts/get-verification/094b53bf951b4dd1ad8862ef78f44727`. Ошибок очистки нет.
- **Остановка и пауза:** все фоновые и задачные команды и записи полностью остановлены. Файл `.agent-exchange/STOP` проверен и сохранён без удаления. В `.agent-exchange/mailbox.json` зафиксировано состояние `PAUSED` (`resume_state=RUNNING`, `recipient=User`) по прямому указанию пользователя.
