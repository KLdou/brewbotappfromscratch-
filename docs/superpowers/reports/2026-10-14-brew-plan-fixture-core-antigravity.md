# Отчёт об исполнении: PREP-PLAN-GET-01A (Isolated BrewPlan Candidate Fixture Core)

- **Задача:** `PREP-PLAN-GET-01A` (Isolated BrewPlan candidate fixture factories and complete persisted-field encoding).
- **Исполнитель:** Antigravity (Gemini).
- **Сессия:** `31577e17-e018-4467-8223-3612192a31a8`.
- **Ветка:** `feat/application` (primary checkout `D:\Projects\brewbotappfromscratch`).
- **Базовый коммит:** `f968747ac1ec2dda1125755518999b7b08cef483`.
- **План:** `docs/superpowers/plans/2026-10-14-brew-plan-fixture-core.md`.
- **RED-отчёт Codex:** `docs/superpowers/reports/2026-10-14-brew-plan-fixture-core-red-codex.md`.
- **Дата:** 2026-10-14.

---

## 1. Исходная цель и границы задачи

Реализация изолированного набора кандидатов-фикстур для среза чтения рецептурных планов варки (`BrewPlan` list / detail с текущей и явно запрошенной исторической ревизией, а также ссылкой на фактическую сессию варки).

### Границы и исключения:
- Задача включает исключительно чистые модульные фабрики данных и детерминированные энкодеры строк БД в `BrewBotApp.TestSupport`.
- Не затрагиваются и не подключаются активный 16-табличный профиль фикстур и манифест `read-fixtures.manifest.json`.
- Никаких операций с базой данных (подключений, миграций, сидинга, сброса, создания/удаления БД или использования ролей администратора).
- Никаких изменений прикладных запросов, runtime-адаптеров, каталога инструментов агентов (`docs/agent-tools/`) или моделей сущностей.
- Замороженные тесты Codex (`BrewPlanFixtureCoreTests.cs`) не изменялись и не ослаблялись.

---

## 2. Изменённые и созданные файлы

1. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanFixtureIds.cs`:
   - Создан вспомогательный класс изолированных идентификаторов (префиксы GUID: `0000000f` для планов 1–8, `00000010` для ревизий 1–10, `00000011` для ингредиентов 1–10, `00000012` для шагов 1–10, `00000013` для сессий 1–5).
2. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanReadFixtureData.cs`:
   - Полная замена каркаса Codex реализацией:
     - `CreateBrewPlans()`: 8 строк `BrewPlanRow` (P1..P7 для Owner A, P8 для Owner B; статусы Draft, Planned, Started, Completed, Cancelled; расписания Unscheduled, Date, Instant; архивирование P7; ConcurrencyVersion 1).
     - `CreateBrewPlanRevisions()`: 10 строк `BrewPlanRevisionRow` (R1..R10; R3 с известными целевыми параметрами и стилем `BohemianPilsnerStyle`; R5 с граничными нулевыми параметрами `0` volume/OG/FG/ABV/IBU/Color/efficiency; остальные ревизии с null-целями).
     - `CreateBrewPlanIngredients()`: 10 строк `BrewPlanIngredientRow` (по 2 на ревизии R2, R3, R4, R5, R10; нечётные — Mash / `PilsnerMalt`, чётные — Boil / `SaazHop`, I3 — декларация `Adjunct` с производителем/страной/формой/помолом, I4 — `OwnerAUnmappedPackage` с концентрацией и плотностью, I10 — `OwnerBPackage` с нулевым количеством и `PropertyBasis="Unknown"`).
     - `CreateBrewPlanSteps()`: 10 строк `BrewPlanStepRow` (по 2 на ревизии; нечётные — Timed, чётные — Action с привязкой `ParentStepId` к предыдущему нечётному шагу; S3 с параметрами затирания 65 °C, pH 5.2–5.4, плотностью; S4 с нулевой длительностью).
     - `CreateBrewSessions()`: 5 строк `BrewSessionRow` (для P3..P7; статусы Brewing, Fermenting, Packaging, Completed, Cancelled; привязка к замороженным ревизиям; S4 с `CompletedAt` и `ArchivedAt`, S5 с `CancelledAt` и отключёнными напоминаниями).
     - Каждый вызов фабрик возвращает независимые новые экземпляры строк.
     - Детерминированные энкодеры: `EncodeBrewPlan` (19 колонок), `EncodeBrewPlanRevision` (19 колонок), `EncodeBrewPlanIngredient` (31 колонка), `EncodeBrewPlanStep` (20 колонок), `EncodeBrewSession` (17 колонок). Все колонки закодированы в строгом физическом порядке колонок PostgreSQL с использованием `DeterministicRowEncoder`. При передаче `null` выбрасывается `ArgumentNullException`.
     - `ComputeAdditionalTableManifests()`: вычисление изолированных записей манифестов (таблицы `brew_plan`, `brew_plan_revision`, `brew_plan_ingredient`, `brew_plan_step`, `brew_session`; подсчёт строк и вычисление SHA256-хеша ordinally отсортированных строк, объединённых переносом строки).
3. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanFixtureCore.md`:
   - Документация назначения, изоляции, структуры кандидатов-фикстур, схемы энкодеров и отложенного доказательства в живой БД.

---

## 3. Выполненные команды и результаты верификации

### 3.1. Восстановление инструментов и проверка стиля кода
- `dotnet tool restore` — успешно (dotnet-ef 10.0.12, csharpier 1.3.0).
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` — exit 0, без нарушений.
- `dotnet csharpier format .` — exit 0, отформатировано 399 файлов за 768 ms.
- `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` — exit 0, проверено 399 файлов за 1597 ms.

### 3.2. Сборка решения
- `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`
  - Exit code: 0
  - Warnings: 0, Errors: 0
  - Elapsed: 12.83 s
  - Процессоров: 16 logical cores.

### 3.3. Запуск чистых тестов Infrastructure
- **Команда:**
  ```powershell
  dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter "FullyQualifiedName~BrewPlanFixtureCoreTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests" --logger "trx;LogFileName=brew-plan-fixture-core-tests.trx" --results-directory "D:\Projects\brewbotappfromscratch\.artifacts\brew-plan-fixture-core\18d05ffb25f44a25b2570e6e73a52964" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
  ```
- **Результат:**
  - Total tests: 271
  - Passed: 271
  - Failed: 0
  - Skipped: 0
  - Duration: 5 s (host test runner duration)
  - TRX-отчёт сохранён в `.artifacts/brew-plan-fixture-core/18d05ffb25f44a25b2570e6e73a52964/brew-plan-fixture-core-tests.trx`.

### 3.4. Проверка синтаксиса diff и неизменности защищённых файлов
- `git diff --check` — exit 0, вывод чист.
- Сверка контрольных сумм по `.agent-exchange/plan-fixture-core-red-lock.json`:
  - `AGENTS.md`: `f6209d74639f9af08b9754746232300461128e78bcf1d92a4f72f0b5ed0c67f1` — OK
  - `docs/architecture/2026-10-09-infrastructure-review.md`: `ba76e69448efcc267a4586c22b638c2e03b09edc65bb7b4cb84d6538cae886a9` — OK
  - `.env.get-tests.local`: `962f577c84040e7ce5ae65c89f42cbe066bcc6b75e3619b60f682f90322de171` — OK
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json`: `9761bfb36da88413654cae9825a562d8ca0fbff2f05a370f495b70b714b755c3` — OK
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureData.cs`: `2d6e16d0b5e4961d38406e5a6a47764199f4e08574fcef97934afe54acd6f034` — OK
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureIds.cs`: `6b367c330b267c333c78f4fe6c1accf6578bf4b5e00884079f47e109a9c87066` — OK
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/DeterministicRowEncoder.cs`: `2ca6968a32df8d178daa6cd1091bc82b6a9e9c8e7331b34f18b00d1d9a1a7dfb` — OK
  - `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseManifest.cs`: `950b5185c4462519ac7a01f3f2eb2ea3f7e97d9bfbe8897eda7376f383be9d95` — OK
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureCoreTests.cs`: `260671554650538cca03da542366ee564d36f6972069bee8c73aa45e33a45272` — OK

---

## 4. Ограничения

- Фикстуры кандидатов являются изолированной модульной библиотекой.
- Набор данных не зарегистрирован в активном 16-табличном профиле `read-fixtures.manifest.json`.
- Настоящие запросы чтения `BrewPlan` (list/detail), а также наполнение постоянной тестовой базы данных и проверка FK в PostgreSQL не входили в объём данной задачи и будут реализованы в последующих шагах.

---

## 5. Очистка временных ресурсов

- Все сырые артефакты и лог TRX сохранены в директории `.artifacts/brew-plan-fixture-core/18d05ffb25f44a25b2570e6e73a52964/`.
- Никакие ранее сохранённые доказательства Codex (`.artifacts/brew-plan-fixture-core/codex-red-ac628577cb60454ebd7cd02ac2279a86`) не удалялись.
- Базы данных PostgreSQL не создавались и не удалялись.

---

## 6. Подтверждение остановки и готовности к передаче

- Все задачи, скрипты, тестовые процессы и фоновые команды полностью остановлены (`commands_stopped: true`).
- Запись в файлы исходного кода завершена.
- В соответствии с решением пользователя («One Gemini task today, then Luna») данная задача является единственным назначением Gemini на сегодня. После публикации данного результата управление переходит к независимому ревью Codex и последующему назначению внутренней Luna без повторного захвата задач со стороны Gemini.
