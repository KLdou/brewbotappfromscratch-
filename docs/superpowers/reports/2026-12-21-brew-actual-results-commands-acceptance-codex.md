# APP-MES-08C-TX · Независимая приёмка Codex

21 декабря 2026, feat/application, база c7b7fca, READY 344 → RESULT 346 (остановлено)
→ REVIEWING 347. [План](../plans/2026-12-21-brew-actual-results-commands.md),
[передача Antigravity](2026-12-21-brew-actual-results-commands-antigravity.md).
Принят ограниченный шаг транзакций измерений, не весь 8C. Хеш после коммита — в архиве
файлового обмена 347. Без merge/push.

## Проверка поведения

- Сверены все изменённые участки и новые файлы. Общий вход четырёх команд до Begin
  на том же scoped DbContext обнаруживает незаписанные изменения, включая изменение
  свойства без явной установки State. Отмена проверяется раньше. Не теряем работу
  владельца контекста, отказ не закрывает UoW для последующей корректной записи.
- Успешные повторы Record/Revise, ChangeSelection и Correct больше не вызывают
  CommitCoreAsync → SaveCoreAsync. После проверки права и идентичности операции идёт
  RollbackCleanAsync без записи. При новой операции после lock отсоединяются адресно
  только чистые корни своей варки и затронутые назначения. Не сбрасываем весь tracker.
  Существующие пути записи, роли, контракты команд и GET не изменены.
- Проверены новые тесты с EfUnitOfWork и реальным EF ChangeTracker. Источник строк и
  IUnitOfWorkSession инструментированы; работа другого scope в unit моделируется
  заменой данных источника. Codex усилил проверки точных ключей блокировки, версий
  ответов и исходных токенов, повторного чтения после последующих записей, состояний
  Added/Modified/Deleted и отсутствия побочных эффектов просмотра и отказов.
- [Реестр](../../development/external-reviews.csv): 6dba6dd9b56b 01/05,
  563514cdb410 строки 34–49, a6ef7a050364 6–7, 9ce6e3405665 строки 31–41 относятся
  к этим путям. Дефекты устранены на уровне кода и unit. Остаются проверка согласия,
  сверка аудита с историей и конфликт номера ревизии. Реестр не закрыт целиком.

## Свидетельства

Проверены счётчики TRX и поведенческий характер RED исполнителя (грязное состояние,
flush при replay и устаревшие данные повторного вызова), коды и время по отчёту.
- Infrastructure BrewMeasurementWrite RED ожидаемый FAIL 39/6/0 (P/F/S), 14.03 с, exit 1.
- Infrastructure BrewMeasurementWrite GREEN PASS 45/0/0, 17.31 с, exit 0.

Первый прогон Codex: Application PASS 1101/0/0, 3.69 с, exit 0.
Infrastructure FAIL 2780/1/0, 154.29 с, exit 1. Повтор после последующих записей
в Replay_of_all_four_commands получил ObjectDisposedException: тестовый источник
отдавал при повторной проекции один JsonDocument, уже освобождённый после первого
чтения. Подтверждено повтором с фильтром FullyQualifiedName~BrewMeasurementWriteScopeTests
в Infrastructure в том же режиме: FAIL 5/1/0, 8.83 с, exit 1. Теперь тестовая сессия
выдаёт отдельные документы и освобождает их по завершении транзакции. Без изменений
продуктового кода и ожиданий, тот же фильтр с -m --no-restore: PASS 6/0/0, 13.46 с, exit 0.

После последних изменений Codex: CPU 16, Release net10.0, команды раздела 3 плана.
Locked restore 1.42 с, tool restore 0.40 с, format style 29.72 с, csharpier format .
1.64 с, check-code-style 35.97 с, diff --check 0.09 с, сборка --no-restore -m 4.04 с,
0 предупреждений и ошибок, везде exit 0. Два проекта параллельно --no-build
с RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0, сверены оба TRX и коды.
- Application PASS 1101/0/0, 3.60 с, exit 0.
- Infrastructure PASS 2781/0/0, 154.71 с, exit 0.

Сценарий двух scope в BrewMeasurementSlice8BDatabaseTests проверен чтением и сборкой,
не запускался. По [политике](../../decisions/2026-10-11-targeted-integration-tests.md)
нет затронутых GET или изменений схемы, нет разрешения на mutating suite. Это не
доказательство фактической записи, отката или конкуренции в PostgreSQL.

Очистка не завершена: автоматическая проверка отклонила команду удаления ещё до
исполнения (blocked by policy). Под .artifacts/ остались APP-MES-08C-TX,
APP-MES-08C-TX-codex-347 и APP-MES-08C-TX-codex-347b с логами и TRX, вне Git.
После снятия ограничения перепроверить принадлежность файлов и удалить только
эти свидетельства шага. БД и иные внешние ресурсы не создавались.
