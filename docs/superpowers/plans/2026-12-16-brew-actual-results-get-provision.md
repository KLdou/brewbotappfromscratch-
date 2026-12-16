# APP-MES-08C-GET-PROVISION · Отдельная постоянная база чтения

> Antigravity реализует и проверяет инструмент. Codex после остановки проверяет diff, затем
> отдельно выполняет разрешённую операцию и независимую приёмку. Только feat/application.
> Основание — решение пользователя от 15 декабря 2026 создать и проверить новую GET-базу,
> сохранить предыдущую и возможность возврата. Схема f9e07a4, профиль c9124b526153ea0180944d69d4147781692f827b.

**Цель.** Создать новую постоянную тестовую генерацию для MES-09 с полным фиксированным
профилем `actual-results-v1` (0a60ea2c7e6c084b62fb017e82ada13e0530d90ee43ef0950a16d1d8214f6434). Сохранить `inventory-history-v1`
(`164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`) и все другие Ready
базы, роли и записи. Никогда не менять схему и строки существующей БД. Переключение
затрагивает только локальный файл чтения в этом checkout.

**Архитектура** — отдельные команды TestSupport для создания поколения и выбора reader.
Единая проверка существующего профиля через ReadTestDatabase. Применяется [спецификация 8C](../specs/2026-12-14-brew-measurements-and-actual-results-design.md)
и [принятый снимок](../reports/2026-12-16-brew-actual-results-get-acceptance-codex.md).
.NET SDK 10.0.401, EF Core 10.0.12, Npgsql и провайдер 10.0.3, PostgreSQL 18, xUnit 2.9.3.
Порядок исполнения для Antigravity — сначала тесты раздела 4 по контракту 1–3,
после RED реализация, GREEN и отчёт. Раздел 5 выполняет только Codex.

Обязательны [AGENTS](../../../AGENTS.md), [GEMINI](../../../GEMINI.md),
[сотрудничество](../../agent-collaboration.md), [протокол](../../agent-file-protocol.md),
[политика](../../decisions/2026-10-11-targeted-integration-tests.md),
[контракт данных](2026-12-15-brew-actual-results-get.md),
[хранение](../reports/2026-12-15-brew-actual-results-schema-acceptance-codex.md),
[профили](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.md).
Следовать инструкциям Context7 при вопросах по библиотекам.
Отчёт вместо правки плана. Не менять HEAD, индекс, другие задачи, продукт, данные
профилей, генератор отпечатков, старые переходы, grants действующих ролей или схему.

## 1. Контракт средства подготовки

- [ ] Разделить команды TestSupport. `prepare-actual-results-get --env-file ./.env`
  использует только корневой игнорируемый .env через TestDatabaseSettings.FromSources(null, null, path)
  при подготовке. Не подменять этот источник значениями из окружения. Команды
  `select-actual-results-get activate` и `select-actual-results-get rollback` выполняют
  только reader-проверки и локальное переключение. Не принимать адрес БД, профиль,
  произвольные пути целей или SQL от вызывающего. Повторные, отсутствующие и неизвестные
  аргументы отвергать до подключения, не печатать переданные значения, exception.ToString(),
  пароли, строки подключения, nonce и данные settings. Диагностика содержит операцию,
  безопасную стадию, вид сбоя и при наличии SQLSTATE. Не изменять обычный GET runner.
- [ ] Путь A — корневой `.env.get-tests.local`. B — `.artifacts/persistent-get-databases/actual-results-v1/.env.get-tests.local`.
  R — `.artifacts/persistent-get-databases/pre-actual-results/.env.get-tests.local`.
  Везде подтвердить точный checkout, отдельные игнорируемые пути, неизменность источника,
  отсутствие подмены файлов и каталогов, reparse points и секретов в Git. Никаких
  изменений .env или глобальных переменных. Владение доступом сериализует существующий
  ReadLifecycleLock общего реестра. Не брать тот же lock рекурсивно. Отказ при конфликте
  с параллельной операцией, неопознанном незавершённом этапе или изменении источника.
- [ ] Загружать явные файлы через ReadTestDatabaseSettings.FromSources(null, null, path)
  после проверки путей. Сверить также эффективную конфигурацию обычного reader.
  Учитывать поиск файла в PersistentGetFixture и ReadFixtureProfileReadTests,
  в том числе BREWBOT_TEST_READ_ENV_FILE и BREWBOT_TEST_GET_ENV_FILE. Сверять Load(path)
  с явным файлом. Запретить конфликтующие overrides процесса или пользователя. Сравнить все независимые
  значения с точной Ready записью ReadDatabaseRegistry.FindEntry и живым ValidateAsync,
  включая сервер, generation, имя и OID базы, роль и её OID, маркер, схему, профиль и данные.
  Не отождествлять выбранную генерацию с последней созданной. Для старой и новой общий
  сервер, разные базы и роли. Сверять обе схемы и состав миграций по своим манифестам.
  У A до активации и у R ожидаются 30 таблиц и только 20261007192548_InitialFullSchema,
  SHA схемы `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`.
  У B ожидаются также 20261215090725_ActualResultInputs, 33 таблицы и SHA схемы
  `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`.
  Данные OwnerC включают 7 расчётов, 7 строк входов замеров и 1 строку входа расхода.
