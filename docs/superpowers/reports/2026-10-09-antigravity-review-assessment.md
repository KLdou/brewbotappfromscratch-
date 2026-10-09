# Проверка ревью Antigravity

Статус: замечания проверены по исходникам и принятым контрактам; runtime-код не менялся.
Основание: пользователь передал `docs/architecture/2026-10-09-infrastructure-review.md`
для проверки. SHA256 исходного отчёта: `ba76e69448efcc267a4586c22b638c2e03b09edc65bb7b4cb84d6538cae886a9`.
Отчёт Antigravity сохраняется без редакции; он не отслеживался Git на момент получения.
Проверяемая runtime-база остаётся `07487db`; план и итоги Sol записаны коммитом `b966028`.

## Verdict по каждому пункту

| Пункт Antigravity | Результат проверки Codex | Действие |
| --- | --- | --- |
| 2.1. DI использует brew для migrations history из-за HasDefaultSchema | **Причина опровергнута; отсутствие явной настройки подтверждено.** HistoryRepository создаёт отдельную модель, TableSchema берёт из options, не из схемы модели приложения. Без настройки SQL history не квалифицирован схемой; выбор зависит от PostgreSQL search_path. | Добавить небольшую задачу явного public в DI и регрессию с изменённым search_path. Это условный configuration risk, не доказанный текущий P1 сбой. |
| 2.2. Application не может Add/Remove через IUnitOfWork | **Подтверждено как ограничение интерфейса.** IQueryable не предоставляет регистрацию новых/удаляемых сущностей. В принятом GetTable scope добавление/удаление намеренно оставалось через DbContext в Infrastructure/fixtures. | Архитектурный checkpoint перед первыми Application write commands. Методы Add/Remove сами по себе не решают доступность типов Row. |
| 2.3. Application не видит Row-типы | **Подтверждено.** Application не ссылается на Infrastructure, в которой объявлены все 74 Row-класса. | Закрыть границу типов/доступа до первых Application-сценариев; сейчас не делать обратную зависимость или механический перенос всех моделей. |
| 2.4. Связать токен запроса с COMMIT | **Отклонено: противоречит принятому контракту.** Перед COMMIT caller cancellation проверяется; после начала используется независимый 20s token. | Сохранить политику и существующие regression tests. Отдельная политика shutdown требует своего решения. |
| 2.5. Dispose handle штатно бросает после fault/dispose UoW | **Заявленный обычный путь не подтверждён.** TransactionHandle сначала проверяет IsCompleted; save failure/rollback/unknown commit/UoW disposal отмечают handle завершённым до дальнейшей очистки. | Не удалять lifecycle guards вслепую. В Task 1 добавить тест на новый случай observer-poisoned active handle; текущие реальные риски Trace/cleanup уже покрывает план. |
| 3.1. Быстрый HasChanges и UpdatedAt без версии | **Предложение оптимизации не обосновано.** HasChanges сам запускает DetectChanges. В текущем каталоге ноль таблиц с updated_at без concurrency_version. | Не добавлять ещё один scan; профиль до оптимизации. Единый timestamp на save — отдельная возможная договорённость, не исправление текущей ошибки. |
| 3.2. Нет read-only query support | **Опровергнуто как отсутствие возможности.** EF AsNoTracking доступен на возвращённом IQueryable и уже документирован; Select известных скаляров не требует загрузки всей сущности. | Не добавлять дублирующий GetReadOnlyTable/track parameter без потребителя. Не менять tracking default, нужный для принятого edit/save workflow. |
| 3.3. NpgsqlDataSource и AddDbContextPool | **Возможная будущая оптимизация, не текущий дефект.** Connection pooling и context pooling различаются; API workload/измерений ещё нет. | Отложить. Перед context pooling доказать reset собственного fault/ownership state и корректность clock/lifetime. |
| 3.4. Два WaitAsync для dispose | **Подтверждено.** Один wait в UoW, второй в session. | Учесть в Task 3: один владелец deadline/операции. Удаление одного WaitAsync не доказывает остановку underlying task и не закрывает риск само по себе. |
| 3.5. IX_ deletion избыточен | **Подтверждён риск удаления будущего explicit index; текущая потеря не установлена.** Утверждение о существенной цене перестройки caches не измерено; OnModelCreating не выполняется на каждый запрос. | Совпадает с существующим deferred пунктом. В Task 4 проверять точный physical/runtime index set. |
| 4.1. TryAdd TimeProvider | **Подтверждено.** | Уже Task 5. |
| 4.2. Не хватает 68 DbSet properties | **Не является дефектом.** ApplyConfigurationsFromAssembly регистрирует модели; Set<T>/GetTable<T> дают доступ без каждого именованного свойства. | Не раздувать контекст механически; generic access уже описан в usage guide. |
| 4.3. Много навигаций AppUser | **Риск широких запросов реален; автоматической загрузки всей БД нет.** Найдено 58 collection properties. Навигации сами не выполняют SQL, lazy loading не включён. | Применять существующие Select/Include правила. Blanket ban Include/новые analyzers не требуются без конкретного проблемного запроса. |

