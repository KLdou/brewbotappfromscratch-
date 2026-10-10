# Все EF-модели, схема PostgreSQL и Unit of Work — 2026-10-07

Статус: дизайн утверждён пользователем; поручено исполнение через gpt-6-luna.
Обновлённый [план реализации](../plans/2026-10-07-full-persistence.md) исполняется последовательно.
Заменяет узкую границу «две таблицы Identity» из
[предыдущего дизайна](2026-10-07-monolith-persistence-design.md) и
[плана](../plans/2026-10-07-persistence-foundation.md).
Положительные reviews прежнего плана не означают проверки этого расширения.

Основание: [исходные требования](../../requirements/ai_first_homebrewing_architecture_spec.md),
[fresh-start](../../decisions/2026-10-07-fresh-start.md),
[продуктовые решения](../../decisions/2026-10-07-product-clarifications.md),
[каталог](../../architecture/schema/catalog.json),
[процедура сверки](../../architecture/schema/README.md).

## Что должно получиться

Реализовать всю описанную схему хранения: **74 таблицы, 1096 колонок, 234 FK,
132 дополнительных UNIQUE и 163 дополнительных индекса**. PK/UQ backing indexes
не входят в последнее число. Таблицы отложенных функций тоже входят в миграцию:
stores/shopping, equipment_performance, packaging_entry, knowledge_chunk, shares и asset.
Готовность их хранения не означает готовность парсеров, поиска, публикации или UI.

Каждая таблица получает строго типизированную EF-модель и явную конфигурацию.
Каждый FK имеет навигацию к связанной модели и обратную навигацию по кардинальности.
Один DbContext содержит весь набор. Unit of Work согласованно сохраняет изменения
нескольких моделей. Интеграционные тесты действительно записывают и читают PostgreSQL.

На этом этапе не создаются Telegram login, регистрация, сессии входа, agent tools,
HTTP endpoints, бизнес-команды склада/варки, расчётные сервисы или загрузка старых данных.
Identity/operation/notification таблицы существуют как модели хранения и тестовые факты.
Тестовые UserId/Telegram ID задаются fixtures и не являются реализацией аутентификации.

## Минимальные границы проектов

```text
server/
  BrewBotApp.slnx
  src/
    BrewBotApp.Application/            # только persistence ports / Unit of Work
    BrewBotApp.Infrastructure/         # EF-модели, configs, DbContext, migrations, UoW
  tests/
    BrewBotApp.Infrastructure.Tests/   # фазовые ошибки UoW, конфигурация моделей
    BrewBotApp.Postgres.IntegrationTests/ # migrations, constraints, schema comparison
    BrewBotApp.RoundTrip.IntegrationTests/ # реальные связанные записи всех модулей
    BrewBotApp.TestSupport/            # owned DB runner, fixtures, exporters
```

Это часть будущего монолита. Api host и предметное наполнение Domain сейчас не нужны.
Application не зависит от EF/Npgsql. Infrastructure зависит от Application.
Тесты имеют прямой доступ к EF-моделям; наружного CRUD/API для этого не создаётся.
Будущие API/тулы по-прежнему будут вызывать Application с доверенным identity context.

## EF-модели и точная схема

Source of schema contract — catalog.py/catalog.json. Сохраняются все существующие типы,
NULL/default, PK/UQ/CHECK, составные owner/context FK, delete/update rules и индексы.
Изменение определения требует одновременной правки словаря/диаграмм и технического обзора.
UUID назначает код/fixture; EF не добавляет DB defaults, отсутствующие в каталоге.
Все EF-модели — простые DTO/POCO, не предметные агрегаты.

Типы: uuid -> Guid; bigint -> long; integer -> int; boolean -> bool; date -> DateOnly;
timestamptz -> DateTimeOffset с UTC; numeric -> decimal с точными precision/scale;
text/varchar/char -> string; text[] -> string[]; bytea -> byte[];
jsonb -> JsonDocument; tsvector -> NpgsqlTsVector. NULL отражается nullable CLR-типом.
JSON используется лишь в уже описанных metadata/trace полях, не вместо typed columns.
knowledge_chunk.search_text остаётся generated stored выражением из каталога,
с GIN-индексом. Вектора embeddings и pgvector сейчас не добавляются: их нет в каталоге.