- [ ] При подготовке требовать валидную A со старым профилем и отсутствие конфликтующих
  R или B. Проверить идентичность административного сервера до первого изменения.
  Полностью валидная готовая B допускает повтор без создания ещё одной БД. При частичном
  состоянии сохранять свидетельства, не удалять чужие ресурсы и не создавать дубликат.
  Ветка подготовки этого профиля не должна выполнять общую очистку других поколений.
  Не модифицировать записи других Ready и не удалять их даже при сбое публикации.

## 2. Новая генерация и загрузка

- [ ] Использовать существующую реализацию ReadTestDatabaseProvisioner с явным внутренним
  выбором профиля и изолированным seed. Сохранить прежние контракты. Уникальные имена
  bbget и bbgetr до 63 байт, криптографическая случайность, registry с прогрессом и OID,
  проверяемая маркировка владения, штатный maintenance gate и точная очистка своих
  незавершённых ресурсов. Осторожно обработать разрыв после Ready до публикации настроек.
  Сбой не разрешает повторное создание, удаление Ready или подмену её личности.
- [ ] Только в собственной новой пустой базе применить ровно обе миграции, проверить их,
  затем загрузить ReadFixtureData.SeedAsync. Ещё до создания сверить список миграций
  сборки с двумя полными ID профиля. Не использовать fallback или refresh baseline.
  Возврат к R никогда не вызывает Down. Удаление столбцов разрушит исторические данные. Для последующих расширений переиспользовать
  параметризованные batch-фабрики BrewPlan, BrewPlanResources, BrewSessionDetail,
  BrewMeasurement, InventoryHistory в порядке зависимостей. Не запускать updater на старой базе.
  Подключить только принятые новые фабрики данных. Проверять ожидаемые числа строк и
  порядок сохранения циклических ссылок. Не отключать FK, триггеры, ограничения или проверку
  владельца. Для немедленных FK сначала цель, затем ссылка, включая FrozenRevisionId,
  BoilStepId и CurrentCalculationId. В конце транзакции расширений SET CONSTRAINTS ALL IMMEDIATE.
  При сбое до готовности база остаётся неопубликованной.
- [ ] Минимальные права на зафиксированные таблицы и миграции по существующему контракту.
  Обязательны ограничения роли, схем, последовательностей и доступа PUBLIC.
  Передать ID нового профиля и в ReadTestDatabaseSettings.Create, и в ReadSettingsPublisher.
  Перед Ready и публикацией B обязательна полная проверка из-под этой роли только SELECT.
  Весь набор таблиц и их содержимое должны соответствовать принятому манифесту. Дрейф
  не лечить перегенерацией ожидаемого снимка. A в этой фазе неизменна.

## 3. Выбор и возврат

- [ ] Оба действия выполняются без администратора и DDL/DML. До активации подтвердить A
  и B, сохранить прежние настройки отдельно в R без перезаписи чужого файла, проверить
  R тем же reader и только затем атомарно опубликовать B в A. Использовать защищённую
  публикацию и сравнение ожидаемой версии файла перед заменой. Повторная активация
  уже выбранной B не меняет R. При rollback проверить, что A указывает именно на B,
  затем валидировать R и вернуть A из R, сохранив B. Если A уже соответствует R,
  повтор безопасен. Произвольную третью генерацию не трогать.
  Резервная копия R побайтно совпадает с исходным A. Активация публикует точные байты B.
  Возврат при недоступной B допускается только при точном совпадении A с сохранённой B,
  проверке обеих записей Ready и успешной живой проверке R. В этом случае доступность
  B остаётся неподтверждённой. Невалидная R всегда блокирует возврат.
- [ ] При неуспехе финальной проверки после замены восстановить проверенное прежнее
  состояние, только если A всё ещё принадлежит своей операции. При прерывании между
  фазами обеспечить безопасное распознавание и продолжение или явно описать состояние
  и границы ручного восстановления. Обе генерации должны остаться доступными для SELECT.
  Документировать проверку до, после и возврат по конкретным командам.

## 4. Разрешённые пути и TDD Antigravity

Только перечисленные файлы, включая новые. В `server/tests/BrewBotApp.TestSupport/`
разрешены `Program.cs`, `Postgres/Reads/ReadTestDatabaseProvisioner.cs`,
`Postgres/Reads/ReadSettingsPublisher.cs` (при необходимости защищённой замены),
`Postgres/Reads/ActualResultGet{Commands,Paths,Guard,Seed,Selection,Recovery,Snapshot,Reader}.cs`,
`Postgres/Reads/IActualResultGet{Seed,Selection,Reader}.cs`, `Postgres/Reads/ActualResultGetMaintenance.md`.
Дополнительно разрешены следующие пути.

- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGet{Command,Guard,Seed,Selection,Recovery}Tests.cs`.
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/{BrewPlanDetail,InventoryPackageHistory,InventoryFreshness,InventoryMatching}ReadTests.cs`
  и `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ActualResultFixtureIdentity.cs`.
  В них сохранить строгую проверку прежних данных и добавить отдельные ожидания нового
  SHA с явной привязкой к проверенному профилю и схеме. Не менять клиентские результаты,
  лимиты SQL и выборку методов. Никаких wildcard или автоматически принимаемых хешей.
- `artifacts/reusable/README.md` для ссылки на инструкцию.
- `docs/superpowers/reports/2026-12-16-brew-actual-results-get-provision-antigravity.md`
  и временные данные в `.artifacts/APP-MES-08C-GET-PROVISION/`. Не хранить секреты
  и реальные настройки среди тестовых артефактов.

- [ ] Сначала компилируемые поведенческие тесты и минимальные сигнатуры, RED, затем
  реализация и GREEN. Независимые ожидания по разделам 1–3. Синтетические settings
  только под своим временным каталогом. Убедиться в отсутствии записи и обращения к БД
  на отрицательных входах, покрыть подмену профиля, сервера, OID, nonce и чужое Ready.
  Проверить коллизии путей, отказ до/после замены, повтор после прерывания, изменение A
  между проверкой и заменой, недоступность B, дубликат действий, конкурентную блокировку,
  неизменность R и отсутствие утечек на синтетических примерах. Проверить полное покрытие
  seed данными принятого профиля, версии, зависимости, корректность привязки профиля
  к preflight и обеим публикациям. На тестах не выполнять DDL/DML и не использовать admin.
  Запрещены запуск подготовки, переключение и возврат исполнителем.
- [ ] До правок проверить HEAD, ветку, CPU, git status. Узкий test повторить после RED.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$unit = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $unit -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultGet" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

- [ ] После последней правки запустить последовательно до сборки, затем параллельно
  два проекта. На прежней базе только затронутые проверки исторических хешей и профиля.
  Использовать отдельные процессы для скриптов с exit. Контролировать exit code каждого.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -File scripts/check-code-style.ps1
powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1
powershell -NoProfile -File artifacts/reusable/check-get-log-redaction.ps1
git diff --check
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $unit -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching
```

- [ ] Отчёт содержит реальные команды, RED, GREEN, файлы, CPU и время, параметры,
  ограничения и очистку. Положительная проверка новой БД ожидает Codex. Не выдавать
  результат mock за проверку SQL. Остановить все команды и записи до RESULT. Продолжать
  scripted wait. При необходимости исправлений сохранять среду и отчёты предыдущих фаз.

## 5. Только Codex после остановки, проверки diff и независимых gates

- [ ] Сначала проверить отсутствие STOP и расхождений в выбранной среде. До выдачи
  административного доступа убедиться в отсутствии побочных действий и утечек.
  Подтвердить работоспособность A, сверить registry без вывода закрытых полей. Выполнить
  только подготовку. После неё A и все прежние Ready неизменны. B отдельно удостоверена
  через SELECT новой reader-ролью. Сравнить фактическую схему, обе миграции, все таблицы,
  данные и ограничения прав. Никогда не путать привилегии подготовки и запуска тестов.

```powershell
$dll = 'server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll'
dotnet $dll prepare-actual-results-get --env-file ./.env
```

- [ ] В отдельном процессе GET на B выбрать указанные 21 сценарий. Все они зависят от
  общего нового preflight, ACL и впервые загруженного суммарного набора данных.
  Не добавлять автоматически новые сценарии. Проверить выполнение каждого метода
  из каталога (131 метод на c9124b5), расход запросов, отсутствие пропусков и mutating test suites.
  На ошибке не переключать A и не изменять манифест для подгонки.

```powershell
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.artifacts/persistent-get-databases/actual-results-v1/.env.get-tests.local -Configuration Release -NoBuild -Scenarios inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search,recipes.list,recipes.detail,equipment.list,equipment.detail,fixture.profile,plans.list,plans.resources,sessions.list,sessions.detail,sessions.progress,plans.detail,measurements.list,measurements.detail,inventory.history,inventory.freshness,inventory.matching
```

- [ ] Только после успеха B подтвердить активацию, проверить R как независимый старый
  reader и A через стандартную конфигурацию, сверить фактические идентификаторы.
  Выполнять по одной команде, при сбое остановить дальнейшую активацию и по подтверждённой
  личности восстановить прежний выбор через `dotnet $dll select-actual-results-get rollback`.
  Положительный финал оставляет выбранной новую базу и сохранённый возврат к старой.

```powershell
dotnet $dll select-actual-results-get activate
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.artifacts/persistent-get-databases/pre-actual-results/.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,inventory.history
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,measurements.detail,sessions.detail,inventory.history
```

- [ ] В протоколе приёмки записать обе версии схем и данных, права и результаты по фазам,
  очистку временных артефактов, сохранённые настройки без значений и порядок возврата.
  Зафиксировать hash коммита перед следующей передачей. Сохранить A, B, R, реестр, обе постоянные базы и роли вне Git и вне одноразовой очистки.
  Дальше перейти к разделу 2 [плана 8C](2026-12-15-brew-actual-results.md).