## История миграций: важное уточнение

В `DependencyInjection.cs:14` отсутствует явный `MigrationsHistoryTable`, а factory и PostgreSQL
fixtures задают `public`. Это расхождение конфигурации действительно есть. Но объяснение,
что `HasDefaultSchema("brew")` автоматически переносит migrations history в brew, неверно.
В закреплённом [EF HistoryRepository](https://raw.githubusercontent.com/dotnet/efcore/v10.0.12/src/EFCore.Relational/Migrations/HistoryRepository.cs)
TableSchema устанавливается из RelationalOptionsExtension, а модель HistoryRow создаётся отдельно.
Закреплённый [NpgsqlHistoryRepository](https://raw.githubusercontent.com/npgsql/efcore.pg/v10.0.3/src/EFCore.PG/Migrations/Internal/NpgsqlHistoryRepository.cs)
использует такой же отдельный model builder и прямо учитывает зависимость неквалифицированных
имён от search_path. Поэтому при обычном search_path DI может обращаться к той же public history.

Явное public всё же полезно: фиксирует уже принятую физическую область history и исключает
зависимость от внешнего search_path. Task 6 требует сначала RED на генерируемом DI history SQL,
затем owned PostgreSQL миграцию при brew первым в search_path и сравнение history/catalog.
Это будущие проверки; текущего воспроизведения сбоя не было.

## Application: два замечания нужно решать вместе

`BrewBotApp.Application.csproj` не содержит ссылок на Infrastructure/EF/Npgsql;
`BrewBotApp.Infrastructure.csproj` ссылается на Application. Поэтому вызов
`unitOfWork.GetTable<RecipeRow>()` внутри Application сейчас не скомпилируется.
Тестовые consumers находятся в тестовом проекте со ссылкой на Infrastructure, что не доказывает
готовность этого контракта для будущих Application handlers.

Это моя недооценка в предыдущем аудите: persistence slice выполняет согласованный объём,
но из этого не следует готовность Application к прямому generic LINQ над Row-моделями.
Архитектурный checkpoint добавлен в план перед первым прикладным сценарием.

Варианты для отдельного решения: доступные Application простые persistence contracts при
сохранении EF mapping в Infrastructure либо типизированные data ports/read projections с
Infrastructure реализацией. Для generic LINQ и simple DTO предпочтителен минимальный доступный
контракт сущностей, однако автоматический перенос всех Row в Domain пока не обоснован:
`KnowledgeChunkRow.SearchText` имеет provider-тип `NpgsqlTsVector`, а существующие слои и generator
уже зафиксированы. Нужно сначала определить границу provider-specific данных.

Выход checkpoint — короткий рассмотренный design, выбранное направление зависимостей и точные
query/staging signatures; проверки одного Application-потребителя должны доказывать LINQ projection,
add/remove staging, единый scoped context и отсутствие SQL/commit до выбранной границы сохранения.
Unit of Work при любом варианте остаётся scoped, с прежними public save/transaction методами.
Обратную ссылку Application → Infrastructure, arbitrary CRUD tools для агента и новый общий
repository framework это ревью не разрешает.

## Почему остальные рекомендации не принимаются автоматически

Независимый commit token закреплён в [принятом UoW contract](../specs/2026-10-08-scoped-unit-of-work-design.md)
и явно проверяется тестом `Execute_waits_for_async_commit_and_caller_cancellation_does_not_cancel_commit`.
Связывание с cancellation запроса повысит вероятность неопределённого исхода COMMIT и изменит
поведение, выбранное пользователем. Наличие async ожидания также не означает удержание отдельного
worker thread на все 20 секунд. Shutdown budget обсуждается отдельно от токена HTTP/Telegram запроса.

`TransactionHandle.DisposeAsync` проверяет IsCompleted до EnterOperation. При текущих достижимых
штатных failure transitions handle завершается до очистки. Конкурентный dispose во время активного
save/commit запрещён принятой моделью DbContext. Это не доказательство отсутствия всех будущих
ошибок: Task 1 добавляет observer fault вне SaveCore, поэтому disposal этого нового active/faulted
состояния обязательно требует отдельного regression test и не должен маскировать исходную ошибку.

`ChangeTracker.HasChanges()` вызывает DetectChanges при включённом AutoDetectChangesEnabled:
[закреплённый ChangeTracker source](https://raw.githubusercontent.com/dotnet/efcore/v10.0.12/src/EFCore/ChangeTracking/ChangeTracker.cs).
Добавление HasChanges перед Entries при изменениях может увеличить число scans. Независимый
catalog scan подтвердил: таблиц с updated_at, но без concurrency_version — **0 из 74**.

Context pooling требует reset состояния между scope и отличается от driver connection pooling;
оно также сохраняет экземпляр контекста и его constructor state между использованиями.
Основание: [официальная документация EF pooling](https://learn.microsoft.com/en-us/ef/core/performance/advanced-performance-topics).
Профиль, workload и доказанный reset должны предшествовать такому изменению, особенно после
добавления context-local query fault state. Отдельный DataSource может понадобиться для общей
provider configuration, однако это не свидетельствует об отсутствии connection pooling сегодня.

## Выполненная проверка и границы

Прочитан полный внешний отчёт; проверены actual UoW/DI/DbContext/factory/ports/project references,
принятые full-persistence/GetTable/scoped-UoW contracts, существующие фазовые/DI тесты и usage guide.
Адресно просмотрены primary sources закреплённых EF/Npgsql версий; выполнен независимый read-only
catalog scan и подсчёт AppUser коллекций. Найдено 0 updated_at-only таблиц и 58 collection properties.
Исходный отчёт не содержит точных build commands/TRX/elapsed или STOP подтверждения, поэтому
утверждение о свежем успешном build не засчитывается как новый gate. Авторство и выводы не редактируются.

Новые build/tests/live database connections не запускались: текущие изменения только документальные.
Доступно 16 logical CPU, независимые чтения выполнены параллельно. Документальная verification
проверила 2 документа, 8 локальных ссылок, 6 задач и architecture checkpoint, SHA256 исходного
review/frozen migration и 74-table timestamp inventory: PASS, 0.009 секунды; это последовательный
acceptance scan, не test runner. `git diff --check` завершился с exit 0.
Код, зависимости и physical schema неизменны.
Итоговые дополнения: [план исправлений](../plans/2026-10-09-infrastructure-hardening.md),
Task 1 disposal regression, Task 3 single cleanup deadline owner, Task 6 explicit history configuration
и отдельный Application-boundary checkpoint. Основной P1 query/commit риск из двух Sol reviews
сохраняет первый приоритет.
