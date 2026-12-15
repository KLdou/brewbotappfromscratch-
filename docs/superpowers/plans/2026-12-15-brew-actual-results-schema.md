# APP-MES-08C-DB · Источники фактического результата · Implementation Plan

> **For agentic workers:** Use superpowers:executing-plans task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
> Исполняет Antigravity после READY → RUNNING. Только одно задание, round 0. Отметки в отчёте. Коммит делает Codex.

**Goal** — сохранить доказуемую связь варки с выбранным кипячением, исторический интервал и роль каждого входа расчёта, разрешить выбор PreBoilGravity в БД.

**Architecture** — одна добавочная миграция, типизированные поля существующих таблиц, составные FK владельца и сессии. Физический каталог, модель EF, документация и PostgreSQL проверяются вместе.

**Tech Stack** — .NET SDK 10.0.401, EF Core и dotnet-ef 10.0.12, Npgsql и провайдер 10.0.3, PostgreSQL 18, xUnit 2.9.3, Release/net10.0. Версии не менять.

**Spec** — [решения пользователя и источники](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[план 8C](2026-12-15-brew-actual-results.md), [физическое отображение EF](../../decisions/2026-10-07-ef-physical-schema-mapping.md),
[карта БД](../../architecture/database-map.md), [каталог и проверка](../../architecture/schema/README.md),
[модуль 06](../../architecture/schema/modules/06-brewing.md), [политика проверок](../../decisions/2026-10-11-targeted-integration-tests.md).
Прочитать также AGENTS.md, GEMINI.md, docs/agent-collaboration.md, docs/agent-file-protocol.md.
Для вопросов по документации сначала Context7 MCP (resolve ID, query docs, сверить версию).
При недоступности или пробеле явно сообщить и обратиться к первичной официальной документации.

## Global Constraints

Корень `D:\Projects\brewbotappfromscratch`, ветка `feat/application`, HEAD строго из READY.
Только схема и её доказательства. Не реализовывать команды, калькуляторы, GET, изменения
бизнес-правил или адаптеры. Не трогать исходную миграцию, чужие файлы, .env,
настройки и профили GET, внешние ревью, Git index и HEAD. Без push, merge и запуска агентов.
Никаких подключений к прикладной, старой или постоянной GET-базе. Любые реальные миграции
только на одноразовых БД штатного runner в конце этого задания. Не выполнять database update,
database drop, provision, refresh, ручной SQL вне тестов или общую очистку. Не печатать секреты.

### Разрешённые файлы

Скобки означают только перечисленные имена. Создавать лишь нужное.

- `server/src/BrewBotApp.Infrastructure/Persistence/` → `Models/Brewing/{BrewSession,BrewSessionStep,BrewCalculation,CalculationMeasurementInput}Row.cs`,
  `Configurations/Brewing/{BrewSession,BrewCalculation,BrewMeasurementSelection,CalculationMeasurementInput}Configuration.cs`,
  `navigation-manifest.json`, `Migrations/BrewBotDbContextModelSnapshot.cs` и единственная новая пара
  `Migrations/<14 цифр UTC>_ActualResultInputs{,.Designer}.cs` от dotnet-ef.
- `server/tests/BrewBotApp.Infrastructure.Tests/Mapping/{ActualResultInputMappingTests,ModelContractTests}.cs`,
  `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/{FullSchemaTests,ActualResultInputSchemaTests}.cs`,
  `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/ConstraintTests.cs`,
  `server/tests/BrewBotApp.RoundTrip.IntegrationTests/Modules/BrewingRoundTripTests.cs`.
  Существующие фикстуры расширять в этих тестах локально. Прежнее покрытие сохранять.
- `docs/architecture/database-map.md`, `docs/architecture/2026-10-07-database-design.md`,
  `docs/architecture/schema/{catalog.py,render.py,README.md,verification-actual-result-inputs-2026-12-15.md}`.
  Генератору разрешены только его штатные `catalog.json`, `table-register.md`, девять
  `modules/01-identity.md` … `modules/09-knowledge-sharing.md` и соответствующие SVG
  в `svg/` плюс `svg/overview.svg`. Не переписывать прошлые свидетельства.
- Полный отчёт `docs/superpowers/reports/2026-12-15-brew-actual-results-schema-antigravity.md`.
  Временные данные в `.artifacts/APP-MES-08C-DB/` и собственном каталоге runner,
  протокол и штатные записи владения согласно AGENTS.md. При необходимом выходе за границы
  передать Codex точную причину в остановленном результате.

## 1. Поведенческий RED без БД

- [ ] Записать CPU, HEAD, статус, восстановить зависимости. В ActualResultInputMappingTests
  проверить через Npgsql design model по именам колонок, ограничений и навигаций контракты
  раздела 2. Использовать существующую настройку ModelContractTests. Сначала независимые
  тесты на прежней модели без ссылок на отсутствующие CLR-свойства. Пример проверки:

```csharp
var selection = model.GetEntityTypes().Single(e => e.GetTableName() == "brew_measurement_selection");
var role = selection.GetCheckConstraints().Single(c => c.Name == "ck_brew_measurement_selection_value_role");
Assert.Contains("'PreBoilGravity'", role.Sql);
var input = model.GetEntityTypes().Single(e => e.GetTableName() == "calculation_measurement_input");
Assert.Contains(input.GetProperties(), p => p.GetColumnName() == "role" && p.IsNullable);
```

- [ ] Разнести проверки по тестам. Проверить также оба полных FK, типы и nullable снимка,
  уникальность роли и сохранение ограничений первого релиза. Выполнить команды из корня,
  последнюю повторить на GREEN. Сохранить лог RED с именами и ожидаемыми несовпадениями.
  Сбой компиляции, конфигурации, загрузки модели или отсутствие тестов не засчитываются.

```powershell
[Environment]::ProcessorCount
git status --short --branch
git rev-parse HEAD
dotnet restore server/BrewBotApp.slnx --locked-mode
dotnet tool restore
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultInputMappingTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

## 2. Дельта модели и миграции

- [ ] В исходном catalog.py и EF добавить в конец соответствующих таблиц семь nullable
  полей без defaults. Для существующих строк сохранить null без восстановления из текущих
  ролей, событий или имени шага. Обновить старый CHECK выбора ровно седьмой ролью.

| Таблица | Новые поля PostgreSQL | Контракт |
| --- | --- | --- |
| brew_session | boil_step_id uuid | Единственный текущий выбор, может отсутствовать |
| brew_calculation | boil_step_id uuid, boil_step_version bigint, boil_step_status varchar(40), boil_started_at timestamptz, boil_ended_at timestamptz | Неизменяемый снимок известных границ UTC до микросекунд |
| calculation_measurement_input | role varchar(40) | Явная роль именно в этом расчёте. Старые/неразмеченные входы остаются null |

- [ ] Роли для обоих CHECK ровно OG, FG, PreBoilGravity, PreBoilVolume, PostBoilVolume,
  IntoFermenterVolume, PackagedVolume. Оставить текущую уникальность ревизии. Добавить
  физический UNIQUE (user_id, calculation_id, role) с обычной семантикой NULL
  и соответствующий runtime unique index согласно решению EF. Не сделать роль частью
  ключа EF. Выбор входов для новых результатов обеспечит Application.
- [ ] Версия шага >= 1, статус из словаря brew_session_step. Дополнительный CHECK
  исключает неполную идентичность снимка, некорректный scope и отрицательный интервал.
  Для неполного результата допустимы неизвестные границы. Сохранить равенство для
  достоверного отражения BRE-08, пригодность для IBU проверяется отдельно.

```sql
(boil_step_id IS NULL AND boil_step_version IS NULL AND boil_step_status IS NULL
 AND boil_started_at IS NULL AND boil_ended_at IS NULL)
OR
(scope = 'ActualResult' AND brew_session_id IS NOT NULL AND boil_step_id IS NOT NULL
 AND boil_step_version IS NOT NULL AND boil_step_status IS NOT NULL
 AND (boil_started_at IS NULL OR boil_ended_at IS NULL OR boil_started_at <= boil_ended_at))
```

- [ ] Обе ссылки идут на brew_session_step(user_id, brew_session_id, id).
  Для brew_session локальные поля (user_id, id, boil_step_id), для brew_calculation
  (user_id, brew_session_id, boil_step_id). MATCH SIMPLE, NOT DEFERRABLE, ON DELETE RESTRICT,
  ON UPDATE NO ACTION. Явные двусторонние навигации BoilStep и отдельные обратные коллекции
  по правилу точного кортежа ApprovedSchemaMappingPolicy. Существующие связи шагов сохранить.
  Уровень EF и физические FK совпадают, исключения не добавлять. PK сессии покрывает первую
  проверку, для второй индекс по тройке. Для истории btree (user_id, brew_session_id,
  scope, created_at DESC, id DESC). Не дублировать индексы UNIQUE.
- [ ] Сверить имена с catalog.py, порядок полей с фактической миграцией, manifest,
  ранее принятые исключения и отсутствие лишних операций scaffold. Ожидаем 74 таблицы,
  1103 колонки, 236 FK, 133 дополнительных UNIQUE, 165 дополнительных индексов,
  372 индекса вместе с PK/UQ и 659 CHECK. В EF 235 связей, 50 альтернативных ключей,
  246 индексов. Проверять точные определения, расхождения расследовать.
- [ ] Использовать design-time factory с локальным значением без учётных данных только
  для построения модели. Восстановить переменную даже при ошибке. Для новой миграции
  проверить Up и Down, заменить представление UNIQUE по решению EF. Не удалять данные
  для обхода CHECK при откате. Не редактировать прежний Designer.

```powershell
$previous = $env:BREWBOT_DESIGN_CONNECTION
try {
    $env:BREWBOT_DESIGN_CONNECTION = 'Host=localhost;Database=model_only'
    dotnet ef migrations add ActualResultInputs --project server/src/BrewBotApp.Infrastructure --startup-project server/src/BrewBotApp.Infrastructure --output-dir Persistence/Migrations
    if ($LASTEXITCODE) { throw 'Scaffold failed' }
    dotnet ef migrations has-pending-model-changes --project server/src/BrewBotApp.Infrastructure --startup-project server/src/BrewBotApp.Infrastructure
    if ($LASTEXITCODE) { throw 'Snapshot differs' }
} finally { $env:BREWBOT_DESIGN_CONNECTION = $previous }
```

## 3. Подтверждение сохранения и передача

- [ ] В штатных тестах на owned PostgreSQL проверить обе миграции по порядку, включая
  переход со строками первого релиза и сохранность null. Проверить успех для PreBoilGravity
  и прежних ролей, двух безымянных исторических входов, запрет неизвестной и повторной
  роли с разными ревизиями, неверных версии, статуса, границ, неполного снимка и Plan.
  Подставить существующий шаг другой сессии того же владельца и другого владельца
  для обеих новых ссылок. Проверить SQLSTATE и имя конкретного ограничения.
  Соблюдать штатные lease, maintenance gate и runtime-права. При создании циклического
  графа сначала сессия без выбора, затем шаг и обновление указателя в той же транзакции.
- [ ] Через новый контекст прочитать исторический результат после изменения шага с
  11:30 до 11:40, смены/снятия выбора и изменения текущей роли. Вход сохраняет роль,
  ревизию, CorrectionId, исходный ID шага, версию, статус и 11:30, включая отдельный тест
  точности долей секунды. Старая ActualForecast также читается. Проверить ввод неполного
  результата без выдуманного окончания. Не реализовывать расчёт в фикстуре.
- [ ] Обновить карту, ER, словарь, SVG, версию и свидетельство, отмечать проверку
  пройденной только по фактическому сравнению. Проверить отсутствие посторонних изменений
  до и после форматирования. После последней правки исходников выполнить по порядку,
  проверять exit code после каждой команды. Скрипт сам запускает проверку стиля,
  единственную финальную сборку Release с bare -m и три проекта параллельно
  (Infrastructure, Postgres, RoundTrip, net10.0, --no-build, MaxCpuCount=0, MaxParallelThreads=0).

```powershell
python -B docs/architecture/schema/render.py
python -B docs/architecture/schema/render.py --check
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
git diff --check
./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged
```

- [ ] Нет изменений пути GET, GET не запускать. Сверить реальные source/EF/live hashes,
  версию PostgreSQL, обе миграции, пройденные тесты, TRX, покрытие всех 74 таблиц и
  результат очистки owned ресурсов. При ошибке runner не заменять его упрощённой проверкой.
  После внесения фактических доказательств повторить render.py и --check, git diff --check,
  git status --short --branch. Сгенерированные описания должны совпадать с проверенной
  схемой. Отчёт содержит пути, команды, коды, время, CPU, параллелизм, ограничения,
  очистку, сохранённые для Codex логи и ошибки. Если есть сбой, отметить неполноту.
  Удалить ненужные временные файлы, сохранить RED и каталог runner до приёмки.
  Остановить все записи и команды, затем RESULT и scripted wait. Соблюдать STOP.
