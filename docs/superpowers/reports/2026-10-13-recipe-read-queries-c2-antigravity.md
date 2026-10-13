# Отчёт о коррекции: APP-REC-01-C2 (Recipe Fixture & Read-Contract Corrections)

- **Задача:** `APP-REC-01-C2` (раунд коррекции 2 фикстур, контрактов и проверок чтения рецептов).
- **Исполнитель:** Antigravity (Gemini).
- **Сессия:** `6f0bc850-d30c-4488-947d-eec7f009758e`.
- **Ветка:** `feat/application` (primary checkout `D:\Projects\brewbotappfromscratch`).
- **Базовый коммит:** `49a7ca7b0d1588608ed648481447395984b954ea`.
- **План:** `docs/superpowers/plans/2026-10-13-recipe-read-queries-correction-2.md`.
- **Отчёт ревью Codex:** `docs/superpowers/reports/2026-10-13-recipe-read-queries-review-2-codex.md`.
- **Дата:** 2026-10-13.

---

## 1. Выполненные исправления и результаты

### 1.1. Исправление P1: Валидация enum фикстур по словарю каталога БД
- В `RecipeReadFixtureTests.cs` добавлен чистый модульный тест `Recipe_fixture_enums_strictly_match_catalog_check_constraint_vocabulary`, проверяющий соответствие всех строковых enum-значений фикстур ограничениям `CHECK` схемы PostgreSQL (без произвольного SQL-парсинга, на основе именованных словарей ограничений):
  - Рецепт: `ck_recipe_visibility`, `ck_recipe_state`.
  - Версия рецепта: `ck_recipe_version_volume_target_basis`, `ck_recipe_version_gravity_target_basis`, `ck_recipe_version_efficiency_basis`.
  - Ингредиент: `ck_recipe_ingredient_unit`, `ck_recipe_ingredient_kind`, `ck_recipe_ingredient_stage`, `ck_recipe_ingredient_extract_basis`, `ck_recipe_ingredient_value_concentration_basis`, `ck_recipe_ingredient_grain_state`.
  - Шаг: `ck_recipe_step_kind`, `ck_recipe_step_expected_measurement`.
- **RED-прогон:** Тест был запущен до исправления значения `ConcentrationBasis = "Weight"` для ингредиента `OwnerAIngredient3`. Получено ожидаемое падение:
  `Recipe ingredient ConcentrationBasis 'Weight' violates constraint ck_recipe_ingredient_value_concentration_basis (MassFraction, VolumeFraction, Unknown)`.
  Вывод RED-прогона сохранён в `.artifacts/recipe-read-01/c2-7b24e6a1/red-enum-guard.log`.
- **GREEN-прогон:** Значение `ConcentrationBasis` в `RecipeReadFixtureData.cs` обновлено на `MassFraction`, соответствующее утверждение внесено в `RecipeDetailReadTests.cs`. Тест успешно пройден за 46 ms.

### 1.2. Дискриминирующие значения фикстур и синтетический несмапленный ингредиент
- В `ReadFixtureIds.cs` зарегистрирован идентификатор `OwnerAUnknownTargetsIngredient` (`00000008-0000-0000-0000-000000000030`).
- В `RecipeReadFixtureData.cs`:
  - Для `OwnerAIngredient1` добавлено `ColorEbc = 3.123456m`.
  - Для `OwnerAIngredient3` заданы шестизначные дискриминирующие значения: `Amount = 150.123456m`, `DensityGPerMl = 1.035789m`, `ConcentrationPercent = 12.345678m`, `ConcentrationBasis = "MassFraction"`.
  - Для `OwnerAIngredient3` установлена позиция `Position = 2`, совпадающая с `OwnerAIngredient2` (tied position). В тестах деталей подтвержден порядок детерминированной сортировки по GUID: `00000008-0000-0000-0000-000000000002` предшествует `...0003`.
  - В версию `OwnerAUnknownTargetsVersion` добавлен несмапленный ингредиент `OwnerAUnknownTargetsIngredient` с положительным количеством (`Amount = 10.123456m`, `Unit = "g"`), `Stage = "Other"`, `IngredientKind = null`, `CanonicalIngredientId = null`.
- 8 нерецептурных таблиц сохранили исходные счетчики и SHA256-хеши содержимого (`Non_recipe_tables_match_known_row_counts_and_content_hashes` пройден за 96 ms).

### 1.3. Завершение тестов списка (`RecipeListReadTests.cs`)
- Добавлены строгие проверки точного порядка рецептов при совпадении времени:
  - `page1.Items[0].Id == OwnerATiedTimeRecipe1`.
  - `page2.Items[0].Id == OwnerATiedTimeRecipe2`.
  - Страница с `Limit = 2` возвращает оба рецепта в строгом порядке `[Recipe1, Recipe2]`.