Модели и конфигурации можно воспроизводимо генерировать в обычные C#-файлы из каталога.
Генератор не создаёт runtime dynamic entities и не генерирует позитивные fixtures из CHECK:
тестовые графы задаются отдельно. Unknown catalog construct должен приводить к ошибке.
Навигационный manifest содержит FK name, пары колонок и имена обоих C#-свойств.
Навигации загружаются Include/explicit loading; proxies и AutoInclude не включаются.
Одна необязательная обратная ссылка применяется, если source FK покрывает PK/UQ источника;
иначе обратная навигация — коллекция. Несколько связей между одними таблицами различаются.
Составные owner/context FK не заменяются упрощёнными FK только по id.

Убираются незаказанные convention indexes и shadow columns. При default=true для boolean
явный false обязан сохраняться; выбранный sentinel/initializer проверяется round-trip.
concurrency_version — отдельный concurrency token. Infrastructure увеличивает его для
изменяемых записей при сохранении, не превращая его в номер рецептной ревизии.
Readonly/append-only предметные правила и разрешённые финализации версий не придумываются
в DTO: полная реализация соответствующих Application-сценариев остаётся будущим этапом.
В этой приёмке проверяются ограничения SQL и поведение слоя хранения, без заявления
о готовности всех бизнес-инвариантов/авторизации.

## Unit of Work и циклические ссылки

Update2026-10-08: the required callback interface below is historical. The user approved
[direct scoped saves and explicit transactions](2026-10-08-scoped-unit-of-work-design.md).
Physical-schema, cyclic-write and integrity requirements remain unchanged.

Application объявляет IUnitOfWork и IUnitOfWorkScope. Infrastructure реализует их одним
scoped BrewBotDbContext и одной явной транзакцией. Репозитории самостоятельно не коммитят.
ExecuteAsync выполняет callback, финальное сохранение и COMMIT. Scope предоставляет
FlushAsync: отправку накопленных изменений в PostgreSQL **без COMMIT** той же транзакции.
После Flush изменения не должны быть видны независимому соединению до COMMIT.

Это требуется, в частности, для brew_plan.current_revision_id: поле NOT NULL,
FK DEFERRABLE INITIALLY DEFERRED; brew_plan_revision одновременно ссылается на brew_plan.
Оба UUID известны заранее. Сначала через EF добавляется только plan с известным revision ID,
затем FlushAsync; далее через EF добавляется revision, финальное сохранение и COMMIT.
Не ставить в tracking сразу весь required cyclic graph: PostgreSQL deferral не отменяет
проверку циклического порядка команд самим EF. Raw SQL INSERT не подменяет EF round-trip
этих двух таблиц. Незаполненная связь при COMMIT должна отклоняться реальным PostgreSQL.
Другие optional current-pointer связи записываются в допустимых стадиях той же транзакции.

При ошибке до начала COMMIT выполняется bounded best-effort rollback и сохраняется исходная
ошибка; cleanup error записывается отдельно. Ошибка ответа после начала COMMIT означает
CommitOutcomeUnknownException; автоматический retry и компенсирующее удаление запрещены.
После подтверждённого COMMIT поздняя cancellation не меняет результат на отмену.
Нельзя вложить UoW или повторно использовать completed/failed scope. Параллельные операции
получают отдельные контексты. Driver transient retry самовольно не включается.

## Доказательства записи и чтения

Для каждого из девяти модулей — явно заданный связанный граф с реальными значениями:
Identity/operations; dictionary; equipment/water; recipes/plans; inventory; brewing;
communication; stores/shopping; knowledge/sharing/assets. Каждый из 74 DTO хотя бы один
раз добавляется через EF внутри Unit of Work и читается из нового DbContext AsNoTracking.
Coverage manifest перечисляет все таблицы и соответствующие test names; gate требует
точное равенство множеств catalog tables и успешно проверенных таблиц.

Тесты проверяют значения, а не только количество: decimal precision, NULL, даты/UTC,
bytea, text[] и JSON semantic equality, generated search_text, default=true/explicit false,
parent/reference и child/collection навигации, self references и несколько связей
между одной парой таблиц. Изменяемая модель проходит update/read и stale-concurrency conflict.
Другой контекст обязателен: EF tracking/fixup не считается чтением из БД.

Unit of Work проверяется на нескольких моделях/модулях: commit, ошибка после Flush,
cancellation после реально выполненной SQL-записи, nested/reuse rejection, unknown COMMIT,
ошибка rollback/dispose без потери primary error. Lost-response scenario действительно
коммитит данные перед симуляцией потери ответа; тест не требует их отсутствия.

