# Сверка схемы PostgreSQL

Статус: **схема хранения реализована и сверена**. Миграция `20261007192548_InitialFullSchema` применена реальным Npgsql к PostgreSQL 18.6. Все 74 физические таблицы, 1096 колонок, 234 FK, 132 дополнительных UNIQUE, 163 дополнительных индекса и 655 CHECK совпали с source SQL catalog и EF model без различий. Подробное свидетельство: [verification-full-persistence-2026-10-07.md](verification-full-persistence-2026-10-07.md).

## Документация схемы

Из корня worktree, Python 3.13, стандартная библиотека:

```powershell
python -B docs/architecture/schema/render.py
python -B docs/architecture/schema/render.py --check
```

`render.py` генерирует JSON-каталог, реестр, девять словарей модулей и десять SVG. `--check` сравнивает генерируемые байты без записи. Эти команды проверяют документацию, а не подключаются к PostgreSQL.

## Повтор PostgreSQL acceptance gate

Секрет хранится во внешнем `.env`, не включённом в Git. Из корня репозитория укажите его явно:

```powershell
./scripts/verify-persistence.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
./scripts/cleanup-owned-test-databases.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
```

Runner один раз строит solution в Release с bare `-m`, затем запускает Infrastructure, PostgreSQL integration и round-trip проекты параллельно с `--no-build`, `RunConfiguration.MaxCpuCount=0` и `xUnit.MaxParallelThreads=0`. Он пишет TRX, schema comparison/export, coverage и cleanup report в ignored `.artifacts/persistence-verification/<run-id>/`. Пример принятого запуска и все версии приведены в свидетельстве.

Runner создаёт только точно отмеченные owned database/role, ограничивает измеренную длину имён 63 байтами, требует PostgreSQL configuration и отказывает на missing/malformed/placeholder значениях. Восстановление после kill проверяет durable ownership identity. Cleanup независимо пытается убрать каждый подтверждённый owned ресурс; чужие и неотмеченные ресурсы не удаляются. Глобальная очистка пулов не используется.

## Границы доказанного

Сценарии доказывают физический контракт, runtime-права, реальные SQL-транзакции/блокировки и модельное сохранение/чтение. Storage gates не доказывают actor authorization, подтверждение consequential-команд, lifecycle-переходы, суммы allocations/reservations, парсеры, вход или бизнес-расчёты. Эти правила принадлежат будущему Application-этапу. Старые проекты и их данные не использовались.