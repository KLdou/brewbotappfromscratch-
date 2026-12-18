# APP-MES-08C-GET-PROFILE-FIX-C1 · Отчёт Antigravity (Gemini)

- **Дата:** 2026-12-18
- **Ветка / HEAD:** `feat/application` / `b28cd63e22612c03e1c1fff8169192934a3882f0`
- **Рабочий корень:** `D:\Projects\brewbotappfromscratch`
- **Сессия:** `48736138-32dc-4928-8ec6-c65d6c5c8590` (`antigravity/file`)
- **Задание:** `APP-MES-08C-GET-PROFILE-FIX-C1` (plan `docs/superpowers/plans/2026-12-18-brew-actual-results-get-profile-fix-c1.md`, §§1–4; коррекция раунда 1 к `APP-MES-08C-GET-PROFILE-FIX`)
- **Среда:** Windows, .NET SDK `10.0.401`, EF Core `10.0.12`, Npgsql `10.0.3`, xUnit `2.9.3`, логических процессоров: **16**, настройки параллельности: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, сборка `-m`.
- **Context7 MCP:** недоступен в данной сессии Antigravity (инструменты Context7 не подключены). Использованные API .NET 10 / Npgsql `10.0.3` (`NpgsqlDbType.Numeric`, `NpgsqlBatchCommand`, `DBNull.Value`) и EF Core `10.0.12` сверены с закреплёнными версиями SDK/пакетов и действующим кодом репозитория.

## 1. Проверка исходного состояния до правок

- `.agent-exchange/STOP` отсутствует (`False`), `.agent-exchange/writer.lock` отсутствует (`False`); задача `APP-MES-08C-GET-PROFILE-FIX-C1` принята под lock (`sequence=319 → 320`, `READY → RUNNING`).
- `BRANCH=feat/application`, `HEAD=b28cd63e22612c03e1c1fff8169192934a3882f0`.
- Сверка 51 сохранённого файла по `.artifacts/APP-MES-08C-GET-PROFILE-FIX-codex/files.csv` (`CSV_SHA256=95c758393664741049b97554f633b1df59f170786c5b2850b0d30a38def4291c`): `CSV_ROWS=51 MISMATCHES=0`.
- `dotnet restore server/BrewBotApp.slnx --locked-mode`: `exit=0`, `2.05s`.

## 2. Выполненные изменения (строго в allowlist §4, 9 из 51 файлов + отчёт)

Проверка после всех правок и форматирования: `CHANGED_FROM_51=9 OUTSIDE_ALLOWLIST=0` (все остальные 42 файла из `files.csv` не изменились ни на байт; 11 старых снимков манифестов не затронуты).

### §1. Потеря 12 температур в `measurement_revision` при загрузке профиля

1. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetSeed.cs` (только `AddMeasurementRevision`):
   - Метод переведён в `internal static` (доступен тестам через существующий `InternalsVisibleTo`).
   - Добавлены параметризованные столбцы `("temperature_c", row.TemperatureC, NpgsqlDbType.Numeric)` и `("calibration_temperature_c", row.CalibrationTemperatureC, NpgsqlDbType.Numeric)` без констант, без подмены неизвестных значений и без изменения числа команд, порядка FK, транзакций, исходных данных или SHA данных.
2. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetSeedTests.cs`:
   - Добавлен тест `OwnerC_batch_binds_temperature_c_and_calibration_temperature_c_for_all_seven_measurement_revisions`: на реальном `CreateOwnerCBatch()` связывает все 7 `INSERT INTO brew.measurement_revision` с исходными строками `ActualResultFixtureData.CreateMeasurementRevisions()` по `id`, разбирает списки столбцов и параметров SQL, проверяет точные позиции `@temperature_c` и `@calibration_temperature_c`, тип `NpgsqlDbType.Numeric` и значения (6 раз `20m`/`20m` и 1 раз `DBNull.Value`/`DBNull.Value`).
   - Добавлен тест `AddMeasurementRevision_distinguishes_temperature_c_from_calibration_temperature_c_and_preserves_nulls`: напрямую вызывает реальный `ActualResultGetSeed.AddMeasurementRevision` на синтетических строках (`18m`/`20m` для различения полей и `null`/`null` для сохранения `DBNull.Value`).

### §2. Обратно совместимая проверка ранее поддержанных профилей

3. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultFixtureMismatch.cs`:
   - Добавлена функция `ResolveUnselectedProfile(string configuredProfileId)`: для `actual-results-v1` возвращает `inventory-history-v1`; для `inventory-history-v1` и пяти ранее поддержанных профилей (`baseline-v1`, `brew-plan-v1`, `brew-plan-resources-v1`, `brew-session-detail-v1`, `brew-measurement-v1`) возвращает `actual-results-v1`; неизвестные и неканонические по регистру/пробелам имена отвергает `InvalidOperationException`.
   - Добавлена функция `IsExpectedRefusal(...)`: сохраняет без ослабления строгую двустороннюю проверку `IsExpectedPairRefusal` для пары `inventory-history-v1 ↔ actual-results-v1`; для пяти ранее поддержанных профилей при кандидате `actual-results-v1` принимает только точный `InvalidOperationException` с точным несовпадением структурных `SchemaSha256` (`expected` / `live`) либо точным отказом `SELECT=False` без DML (`INSERT=False, UPDATE=False, DELETE=False, TRUNCATE=False`) на таблице разности (`unselected \ configured`), отвергая смену направления, неканонический регистр, неизвестные профили, чужой/переставленный SHA, DML-привилегии, общие таблицы, общие ошибки и drift-сообщения.
4. `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs`:
   - Сохранены имя, атрибуты, регистрация и остальные пять тестов. Шестой тест `Actual_results_and_inventory_history_profiles_are_not_interchangeable_on_the_active_store` вызывает `ActualResultFixtureMismatch.ResolveUnselectedProfile` и `ActualResultFixtureMismatch.IsExpectedRefusal`.
   - Проверка на утечку строки подключения использует `Assert.False(leaksConnectionString, ...)` вместо `Assert.DoesNotContain(configured.ReadConnectionString, ...)`, чтобы строка подключения не могла попасть в диагностику даже при падении проверки; непроверенный текст `error.Message` не передаётся в сообщение `Assert.True`.
5. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureMismatchTests.cs`:
   - Сохранены все прежние проверки `IsExpectedPairRefusal`.
   - Добавлены проверки всех 7 вариантов `ResolveUnselectedProfile`, 9 негативных вариантов (пустые, пробельные, неизвестные, неканонический регистр), позитивные проверки `IsExpectedRefusal` для всех 5 ранее поддержанных профилей (структурный SHA и 3 таблицы разности) и негативные контроли (обратное направление, регистр, неизвестный профиль, переставленный/чужой SHA, общие тексты, DML-привилегии, общая таблица `app_user`, drift).

### §3. Проверка реальных агрегаторов и обновление отпечатка снимка

6. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ActualResultFixtureProfileData.cs` (только доступность методов):
   - `ComputeManifest` и `ComputeOuterEncodedManifest` переведены из `private static` в `internal static`.
7. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureParityTests.cs`:
   - В `AppUser_recipe_and_recipe_version_detect_permutation_addition_removal_and_every_field_mutation` на каждой перестановке, добавлении, удалении и мутации каждого поля вызываются реальные агрегаторы (`ActualResultFixtureProfileData.Compose(...)` для `app_user` и `ActualResultFixtureProfileData.ComputeOuterEncodedManifest(...)` для `recipe` и `recipe_version`), и их `(TableName, RowCount, ContentSha256)` сверяются с независимым эталоном (`HashLf` / `HashOuterEncoded`), при сохранении покрытия всех полей, трёх владельцев, `ArchivedAt`, 33 таблиц и байт снимка.
8. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/actual-results-fixtures.manifest.json` и `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultReadFixtureProfileTests.cs` (только отпечаток):
   - Пересоздан штатным генератором из исходников после форматирования; единственная дельта в JSON — строка 177 (`fixtureSourceSha256`), вызванная изменением доступности двух методов в `ActualResultFixtureProfileData.cs`:
     - **FixtureSha256 (неизменен):** `7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7`
     - **SchemaSha256 (неизменен):** `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`
     - **FixtureSourceSha256:** `5802ee010aee20cc016686d0e24efe0c148e8fb643e715c525d259f4574dc7d6` → `48b0aabb18f3d1cdb4dfb5a8667e8509d6714e2ffb8709a40ce3e5ec0e0840be`
     - **SHA-256 файла снимка (до и после форматирования совпали побайтно):** `23cc5876868f5373623dc493fd94b84f87f796b6d01903f905d738c429568e8b` (`6103` байта, UTF-8 без BOM, только CRLF, `LONE_LF=False`, `LONE_CR=False`).

## 3. Команды и результаты проверок (16 логических CPU, Release / net10.0)

### TDD RED → GREEN (разделение фактического RED §§1–2 и зелёных контролей §3)

- **Фактический поведенческий RED (§§1–2, до исправления, без БД, `ActualResultGetSeedTests|ActualResultFixtureMismatchTests`):**
  `status=Failed passed=38 failed=12 skipped=0 total=50 wall=10.13s exit=1` (логи/TRX: `.artifacts/APP-MES-08C-GET-PROFILE-FIX-C1/red-narrow.{trx,log,err}`).
  - **2 отказа §1 (`ActualResultGetSeedTests`):** `OwnerC_batch_binds_temperature_c_and_calibration_temperature_c_for_all_seven_measurement_revisions` (`INSERT INTO brew.measurement_revision is missing temperature_c.`) и `AddMeasurementRevision_distinguishes_temperature_c_from_calibration_temperature_c_and_preserves_nulls` (отсутствие столбца `temperature_c`).
  - **10 отказов §2 (`ActualResultFixtureMismatchTests`):** 5 отказов `ResolveUnselectedProfile` для `baseline-v1`, `brew-plan-v1`, `brew-plan-resources-v1`, `brew-session-detail-v1`, `brew-measurement-v1` (текущее ограничение A/B-only выбрасывало `InvalidOperationException`) и 5 отказов `IsExpectedRefusal` на тех же пяти профилях (`Expected: True Actual: False`).
  - Ноль `NotImplementedException`, ноль ошибок компиляции и ноль отказов устаревшего снимка.
- **Контроли §3 (`ActualResultFixtureParityTests`):** проверяют уже корректную работу `Compose` и `ComputeOuterEncodedManifest` против независимого эталона; искусственная ошибка ради RED не вносилась.
- **Штатная генерация снимка в `.artifacts/APP-MES-08C-GET-PROFILE-FIX-C1/actual-results-fixtures.manifest.json`:** `exit=0`, `1.02s`.
- **Узкий пакет GREEN (`ActualResultFixture|ActualResultReadFixture|ActualResultGet`):**
  `status=Completed passed=343 failed=0 skipped=0 total=343 wall=34.57s trx=31.91s exit=0` (логи/TRX: `.artifacts/APP-MES-08C-GET-PROFILE-FIX-C1/green-narrow.{trx,log,err}`).

### Полный блок §4 (`GET-PROVISION`, после последней правки)

| Шаг | Команда | Exit | Время |
| --- | --- | ---: | ---: |
| 1 | `dotnet tool restore` | 0 | 1.39s |
| 2 | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 30.25s |
| 3 | `dotnet csharpier format .` | 0 | 2.03s |
| 4 | `powershell -NoProfile -File scripts/check-code-style.ps1` | 0 | 36.26s |
| 5 | `powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1` | 0 | 50.33s |
| 6 | `powershell -NoProfile -File artifacts/reusable/check-get-log-redaction.ps1` | 0 | 2.04s |
| 7 | `git diff --check` | 0 | 1.02s |
| 8 | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 5.05s |
| 9 | Повторная генерация и побайтовая сверка `actual-results-fixtures.manifest.json` после форматирования | 0 | 1.03s |

Параллельно из одной финальной Release-сборки (`--no-build` / `-NoBuild`, `MaxCpuCount=0`, `MaxParallelThreads=0`, с захватом точных кодов процессов через `System.Diagnostics.Process` до чтения TRX):

- `BrewBotApp.Infrastructure.Tests` (`--no-build`): `status=Completed passed=2743 failed=0 skipped=0 total=2743 wall=158.11s trx=156.19s exit=0` (TRX: `.artifacts/APP-MES-08C-GET-PROFILE-FIX-C1/s4-infra-final.trx`).
- `verify-get-queries.ps1` (`-ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching`, SELECT-only на A): `status=Completed passed=29 failed=0 skipped=0 total=29 wall=24.43s trx=17.63s exit=0` (TRX/доказательства: `.artifacts/get-verification/b0b2e68cdedc4f63a9821e6d833e8cae/results/get-tests.trx`).

## 4. Ограничения, очистка и подтверждение остановки

- **Ограничения / отложенные проверки:** повторный независимый Codex seed-probe 1156 свойств и весь §5 (подготовка/активация B и 21 GET-сценарий на B) не выполнялись и остаются за Codex. Другие живые БД, административные операции, обслуживание БД, изменение `.env`/настроек, мутирующие интеграционные наборы, `commit`, `push` и `merge` не выполнялись.
- **Очистка:** удалены временные логи предварительных сборок и подкаталог повторной генерации под `.artifacts/APP-MES-08C-GET-PROFILE-FIX-C1/` (`tool-restore-pre.*`, `csharpier-pre.*`, `build-ts.*`, `red-build.*`, `green-build.*`, `post-format/`). Сохранены доказательства для независимой приёмки Codex под `.artifacts/APP-MES-08C-GET-PROFILE-FIX-C1/` и `.artifacts/get-verification/b0b2e68cdedc4f63a9821e6d833e8cae`. Предыдущие отчёты, доказательства и файлы Codex не изменялись. Ошибок очистки нет.
- **Подтверждение остановки:** все задачные команды, сборки и записи полностью остановлены до публикации `RESULT`.