Отрицательные SQL-тесты покрывают PK/UQ, обязательные/несуществующие FK, owner/context
несовпадения, CHECK единиц/статусов/границ, RESTRICT и deferred FK на момент commit.
Service-only инварианты (например, сумма журнала/резервов и право actor) не объявляются
проверенными простым DbContext insert. Контракт типов/ограничений всех 74 таблиц покрывает
точная каталожная сверка, а не генерация тысяч тестов, повторяющих каждый CHECK.

## Реальная БД, миграции и сравнение

Изолированный PostgreSQL 18, Npgsql, реальные migrations; EnsureCreated и in-memory
не используются в качестве доказательства. Техническая __EFMigrationsHistory вне brew.
Initial migration создаёт все таблицы/ключи до замыкания FK циклов. Единственный deferred FK
сохраняется явным migration SQL/annotation, если стандартный EF API не передаёт этот флаг.

Точное сравнение: согласованный структурный catalog -> EF/migration -> PostgreSQL catalogs.
Сравниваются типы, nullable/default/generated, PK/UQ/CHECK, FK actions/match/deferral,
все index methods/порядок/predicates. SQL expressions канонизирует тот же PostgreSQL
на reference DDL из каталога; сравнение не ограничивается числами или EF-моделью самой с собой.
Негативные drift fixtures обязаны обнаруживать изменения в каждом классе контракта.

Runner сохраняет ownership и cleanup протокол предыдущего проверенного плана: отдельные
runnerRunId/leaseId, короткие имена БД/ролей, OID/nonce/server identity, отдельный runtime login,
очистка всех owned ресурсов независимо, recovery после kill по реальному worker PID/start time.
Не трогает старые БД, не удаляет по prefix и не очищает чужие pools.
Нет настроек/нет доступного PostgreSQL — явный FAIL, не skip или fallback.

SDK/packages фиксируются перед первой реализацией; предыдущие проверенные версии:
SDK 10.0.401, EF/Design/Relational/dotnet-ef 10.0.12, Npgsql/provider 10.0.3,
Test.Sdk 18.10.1, xunit 2.9.3, VS runner 4.0.0. Lock files обязательны.
После final source edit один build с bare -m, независимые test projects параллельно
--no-build для одной configuration/net10.0 с MaxCpuCount=0/MaxParallelThreads=0;
record CPU/concurrency/elapsed, collection locks сохраняются.

## Последовательность и статус

Работа будет разбита на ограниченные задачи: runner/UoW; полные модели и миграция со сверкой;
round-trip всех модулей; расширенные транзакционные/constraint проверки и финальная приёмка.
Выбранный на рабочую сессию исполнитель (Antigravity/Gemini в приоритете, либо Luna внутри Codex)
реализует по одной задаче; Codex принимает остановленный результат и коммитит.
Выбор и обмен регулирует [политика сотрудничества](../../agent-collaboration.md).
Перед реализацией нужен обновлённый письменный план с точными paths/contracts/checks.

После реальных gates карта показывает implemented **persistence schema** всех 74 таблиц,
migration ID и evidence. Feature phase сохраняется отдельно: наличие таблицы магазина
не означает подключённый парсер, наличие api_session не означает готовый login.
Генератор карты, SVG, словари, status metadata обновляются вместе с реализацией.

Пользователь выбрал существующий PostgreSQL через BREWBOT_TEST_ADMIN_CONNECTION.
Read-only preflight 2026-10-07: переменная пока отсутствует в текущем process environment;
Docker Engine недоступен и не требуется для выбранного варианта. Перед реальными gates
настройка должна быть предоставлена вне Git. Секреты не читались, подключения/контейнеры/БД
не создавались.

Технические основания: [EF transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions),
[навигации](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/navigations),
[Npgsql full-text mapping](https://www.npgsql.org/efcore/mapping/full-text-search.html).

## EF provider representation ruling

The exact physical schema is unchanged. The six nullable-principal FK mappings and non-principal
UNIQUE declarations use the explicit runtime/physical separation in
[the EF mapping decision](../../decisions/2026-10-07-ef-physical-schema-mapping.md).
This narrow exception supersedes the literal one-EF-relationship-per-full-physical-FK rule above:
every physical FK remains enforced in PostgreSQL and has a documented navigation, with one explicit
alias for the duplicate plan relationship. No unknown mismatch is allowed by the verifier.
