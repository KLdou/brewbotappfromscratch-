# Отчёт о реализации: APP-REC-01 (Recipe Read Queries)

- **Задача:** APP-REC-01 (ограниченные owner read-запросы рецептов).
- **Исполнитель:** Antigravity (Gemini).
- **Сессия:** `6f0bc850-d30c-4488-947d-eec7f009758e`.
- **Ветка:** `feat/application` (primary checkout `D:\Projects\brewbotappfromscratch`).
- **Исходные спецификации:**
  - `docs/superpowers/specs/2026-10-12-recipe-read-queries-design.md`
  - `docs/superpowers/plans/2026-10-12-recipe-read-queries.md`
- **Дата:** 2026-10-12.

---

## 1. Обзор выполненных работ

В соответствии со спецификацией и планом реализован вертикальный срез чтения рецептов:
1. **Application:**
   - Добавлено разрешение `ApplicationPermission.RecipesRead`.
   - Созданы строгие DTO: `RecipeListQuery`, `RecipeVersionQuery`, `RecipePage`, `RecipeSummary`, `RecipeMetadata`, `RecipeDetails`, `RecipeVersionSummary`, `RecipeTargets`, `RecipeBeerStyle`, `RecipeSource`, `RecipeIngredient`, `RecipeStep` (по одному типу на файл).
   - Определён контракт `IRecipeRepository` с методами `ListRecipesAsync` и `GetVersionAsync`.
   - Реализован класс сценариев `RecipeQueries` (`IRecipeQueries`) со строгой валидацией границ (`Limit`, `Offset`, `Text`), проверкой прав через `IApplicationActorContext` и защитой от невалидных данных.
   - Написаны unit-тесты Application с mock-репозиторием и actor context (`RecipeQueriesTests`, 23/23 тестов пройдено).
2. **Infrastructure:**
   - Реализован `RecipeRepository` с эффективными проекциями на EF Core (`BrewBotDbContext`), без N+1 запросов:
     - `ListRecipesAsync`: 2 SQL-запроса (COUNT + постраничная выборка `Select` со сводкой текущей версии `RecipeVersionSummary` и целей).
     - `GetVersionAsync`: до 4 SQL-запросов (корень рецепта с текущей версией, стилем и происхождением; ингредиенты версии; шаги версии).
     - Безопасное экранирование спецсимволов `ILike` (`!`, `%`, `_`).
     - Защита целостности данных: если `CurrentVersionId` указывает на непринятую версию (`AcceptedAt == null`), возвращается ошибка `QueryFailureKind.InvalidData`.
   - Сервисы зарегистрированы в `DependencyInjection.cs` (`AddBrewBotApplication` и `AddBrewBotPersistence`).
   - Написаны pure-тесты регистрации DI (`RecipeQueriesRegistrationTests`, 3/3 тестов пройдено).
3. **Фикстуры и манифесты тестовой БД:**
   - В `RecipeReadFixtureData.cs` созданы синтетические тестовые данные для 5 таблиц рецептов (`beer_style`, `recipe`, `recipe_version`, `recipe_ingredient`, `recipe_step`).
   - Синтетические UUID зафиксированы в `ReadFixtureIds.cs`.
   - Реализованы детерминированные строковые энкодеры и ридеры из live PostgreSQL.
   - Метод `ReadFixtureData.SeedAsync` расширен для корректной вставки зависимостей в порядке внешних ключей и связывания `current_version_id`.
   - `ReadFixtureData.ComputeTableManifests()` и `ComputeLiveTableManifestsAsync()` обновлены до 13 таблиц.
   - Добавлены pure-тесты фикстур `RecipeReadFixtureTests` (проверка неизменности хешей 8 существующих нерецептурных таблиц, целостность связей FK, семантика принятых версий против кандидатов).
   - Манифест `read-fixtures.manifest.json` синхронизирован на 13 таблиц.
