# Slice 8. Замеры и фактические результаты — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
> В Antigravity следовать процедуре ниже и GEMINI.md. Единственный исполнитель работает в основном checkout. План не даёт права запускать агентов или делать коммиты.

**Goal:** Сохранить фактические замеры, историю исправлений и происхождение расчётов от показания до результата варки.

**Architecture:** Application проверяет доступ и правила команд. Infrastructure обеспечивает атомарность и изоляцию владельца в PostgreSQL. Существующие запросы читают факты, вычисления принадлежат BrewingCalculations.

**Tech Stack:** .NET SDK 10.0.401, EF Core 10.0.12, Npgsql и провайдер 10.0.3, xUnit 2.9.3, Release/net10.0. Пакеты и схему не менять.

**Spec:** [Решения пользователя и контракт Slice 8](../specs/2026-12-14-brew-measurements-and-actual-results-design.md). Прочитать целиком вместе с указанными в нём источниками, AGENTS.md, GEMINI.md, [политикой](../../agent-collaboration.md), [протоколом](../../agent-file-protocol.md) и [правилами интеграционных тестов](../../decisions/2026-10-11-targeted-integration-tests.md).

## Global Constraints

Корень `D:\Projects\brewbotappfromscratch`, ветка `feat/application`. Исходная точка анализа
`997868254e111a13a3e8180c8a7cfa1482c0e6e3`. Для запуска обязателен свежий READY от Codex
с точным HEAD после коммита документации. Сверить состояние под writer.lock, выполнить claim
по протоколу и только после RUNNING переходить к редактированию. При расхождении остановиться.
Само наличие этого плана заданием не является.

| Очередь | Сценарии и проверяемый результат | Условие запуска |
| --- | --- | --- |
| 8A · APP-MES-08A | MES-01…05. Создать и исправить наблюдение, увидеть исходную и текущую ревизии через имеющийся MES-08 | Только отдельный READY для 8A |
| 8B | MES-06…07. Явно назначить точки, получить поправку с методом или причину её недоступности | После приёмки и коммита 8A, новый план и READY |
| 8C | MES-08…09. Проследить ABV, IBU и объёмы до фактических входов, проверить частичный и повторный расчёт и выдачу истории | После приёмки и коммита 8B, решения вопросов из спецификации и нового READY |

**Единственная передаваемая задача этого плана — APP-MES-08A, round 0.** Ниже три части
одного задания с единым отчётом. Полный путь отчёта
`D:\Projects\brewbotappfromscratch\docs\superpowers\reports\2026-12-14-brew-measurements-slice8a-antigravity.md`.
Ставить отметки о выполнении в отчёте. Текущий план и спецификацию не редактировать.
Для вопросов по библиотекам сначала Context7 MCP (resolve ID, query docs, сверить закреплённую
версию). При недоступности или пробеле указать это и использовать официальные первичные источники.

## 1. Контракт, тесты и команды Application

**Новые файлы** относительно `server/src/BrewBotApp.Application/BrewMeasurements/` (фигурные
скобки обозначают только перечисленные имена).

- `Commands/{IBrewMeasurementCommands,BrewMeasurementCommands,BrewMeasurementRequestHash}.cs`
- `Models/Commands/{BrewObservationInput,RecordBrewMeasurementCommand,ReviseBrewMeasurementCommand,PreparedRecordBrewMeasurement,PreparedReviseBrewMeasurement}.cs`
- `Models/Results/{BrewMeasurementWriteResult,BrewMeasurementChangePreview,BrewObservationSnapshot}.cs`
- `IBrewMeasurementWriteRepository.cs`, `BrewMeasurementWriteValidation.cs`, `BrewMeasurementRoleRules.cs`
- Тесты в `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/{BrewMeasurementCommandsTests,BrewMeasurementValidationTests,BrewMeasurementRequestHashTests}.cs`.

**Форма публичного контракта** (один файл на тип, пространства имён по соседним классам).

