# Отчёт о реализации: APP-EQUIP-GET-01 (Owner Equipment Read Scenarios)

- **Задача:** `APP-EQUIP-GET-01` (реализация чтения списка и деталей оборудования владельца).
- **Исполнитель:** Antigravity (Gemini).
- **Сессия:** `9fd4459d-5622-4461-9329-55bf1dd8b06f`.
- **Ветка:** `feat/application` (primary checkout `D:\Projects\brewbotappfromscratch`).
- **Базовый коммит:** `2056752233538151542694ef64dfe537d11f7e2c`.
- **Спецификация:** `docs/superpowers/specs/2026-10-13-equipment-queries-design.md`.
- **План:** `docs/superpowers/plans/2026-10-13-equipment-queries.md`.
- **RED-отчёт Codex:** `docs/superpowers/reports/2026-10-13-equipment-queries-red-codex.md`.
- **Дата:** 2026-10-13.

---

## 1. Назначение и контекст задачи

Реализация клиентских сценариев чтения оборудования владельца (`IEquipmentQueries`) и уровня персистентности (`IEquipmentRepository`):
1. **Список оборудования (`ListEquipmentAsync`):** постраничный просмотр профилей оборудования текущего владельца с фильтрацией по регистронезависимому литералу имени, типу (`Kind`), техническому состоянию (`OperationalStatus`) и флагу архивации (`IncludeArchived`).
2. **Детали оборудования (`GetEquipmentAsync`):** просмотр полной спецификации оборудования, включая скорости выкипания, ступени мощности (`Powers`), упорядоченные по возрастанию мощности (`Watts ASC, PowerId ASC`), и параметры измерительного прибора (`MeasurementDevice`).
3. Достижение состояния **GREEN** на всех зафиксированных в замке `.agent-exchange/equipment-query-red-lock.json` тестах Codex без изменения тестовых файлов, ослабления проверок или внесения фиктивных ответов.

---

## 2. Реализованные изменения

### 2.1. Уровень Application (`server/src/BrewBotApp.Application/Equipment/`)
- `Queries/EquipmentQueries.cs`:
  - Заменена заглушка Codex RED на полную реализацию с инжекцией зависимостей `IEquipmentRepository`, `IQueryAccessService`, `IQueryRequestValidator`.
  - Реализован строгий порядок валидации запроса списка:
    1. Проверка отмены операции (`cancellationToken.ThrowIfCancellationRequested()`).
    2. Проверка контекста доступа (`accessService.CheckAccess`) -> `AuthenticationRequired` при пустом акторе (`Guid.Empty`).
    3. Проверка на `null` запроса -> `InvalidRequest`, поле `"query"`.
    4. Валидация пагинации через `requestValidator.ValidatePagination(query.Offset, query.Limit)` (`Offset >= 0`, `Limit 1..200`).
    5. Валидация текста: обрезка пробелов (`Trim()`), ограничение длины `<= 200` символов, пустая строка нормализуется в `null`.
    6. Валидация и нормализация закрытого словаря `Kind` (`Kettle`, `Fermenter`, `Mill`, `Chiller`, `TemperatureController`, `MeasuringDevice`, `Other`) с приведением к PascalCase; невалидные значения возвращают `InvalidRequest`, поле `"Kind"`.
    7. Валидация и нормализация закрытого словаря `OperationalStatus` (`Unknown`, `Serviceable`, `Faulty`, `Maintenance`) с приведением к PascalCase; невалидные значения возвращают `InvalidRequest`, поле `"OperationalStatus"`.
    8. Формирование отсоединенного нормализованного рекорда `EquipmentListQuery` и передача доверенного `ownerId` в репозиторий.
  - Реализована валидация деталей:
    1. Проверка отмены операции.
    2. Проверка контекста доступа (`accessService.CheckAccess`).
    3. Проверка на `null` запроса -> `InvalidRequest`, поле `"query"`.
    4. Проверка `EquipmentId != Guid.Empty` -> `InvalidRequest`, поле `"EquipmentId"`.
    5. Передача запроса в репозиторий.
- `README.md`:
  - Создана документация модуля `BrewBotApp.Application.Equipment`: назначение, сценарии, ограничения доступа и нецелевые области.

