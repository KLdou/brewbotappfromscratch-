# Проверка выводов аудита Infrastructure

Статус: **две независимые проверки завершены; исправления только запланированы**.
Проверяемый код: `07487dbcd5a27f0cf49549a71d273a90bdd6c397`, `feat/full-persistence`.
Дата исходного аудита и проверки A: 2026-10-08; завершение проверки B и подготовка плана: 2026-10-09.

Пользователь запросил двух рецензентов Sol 6.1. Оба проверяли исходные утверждения по коду,
принятым контрактам и исходникам закреплённых зависимостей; отчёт другого рецензента не читали.
A завершил проверку в предыдущем рабочем периоде. У первоначального B сохранились промежуточные
выводы, но не финальный файл; после проверки отсутствия живого агента вторая проверка завершена
отдельным `gpt-6.1-sol` с изолированным контекстом. Повторная проверка A не запускалась.
Оба финальных отчёта прочитаны Codex; оба рецензента подтвердили STOP всех команд/записей.

## Что подтвердили и что ограничили

| Утверждение | Sol 6.1 A | Sol 6.1 B | Решение Codex |
| --- | --- | --- | --- |
| После successful flush, перехваченной серверной ошибки SELECT и final no-op Save COMMIT может вернуть ложный успех | Подтверждено по исходникам; нужен живой repro | То же | P1, первая задача: реальный PostgreSQL RED и наблюдение отказов общего контекста |
| Cleanup deadline допускает ещё работающий provider task перед следующим dispose | Условный пробел владения операцией | То же | P2, доказать безопасное завершение/владение при сохранении bounds; утечка соединений не доказана |
| Бросающий TraceListener может подменить результат операции | Условно: включён TRACE, cleanup fault и неисправный sink | То же | P2, маленькая nonthrowing граница диагностики и независимые cleanup attempts |
| Девять collection inverses должны быть optional references по unique subset | Подтверждены ровно девять | Независимо подтверждены ровно девять | P2, исправить generator/model/manifest/snapshot без изменения физической схемы |
| System TimeProvider перекрывает предыдущую typed custom регистрацию | Подтверждено | Подтверждено | Отдельная небольшая DI-правка через TryAddSingleton |
| Entries + base Save могут дважды вызывать DetectChanges | Путь подтверждён, выигрыш не измерен | То же | Отложить до профилирования; не удалять первый проход вслепую |
| Удаление IX_-индексов может удалить будущий явно заданный индекс | Риск сопровождения; текущей потери нет | То же | Отдельный backlog; проверка точного набора индексов обязательна при исправлении навигаций |

Ни одно узко сформулированное утверждение не опровергнуто. Не подтверждены широкие версии:
«любая ошибка LINQ ломает транзакцию», «cleanup всегда течёт», «обнаружена порча данных»,
«найден текущий N+1» или «оптимизация DetectChanges даст измеримый выигрыш».
Ранее предположение об отсутствии генератора снято: `tools/persistence/generate_models.py`
существует и отслеживается Git.

## Почему первым идёт commit после ошибки запроса

`EfUnitOfWork.GetTable` возвращает deferred query из `EfUnitOfWorkSession.GetTable`.
Его последующее выполнение не проходит через catch в `EfUnitOfWork.SaveCoreAsync`.
После успешного Save EF принимает отслеженные изменения; финальный Save без новых изменений
может не отправить SQL. PostgreSQL после серверной ошибки может ответить на COMMIT завершением
ROLLBACK; закреплённый Npgsql 10.0.3 проверяет типы сообщений, не соответствующий completion tag.
UoW при нормальном возврате provider Commit отмечает транзакцию завершённой успешно.