```csharp
public sealed record BrewObservationInput(
    string Kind, decimal RawValue, DateOnly ObservedOn,
    string? RawUnit = null, string? Method = null, Guid? DeviceId = null,
    string? ObservedTimeZone = null, DateTimeOffset? ObservedAt = null,
    string Stage = "Unknown", Guid? StepId = null,
    string FermentationContext = "Unknown", decimal? TemperatureC = null,
    string? Notes = null
);

public sealed record RecordBrewMeasurementCommand(
    string IdempotencyKey, Guid BrewSessionId, long ExpectedSessionConcurrencyVersion,
    BrewObservationInput Observation
);

public sealed record ReviseBrewMeasurementCommand(
    string IdempotencyKey, Guid BrewSessionId, long ExpectedSessionConcurrencyVersion,
    Guid MeasurementId, Guid ExpectedCurrentRevisionId, BrewObservationInput Observation,
    string? ConfirmedPreviewHash = null
);

public interface IBrewMeasurementCommands
{
    Task<CommandResult<BrewMeasurementWriteResult>> RecordAsync(
        RecordBrewMeasurementCommand command, CancellationToken cancellationToken = default);
    Task<CommandResult<BrewMeasurementWriteResult>> ReviseAsync(
        ReviseBrewMeasurementCommand command, CancellationToken cancellationToken = default);
}
```

- `IBrewMeasurementWriteRepository` предлагает те же методы и типы результата,
  аргументы `Guid ownerId`, соответствующий Prepared-тип (нормализованная команда и
  `string RequestHash`), CancellationToken. Owner приходит только из CheckMutationAccess.
  В командах и tool нет полей actor, прав, calibration snapshot, рассчитанного значения,
  версии новой ревизии или IsVoid.
- В результате передать Guid BrewSessionId и MeasurementId, long SessionConcurrencyVersion,
  bool Committed, WasReplayed, Guid? OperationId, RevisionId, int? RevisionNumber,
  DateTimeOffset? CommittedAt, BrewObservationSnapshot Observation и BrewMeasurementChangePreview?
  Preview. В снимке нормализованные фактические поля Observation и TimePrecision, DeviceNameSnapshot,
  InstrumentOffset, InstrumentOffsetUnit, CalibrationTemperatureC, WortCorrectionFactor с точной
  nullable-семантикой существующего BrewMeasurementRevision. В preview добавить CurrentRevisionId,
  прежний снимок, отсортированные роли, CurrentCalculationId?, список последствий и PreviewHash.
  Предложенные значения в Observation. Preview имеет Committed=false, текущую версию сессии,
  без присвоенных ID операции/новой ревизии, номера новой ревизии и времени коммита.
  У записанного результата Preview=null, все идентификаторы и время известны.
- Токены доступны через `IBrewSessionProgressQueries.GetSessionProgressAsync` и
  `IBrewMeasurementQueries.GetMeasurementAsync`. Для исправления не требовать от клиента
  скрытого счётчика measurement. В хранилище сохраняется собственная проверка EF concurrency.

### RED → GREEN

- [ ] Сначала зафиксировать исходный git status, HEAD, окружение и число CPU. Подготовить
  контракты, минимальные компилируемые заглушки и fake repository с записью вызовов.
  Написать тесты до соответствующей реализации. Выполнить RED из раздела 3.
  Зафиксировать конкретные расхождения expected/actual, затем реализовать команды.
  Пример независимых проверок из теста с владельцем и успешным fake-ответом

```csharp
var observation = new BrewObservationInput(
    "Density", 1.020m, new DateOnly(2026, 12, 13), "SG", "Hydrometer",
    ObservedTimeZone: "Europe/Minsk");
var command = new RecordBrewMeasurementCommand("read-1", sessionId, 4, observation);
var result = await sut.RecordAsync(command);
Assert.True(result.IsSuccess);
Assert.Equal(ownerId, repository.LastOwnerId);
Assert.Equal(1, repository.RecordCalls);
var invalid = command with { Observation = observation with { RawValue = 0m } };
var failure = await sut.RecordAsync(invalid);
Assert.Equal(CommandFailureKind.InvalidRequest, failure.Error?.Kind);
Assert.Equal("RawValue", failure.Error?.Field);
Assert.Equal(1, repository.RecordCalls);
```

- [ ] Сначала отмена и `ICommandAccessService.CheckMutationAccess`, затем проверка входов.
  Проверить OperationCanceledException, AuthenticationRequired и PermissionDenied для viewer
  на обеих командах до любых вызовов репозитория. Пустые UUID, версия <1, null-команда,
  null-наблюдение, default(DateOnly), NUL, пустые обязательные строки, неизвестный словарь
  или несочетаемые поля дают InvalidRequest с конкретным именем поля.
  Нормализовать регистр словарей и пробелы. Использовать правила соседнего BrewSessionValidation
  для ключа (до 256 байт UTF-8 после trim) и notes (до 4000 символов). Не принимать подмену
  чисел округлением, молчаливым обрезанием или переполнением.
