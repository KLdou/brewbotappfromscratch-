# Воспроизводимая карта и будущая сверка PostgreSQL

Статус: проект документации. Генерация/проверка карты работает без БД. Каталожная сверка
миграции ещё не выполнялась; таблицы не созданы. Источник — [catalog.py](catalog.py),
обоснование — [проект схемы](../2026-10-07-database-design.md).

## Экспорт и проверка документации

Из корня репозитория, Python 3.13 (только стандартная библиотека):

```powershell
python -B docs/architecture/schema/render.py
python -B docs/architecture/schema/render.py --check
```

Первый вызов пересобирает catalog.json, table-register.md, девять module Markdown и десять SVG.
Второй только проверяет структуру и побайтовое равенство экспорта; не пишет файлы.
SVG можно открыть обычным браузером. Дополнительный Mermaid renderer не нужен.
Экспорт детерминирован: нет часов запуска, случайных UUID или сетевых данных в артефактах.

Проверяются существование/типы всех концов FK, PK/UQ-якоря, owner-prefix для owned-связей,
уникальность имён, длина идентификаторов <=63 bytes, XML корректность SVG и актуальность файлов.
Это **не** PostgreSQL parser, SQL constraint execution или доказательство корректности блокировок.

[Свидетельство проверки документации от 2026-10-07](verification-2026-10-07.md) фиксирует
среду, результаты и ограничения; это не evidence приёмки работающей PostgreSQL-схемы.

## Сверка после согласованной миграции

Эти шаги — gate первой database-задачи; сейчас они не запускались.

1. Runner создаёт отдельную тестовую БД с точной ownership identity и измеренной длиной
   имени <=63 bytes. Секреты подключения находятся вне Git; хранить их в командах/отчёте нельзя.
2. Фиксирует PostgreSQL/EF/Npgsql версии, migration ID и commit схемы. Сохраняет согласованный
   deployed subset из catalog.json под `.artifacts/schema/<run-id>/expected.json`.
3. Применяет migrations реальным Npgsql. Отдельным соединением под runtime-role проверяет
   сервисы и DB-ограничения; in-memory provider не является заменой.
4. После проверки ownership запускает read-only [export-catalog.sql](export-catalog.sql),
   передав schema=`brew`, и сохраняет JSON без строк доменных таблиц. Например, с заранее
   настроенным внешним PGSERVICE для **этой owned test DB**:

   ```powershell
   psql -X -q -A -t -v ON_ERROR_STOP=1 -v schema=brew -f docs/architecture/schema/export-catalog.sql
   ```

   `-q` убирает command tags BEGIN/COMMIT из JSON-вывода. Команда ничего не создаёт/не удаляет.
   PGSERVICE не коммитится. Runner, а не SQL-файл,
   обязан проверить целевую БД; нельзя направить процедуру на старую application database.
5. Сравнивает отдельно документацию, migration/EF model и JSON реального PostgreSQL.
   Сопоставляются table/column sets, `format_type` включая precision/scale, nullable/default,
   generated expression, PK/UQ/check definitions, FK column order/target/actions/match/deferral,
   index column/expression order, method, uniqueness и predicates. DB implicit PK/UQ indexes
   не считаются отсутствующими отдельными индексами. Никаких сравнений только числа таблиц.
6. Нормализует только технические SQL-алиасы (`timestamptz`/`timestamp with time zone`,
   `varchar`/`character varying`) и серверное форматирование выражений. Не скрывает различия
   поведения или bounds. Точные сравнения CHECK/index expressions выполняются через
   PostgreSQL canonical definitions на той же закреплённой версии, не произвольным regex.
   Автоматический 3-way comparator и EF extraction — обязательный deliverable database-задачи;
   документационный render.py их сейчас не подменяет.
7. Отрицательные проверки: чужой владелец, чужой plan/session context, invalid enum/unit,
   duplicate idempotency key/ledger line, отсутствие confirmation, повтор allocation,
   immutable snapshot update и переход из Cancelled должны отклоняться на нужной границе.
8. Сохраняет diff/report, catalog JSON, migration/commit/version, processor count, concurrency,
   elapsed time и результат cleanup в ignored `.artifacts/`. Каждая cleanup-попытка независима;
   runner убирает только верифицированные owned remnants после kill. Никакого ClearAllPools.
9. Только после gate обновляет статус **конкретного deployed модуля** в карте на «Реализовано»
   со ссылкой на evidence. Наличие generated files не означает, что схема реализована.

## Данные и расширения

Общий register описывает и следующие этапы. Перед реальной migration нужно зафиксировать
её точный subset; поздние nullable-ссылки добавляются вместе со своими целевыми таблицами.
Vector extension/dimensions/index не включены в первый schema draft без embedding-модели.
Это отдельный последующий дизайн, не скрытый default.

Unified transfer требует отдельного read-only inventory реальных старых строк, точного export,
counts/hashes и deterministic mapping. Этот генератор старый проект и его данные не читает.