Оба рецензента проверили контраргумент с EF savepoints: savepoint охватывает пакет Save,
а не следующий обычный SELECT; final no-op Save не создаёт SQL-пакета.
Основание: закреплённые [EF StateManager](https://raw.githubusercontent.com/dotnet/efcore/v10.0.12/src/EFCore/ChangeTracking/Internal/StateManager.cs),
[EF BatchExecutor](https://raw.githubusercontent.com/dotnet/efcore/v10.0.12/src/EFCore.Relational/Update/Internal/BatchExecutor.cs),
[NpgsqlTransaction](https://raw.githubusercontent.com/npgsql/npgsql/v10.0.3/src/Npgsql/NpgsqlTransaction.cs),
[NpgsqlConnector](https://raw.githubusercontent.com/npgsql/npgsql/v10.0.3/src/Npgsql/Internal/NpgsqlConnector.cs)
и [PostgreSQL COMMIT dispatch](https://raw.githubusercontent.com/postgres/postgres/REL_18_STABLE/src/backend/tcop/utility.c).
Это вывод по исходникам, а не результат запуска на локальном PostgreSQL 18.6.

Первый RED должен выполнить серверную decimal division by zero с SQLSTATE `22012` через
тот же контекст после успешного flush, перехватить её и попытаться commit без новых изменений.
После исправления commit отвергается до отправки COMMIT, а свежий независимый контекст
подтверждает отсутствие ранее flushed изменения после disposal. Ошибка клиентской трансляции
или `SingleAsync` из-за числа строк таким доказательством не является.

Оба рецензента уточнили предложенное исправление: одного `DbCommandInterceptor.CommandFailed`
недостаточно. Успешное создание reader может предшествовать ошибке при последующем Read/ReadAsync;
нужно проверить покрытие раннего выполнения и позднего чтения, включая cancellation и доступные
sync/async пути. Это видно в [EF RelationalCommand](https://raw.githubusercontent.com/dotnet/efcore/v10.0.12/src/EFCore.Relational/Storage/RelationalCommand.cs)
и [SingleQueryingEnumerable](https://raw.githubusercontent.com/dotnet/efcore/v10.0.12/src/EFCore.Relational/Query/Internal/SingleQueryingEnumerable.cs).
Выбор конкретного observer API должен пройти bounded proof checkpoint; общий IQueryable wrapper
или замена внутренних EF сервисов из этого вывода не следуют.

## Уточнения по очистке и диагностике

`WaitAsync(token)` ограничивает ожидание, не подтверждая остановку wrapped task.
Риск возникает только если rollback/dispose продолжает работу после deadline; затем следующий
dispose может пересечься с ним. Session заимствует DbContext, который позже освобождает DI;
нельзя исправить это бездумным dispose чужого контекста из UoW.
Основание: [Task.WaitAsync](https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task.waitasync?view=net-10.0)
и [Npgsql transaction disposal](https://raw.githubusercontent.com/npgsql/npgsql/v10.0.3/src/Npgsql/NpgsqlTransaction.cs).
Нужны deterministic gated tests, затем pinned-provider proof; принятую границу 5 секунд
нельзя молча заменить бесконечным join или увеличить. Если безопасный вариант не доказан,
архитектурный checkpoint должен показать конфликт для решения пользователя.

Trace вызывает listeners без гарантии подавления их исключений. Поэтому ошибка sink при
cleanup fault может заменить подтверждённый commit или исключение из тела await-using,
а также помешать следующему cleanup attempt. Основание: [.NET TraceInternal](https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/libraries/System.Diagnostics.TraceSource/src/System/Diagnostics/TraceInternal.cs).
Исправление — nonthrowing helper; доставка диагностики при сломанном sink остаётся best effort.
Глобальный Trace state в тестах требует локально изолированной коллекции с восстановлением listeners.

## Девять исправляемых обратных связей

Все unique subsets ниже состоят из NOT NULL колонок. Наличие nullable остальных FK-колонок
не позволяет двум зависимым строкам ссылаться на одного principal. Физическая уникальность
сейчас соблюдается: collection может загрузить 0/1 запись, поэтому это несоответствие модели
принятому контракту, а не доказательство утраты данных.

| Dependent → principal | Unique subset зависимой таблицы | Текущий principal inverse |
| --- | --- | --- |
| user_settings → measurement_device | user_id | MeasurementDeviceRow.UserSettingsItems |
| recipe → recipe_version | id | RecipeVersionRow.RecipeItems |
| brew_plan → brew_plan_revision | id | BrewPlanRevisionRow.BrewPlanByUserIdIdCurrentRevisionIdItems |
| brew_plan → brew_calculation | id | BrewCalculationRow.BrewPlanItems |
| inventory_item → inventory_valuation | id | InventoryValuationRow.InventoryItemItems |
| inventory_reservation → brew_plan_ingredient | user_id, brew_plan_id, plan_ingredient_id | BrewPlanIngredientRow.InventoryReservationItems |
| brew_ingredient_usage → brew_usage_revision | id | BrewUsageRevisionRow.BrewIngredientUsageItems |
| brew_measurement → measurement_revision | id | MeasurementRevisionRow.BrewMeasurementItems |
| knowledge_document → knowledge_document_version | id | KnowledgeDocumentVersionRow.KnowledgeDocumentItems |

Причина: generator использует exact tuple equality вместо проверки подходящего уникального
подмножества runtime FK. Текущий manifest/model test повторяет то же предположение;
нужен независимый вывод из catalog PK/UQ. Шесть reduced runtime FK и physical alias остаются
по [принятому решению](../../decisions/2026-10-07-ef-physical-schema-mapping.md);
в частности reduced BrewSession current-calculation inverse остаётся collection.
При переходе WithMany → WithOne обязательны проверка отсутствия redundant unique indexes,
no-op migration и actual-owned PostgreSQL catalog comparison.

## Evidence и сегодняшняя граница

Полные локальные отчёты сохранены в ignored `.artifacts/infrastructure-review-2026-10-08/`:

| Файл | SHA256 |
| --- | --- |
| verification-sol-a.md | `cac049bcff184869a8d41c9c5f5564ef620435cada000a3de11fefe3459656c0` |
| verification-sol-b.md | `9bb774d7c2fd4cc602a1f4a62b8a8657d6a09d01aeacfe9c2d1d0da69f6c833a` |

Данный tracked документ сохраняет итоговые verdicts, уточнения, точные девять связей и ссылки
на primary evidence независимо от наличия ignored файлов. Исходный аудит охватывал 158 C#
файлов Infrastructure; дополнительная verification была адресной проверкой семи утверждений.
Ранее выполненный `python tools/persistence/generate_models.py --check` подтвердил 149 generated
файлов, exit 0, 16 CPU, 0.274 секунды. Это историческая проверка генератора, не свежая сверка БД.

Во время двух verification не выполнялись build/tests, benchmark, PostgreSQL connection,
live reproduction или доступ к credentials. Ранее принятые 56 GetTable tests и 76 scoped-UoW
tests остаются историческими gates и не покрывают выявленные новые сценарии автоматически.
Текущая подготовка меняет только этот отчёт и [план исправлений](../plans/2026-10-09-infrastructure-hardening.md).
Проверки документов: локальные ссылки/пути, согласованность контрактов, `git diff --check`;
backend/PostgreSQL тесты для этого documentation-only изменения не нужны. Доступно 16 logical CPU;
независимые чтения выполнялись параллельно, новые test jobs не запускались.

Фактическая документальная проверка: 2 документа, 7 локальных ссылок, 17 существующих task paths,
согласованная структура 5 задач, парность code fences и отсутствие trailing whitespace — PASS.
SHA256 двух полных reviewer reports и frozen migration проверены повторно — PASS.
Финальная Python-проверка ссылок/структуры/трёх hashes заняла 0.003 секунды при 16 CPU;
она последовательная, так как это небольшой зависимый acceptance scan, а не test runner.
`git diff --cached --check` завершился с exit 0. Изменяются только два Markdown-файла.

Следующий шаг после рассмотрения плана — Task 1: только RED reproduction и observation
checkpoint, с выбором исполнителя для новой рабочей сессии перед реализацией.
Ни один runtime fix не заявляется завершённым. Merge/push не выполняются.
