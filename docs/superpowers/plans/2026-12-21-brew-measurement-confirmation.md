# APP-MES-08C-CONFIRM · Достоверные последствия и срок согласия

План Codex, 21 декабря 2026. Основание: принятый TX 2ea129b38c04e8a25fe830ad34e78b3c3ff98fb9,
[8C §3](2026-12-15-brew-actual-results.md#3-автоматический-пересчёт-и-атомарность),
[8A–C](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[8B C1](2026-12-14-brew-measurements-selection-and-corrections-c1.md),
[правила проверок](../../decisions/2026-10-11-targeted-integration-tests.md), AGENTS.md.
Перед автоматическим пересчётом устранить сценарии 03–04 к 6dba6dd9b56b и замечание
о границе времени к 563514cdb410. Исполнитель Antigravity/Gemini, основная копия
feat/application. Не менять HEAD, не stage/commit/merge/push, без worktrees и агентских CLI.

## Разрешённые пути

- server/src/BrewBotApp.Application/BrewMeasurements/:
  BrewMeasurementRoleRules.cs, Commands/BrewMeasurementRequestHash.cs, при необходимости
  новый Models/Commands/BrewMeasurementRevisionDependency.cs.
- server/src/BrewBotApp.Infrastructure/Repositories/: только части
  BrewMeasurementWriteRepository.Revisions.cs, .Confirmation.cs, .Projections.cs,
  .Selections.cs, .Corrections.cs (для переиспользования разрешения зависимости),
  при необходимости новая BrewMeasurementWriteRepository.Dependencies.cs.
- server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementRequestHashTests.cs;
  server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
  BrewMeasurementWriteConfirmationTests.cs, BrewMeasurementWriteSelectionTests.cs,
  BrewMeasurementWriteRepositoryTests.cs, BrewMeasurementWriteSqlTranslationTests.cs,
  BrewMeasurementWriteReplayTests.cs, при необходимости новый BrewMeasurementWriteDependencyTests.cs.
- docs/agent-tools/measurements/record-and-revise.md и selection-and-corrections.md;
  docs/superpowers/reports/2026-12-21-brew-measurement-confirmation-antigravity.md.
  Логи и TRX только под .artifacts/APP-MES-08C-CONFIRM/. Не создавать необязательные файлы без нужды.

## 1. Замер и зависимость в обоих вызовах

- До preview выбранного замера и заново до проверки подтверждения Revise, под теми же
  блокировками, получить узкий снимок действующих назначений цели (не только имена)
  и проверить совместимость с текущим и предложенным состоянием. Несовместимое
  существующее назначение → InvalidData(Selections), новое → Conflict(Selections).
  Прямые отказы цели, проверки actor и сессии, идемпотентность и TX сохранить.
  Не обходить BeginCleanMeasurementTransactionAsync, адресное отсоединение чистых
  объектов и RollbackCleanAsync для replay. Новые проекции должны быть без tracking.
- Для OG нужна выбранная FG, чтобы определить применимость пересчёта. Для FG при
  Refractometer с AlcoholPresent до или после правки нужна выбранная OG. При уходе
  от зависимости не использовать старую OG для новой поправки. Для объёмов и независимой
  FG не читать OG. Нет назначения ≠ повреждённая связь: явно кодировать отсутствие;
  без OG зависимая поправка остаётся Unavailable. Проверить owner/session, целевую
  принадлежность и валидность текущей ревизии, роль, IsVoid. Сломанная связь, в том
  числе с чужой варкой, даёт InvalidData(Selections) уже вместо preview. Не подменять
  её отсутствием и не раскрывать чужие данные. Пакетная проекция, без N+1.
- Только Revise preview повысить до BrewMeasurementRevisePreview:v3; прежние поля
  и детерминированный порядок сохранить, связать с ролями цели и зависимостью
  (роль, ID и версия назначения, ID и версия замера, ID и номер ревизии, метод и
  контекст, различить нет зависимости и нет выбранной точки). Одни и те же проверенные
  данные для последствий, хеша и реальной поправки. Удалить повторное позднее чтение.
  Для ChangeSelection сохранить уже действующую привязку зависимостей и формат v2.
  При изменившемся снимке без роста версии сессии отклонять устаревшее подтверждение:
  Conflict(ConfirmedPreviewHash). Не подменять ошибки версии цели или сессии.
- В обоих предпросмотрах точно описать последствия для OG/FG и метода замера:
  зависимая FG будет пересчитана, независимая нет, при отсутствии FG не обещать
  её пересчёт. Учесть изменение метода и снятие OG, возможность Unavailable.
  Обновить детерминированные коды в соответствии с реальными последствиями.
  Не утверждать, что OG участвует в IBU или эффективности: она требуется для ABV.
  Сохранить AffectedRoles как роли самой цели. Сообщать о сбросе существующего
  указателя без уничтожения истории. Обновить обе карточки. Не обещать ещё не
  подключённое создание ActualResult. Не менять форматы request hash, ответы DTO,
  аудит и replay сохранённых операций, формулы, роли, схему, GET, DI, API.

## 2. Время и поведенческие доказательства

- Revise и ChangeSelection: после последнего await чтения зависимостей и доверенного
  сообщения, перед подготовкой записи, получить TimeProvider UTC с точностью до мкс.
  Этим моментом проверять IssuedAt <= ConfirmedAt <= now < ExpiresAt (ровно 30 минут)
  и датировать запись, в том числе операцию, аудит, поправки и ответ. Время самого
  подтверждения не заменять. Сохранить обе ветки свидетельства и проверки доступа.
  В обеих карточках явно документировать контракт поставщика свидетельства: UTC
  с точностью 1 мкс (кратно 10 тикам), до передачи свидетельства отбросить остаток
  100 нс; не округлять или нормализовать уже переданное некорректное подтверждение.
  Проверить дробную микросекунду у серверных часов и у переданного подтверждения.
- RED → GREEN: отдельно OG → FG и зависимая FG → OG; сменить связанную ревизию без
  роста session version, заменить/удалить/добавить назначение, изменить только версию
  назначения. Зафиксировать отличие хешей при фиксированных прочих входах, стабильность
  порядка, старый request hash и успешный replay зафиксированной команды 8A. Проверить
  повреждённую текущую роль при совместимом предложении, чужую/void/несовместимую
  зависимость, отсутствие OG, независимый метод, смену метода и правдивость последствий.
  Проверить SQL реально используемой узкой проекции через Npgsql ToQueryString без БД.
  Если прежний тест требует упоминания пересчёта рефрактометра без назначенной FG,
  заменить это конкретное ожидание точным отрицательным и отдельным положительным
  с реальной зависимостью, пояснить в отчёте. Не ослаблять прочие проверки.
- Для обеих команд сдвинуть часы именно при чтении SourceMessage с 29:59.999999
  до 30:00 → Conflict(ConfirmedPreviewHash); за 1 мкс до срока успех, времена
  совпадают с моментом после чтения. Покрыть CallbackDigest, будущее подтверждение,
  replay после срока без нового согласия. При любом отказе и preview нет новых строк,
  продвижения версии, изменения указателя, flush или commit.

## 3. Проверки и отчёт

До реализации поведенческий RED, после GREEN для тех же случаев; компиляция, NotImplemented
и отказ конфигурации не RED. Сохранять логи, TRX и exit code каждого процесса до анализа
в отдельном каталоге задания. К тестам добавлять --logger и --results-directory перед --,
отдельные имена каждого этапа. Например, для RED --logger "trx;LogFileName=red.trx"
--results-directory .artifacts/APP-MES-08C-CONFIRM; для GREEN и финальных проектов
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
В отчёте перечислить пути, команды, результаты, ограничения, границу согласия
и результаты тестирования без сервера. Удалить лишние временные файлы, сохранить свидетельства
до приёмки. Остановить все команды и записи, передать RESULT, продолжать scripted wait.

Codex во время RUNNING готовит только следующий черновик под .artifacts/codex-8c-replay/ по принятому коммиту. Соблюдать STOP и файловый протокол.
