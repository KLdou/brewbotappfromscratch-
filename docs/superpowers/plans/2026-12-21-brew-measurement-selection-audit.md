# APP-MES-08C-AUDIT · Повтор выбора роли и поправки по историческим фактам

План Codex от 21 декабря 2026. Исходная точка a8c535b529425fa46150146fc8fd5aaeee6e7dba, ветка feat/application,
первичная рабочая копия. Основание: [8C §3](2026-12-15-brew-actual-results.md#3-автоматический-пересчёт-и-атомарность),
[8B](2026-12-14-brew-measurements-selection-and-corrections.md),
[исправления 8B](2026-12-14-brew-measurements-selection-and-corrections-c1.md),
[договор измерений](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[карточка](../../agent-tools/measurements/selection-and-corrections.md),
[связи аудита](../../architecture/schema/modules/01-identity.md#domain_audit),
[проверки](../../decisions/2026-10-11-targeted-integration-tests.md), AGENTS.md.
Проверено по 62a89d5: 6dba6dd9b56b/02 воспроизводимо по коду. Парсер проверял структуру,
роль и часть ID, но не читал факты, значение из аудита могло не соответствовать истории.
При одинаковых часах ни CreatedAt, ни сортировка не определяют операцию поправки.

## Разрешённые пути

Antigravity/Gemini. В server/src/BrewBotApp.Infrastructure/Repositories/:
BrewMeasurementSelectionAuditSnapshots.cs, BrewMeasurementWriteRepository.SelectionReplay.cs,
BrewMeasurementWriteRepository.Selections.cs, BrewMeasurementWriteRepository.Corrections.cs,
BrewMeasurementWriteRepository.Projections.cs, при необходимости новые
BrewMeasurementWriteRepository.SelectionHistory.cs и BrewMeasurementCorrectionAuditLinks.cs.
Общая проверка операции в SelectionReplay: разрешено выделить проекцию
признаков подтверждения в Projections.cs или включить их в запрос аудита,
не запрашивать само сообщение или байты digest. После REPLAY (a8c535b) проверка 8A читает признаки отдельно через BuildCommittedOperationHistoryQueryable. Сохранить прежние проекции
Record/Revise, без изменения правил старого 8A. В SQL-тестах проверить предикаты
и отсутствие выдачи digest.

В server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
BrewMeasurementWriteSelectionReplayTests.cs, BrewMeasurementWriteSelectionTests.cs,
BrewMeasurementWriteCorrectionTests.cs, BrewMeasurementWriteSelectionTransactionTests.cs,
BrewMeasurementWriteScopeTests.cs, BrewMeasurementWriteSqlTranslationTests.cs,
BrewMeasurementWriteRepositoryTests.cs, при необходимости новый BrewMeasurementWriteSelectionHistoryTests.cs.
docs/agent-tools/measurements/selection-and-corrections.md,
docs/superpowers/reports/2026-12-21-brew-measurement-selection-audit-antigravity.md,
ignored .artifacts/APP-MES-08C-AUDIT/. Без stage/commit, смены HEAD, worktree, merge, push, CLI агентов.
Не менять Application, DTO, preview, request hash, формулы, DI, UoW, схему, GET, API, поведение
Record/Revise. Привязка создаваемых Revise поправок к операции и итогов 8C для всех путей
идёт в шаге подключения автоматического пересчёта, не имитировать их здесь.

## 1. Независимая привязка

- Для новых ChangeSelection и Correct писать основной аудит BrewMeasurement schemaVersion=2
  с прежними полями и обязательным целым createdCorrectionCount (точное число 0..2 по
  реально добавленным строкам, не по восстановленному JSON). Основной аудит по-прежнему один.
  Для каждой созданной поправки добавлять в ту же транзакцию отдельную неизменяемую связь
  DomainAuditRow: новый Id, тот же UserId, OperationId, CreatedAt, EntityKind=MeasurementCorrection,
  EntityId=ID фактически создаваемой поправки, Action=Created, Details=null. Не добавлять
  записей для старых поправок. При нуле связей не создавать пустого заместителя.
  Связи создаются из вставляемых строк, не из сериализованного ответа. Один прежний event,
  прежний порядок блокировок, одно продвижение версии, те же атомарность и очистка при откате.
  Не использовать для этого BrewEvent.Metadata: оно видно в выдаче анализа.
- Требовать одну главную строку нужного вида/действия и точное множество уникальных связей
  для операции владельца. Сверять с количеством и ID коррекций основного аудита,
  проверять время и действие. Не фильтровать испорченные привязки по ожидаемым ID до сверки.
  Не выдавать служебные данные клиенту. v1 без новых полей и связей читать как раньше,
  но с проверками истории ниже; v1 со связями либо новым счётчиком и неизвестная версия
  недопустимы. Не пытаться угадать, какая из одинаковых попыток была создана, по дате.
  Для v1 невозможно доказать отсутствие потери необязательной второй поправки или подмены
  на идентичную строку с той же датой. Не переписывать историю, указать ограничение.
- Порядок элементов v1/v2 соответствует контракту записи: цель Set, затем при наличии
  зависимая FG; при Clear нет поправки цели. При Correct ровно одна для цели. Прежние
  проверки структуры, намерения, действия, роли, снимков и версии сессии сохраняются.
  Повреждение фактов или аудита → InvalidData(IdempotencyKey). Другой request hash или
  иное намерение → прежний Conflict(IdempotencyKey). Нет записи, flush, commit и блокировки
  сессии на replay; чистый rollback, только lock ключа, отмена и доступ как в TX.

## 2. Сопоставление фактов для v1 и v2

- Узкие пакетные AsNoTracking-проекции с фильтрами владельца и сессии. Читать по точным
  ID, проверять полноту и уникальность до построения словарей. Не загружать CurrentRevisionId,
  текущий выбор/настройки/сессию, устройство, сообщения, текущее согласие. Не пересчитывать
  по сегодняшней формуле. Никаких запросов по одному на элемент, число запросов ограничено
  независимо от числа поправок. Обеспечить освобождение прочитанных JsonDocument во всех ветках.
- Для обоих снимков PreviousSelection / CurrentSelection сверить все поля с исторической
  ревизией и видом её замера: пару ID, номер, kind, raw и unit, method, stage, context.
  Также для Correct проверить связь запрошенного замера и ревизии. Проверить все ревизии
  поправок, включая OriginalExtractRevisionId, владельца/сессию/замер на всех соединениях,
  номер > 0, не void, допустимость ролей там, где они назначены. Явная поправка не требует
  назначения роли. Более новая ревизия или смена роли не делают старую невалидной.
- Сопоставить каждую поправку по её ID с MeasurementCorrectionRow, без пропусков nullable:
  MeasurementRevisionId, FormulaKey и FormulaVersion, State, CorrectedValue и CorrectedUnit,
  OriginalExtractRevisionId и OriginalExtractBrix, UnavailableReason, CreatedAt. Сравнивать
  десятичные значения точно, строки ordinal, время по UTC; время создания коррекции и
  главного аудита равно CommittedAt операции. Без выбора по максимальной дате или ID.
- Проверить смысл даже при одинаковом искажении в JSON и строке: для Calculated по
  контракту 8B объём → ml, ареометр → SG, рефрактометр до алкоголя → Brix, с алкоголем
  → SG и обязательные OG ID/Brix. У остальных зависимость от OG исключена. Значение
  ноль не путать с отсутствием. Unavailable сохраняет причину без значения/единицы,
  ссылка на непригодную OG возможна без Brix; не вводить текущий allowlist версий формул.
- Дополнительная поправка после изменения OG допустима только для совместимой FG
  Density/Refractometer/AlcoholPresent. После Clear OG она Unavailable без OG ID/Brix.
  После Set OG при наличии ссылки она должна указывать на назначенную ревизию OG;
  при Calculated обязательна. Учитывать ранние Unavailable до чтения OG (например raw SG).
  Не требовать единственную причину MissingSelectedOriginalGravity для этих случаев.
- Сверить с сохранённой операцией подтверждение, не вызывая провайдер на replay.
  Для замены и снятия с первой версии 8B (6dba6dd) обязательны совпадающий с запросом
  и аудитом ConfirmedPreviewHash, ConfirmedAt <= CommittedAt, ровно один источник:
  ConfirmationSourceMessageId не пустой Guid либо ConfirmationCallbackDigest 32 байта.
  Исключение для старой Revise без всех четырёх полей здесь не действует.
  Для первого Set и Correct все эти поля должны быть пусты. Обычный SourceMessageId
  независим. Проверить частичную, отсутствующую и противоречивую запись.

## 3. Обязательные тесты

- Сначала доказать поведенческий RED для обеих команд, затем GREEN. Реальные команды
  и точечное повреждение исходно валидных данных; не переписывать парсер в тесте.
  Зафиксировать независимые старые v1 JSON обеих команд по 62a89d5, не через новый writer.
  Старые и новые корректные повторы сохраняют ID, версию, время и порядок поправок
  после смены роли, новой ревизии, отмены сессии или истечения подтверждения, при равных
  часах и других актуальных настройках. Повтор в том же scope дважды. Не читать текущий
  указатель вместо исторической ревизии; на чужом владельце не раскрывать историю.
- 21.45 L → 21450 ml, не SG. Проверить замену ID на несуществующий и в v2 на эквивалентный
  при одинаковом времени, подмену raw, номера, метода и единицы снимка, чужой сессии,
  несовместимой роли, отсутствующую и void ревизию, повреждение строки поправки, версии,
  времени и nullable-полей. Set OG с зависимой FG → две привязки. Утрату второй поправки
  в основном аудите выявлять даже при согласованном уменьшении счётчика. Лишняя,
  дублированная, пропущенная связь, неверное действие и подмена версии недопустимы.
  Clear OG без зависимой FG → ноль. С зависимой FG проверить настоящий Unavailable,
  а также подмену на Calculated или на чужой тип. Проверить оба источника согласия.
- Не ослаблять старые проверки Single: ровно один главный аудит плюс точный состав
  ссылок. При необходимости поправить фикстуры для повторной материализации JsonDocument
  и Details=null. Проверить отсутствие побочных эффектов и транзакционные счётчики
  через настоящий EfUnitOfWork с инструментированной сессией; при сбое нет частичного
  сохранения. Покрыть именно используемые LINQ через ToQueryString Npgsql, предикаты,
  проекции и отсутствие N+1. Описать ошибки и границы исторической совместимости в карточке.

## 4. Проверки и отчёт

До реализации поведенческий RED, после GREEN для тех же случаев; компиляция, NotImplemented
и отказ конфигурации не RED. Сохранять логи, TRX и exit code каждого процесса до анализа
в отдельном каталоге задания. К тестам добавлять --logger и --results-directory перед --,
отдельные имена каждого этапа. Например, для RED --logger "trx;LogFileName=red.trx"
--results-directory .artifacts/APP-MES-08C-AUDIT; для GREEN и финальных проектов
соответственно green.trx, infra.trx, app.trx.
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
В отчёте перечислить пути, команды, результаты, ограничения, границы исторической совместимости
и результаты тестирования без сервера. Удалить лишние временные файлы, сохранить свидетельства
до приёмки. Остановить все команды и записи, передать RESULT, продолжать scripted wait.

Codex во время RUNNING готовит только следующий черновик под .artifacts/codex-8c-roles/ по принятому коммиту. Соблюдать STOP и файловый протокол.
