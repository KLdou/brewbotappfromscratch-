# APP-MES-08C-GET · Фиксированные данные для чтения истории варки

> Исполнитель Antigravity, одна задача в основном checkout на feat/application.
> Предпосылка — принятая схема APP-MES-08C-DB, коммит f9e07a4de5398a743eb34ce1d6331fd1fe21f9ac.
> До claim сверить HEAD с заданием. Соблюдать AGENTS.md, GEMINI.md, [роли](../../agent-collaboration.md),
> [файловый протокол](../../agent-file-protocol.md), [выбор проверок](../../decisions/2026-10-11-targeted-integration-tests.md).

**Цель.** Подготовить воспроизводимый профиль `actual-results-v1` для двух миграций.
Доказать, что данные для [MES-08/09](2026-12-15-brew-actual-results.md) отличают исторические
значения от текущих. Сохранить прежние профили для проверки и возврата.

**Граница.** 15 декабря 2026 пользователь разрешил отдельное создание новой постоянной
GET-базы после приёмки схемы, её проверку и переключение с сохранением предыдущей базы.
В этом задании реализовать контракт данных, проекции, кодирование и проверку профиля.
Подготовка новой базы отдельным следующим шагом. Здесь запрещены provision, refresh, изменение
настроек, реестра баз, ролей или данных. Существующая база доступна только для выбранных GET.
Запрещены изменения продукта, миграций, каталога PostgreSQL, API, пакетов и старых архивов.
Не коммитить. Не менять файлы других задач. Соблюдать STOP.