- Добавлен тест очистки и регистра строки поиска: `  hEmIaN  ` нормализуется в возвращаемом `Query.Text == "hEmIaN"` и находит рецепт.
- Добавлены проверки поиска точных литералов `%` и `_` (`OwnerAPunctuationRecipe`), гарантирующие исключение ложных совпадений при некорректном экранировании wildcards.
- Добавлен тест попытки SQL-инъекции `%' OR TRUE --`, возвращающий пустую страницу (`TotalRows == 0`, `Items` пуст).
- Для владельца B добавлен тест вызова с конструктором по умолчанию `new RecipeListQuery()`, проверяющий значения фильтров по умолчанию, `TotalRows == 1`, `HasMore == false` и полную изоляцию от рецептов владельца A (включая публичные).
- В каждом методе добавлена проверка числа сгенерированных команд `recorder.Commands.Count <= 2`, отсутствия мутаций и пустых записей в трекере.

### 1.4. Завершение тестов деталей (`RecipeDetailReadTests.cs`)
- Добавлен метод `Explicit_current_version_selector_matches_default_current`: явный запрос `VersionId = OwnerACurrentVersion` возвращает идентичный результат с `IsCurrent == true` и совпадающим `CurrentVersionId`.
- Добавлен метод `Missing_nonempty_version_id_on_existing_recipe_returns_not_found`: запрос несуществующей версии на существующем рецепте возвращает `NotFound`.
- Добавлен метод `Accepted_version_of_another_ownera_recipe_returns_not_found`: передача принятой версии одного рецепта владельца A для другого рецепта того же владельца возвращает `NotFound`.
- Подтверждены все конкретные поля, единицы (`g`, `ml`, `each`), плотности, концентрации, `ColorEbc = 3.123456m`, `Stage = "Mash"`, примечания для ингредиентов 1–4.
- Подтверждены канонические имена (`Ячменный солод Pilsner (~3-4 EBC)`, `Synthetic Saaz`, `Synthetic Cascade`) отдельно от `OriginalName`.
- Для рецепта `OwnerAUnknownTargetsRecipe` проверено сохранение несмапленного ингредиента: оба поля `Identity` равны `null`, `CanonicalName == null`, количество `10.123456 g`, этап `"Other"`, шаги пусты, целевые значения и базы равны `null`.
- Для архивированного рецепта без дочерних записей подтверждены пустые коллекции ингредиентов и шагов.
- Во всех методах деталей зафиксировано ограничение `recorder.Commands.Count <= 4`, отсутствие мутаций и пустой трекер EF Core.

### 1.5. Карточки инструментов и каталог сценариев
- В `artifacts/reusable/get-test-scenarios.json` зарегистрированы 3 новых метода детальных тестов в сценарии `recipes.detail`.
- Файл `docs/agent-tools/recipes/list-details.md` полностью переписан:
  - Исправлены типы данных: `TotalRows: int`, `Visibility: Private/Unlisted/Public`, `Identity: IngredientKind, CanonicalIngredientId`, `DeclaredIngredientKind` (nullable), `Position >= 0`.
  - Указаны точные единицы измерений (ml, Brix, %, IBU, EBC, g/ml, seconds, Celsius, pH) и допустимые базы.
  - Описаны семантика null-значений, приоритет канонической идентичности, нормализация поискового текста (whitespace-only -> null), ошибка `InvalidData` для повреждённого корня на текущей странице, поведение при отмене через `OperationCanceledException`.
  - Добавлены конкретные примеры вызовов для будущих инструментов.

### 1.6. Errata в исторических отчётах
- В отчёт первичной реализации `docs/superpowers/reports/2026-10-12-recipe-read-queries-antigravity.md` добавлен раздел 7 Errata (уточнение имени `baseline-AGENTS.diff`, двух директорий попыток запуска GET-тестов, широкого фильтра инфраструктурных тестов, недоступности сырых консольных логов и длительности тестов по xUnit engine).
- В отчёт раунда C1 `docs/superpowers/reports/2026-10-12-recipe-read-queries-c1-antigravity.md` добавлен раздел 7 Errata (исправление состава полей `RecipeMetadata`, точности 6-значных дробных чисел, последовательного выполнения тестов по TRX-окнам, xUnit test engine duration vs wall-clock time, недоступности сырых логов).

---

## 2. Метрики окружения и производительности

- **Окружение:** Windows, 16 логических процессоров (`Environment.ProcessorCount = 16`).
- **Сборка решения (`dotnet build server/BrewBotApp.slnx -c Release -m`):**
  - Время выполнения: 9765 ms.
  - Предупреждения / ошибки: 0W, 0E.
- **Параллельный запуск тестов Application и Infrastructure (Job-based):**
  - Общее астрономическое время (wall-clock): 6727 ms.
  - Application Tests (`Recipes.RecipeQueriesTests`):
    - Результат: 23 passed, 0 failed.
    - Окно выполнения по TRX: `11:26:28.292` – `11:26:31.552` +03:00.
  - Infrastructure Tests (`RecipeQueriesRegistrationTests|RecipeReadFixtureTests|ReadDatabaseManifestTests|UnifiedReadFixtureTests`):
    - Результат: 32 passed, 0 failed.
    - Окно выполнения по TRX: `11:26:28.404` – `11:26:30.472` +03:00.
  - **Перекрытие окон выполнения:** подтверждено одновременное исполнение в интервале `11:26:28.404` – `11:26:30.472` +03:00 (файл `.artifacts/recipe-read-01/c2-7b24e6a1/concurrent-tests.json`).
