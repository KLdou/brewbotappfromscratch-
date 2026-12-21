# APP-MES-08C-TX · Безопасная транзакция команд замеров перед пересчётом

**План Codex**, 21 декабря 2026. Проверено по [WRITE](../reports/2026-12-21-brew-actual-results-write-acceptance-codex.md), HEAD c7b7fcad30d35153747002890eee41be78cc18b5.
Этап [8C §3](2026-12-15-brew-actual-results.md#3-автоматический-пересчёт-и-атомарность)
перед подключением общего сохранения. [Контракт](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[8B C1](2026-12-14-brew-measurements-selection-and-corrections-c1.md),
[правила тестов](../../decisions/2026-10-11-targeted-integration-tests.md), AGENTS.md.
Выполняет Antigravity/Gemini в основной копии feat/application. Никакого staging, commit,
смены HEAD, merge, push, вызовов агентских CLI или отдельных worktree.

**Почему до команды ActualResult.** При повторе Record/Revise, ChangeSelection и Correct
нынешние три успешные ветки CommitAsync сохраняют весь scoped UoW, включая чужую работу.
RollbackCleanAsync отклоняет уже изменённый или сброшенный UoW. Повторный preview под
блокировкой может получить данные старого объекта из identity map. Нельзя строить новое
сохранение результатов поверх этих условий. Проверить наблюдения 01 и 05 к 6dba6dd9b56b
и аналогичные замечания к 563514c о replay и уже отслеживаемых Session и Measurement по фактическому коду. Остальные замечания отдельно.

## Разрешённые пути

Только перечисленные файлы; необязательные не создавать без необходимости.

- server/src/BrewBotApp.Infrastructure/Repositories/:
  BrewMeasurementWriteRepository.cs, BrewMeasurementWriteRepository.Revisions.cs,
  BrewMeasurementWriteRepository.Selections.cs, BrewMeasurementWriteRepository.Corrections.cs,
  BrewMeasurementWriteRepository.SelectionReplay.cs, при необходимости новый
  BrewMeasurementWriteRepository.Transaction.cs.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
  новый BrewMeasurementWriteScopeTests.cs; для переиспользования реальной обвязки и проверок
  BrewMeasurementWriteRepositoryTests.cs, BrewMeasurementWriteTransactionTests.cs,
  BrewMeasurementWriteSelectionTransactionTests.cs, BrewMeasurementWriteReplayTests.cs,
  BrewMeasurementWriteSelectionReplayTests.cs. Не ослаблять проверки.
- server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8BDatabaseTests.cs:
  добавить проверку двух scope с общей сессией варки. Только компилировать.
- docs/superpowers/reports/2026-12-21-brew-actual-results-commands-antigravity.md;
  логи только в .artifacts/APP-MES-08C-TX/.

Не менять Application, DTO, схему, DI, общие IUnitOfWork/EfUnitOfWork и DbContext, компоненты
ActualResult, расчёты, API, карточки (клиентские контракты прежние), конфигурацию, фикстуры
GET, пакеты и посторонние файлы. Не запускать БД. Не устранять соседние дефекты в этом diff.

## 1. Переиспользуемый scope, а не общая запись

- [ ] Один общий путь открытия транзакции для всех четырёх команд после отмены и исходных
  проверок аргументов. Убедиться на том же scoped BrewBotDbContext, что нет несохранённых
  изменений, включая изменения обычных свойств без явного изменения EntityState. При
  нарушении предусловия чистой команды — InvalidOperationException до Begin, блокировок
  и запросов. Это ошибка внутреннего вызывающего кода, не клиента. Не очищать, не терять
  и не фиксировать приготовленное, не отравлять UoW. Не создавать scope, provider, контекст
  или вторую транзакцию. Не менять правила конкуренции/отмены.
- [ ] Только успех replay во всех трёх местах заменяет CommitAsync на чистое завершение
  без flush через RollbackCleanAsync. Сохранить разбор ошибок, проверку прав перед replay,
  проверку владельца и request hash, результат из истории и порядок lock. Успех replay
  не читает текущий выбор, не получает Session lock, не создаёт события/аудит/поправки.
  Обычные успешные записи по-прежнему коммитятся. Ошибка после записи требует реального
  rollback, а не RollbackClean. Не открывать Snapshot/другую транзакцию поверх транзакции.
- [ ] Ветка новой операции после блокировки: состояние сессии, изменяемого замера Revise
  и назначений ChangeSelection должно быть свежим даже при оставшихся Unchanged в EF.
  Не использовать Find/Local как доказательство актуальности. Допустимо перед tracking
  запросами адресно отсоединить только соответствующие неизменённые объекты этого владельца
  и варки в пределах требуемой операции либо явно синхронизировать свежие значения и
  исходные concurrency tokens. Включить зависимые OG/FG, замену и удаление выбора. Не
  трогать посторонние сессии, пользователей и другие типы, не делать ChangeTracker.Clear.
  Не загружать графы и не создавать N+1. Для read-only использовать узкие проекции.
  Сохранить версии и проверки владельца; не менять режим tracking глобально.

## 2. Доказательства

- [ ] RED на исходном коде для успешных повторов и грязного контекста и stale tracking.
  Вызовы через реальные entry points репозитория; не тестировать вызов нового helper вместо
  результата. Для четырёх повторов: реальный EfUnitOfWork с инструментированным
  IUnitOfWorkSession и перехватом блокировок; нулевые изменения счётчиков Flush/Commit
  и числа записей, одна чистая отмена транзакции, только idempotency lock, исходный ответ
  даже после дальнейшей правки и повторная рабочая транзакция в том же экземпляре.
  Не подменять эти проверки фейком с пустым CommitAsync. Сохранить проверки конфликтов.
- [ ] На реальном ChangeTracker (Npgsql без открытия соединения) проверить отказ при
  Added, Modified и Deleted, включая посторонний ожидающий объект; приоритет отмены.
  Проверить отсутствие Begin/SQL/flush, сохранность состояния/значений и возможность
  продолжать после явного разрешения изменений их владельцем. Охватить все четыре входа.
- [ ] На реальной identity map проверить сценарий A preview → B меняет назначение и
  версию → A со свежей версией видит новое назначение/указатель результата, со старой
  получает Conflict; Revise проверяет новую CurrentRevisionId и версию замера.
  В unit-обвязке допустимо имитировать обновление источника B, но результат tracking
  должен зависеть от реального EF tracker. Проверить сохранение других владельцев/варок,
  отсутствие дубля ключа, отсутствие записи в preview, единственное увеличение версии
  при подтверждении и корректный исходный concurrency token. Дополнительно в тесте
  PostgreSQL использовать два DI scope без очистки A между запросами; тест не запускать.
- [ ] Не считать фиктивную блокировку или in-memory доказательством записи в PostgreSQL.
  В отчёте разделить результаты unit и отложенный двухконтекстный сценарий.


## 3. Проверки и отчёт

До реализации поведенческий RED, после GREEN для тех же случаев; компиляция, NotImplemented
и отказ конфигурации не RED. Сохранять логи, TRX и exit code каждого процесса до анализа
в отдельном каталоге задания. К тестам добавлять --logger и --results-directory перед --,
отдельные имена каждого этапа. Например, для RED --logger "trx;LogFileName=red.trx"
--results-directory .artifacts/APP-MES-08C-TX; для GREEN и финальных проектов
соответственно green.trx, infra.trx, app.trx. Проверить положительное число выполненных
тестов, отсутствие пропусков и код каждого процесса. Вывод по AGENTS.md. Все команды из корня.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
git diff --check
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $infra -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Последние два проекта параллельно на одной сборке. Путь чтения клиентских GET не затрагивается;
нет интеграционных запусков. Различать доказательства Npgsql-трансляции и реального исполнения.
В отчёте перечислить пути, команды, результаты, ограничения, границу транзакции
и результаты тестирования без сервера. Удалить лишние временные файлы, сохранить свидетельства
до приёмки. Остановить все команды и записи, передать RESULT, продолжать scripted wait.

Codex во время RUNNING готовит только следующий черновик под .artifacts/codex-8c-confirmation/ по принятому коммиту. Соблюдать STOP и файловый протокол.
