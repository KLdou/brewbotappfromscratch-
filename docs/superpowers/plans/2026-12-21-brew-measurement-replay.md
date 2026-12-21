# APP-MES-08C-REPLAY · История Record/Revise и целостность номера ревизии

План Codex 21 декабря 2026 по 62a89d5f612bd4d8f1b9ee1527febe7a3402f985 (приняты TX и CONFIRM).
[8C §3](2026-12-15-brew-actual-results.md#3-автоматический-пересчёт-и-атомарность),
[8A/8C](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[карточка](../../agent-tools/measurements/record-and-revise.md),
[проверки](../../decisions/2026-10-11-targeted-integration-tests.md), AGENTS.md.
Проверены риски 563514cdb410 (строки 50–65), a6ef7a050364 (4–5), 9ce6e3405665
(старый контракт). До расширения аудита результатов исключить ложную выдачу исторической
ревизии и техническую ошибку при рассинхронизации её номера. Исполнитель Antigravity/Gemini
в основной копии feat/application, без stage/commit/смены HEAD/worktree/merge/push или агентских CLI.

## Разрешённые пути

- server/src/BrewBotApp.Infrastructure/Repositories/:
  BrewMeasurementWriteRepository.cs, BrewMeasurementWriteRepository.Revisions.cs,
  BrewMeasurementWriteRepository.Projections.cs, при необходимости новый
  BrewMeasurementWriteRepository.History.cs и BrewMeasurementAuditSnapshots.cs.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
  BrewMeasurementWriteReplayTests.cs, BrewMeasurementWriteTransactionTests.cs,
  BrewMeasurementWriteSqlTranslationTests.cs, BrewMeasurementWriteRepositoryTests.cs,
  BrewMeasurementWriteScopeTests.cs, при необходимости новый BrewMeasurementWriteHistoryTests.cs.
- При необходимости контрольных векторов только
  server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementRequestHashTests.cs.
- docs/agent-tools/measurements/record-and-revise.md,
  docs/superpowers/reports/2026-12-21-brew-measurement-replay-antigravity.md и
  ignored .artifacts/APP-MES-08C-REPLAY/. Не трогать посторонние файлы.
- Вне шага: изменение DTO, сериализации request/preview, формата записей аудита,
  формул, DI, UoW, схемы, GET, API. Сверка поправок и результатов для всех команд,
  групповой состав ID, собственные правила ChangeSelection/Correct — отдельный шаг;
  сохранить работоспособность общей проекции операции для всех четырёх путей.
  Не менять принятые в CONFIRM-C1 проверки выбранных ролей и времени, формат preview v3
  и тесты BrewMeasurementWriteDependencyTests.cs; убедиться в их прохождении.

## 1. Повтор подтверждает сохранённый факт, а не актуальное состояние

- Сохранить отмену, проверку actor/права до replay, чистый TX, только lock ключа,
  Conflict(IdempotencyKey) при ином намерении и прежнюю проверку запроса и аудита.
  Дополнительно сверять Record и Revise с сохранённой неизменяемой ревизией по
  owner + OperationId, с проверкой сессии, замера, ревизии, номера, времени и IsVoid.
  За операцию создаётся ровно одна ревизия: нет или неоднозначная → ошибка. Проверить
  вид по принадлежащему владельцу замеру той же сессии, не по JSON. Сравнить весь
  BrewObservationSnapshot, включая разрешённые по умолчанию данные, сырой ввод и
  единицу, метод, время, часовой пояс, этап, привязку, температуру, контекст, заметки,
  ID/имя устройства и снимок калибровки со всеми nullable. Не заменять аудит
  данными ревизии молча. Повреждение → InvalidData(IdempotencyKey) без записи.
- Только узкая пакетная no-tracking проекция истории с проверкой уникальности без
  N+1 и без материализации лишних строк. Не читать CurrentRevisionId, сессию, выбор,
  прибор, настройки или текущее согласие. R2 после R3 должна вернуть исходную R2,
  даже после смены настроек, прибора или истечения срока и при равных CreatedAt.
  Не переносить проверки нового выбора/согласия на успешный committed replay.
- Сверить подтверждение команды и аудита с сохранёнными полями операции (не путать
  SourceMessageId и ConfirmationSourceMessageId). У неподтверждённой операции все
  четыре поля пусты. Если свидетельство есть — хеш совпадает, подтверждение не позже
  записи, ровно один источник: непустой Guid либо 32 байта. Проецировать только
  необходимые признаки и значения, не отправлять свидетельство клиенту. Частичное
  или противоречивое свидетельство → InvalidData(IdempotencyKey). Для старой
  подтверждённой Revise 8A до 563514c все четыре поля пусты, хеш в аудите обязателен
  и совпадает с запросом. Не достраивать свидетельство. Нельзя отличить полное
  обнуление полей от исторической строки без другого маркера — отразить в отчёте.
- Проверить неизменяемым синтетическим эталоном по a6ef7a0 (не сериализацией текущего
  объекта) исходные запрос, operation, JSON аудита, замер и R2, ожидаемый ответ и
  фиксированный request hash. Документировать получение эталона. Не менять request v1
  или принимать другой ключ. Не копировать сторонние контрольные значения вслепую.
  В тестовой обвязке сохранять отдельное время жизни JsonDocument на чтение.
- RED → GREEN: правдоподобная замена RevisionId, номера, единицы/прибора/калибровки
  или другого восстановленного поля без изменения запроса, повреждение самой строки,
  неверная операция, отсутствие, дубль, чужой владелец/сессия, расхождение или неполное
  свидетельство. Проверить обе команды, старый/новый положительный replay и нулевые
  записи, flush и commit. Реальная Npgsql ToQueryString для используемых проекций,
  проверить ключи соединения, предикаты, набор полей и отсутствие зависимости от
  текущего состояния. Обновить карточку с точным поведением и ошибками.

## 2. Следующий номер

- На пути новой Revise под lock после прямых проверок цели до preview и записи
  проверить, что нет последующей ревизии того же владельца, сессии и замера
  (включая void и пропуск в номерах). Если указатель отстаёт, вернуть
  InvalidData(CurrentRevisionId) без изменений. Не перескакивать на максимум.
  Сохранить приоритет конфликта ExpectedCurrentRevisionId при реально устаревшем
  ожидании, отказ при int.MaxValue и правила void.
- Если уникальность uq_measurement_revision_revision всё-таки нарушена при сохранении,
  распознать именно PostgreSQL UniqueViolation этого объекта, вернуть тот же
  InvalidData(CurrentRevisionId) с настоящим откатом транзакции. Не подменять
  конфликт ключа идемпотентности, DbUpdateConcurrencyException, отмену и посторонние
  ошибки. Не выполнять чистый rollback после flush.
- RED → GREEN: отстающий указатель у выбранного и невыбранного замера, номер другого
  замера не мешает; имитация конкретного сбоя БД через реальный EfUnitOfWork и
  инструментированный IUnitOfWorkSession для обеих фаз, один rollback, нет commit,
  не осталось частичной записи. Отдельно другой индекс и нормальный путь с одним
  повышением версии. Не выдавать этот тест за запись в PostgreSQL.

## 3. Проверки и отчёт

До реализации поведенческий RED, после GREEN для тех же случаев; компиляция, NotImplemented
и отказ конфигурации не RED. Сохранять логи, TRX и exit code каждого процесса до анализа
в отдельном каталоге задания. К тестам добавлять --logger и --results-directory перед --,
отдельные имена каждого этапа. Например, для RED --logger "trx;LogFileName=red.trx"
--results-directory .artifacts/APP-MES-08C-REPLAY; для GREEN и финальных проектов
соответственно green.trx, infra.trx, app.trx; для фильтра Application отдельные red-app.trx и green-app.trx. Проверить положительное число выполненных
тестов, отсутствие пропусков и код каждого процесса. Вывод по AGENTS.md. Все команды из корня.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementRequestHash" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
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
В отчёте перечислить пути, команды, результаты, ограничения, границы исторической совместимости
и результаты тестирования без сервера. Удалить лишние временные файлы, сохранить свидетельства
до приёмки. Остановить все команды и записи, передать RESULT, продолжать scripted wait.

Codex во время RUNNING готовит только следующий черновик под .artifacts/codex-8c-audit/ по принятому коммиту. Соблюдать STOP и файловый протокол.