**Источники.** [Спецификация](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[схема](2026-12-15-brew-actual-results-schema.md), [исторические форматы](2026-12-15-brew-actual-results-schema-c1.md),
[карта](../../architecture/database-map.md), [правила профилей](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.md),
[архитектура](../../requirements/ai_first_homebrewing_architecture_spec.md), [переход](../../decisions/2026-10-07-fresh-start.md).
Сверить действующие IReadFixtureProfile, ReadTestDatabase, ReadDatabaseManifest, все профили до
InventoryHistory, классы фикстур, модель EF и ограничения. Вопросы о библиотеках проверять
через Context7 по версиям проекта. Работать с синтетическими фактами.

## 1. RED и контроль области

- [ ] Снять состояние репозитория, число CPU, версии и время. До реализации создать тесты,
  допустимы только минимальные сигнатуры для компиляции. Подтвердить падения по поведению
  на каждой группе. Проверять по отдельности идентификатор профиля, содержимое таблиц,
  различение версий и SQL. Сохранять RED и GREEN в `.artifacts/APP-MES-08C-GET/`.
  Ошибки компиляции, отсутствующий файл, не найденные тесты и сбои конфигурации не являются RED.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$unit = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $unit -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultFixture|FullyQualifiedName~ActualResultReadFixture|FullyQualifiedName~ReadFixtureProfileTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

## 2. Независимые примеры и состав данных

- [ ] Воспроизвести все 30 таблиц inventory-history-v1. Сохранить данные обоих прежних
  пользователей и глобального справочника, включая 369 canonical_ingredient. Новый профиль
  дополнительно включает ровно brew_calculation, calculation_measurement_input,
  calculation_usage_input. Проверять 33 уникальные таблицы, точные количества и хеши.
  Использовать полный набор исторических строк, без копирования из БД. Добавить третьего
  синтетического владельца с собственными рецептами, версиями, планами, операциями,
  замороженными ревизиями, сессиями и зависимостями в этих таблицах. Посторонний пользователь
  для будущей проверки прав уже есть. Новые строки не должны менять результаты старых выборок.
  Вернуть данные через отдельные фабричные методы для последующего seed. Детерминированные UUID, UTC с точностью PostgreSQL, канонические единицы и точные decimal.
  Данные должны загружаться с действующими FK и CHECK. Проверить граф связей и контекст
  owner / session / plan / revision в тестах. Не подменять обязательные связи null.
- [ ] Для одной сессии нового владельца создать минимум три ActualResult. Два снимка с
  одинаковым CreatedAt и разными Id нужны для детерминированной пагинации. Текущий результат
  задаётся указателем сессии. Для проверки чтения по указателю предусмотреть более поздний
  ActualForecast вне истории результатов. Запись Plan без сессии также не входит в историю.
  В старом снимке сохранить вход без роли и без снимка кипячения. В другом зафиксировать
  предыдущую версию шага и время, прежнюю роль или выбранную ревизию и прежнюю поправку.
  Текущие выбор и версия шага отличаются. Не восстанавливать старую роль из текущего выбора.
  Включить недоступную метрику с кодом причины и null. Для проверки пустой истории, отмены,
  архива и чужого владельца переиспользовать имеющиеся сессии, дополнив недостающие случаи.
- [ ] Для полного результата взять отдельные фактические входы OG 1.050 SG, FG 1.010 SG,
  PreBoilGravity 1.050 SG, PostBoilVolume 20 000 мл. Разные ID у обеих плотностей обязательны.
  Сохранить raw, исправления и метод, записи выбранных ролей, версии движка и формул.
  Пример из плана 8C даёт 5.32% ABV и 41.52 IBU для 30 г цельного хмеля с 12% AA,
  внесённых в 10:10 UTC при фактическом кипячении 10:00–11:10 UTC. Плановое окончание
  отличается. Зафиксировать расход, его действующую ревизию и ссылку из расчёта.
  Значения в БД представлять в единицах колонок. Проверить независимыми константами,
  не вызывать будущую реализацию MES-09 для построения ожиданий. Если принятый CHECK или
  контракт не позволяет пример, сообщить точную причину до изменения ожиданий.

## 3. Манифест и SELECT

- [ ] Зарегистрировать только точное имя `actual-results-v1`, фиксированный файл
  `actual-results-fixtures.manifest.json` и профиль генератора. Защитить файл и все старые
  имена от перезаписи генератором другого профиля. Default прежний. Проверить неизвестные,
  пустые, повторные, неверного регистра и неподходящие имена без утечки значений.
  Требовать фиксированный снимок. Отсутствие, подмена или устаревание приводят к ошибке.
  Не получать ожидаемый манифест из живой БД.
- [ ] Схема `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`. Список миграций ровно `20261007192548_InitialFullSchema`
  и `20261215090725_ActualResultInputs`. Использовать полные имена в порядке применения.
  Не брать сокращённые префиксы CreateCurrent. В live-проверке сравнивать переданные данные
  БД с независимым контрактом, не заменять их константами. Проверить дрейф любого поля,
  удаление или добавление строки, несовпадение схемы или миграций, перестановку входа,
  дубликаты таблиц и отсутствие обязательной таблицы. Зафиксировать точный хеш нового
  набора, SHA исходников и состав новых таблиц отдельными ожиданиями после ручной сверки.
- [ ] Включить в отпечаток весь набор исходников InventoryHistory и все новые генераторы,
  проекции и кодировщики, включая принятые в C1
  ActualResultSessionFixtureQueries и ActualResultSessionFixtureEncoder. Для пяти расширений v1 изменится только
  fixtureSourceSha256 из-за общих ReadFixtureProfiles и ReadFixtureProfileSourceFingerprint.
  Проверить по байтам Git, что это единственная замена. Прежний хеш данных inventory-history-v1
  `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`. Никаких изменений baseline, архивов,
  хешей данных и миграций старых профилей. Сохранить независимое воспроизведение всех
  исторических байтов. Отдельно проверить изменение каждого нового исходника на копии.
- [ ] В live-части сохранить проверку предшественника. Для добавленных строк пересчитать
  затронутые таблицы целиком. Допустимо повторно использовать готовые полные хеши из
  предыдущих SELECT, если они охватывают все строки и поля этой таблицы. Для сессии
  заменить старый хеш полным по 18 полям с BoilStepId. Нельзя объединять готовые хеши
  частей вместо кодирования строк. Для новых таблиц и сессий использовать явные проекции
  без JOIN, tracking, загрузки навигаций и фильтрации известных ID. Проверить SQL,
  полноту скалярных полей относительно принятой модели, фиксированный порядок, отсутствие
  N+1, отмену, отсутствие смены владельца соединения. Зафиксировать число SELECT и причины
  повторов. Роли, версии, интервалы, оба типа входов, источники, массив причин с порядком
  и различия null / пусто / ноль участвуют в кодировании. Проверить независимо эталонные
  строки и изменение каждого поля. Не менять лимиты клиентских запросов.
- [ ] При будущей проверке история и выбор не должны требовать доступа к таблицам
  вне манифеста. Если это невозможно, предъявить конкретный FK или SQL и остановиться.
  До создания новой базы разрешён только существующий сценарий fixture.profile на прежней
  генерации для подтверждения совместимости выбора профиля. Добавить отрицательное покрытие
  взаимной несовместимости inventory-history-v1 и actual-results-v1. Разрешённые отказы —
  проверяемый отказ прав, дрейф данных или конкретное несовпадение структурного хеша
  (сверить ожидаемое и фактическое значения). Не принимать произвольный InvalidOperationException.

## 4. Точные пути

Относительно `server/tests/BrewBotApp.TestSupport/` разрешены только следующие файлы.

- `Program.cs` для защиты нового имени в generate-manifest, `BrewBotApp.TestSupport.csproj`
  для копирования нового снимка.
- `Postgres/Reads/{ReadFixtureProfiles,ReadFixtureProfileSourceFingerprint,ActualResultReadFixtureProfile,ActualResultFixtureQueries}.cs`
  и `Postgres/Reads/ReadFixtureProfiles.md`.
- `Fixtures/Reads/ActualResultFixture{Ids,Data,Encoder,ProfileData}.cs`,
  `Fixtures/Reads/actual-results-fixtures.manifest.json` и только поле fixtureSourceSha256
  в `Fixtures/Reads/{brew-plan,brew-plan-resources,brew-session-detail,brew-measurement,inventory-history}-fixtures.manifest.json`.

Дополнительно разрешены следующие файлы.

- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/{ActualResultFixtureData,ActualResultFixtureProfileData,ActualResultFixtureProjection,ActualResultFixtureEncoder,ActualResultReadFixtureProfile,ReadFixtureProfile,ReadFixtureSourceDrift,BrewPlanResourcesFixtureProfile,BrewSessionDetailReadFixtureProfile,BrewMeasurementReadFixtureProfile,InventoryHistoryReadFixtureProfile}Tests.cs`.
  Старые тесты менять только для точных отпечатков или новых проверок, не ослаблять.
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs`
  и `artifacts/reusable/get-test-scenarios.json` только для fixture.profile.
- Полный отчёт `docs/superpowers/reports/2026-12-15-brew-actual-results-get-antigravity.md`.
  Любое расширение согласовать через остановленный RESULT.

## 5. GREEN и передача

- [ ] Сгенерировать новый снимок после подготовки кода, проверить по независимым
  ожиданиям. Генератору требуется предварительная компиляция. Перенести в репозиторий
  только проверенный файл. При изменении отпечатков повторить до финальной сборки.
  Повторить узкие тесты пункта 1 до GREEN. В итоговой проверке указать фактическое
  число процессоров, параметры параллелизма и длительности. Вызовы скриптов с exit
  выполнять отдельным процессом. Проверять каждый exit code.

```powershell
dotnet build server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c Release -m --no-restore
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile actual-results-v1 .artifacts/APP-MES-08C-GET/actual-results-fixtures.manifest.json
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -File scripts/check-code-style.ps1
git diff --check
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $unit -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Scenarios fixture.profile -Configuration Release -NoBuild
```

- [ ] Две последние проверки запускать одновременно после итоговой сборки. Проверить
  точное число выбранных методов, отсутствие пропусков, реальный PostgreSQL и очистку.
  При отсутствии рабочей конфигурации не создавать замену. Новые положительные проверки
  на новой схеме ожидают отдельной подготовки базы. Не запускать мутационные наборы.
  Сохранить только нужные для приёмки временные свидетельства в ignored .artifacts.
  Привести команды без секретов, изменённые файлы, ограничения и состояние очистки.
  Остановить команды и записи до RESULT, затем продолжать scripted wait.