- [ ] Проверить матрицу видов из спецификации, все стадии объёма, PH 5.31 при 20 °C и с
  неизвестной температурой, 32 F, граничные значения температуры, 0 ml, −1 ml, 21.45 L,
  неизвестную единицу, SG=0, 6.234567891234 Brix и 13-ю значащую дробную цифру. Два разных
  наблюдения в один день допустимы. Для Europe/Minsk момент 2026-12-13T22:30:00Z соответствует
  14 декабря, с датой 13 декабря отклонить. Проверить неизвестную зону.
- [ ] Проверить все пары роль/стадия из спецификации, PH→OG, Unknown→FG, PreBoil→PackagedVolume,
  отсутствие роли и сохранение выбора при совместимой замене. Вся логика совместимости
  доступна Infrastructure из Application, без второй копии словаря.
- [ ] Детерминированный SHA-256 в нижнем hex по типу операции и всем нормализованным полям
  намерения, включая версию, ID исправляемой ревизии и подтверждение. Ключ поиска отдельно.
  Использовать однозначное кодирование с длинами и признаками null по образцу
  BrewSessionRequestHashWriter. Равны 1.020 и 1.02, эквивалентные UTC-моменты. Различаются
  дата, зона, метод, единица, контекст, шаг, ID прибора и версия. Не включать серверное
  время и изменяемые настройки в хеш запроса. Повторить фильтр Application до GREEN.

## 2. Хранилище, подтверждение и история

**Новые файлы**

- `server/src/BrewBotApp.Infrastructure/Repositories/{BrewMeasurementWriteRepository,BrewMeasurementWriteRepository.Revisions,BrewMeasurementWriteRepository.Projections,BrewMeasurementAuditSnapshots}.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/{BrewMeasurementWriteRepositoryTests,BrewMeasurementWriteReplayTests,BrewMeasurementWriteSqlTranslationTests,BrewMeasurementWriteRegistrationTests}.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8ADatabaseTests.cs`