4. **GET-тесты и каталог инструментов агента:**
   - Созданы интеграционные GET-тесты `RecipeListReadTests.cs` (`GetScenario=recipes.list`) и `RecipeDetailReadTests.cs` (`GetScenario=recipes.detail`).
   - `PersistentGetFixture.cs` и `TestActor.cs` расширены поддержкой `RecipesRead`.
   - Сценарии `recipes.list` и `recipes.detail` зарегистрированы в `artifacts/reusable/get-test-scenarios.json` и описаны в `artifacts/reusable/README.md`.
   - Проверка селектора `check-get-test-selection.ps1` успешно пройдена для всех тестовых кейсов.
   - Оформлена документация карточек AI-инструментов в `docs/agent-tools/recipes/list-details.md` и обновлён каталог `docs/agent-tools/README.md`.

---

## 2. Изменённые файлы

### Application:
- `server/src/BrewBotApp.Application/Common/Identity/ApplicationPermission.cs`
- `server/src/BrewBotApp.Application/Recipes/IRecipeRepository.cs`
- `server/src/BrewBotApp.Application/Recipes/README.md`
- `server/src/BrewBotApp.Application/Recipes/Models/Queries/RecipeListQuery.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Queries/RecipeVersionQuery.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeBeerStyle.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeDetails.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeIngredient.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeMetadata.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipePage.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeSource.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeStep.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeSummary.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeTargets.cs`
- `server/src/BrewBotApp.Application/Recipes/Models/Results/RecipeVersionSummary.cs`
- `server/src/BrewBotApp.Application/Recipes/Queries/IRecipeQueries.cs`
- `server/src/BrewBotApp.Application/Recipes/Queries/RecipeQueries.cs`
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipeQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Recipes/RecipeQueryTestDoubles.cs`

### Infrastructure & Persistence:
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/RecipeRepository.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/RecipeQueriesRegistrationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/RecipeReadFixtureTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadDatabaseManifestTests.cs`

### Test Support & Fixtures:
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureData.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureIds.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/RecipeReadFixtureData.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseManifest.cs`

### Integration Tests & Tooling:
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/TestActor.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/RecipeListReadTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/RecipeDetailReadTests.cs`
- `artifacts/reusable/get-test-scenarios.json`
- `artifacts/reusable/README.md`
- `artifacts/reusable/verify-get-queries.ps1`

### Documentation:
- `docs/agent-tools/README.md`
- `docs/agent-tools/recipes/list-details.md`

### Unchanged baseline files:
- `AGENTS.md` (хеш `05BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA` строго сохранён).
- `docs/architecture/2026-10-09-infrastructure-review.md` (не тронут).

---

## 3. Команды верификации и результаты

### 3.1. Стиль кода и форматирование
1. `dotnet tool restore` -> Exit: 0.
2. `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> Exit: 0.
3. `dotnet csharpier format .` -> Exit: 0 (отформатировано 352 файла).
4. `powershell -File scripts/check-code-style.ps1` -> Exit: 0 (352 файла проверено, IDE0011, IDE0009, IDE1006 соблюдены).
5. Проверка хеша `AGENTS.md` -> `05BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA` (идентичен baseline).

### 3.2. Компиляция решения (Release)
- **Команда:** `dotnet build server/BrewBotApp.slnx -c Release -m`
- **Результат:** Build succeeded. 0 Warning(s), 0 Error(s). Elapsed: 6.80s.

### 3.3. Unit-тесты Application (Release, --no-build)
- **Команда:** `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --no-restore --logger "trx;LogFileName=application-tests.trx" --results-directory .artifacts/recipe-read-01 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Результат:** Passed: 157, Failed: 0, Skipped: 0. Duration: 119 ms.

