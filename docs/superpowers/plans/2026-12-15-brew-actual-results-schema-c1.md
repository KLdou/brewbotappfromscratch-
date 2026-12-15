# APP-MES-08C-DB-C1 · Совместимость фикстур и полная проверка миграции

Round 1, основной checkout, feat/application, HEAD 0257bd5181e3842ee8491b59ee3c966fe66adc7a.
Продолжить собственную остановленную работу по [8C-DB](2026-12-15-brew-actual-results-schema.md),
сохранить весь diff, прежний отчёт и логи. Действуют исходные правила, TDD, спецификация,
источники, Context7, AGENTS.md, GEMINI.md и файловый протокол. Приоритет у этого уточнения.
Изменения только для устранения причин провала общего gate. Адаптеры, продуктовые команды,
GET-приложение, новая генерация фикстур и работа с постоянной базой остаются за пределами C1.

## Доказательства Codex после RESULT 275

Run `24b8b917b32248c8b28e32ddf3b3a1d9` в .artifacts/persistence-verification. Четыре RED
на прежней модели подтверждены. По schema-comparison на PostgreSQL 18.6 расхождений нет.
В unit TRX 154 падения, в том числе два отдельных несоответствия формы строки сессии.
В postgres TRX ошибки 23503 в 7B:212 и 7C:308, ещё девять падений при ожидании
OwnedDatabaseMaintenanceGate, включая создание лиз до тестируемого действия.
RoundTrip 12/12. Общая приёмка не состоялась. Исправляем без исключения тестов.

## 1. Проверка текущей схемы и сохранение исторического контракта

- [ ] Повторить узкий RED, сохранить лог. Для семантики первоначального профиля использовать
  неизменяемую TargetModel первой миграции либо независимо закреплённые точные имена и типы
  его колонок. Для текущей модели обеспечить отдельное полное покрытие. Запрещено
  фильтровать BoilStepId из проверки текущей модели, ослаблять проверки SQL или хеширования.
  Сначала добавить поведенческие проверки на текущем коде с неверным охватом данных.
  Уже доказанные ошибки seed и очереди не воспроизводить отдельным запуском БД.