- **Генерация манифеста (`generate-manifest`):** 6794 ms.
- **Проверка селектора сценариев (`check-get-test-selection.ps1`):** 18/18 сценариев passed, 0 подключений к БД, время: 52631 ms.
- **Discovery GET-тестов (`--list-tests`):** 49 тестов обнаружено, 2112 ms.
- **Проверка стиля кода (`scripts/check-code-style.ps1`):** 1367 ms, exit code 0.
- **Проверка Git diff (`git diff --check`):** exit code 0.

---

## 3. Точные команды, коды возврата и wall-clock время

| Этап / Действие | Команда | Exit Code | Wall-clock Time | Сохранённый артефакт |
|---|---|---|---|---|
| RED guard enum check | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/... --filter 'FullyQualifiedName~Recipe_fixture_enums_strictly_match_catalog_check_constraint_vocabulary'` | 1 | 2125 ms | `.artifacts/recipe-read-01/c2-7b24e6a1/red-enum-guard.log` |
| Восстановление инструментов | `dotnet tool restore` | 0 | 1146 ms | Консоль |
| Форматирование стиля | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 3824 ms | Консоль |
| CSharpier форматирование | `dotnet csharpier format .` | 0 | 487 ms | Консоль (352 файла) |
| Проверка стиля кода | `powershell -NoProfile -File scripts/check-code-style.ps1` | 0 | 1367 ms | Консоль |
| Чистая генерация манифеста | `dotnet run --project server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c Release --framework net10.0 --no-build --no-restore -- generate-manifest` | 0 | 6794 ms | `server/tests/.../read-fixtures.manifest.json` |
| Проверка неизменности 8 таблиц | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/... --filter 'FullyQualifiedName~Non_recipe_tables_match_known_row_counts_and_content_hashes'` | 0 | 2045 ms | Консоль (test duration 96 ms) |
| Финальная сборка решения | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 9765 ms | Консоль (0 warnings, 0 errors) |
| Параллельные тесты Application & Infrastructure | Background PowerShell Jobs (`dotnet test ...`) | 0 | 6727 ms | `.artifacts/recipe-read-01/c2-7b24e6a1/application/application.trx`, `infrastructure/infrastructure.trx`, `concurrent-tests.json` |
| Проверка селектора тестов | `powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1` | 0 | 52631 ms | `.artifacts/recipe-read-01/c2-7b24e6a1/selection.log` |
| Discovery GET-тестов | `dotnet test server/tests/BrewBotApp.Get.IntegrationTests/... -c Release --framework net10.0 --no-build --no-restore --list-tests` | 0 | 2112 ms | `.artifacts/recipe-read-01/c2-7b24e6a1/discovery.log` |
| Проверка git diff | `git diff --check` | 0 | 420 ms | Консоль |

---

## 4. Сохранение инвариантов и целостности

1. **Неприкосновенные файлы:**
   - `AGENTS.md`: SHA256 `05BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA` (сохранён без изменений).
   - `docs/architecture/2026-10-09-infrastructure-review.md`: SHA256 `BA76E69448EFCC267A4586C22B638C2E03B09EDC65BB7B4CB84D6538CAE886A9` (сохранён без изменений).
2. **База данных PostgreSQL:**
   - Никаких операций миграции, сидинга, сброса, создания/удаления БД или использования учетных данных администратора не производилось.
   - Никаких подключений к БД в ходе раунда C2 не выполнялось.
   - Выполнение live GET-тестов зафиксировано как ожидающее отдельного явного решения пользователя и последующего refresh БД.
3. **Операции Git:**
   - Никаких коммитов, слияний или push-операций не производилось.

---

## 5. Очистка временных файлов и сохранённые доказательства

- Временные артефакты сборки и вспомогательные скрипты удалены.
- Доказательства раунда C2 сохранены в каталоге `.artifacts/recipe-read-01/c2-7b24e6a1/`:
  - `red-enum-guard.log` — консольный лог RED-прогона проверки enum фикстур;
  - `application/application.trx` — TRX-отчёт прогона тестов Application (23 теста);
  - `infrastructure/infrastructure.trx` — TRX-отчёт прогона тестов Infrastructure (32 теста);
  - `concurrent-tests.json` — верификация одновременных окон выполнения тестов;
  - `selection.log` — полный вывод скрипта проверки селектора GET-сценариев;
  - `discovery.log` — вывод обнаружения 49 тестов в проекте GET-интеграционных тестов.
- Предыдущие доказательства (`.artifacts/recipe-read-01/` и `.artifacts/recipe-read-01/c1/`) сохранены в неизменном виде.

---

## 6. Подтверждение остановки и готовности к сдаче

- Все команды, фоновые задания PowerShell и дисковые операции записи завершены.
- Никаких активных фоновых процессов не запущено.
- В соответствии с протоколом результат передаётся в почтовый ящик со статусом `outcome: incomplete` (в связи с тем, что live GET-тесты ожидают авторизованного refresh постоянной БД).
