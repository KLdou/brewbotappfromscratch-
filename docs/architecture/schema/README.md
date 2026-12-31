# Сверка схемы PostgreSQL

Статус: **схема хранения реализована и проверена**. Миграции `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, `20261229113734_SessionReminderSteps`, `20261230194522_TelegramReplyOutbox`, `20261231040645_AiQuotaReservation`, `20261231085617_InventoryReceiptJournal` и `20261231103857_TelegramReceiptOutboxLink` применены реальным Npgsql к PostgreSQL 18.6. Все 78 физических таблиц, 1152 колонки, 245 FK, 141 дополнительных UNIQUE, 170 дополнительных индексов (389 индексов вместе с PK/UQ) и 697 CHECK совпали с source SQL catalog и EF model без различий. Актуальное свидетельство: [verification-receipt-ack-2026-12-31.md](verification-receipt-ack-2026-12-31.md); предыдущие свидетельства: [verification-receipt-journal-2026-12-31.md](verification-receipt-journal-2026-12-31.md), [verification-ai-quota-2026-12-31.md](verification-ai-quota-2026-12-31.md), [verification-telegram-reply-outbox-2026-12-30.md](verification-telegram-reply-outbox-2026-12-30.md), [verification-session-reminder-steps-2026-12-29.md](verification-session-reminder-steps-2026-12-29.md), [verification-actual-result-inputs-2026-12-15.md](verification-actual-result-inputs-2026-12-15.md), [verification-full-persistence-2026-10-07.md](verification-full-persistence-2026-10-07.md).

## Документация схемы

Из корня worktree, Python 3.13, стандартная библиотека:

```powershell
python -B docs/architecture/schema/render.py
python -B docs/architecture/schema/render.py --check
```

`render.py` генерирует JSON-каталог, реестр, девять словарей модулей и десять SVG. `--check` сравнивает генерируемые байты без записи. Эти команды проверяют документацию, а не подключаются к PostgreSQL.

## Повтор PostgreSQL acceptance gate

Секрет хранится во внешнем `.env`, не включённом в Git. Из корня репозитория укажите его явно и передайте `-Reason SchemaChanged` (или `-Reason UserRequested` по [политике выборочных интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md)). При диагностированном конфликте очереди `OwnedDatabaseMaintenanceGate` на многоядерном локальном PostgreSQL допустим явный лимит `-PostgresMaxParallelThreads 4` только для проекта `postgres` (по умолчанию `0`, для `unit` и `roundtrip` всегда остаётся `0`):

```powershell
./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
```

Runner сам выполняет проверку стиля, один раз строит solution в Release с bare `-m`, затем запускает Infrastructure, PostgreSQL integration и round-trip проекты параллельно с `--no-build --no-restore --framework net10.0`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0` (для `unit`/`roundtrip`) и `xUnit.MaxParallelThreads=$PostgresMaxParallelThreads` (для `postgres`), а в `finally` автоматически очищает собственные owned-ресурсы и пишет TRX, schema comparison/export, coverage и cleanup report в ignored `.artifacts/persistence-verification/<run-id>/`. Отдельный ручной запуск `cleanup-owned-test-databases.ps1` требуется только для аварийного восстановления после прерывания процесса. Пример принятого запуска и все версии приведены в свидетельстве.

Runner создаёт только точно отмеченные owned database/role, ограничивает измеренную длину имён 63 байтами, требует PostgreSQL configuration и отказывает на missing/malformed/placeholder значениях. Восстановление после kill проверяет durable ownership identity. Cleanup независимо пытается убрать каждый подтверждённый owned ресурс; чужие и неотмеченные ресурсы не удаляются. Глобальная очистка пулов не используется.

## Границы доказанного

Сценарии доказывают физический контракт, runtime-права, реальные SQL-транзакции/блокировки и модельное сохранение/чтение. Storage gates не доказывают actor authorization, подтверждение consequential-команд, lifecycle-переходы, суммы allocations/reservations, парсеры, вход или бизнес-расчёты. Эти правила принадлежат будущему Application-этапу. Старые проекты и их данные не использовались.