```powershell
[Environment]::ProcessorCount
git status --short --branch
git rev-parse HEAD
dotnet restore server/BrewBotApp.slnx --locked-mode
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewPlanFixtureProjectionTests|FullyQualifiedName~BrewPlanFixtureCoreTests|FullyQualifiedName~ReadFixtureProfileTests|FullyQualifiedName~ActualResultFixtureContractTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

- [ ] Прежние v1 проекции и энкодер соответствуют базе InitialFullSchema. Сохранить их
  поведение, проверять точную исходную форму из 17 полей, включая порядок, без JOIN и
  отслеживания. Для схемы ActualResultInputs подготовить самостоятельные явную проекцию
  сессии и детерминированное кодирование всех 18 полей с BoilStepId последним. Не подключать
  их к профилям v1. Подтвердить ToQueryString, отсутствие JOIN, отсутствие tracking,
  независимое ожидаемое кодирование, влияние каждого значения и различие null/Guid.
  Смена только BoilStepId обязана менять кодирование. Никакого обращения к БД.
- [ ] Восстановить LF согласно .gitattributes в трёх новых/изменённых файлах Migrations,
  проверить после CSharpier. Прежнюю миграцию не менять. ReadDatabaseManifest.HashFiles
  учитывает точные байты всех пяти .cs. В шести рабочих манифестах v1 обновить исключительно
  migrationSourceSha256 по фактическим LF-байтам. Это отпечаток исходников сборки.
  SchemaSha256, список установленных миграций v1, факты и обе группы хешей фикстур,
  окончания строк и все архивы оставить неизменными. Сверить с git show HEAD по исходным
  байтам, доказать единственную замену и воспроизводимость чистого checkout.
  Не заменять проверки на сравнение значения с собой. Не присваивать новой БД старую идентичность.
- [ ] Проверки исторических байтов должны воспроизводить и прежний отпечаток миграций
  `b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892`
  при реконструкции старой версии вместе с прежним FixtureSourceSha256. Сохранить старые
  константы, сравнение архивов и все проверки дрейфа. Закрепить точный новый хеш независимо,
  менять в реконструкции только проверенные значения. Проверить, что неверный отпечаток,
  чужая схема или вторая миграция в живом v1 по-прежнему отвергаются. Добавить проверку
  изменения новой миграции и snapshot в изолированной копии. Не менять генератор проверки
  хешей, guard, preflight, recovery, профили, настройки или постоянную базу.
- [ ] Повторить узкий GREEN. Выполнить до итоговой проверки весь Infrastructure.Tests
  с фильтром `FullyQualifiedName~.Postgres.` (тот же dotnet test, без подключения к БД).
  Если остаётся сбой, установить причину до запуска runner.

## 2. Фикстуры и очередь

- [ ] В обеих Seed-функциях создать план в той же транзакции с CurrentRevisionId,
  без FrozenRevisionId/FrozenAt. Сохранить ревизию, затем заморозить план отдельным
  SaveChangesAsync до commit и вставки сессии. Проверить исходное состояние и версии
  перед действием через свежее чтение. Current FK отложен, Frozen FK немедленный.
  Не менять FK, намерения или ожидаемые результаты 7B/7C. Устранить другие ошибки подготовки
  данных этих сценариев при доказанном несоответствии модели. При дефекте продукта
  предъявить доказательства, бизнес-логику самостоятельно не править.
- [ ] На 16 CPU девять тестов упали по 300-секундной очереди при 597.541 с общего прогона.
  Во исполнение исключения AGENTS.md для диагностированного конфликта добавить только
  параметр `-PostgresMaxParallelThreads` с допустимыми значениями 0 (default) и 4
  в scripts/verify-persistence.ps1. Передавать через Start-Job явно только для проекта
  postgres, отражать реально переданные параметры в выводе. Выбрать 4 для исправленного
  прогона. Сохранить общий bare -m, три проекта одновременно, MaxCpuCount=0,
  MaxParallelThreads=0 для unit/roundtrip, неизменные границы времени, все классы и locks.
  Никаких ретраев, изменений lease, очистки, привилегий и выборки тестов.

## 3. Пути и проверка

Дополнение и уточнение области C1. Разрешены только следующие правки поверх имеющегося diff.

- Три файла миграции и snapshot из 8C-DB только для LF. Навигационное имя BrewSessionStep
  согласуется с принятой схемой именования по principal type, оставить как есть.
- В `server/tests/BrewBotApp.TestSupport/` только новые `Postgres/Reads/ActualResultSessionFixtureQueries.cs`,
  `Fixtures/Reads/ActualResultSessionFixtureEncoder.cs`, шесть файлов в `Fixtures/Reads/`
  `{read,brew-plan,brew-plan-resources,brew-session-detail,brew-measurement,inventory-history}-fixtures.manifest.json`
  для единственного поля по п.1. Без изменений *.pre-*.json или *.predecessor.*.
- В `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/` только
  `{BrewPlanFixtureCore,BrewPlanFixtureProjection,ActualResultFixtureContract,ReadFixtureSourceDrift,BrewPlanResourcesFixtureProfile,BrewSessionDetailReadFixtureProfile,BrewMeasurementReadFixtureProfile,InventoryHistoryReadFixtureProfile}Tests.cs`.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewSessionSlice7{B,C}DatabaseTests.cs`,
  `scripts/verify-persistence.ps1`, `docs/architecture/schema/README.md` (включая пропущенный
  -Reason SchemaChanged, назначение лимита, убрать лишний отдельный cleanup из обычного запуска),
  `docs/architecture/schema/verification-actual-result-inputs-2026-12-15.md` с уточнением
  первого прогона, SHA после LF и результатами C1. Не объявлять весь gate зелёным до успеха.
- Новый отчёт `docs/superpowers/reports/2026-12-15-brew-actual-results-schema-c1-antigravity.md`.
  Временные данные в `.artifacts/APP-MES-08C-DB-C1/` и своём каталоге runner.
  Сохранить оба комплекта RED, данные первого и последнего прогона для приёмки.

После последней правки выполнить раздел 3 исходного плана с единственным изменением запуска
в связи с доказанным конфликтом. Перед runner проверить LF и отсутствие посторонних правок.

```powershell
./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
```

Обязательны все три проекта без падений, пропусков и пустых наборов, покрытие 74/74,
сравнение EF/source/live и cleanup. Отдельные GET-проверки не выбраны, рабочий SQL старых
профилей неизменен. Не выполнять provision или refresh. Зафиксировать точные команды без
сокращений, время, результаты, ограничения и очистку. При блокере остановиться с отчётом.
После остановки команд и записей опубликовать RESULT и продолжать scripted wait.