**Изменить только регистрацию** в `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
и `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`.
Добавить scoped IBrewMeasurementCommands и IBrewMeasurementWriteRepository в соответствующие
точки композиции по примеру 7C. Сохранить существующие регистрации чтения.

- [ ] До реализации написать поведенческие тесты с фиксированными часами и контролируемым
  UoW по примеру BrewSessionUsageWriteReplayTests. Прогнать фильтр Infrastructure из раздела 3,
  сохранить конкретный RED. Проверить DI, SQL-проекции и работу с реальными EF-моделями.
  Статический текст SQL и mock-ответ сами по себе не подтверждают сохранение в PostgreSQL.
- [ ] Одна операция, один scoped контекст, одна транзакция. Взять
  InventoryWriteLocks.AcquireIdempotencyLockAsync, выполнить проверку replay до чтения текущих
  версий и настроек. Для новой записи взять BrewSessionWriteLocks.AcquireOwnerSessionLockAsync.
  Повторно проверить владельца и переданные идентификаторы. Отбирать только нужные колонки,
  отслеживать изменяемые строки. Никаких запросов по одному на каждую роль или ревизию.
- [ ] Не найденная или чужая сессия, чужой прибор/шаг/замер, шаг/замер другой варки —
  NotFound без утечки данных. Архивная сессия, запрещённый статус, архивный новый прибор
  или родитель, устаревшие версия/ревизия, переполнение счётчика — Conflict с полем.
  Проверять владельца каждой связи в запросах, включая Equipment, и согласованность step
  с сессией. Для исправления запрещены смена Kind и изменение void-записи. Повреждённая
  цепочка текущей ревизии — InvalidData. Не создавать пустую ревизию при совпадении всех
  значений под новым ключом, вернуть Conflict(Observation).
- [ ] Разрешить настройки и снимок по спецификации. Проверить приоритет явного SG перед
  настройкой Brix, явного Hydrometer перед настроенным Refractometer, согласованный прибор
  по умолчанию, отсутствие метода, конфликт прибора и метода, отсутствие часового пояса.
  Сохранить 7 Brix при AlcoholPresent без вычисления SG. Исправление notes или даты не
  обновляет прежнюю калибровку. Смена прибора делает новый снимок без мутации старого.
- [ ] Для исправления выбранного показания загрузить текущие роли одним запросом. Если нет
  ConfirmedPreviewHash, рассчитать preview и завершить через RollbackCleanAsync, без SaveChanges,
  записи operation, события, аудита и продвижения версии. Для OG перечислить устаревание
  зависимой поправки FG и результатов, для FG — ABV, для объёма — соответствующей точки и
  зависящих от неё расчётов. Не обещать вычисленную числовую дельту в 8A.
- [ ] PreviewHash — отдельный SHA-256 с назначением preview, владельцем, ключом, намерением
  без ConfirmedPreviewHash, текущими версиями и ID, прежним и предлагаемым снимками, ролями,
  последствиями и ссылкой на текущий расчёт. Подтверждение повторяет payload и ключ, добавляет
  64 строчных hex. Пересчитать под блокировкой. Неожиданное подтверждение, изменённая цель
  или неверный отпечаток — Conflict без записей. Это проверка совпадения намерения, она
  не удостоверяет личность. Подтверждение пользователя запрашивает вызывающий клиент.
  Сохранить факт и отпечаток в аудите команды. Не выдумывать message ID и не нарушать
  ck_domain_operation_confirmation_evidence. Воспроизводить подтверждённую команду до
  повторной проверки изменившейся сессии.
- [ ] В транзакции сохранить DomainOperation, BrewMeasurement, неизменяемую MeasurementRevision,
  BrewEvent с MeasurementId и необязательным StepId, версионированный аудит результата.
  Имена операций `BrewMeasurementRecord`, `BrewMeasurementRevise`, события
  `MeasurementRecorded`, `MeasurementRevised`. У ревизии есть OperationId. Избегать
  циклической ссылки CandidateMeasurementRevisionId при вставке. На создании сначала записать
  якорь с null CurrentRevisionId и зависимую ревизию, затем установить указатель в той же
  транзакции. Следовать CommitTwoPhaseUsageRevisionAsync из 7B. Подавление автоматического
  прироста допустимо только для инициализации указателя новой строки без иных ожидающих правок.
- [ ] Ревизии 1 → 2, идентичность неизменна, при правке не перезаписывать прежние строки,
  не переносить старые поправки на новую ревизию. При подтверждённой правке выбранной точки
  сохранить строки выбора, очистить Session.CurrentCalculationId с сохранением истории.
  У несвязанного нового наблюдения нет влияния на выбранные входы. Обновить UpdatedAt
  и продвинуть Session.ConcurrencyVersion ровно один раз на успешную команду, даже при
  одинаковом времени часов. Пример ожидаемого состояния

```text
record(session v4)                 -> session v5, M1/R1, один event
revise(selected M1/R1, v5)         -> preview, session v5, M1/R1, ноль новых записей
revise(same + preview hash)        -> session v6, M1/R2, роль осталась на M1
replay(exact confirmed request)    -> те же M1/R2, версия ответа 6, WasReplayed=true
different value + committed key   -> Conflict(IdempotencyKey), ноль новых записей
```

- [ ] Проверить чистый rollback для preview и ранних отказов, исключение между фазами,
  гонку версий, отмену запроса, отсутствие частичного сохранения. Строго проверить replay
  по владельцу, виду операции, хешу, статусу, цели и версии аудита. Повреждённый снимок
  даёт InvalidData(IdempotencyKey), занятый другим намерением ключ даёт Conflict(IdempotencyKey).
  Повтор после смены настроек, исправления, закрытия сессии или другой правки возвращает
  исходный ответ с WasReplayed=true. Повторить фильтр Infrastructure до GREEN.
- [ ] Добавить компилируемые PostgreSQL-тесты на реальный цикл запись → list/detail →
  исправление → история, FK и двухфазный откат, cross-owner, два конкурирующих изменения
  и replay. Использовать существующие owned fixtures и механизм очистки. В 8A эти тесты
  только компилируются. Явный запрос запуска или изменение схемы регулируются отдельно.

## 3. Карточки, команды проверки и передача

Создать `docs/agent-tools/measurements/record-and-revise.md` с двумя якорями
`brew_measurement_record` и `brew_measurement_revise`. Добавить ссылки в
`docs/agent-tools/README.md`. Описать права, поля, единицы, null, значения по умолчанию,
место получения версий, preview и повтор с подтверждением, ошибки, поздний ввод и replay.
Указать, что runtime-адаптера пока нет. Контракты list/detail не изменяются.

Другие пути запрещены, кроме указанного отчёта, временного `.artifacts/APP-MES-08A/`
и файлов протокола в рамках назначенной роли. Не менять GET-фикстуры, SQL-схему, права БД,
вычислители, настройки проекта, UI/API, агент, связанные с 7B/7C проверки или чужие
неотслеживаемые файлы. Не реализовывать 8B/8C, MES-13…19, удаление замеров и напоминания.
При выявлении необходимого расширения передать конкретный блокер Codex.

- [ ] Выполнить каждый узкий фильтр на RED и затем GREEN в своей части. Не считать RED
  сбой сборки, DI/конфигурации, NotImplementedException или ноль тестов. Минимальный
  компилируемый отказ должен проигрывать именно проверяемому поведению. В отчёт включить
  названия, ожидания и фактические несовпадения. Не менять критерии ради GREEN.

```powershell
[Environment]::ProcessorCount
git status --short --branch
git rev-parse HEAD
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurement" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