### 2.2. Уровень Infrastructure (`server/src/BrewBotApp.Infrastructure/`)
- `Repositories/EquipmentRepository.cs`:
  - Заменена заглушка Codex RED на оптимизированную реализацию через `IUnitOfWork.GetTable<EquipmentRow>()` с `AsNoTracking()`.
  - Защита пустого владельца (`ownerId == Guid.Empty`) до обращения к базе данных (порождает `ArgumentException`, ноль SQL).
  - Передача токена отмены во все асинхронные методы EF Core.
  - **Список (`ListEquipmentAsync`):**
    - Бюджет `<= 2 SELECT` (подсчёт общего количества `CountAsync` и выборка страницы `ToListAsync`).
    - Фильтрация по владельцу (`UserId == ownerId`), статусу архивации (`ArchivedAt == null` при `!IncludeArchived`), типу, техническому статусу и имени.
    - Регистронезависимый поиск подстроки по литералам с явным экранированием `%`, `_` и `!` через `ESCAPE '!'` (`EF.Functions.ILike(row.Name, pattern, "!")`).
    - Сортировка: `OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id)`.
    - Безопасное вычисление `HasMore = (long)query.Offset + items.Count < totalRows`.
    - Ноль загрузок дочерних таблиц мощности, приборов, производительности или метаданных.
  - **Детали (`GetEquipmentAsync`):**
    - Бюджет строго `<= 1 SELECT` для найденных и ненайденных записей.
    - Явная одиночная проекция корневой записи, отфильтрованных ступеней мощности и опционального измерительного прибора через anonymous shape с последующим маппингом в DTO.
    - Корректная обработка `LEFT JOIN` для опционального `MeasurementDeviceItem` без предупреждений компилятора `CS8602`.
    - Дочерняя фильтрация мощности и прибора по `UserId == ownerId` и `ArchivedAt == null` (если `!IncludeArchived`).
    - Сортировка ступеней мощности: `Watts ASC`, затем `PowerId ASC`.
    - При отсутствии записи возвращается ошибка `NotFound` с полем `"EquipmentId"`.
- `DependencyInjection.cs`:
  - Добавлена scoped-регистрация `IEquipmentQueries` -> `EquipmentQueries` в метод `AddBrewBotApplication`.
  - Добавлена scoped-регистрация `IEquipmentRepository` -> `EquipmentRepository` в метод `AddBrewBotPersistence`.

### 2.3. Интеграционный тестовый стенд (`server/tests/BrewBotApp.Get.IntegrationTests/`)
- `PersistentGetFixture.cs`:
  - Удалена временная harness-регистрация `IEquipmentQueries`, так как теперь сервис регистрируется в основном composition root `AddBrewBotApplication`.
  - Сохранена scoped-регистрация `IEquipmentRepository` для тестовой фабрики сессий.

### 2.4. Документация и реестры
- `docs/agent-tools/equipment-queries.md`:
  - Созданы подробные карточки будущих инструментов агента `list_equipment` и `get_equipment` с указанием типов аргументов, правил нормализации, структуры ответа, единиц измерений и примеров вызова.
- `docs/agent-tools/README.md`:
  - В сводную таблицу добавлены ссылки на `list_equipment` и `get_equipment`.
  - Число описанных базовых чтений обновлено с 8 до 10.
- `artifacts/reusable/README.md`:
  - В таблицу поддерживаемых сценариев добавлены строки `equipment.list` и `equipment.detail`.

---

## 3. Метрики окружения и верификация

- **Окружение:** Windows, 16 логических процессоров (`Environment.ProcessorCount = 16`).
- **Целевая тестовая БД:** `bbget_3569b40545ab702eed6149f26a7fb217` (хеш фикстур `13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8`).
- **Сборка решения (`dotnet build server/BrewBotApp.slnx -c Release -m`):**
  - Время: 16.59 с.
  - Предупреждения / ошибки: 0W, 0E.

### 3.1. Сводка выполненных тестов

| Набор тестов | Проект / Сценарий | Результат | Время выполнения |
|---|---|---|---|
| Application Pure Tests | `BrewBotApp.Application.Tests.csproj` | **225 passed**, 0 failed | 154 ms |
| Infrastructure Registration Tests | `BrewBotApp.Infrastructure.Tests.csproj` (фильтр по Equipment/Recipe/Query/Inventory/Canonical) | **17 passed**, 0 failed | 198 ms |
| GET Integration Tests | `verify-get-queries.ps1` (`equipment.list`, `equipment.detail`) | **17 passed**, 0 failed | 13.74 s (тесты: 11.17 s) |