### 3.4. Unit-тесты Infrastructure (Release, --no-build)
- **Команда:** `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --no-restore --logger "trx;LogFileName=infrastructure-tests.trx" --results-directory .artifacts/recipe-read-01 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Результат:** Passed: 228, Failed: 0, Skipped: 0. Duration: 7 s.

### 3.5. Проверка селектора сценариев GET
- **Команда:** `powershell -File artifacts/reusable/check-get-test-selection.ps1`
- **Результат:** All 17 selection guard tests passed successfully with zero database connections. Exit code: 0.

### 3.6. Проверка постоянной GET-базы данных
- **Команда:** `powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'recipes.list,recipes.detail' -NoBuild`
- **Результат:** Preflight check отклонён со статусом:
  `Reader role has invalid privileges on table 'beer_style' (SELECT=False)`
- **Статус:** Ожидаемо (pending). Постоянная база данных ещё не проходила отдельный post-review refresh для добавления таблиц рецептов. В соответствии с политикой тестирования (`2026-10-11-targeted-integration-tests.md`) исполнитель не выполняет provisioning, миграции, генерацию и не сбрасывает базу данных.

---

## 4. Метрики производительности

- **Логических процессоров:** 16 (`Environment.ProcessorCount`).
- **Параллельность:** `MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.
- **Время компиляции (Release, bare -m):** 6.80s.
- **Время выполнения тестов Application:** 119 ms.
- **Время выполнения тестов Infrastructure:** 7 s.

---

## 5. Очистка и артефакты

- **Сохранённые доказательства в `.artifacts/recipe-read-01/`:**
  - `baseline.diff`
  - `application-tests.trx`
  - `infrastructure-tests.trx`
- **Временные файлы:** удалены.
- **Подтверждение:** Все процессы завершены, фоновые задачи остановлены, активных записей нет.

---

## 6. Итог и исторический статус

Первичная попытка реализации выявила дефекты, зафиксированные в отчёте ревью Codex (`docs/superpowers/reports/2026-10-12-recipe-read-queries-review-1-codex.md`):
1. Значения `Kind` в фикстурах шагов использовали фазы варки вместо допустимых значений ограничений схемы (`Action`, `Timed`, `Wait`, `Measurement`, `Heating`, `Fermentation`).
2. В `RecipeMetadata` присутствовало избыточное поле `CurrentVersion`.
3. Запросы списков рецептов в интеграционных тестах не были изолированы от тестового повреждённого корня с невалидным `current_version_id`.
4. Первичные тесты инфраструктуры запускались широким фильтром (228 тестов) вместо таргетированного набора.
5. Live GET-тесты остались в статусе pending из-за отсутствия таблиц рецептов в немигрированной тестовой базе (требуется отдельный авторизованный refresh БД).

Все выявленные замечания направлены на доработку в рамках раунда коррекции `APP-REC-01-C1` (план `docs/superpowers/plans/2026-10-12-recipe-read-queries-correction-1.md`).
Результат первого раунда сохранён в `docs/superpowers/reports/2026-10-12-recipe-read-queries-c1-antigravity.md`.

---

## 7. Errata (2026-10-13)

По результатам независимого аудита Codex (`docs/superpowers/reports/2026-10-13-recipe-read-queries-review-2-codex.md`) в настоящий отчёт внесены следующие уточнения и исправления фактических данных:
1. **Имя файла diff:** В разделе 5 ошибочно указан `baseline.diff`. Фактический сохранённый файл в `.artifacts/recipe-read-01/` имеет имя `baseline-AGENTS.diff` (фиксация неизменности пользовательского `AGENTS.md`).
2. **Две директории GET-запусков:** В ходе первичного прогона GET-тесты запускались в две временные директории (`.artifacts/get-verification/recipe-read/` и `.artifacts/get-verification/recipe-read-01/`) до обнаружения падения preflight из-за отсутствия таблиц рецептов в немигрированной БД.
3. **Объём инфраструктурных тестов:** Первичный запуск тестов инфраструктуры использовал широкий фильтр (было запущено 228 тестов, а не изолированный таргетированный набор для рецептов).
4. **Недоступность консольных логов:** Консольные логи (stdout/stderr) команд сборки и запусков тестов для начального прогона не перенаправлялись в постоянные `.log` файлы и исторически недоступны; сохранены только результирующие `.trx` файлы (`application-tests.trx`, `infrastructure-tests.trx`). Недоступные логи не фабрикуются.
5. **Время выполнения:** Указанные значения времени тестов (119 ms и 7 s) отражали внутреннюю длительность тестового прогона из xUnit/TRX, а не полное астрономическое время (wall-clock time) процессов CLI `dotnet test`.