- [ ] После финальной правки восстановить инструменты и проверить область форматирования. В checkout есть чужой
  неотслеживаемый `Calculators/` с C#-файлами. Сначала проверить его без записи через
  `dotnet csharpier check Calculators`, если он есть. Если общий format затронет чужие
  файлы, вместо запуска из корня выполнить `dotnet csharpier format .` из каталога
  `server`, вернуться в корень, сохранить результаты общей проверки и сообщить
  Codex о расхождении. Не менять и не прятать чужие файлы. Не заявлять общий gate пройденным
  при ошибке. После форматирования проверить diff. Одна финальная сборка с bare -m.

```powershell
dotnet tool restore
if ($LASTEXITCODE -ne 0) { throw 'Tool restore failed' }
$scope = '.'
if (Test-Path -LiteralPath Calculators) {
    dotnet csharpier check Calculators
    if ($LASTEXITCODE -ne 0) { $scope = 'server' }
}
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Style fix failed' }
Push-Location -LiteralPath $scope
try { dotnet csharpier format . } finally { Pop-Location }
if ($LASTEXITCODE -ne 0) { throw 'Format failed' }
& ./scripts/check-code-style.ps1
if ($LASTEXITCODE -ne 0) { throw 'Style check failed' }
git diff --check
if ($LASTEXITCODE -ne 0) { throw 'Whitespace check failed' }
dotnet build server/BrewBotApp.slnx -c Release -m --no-restore
```

- [ ] После успешной сборки запустить три независимых проекта одновременно, без повторной
  сборки, сохранить exit code и время каждого. Проверить ненулевое обнаружение тестов.

```powershell
$root = (Get-Location).Path
$jobs = foreach ($suite in 'Application','Infrastructure','BrewingCalculations') {
    Start-Job -ArgumentList $root,$suite -ScriptBlock {
        param($root,$suite)
        Set-Location -LiteralPath $root
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $name = "BrewBotApp.$suite.Tests"
        & dotnet test "server/tests/$name/$name.csproj" -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
        $code = $LASTEXITCODE
        "$name exit=$code seconds=$($watch.Elapsed.TotalSeconds)"
        if ($code -ne 0) { throw "$name failed" }
    }
}
$jobs | Wait-Job | Out-Null
try {
    $jobs | Receive-Job
    if ($jobs | Where-Object State -ne 'Completed') { throw 'Test project failed' }
} finally {
    $jobs | Remove-Job
}
```

- [ ] 8A добавляет только команды и их зависимости. Не меняются GET-обработчики,
  регистрации чтения, SQL чтения или схема. Интеграционные запуски не выбраны.
  Если изменяется область чтения, остановиться до такого изменения, указать затронутые
  `measurements.list` и/или `measurements.detail` для пересмотра плана Codex.
  Не подменять проверку PostgreSQL результатом тестов памяти.
- [ ] Проверить ссылки карточек, git status и git diff --check, очистить только свои
  ненужные материалы. В отчёте перечислить файлы, RED/GREEN, команды, коды, CPU, параллелизм,
  время, ограничения, пропущенные проверки и причины, остатки и ошибки очистки. Секреты исключить.
  Подтвердить остановку всех команд и записей задачи. Публиковать RESULT только после остановки,
  затем ждать новым запуском общего монитора по протоколу. Не коммитить.

Codex после REVIEWING сверяет реальный diff и тесты с решениями пользователя, проверяет
поведение, повторяет применимые gates, выполняет очистку, фиксирует узкий коммит и его hash.
Лишь после этого готовит следующее назначение. Merge и push в данное задание не входят.