Все 17 интеграционных тестов выполнены на реальном экземпляре PostgreSQL без использования fallback или in-memory хранилищ:
- `EquipmentListReadTests`:
  1. `Owner_list_has_exact_visibility_and_stable_order` — PASSED
  2. `Other_owner_same_name_is_isolated_and_empty_owner_has_empty_page` — PASSED
  3. `Kind_filters_use_canonical_spelling_and_exact_groups` — PASSED
  4. `Technical_status_is_independent_of_archive` — PASSED
  5. `Name_search_is_case_insensitive_literal_and_does_not_search_notes` — PASSED
  6. `Filters_combine_with_and_and_archive_inclusion` — PASSED
  7. `Paging_preserves_count_tie_order_and_overflow_safe_has_more` — PASSED
  8. `Summary_preserves_saved_precise_capacities_and_unknowns` — PASSED
- `EquipmentDetailReadTests`:
  1. `Kettle_detail_preserves_fields_and_orders_visible_power_rows` — PASSED
  2. `Unknown_kettle_has_null_optionals_and_empty_children` — PASSED
  3. `Stored_zero_and_fault_note_are_not_replaced_by_defaults` — PASSED
  4. `Active_refractometer_preserves_raw_saved_calibration` — PASSED
  5. `Archived_device_is_optional_without_hiding_active_root` — PASSED
  6. `Other_owner_device_retains_zero_offset_and_unknown_unit` — PASSED
  7. `Archived_root_is_available_only_when_included_with_its_children` — PASSED
  8. `Foreign_and_missing_roots_have_identical_not_found_errors` — PASSED
  9. `Empty_owner_repository_guard_and_cancellation_execute_no_sql` — PASSED

### 3.2. Соблюдение бюджетов SQL и отслеживания
- Для `equipment.list`: ровно 1 или 2 SELECT (подсчёт + страница), ноль мутаций, пустой `ChangeTracker`, отсутствие запросов к `equipment_power`, `measurement_device`, `equipment_performance` и `metadata`.
- Для `equipment.detail`: ровно 1 SELECT (для существующих и несуществующих записей), ноль мутаций, пустой `ChangeTracker`, отсутствие обращений к `equipment_performance` и `metadata`.
- Для некорректных запросов и пустого актора: 0 обращений к БД.

### 3.3. Проверка целостности зафиксированных файлов
Вычислена сверка SHA-256 по манифесту `.agent-exchange/equipment-query-red-lock.json`:
- `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentQueriesTests.cs`: `True` (хеш совпадает)
- `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentQueryTestDoubles.cs`: `True` (хеш совпадает)
- `server/tests/BrewBotApp.Infrastructure.Tests/EquipmentQueriesRegistrationTests.cs`: `True` (хеш совпадает)
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/EquipmentListReadTests.cs`: `True` (хеш совпадает)
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/EquipmentDetailReadTests.cs`: `True` (хеш совпадает)
- `AGENTS.md`: `True` (сохранён)
- `docs/architecture/2026-10-09-infrastructure-review.md`: `True` (сохранён)
- `.env.get-tests.local`: `True` (сохранён)
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json`: `True` (сохранён)
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/EquipmentReadFixtureData.cs`: `True` (сохранён)

### 3.4. Проверка форматирования и стиля
- `dotnet tool restore`: exit 0.
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit 0.
- `dotnet csharpier format .`: exit 0 (отформатировано 394 файла).
- `powershell -NoProfile -File scripts/check-code-style.ps1`: exit 0 (проверено 394 файла).
- `git diff --check`: exit 0 (отсутствуют пробельные ошибки).

---

## 4. Ограничения и отложенные проверки

1. **Сохранение нулевых объёмов в PostgreSQL:** существующие фикстуры не содержат записей с нулевым значением `CapacityMl` / `WorkingMinMl` / и т.д. Сохранение нулевых значений проверено модульным тестом `Saved_zero_capacities_and_null_values_survive_application_without_defaults` и инспекцией проекции EF Core; прямое подтверждение на строках PostgreSQL с нулевыми значениями объёмов отложено до будущего расширения фикстур.
2. **AI Runtime адаптеры:** адаптеры и схема реестра инструментов отложены до отдельной реализации подсистемы агентов; в данной задаче специфицированы typed-карточки инструментов.
3. **Мутирующие тесты:** согласно Targeted Integration Policy, запускались только затронутые GET-сценарии чтения; мутирующие и round-trip тесты не запускались.

---

## 5. Очистка и подтверждение завершения

- Временные артефакты интеграционного прогона сохранены в директории:
  `.artifacts/get-verification/9e89fd00af564a79a9d0da69b153ce73`.
- Корневые временные файлы отсутствуют.
- Все фоновые задачи остановлены.
- **Подтверждение:** все операции записи в файлы и команды в рамках задачи `APP-EQUIP-GET-01` полностью завершены.
