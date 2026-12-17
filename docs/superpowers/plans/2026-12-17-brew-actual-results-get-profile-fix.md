# APP-MES-08C-GET-PROFILE-FIX · Исправление actual-results-v1 до первого provision

17 декабря 2026. Отдельное задание Antigravity по прямому разрешению пользователя,
не повтор C4. Основа e6b954a на feat/application и 32 сохранённых файла GET-PROVISION.
[C4](../reports/2026-12-17-brew-actual-results-get-provision-c4-review-codex.md) передана
в RESULT 309, проверка продолжена в REVIEWING 312. Общая приёмка остаётся открытой.
В [плане provision](2026-12-16-brew-actual-results-get-provision.md) запрет исправлять
новый профиль снят только в границах ниже. 0a60ea2c… — отклонённый снимок, не цель §5.
Заменить его только проверенным новым значением. 8B и схема f9e07a4 не меняются.

Соблюдать [AGENTS](../../../AGENTS.md), [GEMINI](../../../GEMINI.md),
[сотрудничество](../../agent-collaboration.md), [протокол](../../agent-file-protocol.md),
[выбор проверок](../../decisions/2026-10-11-targeted-integration-tests.md).
Исходные требования и зависимости из [8C-GET §§2–3](2026-12-15-brew-actual-results-get.md),
[8C §§2,4](2026-12-15-brew-actual-results.md), [спецификации](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[предыдущей проверки](../reports/2026-12-16-brew-actual-results-get-acceptance-codex.md),
[правил профилей](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.md).
По вопросам библиотек сначала Context7 resolve/query, сверка pinned versions; если недоступно
или недостаточно, указать ограничение и использовать официальные первичные документы.

## 1. Наблюдаемые критерии (тесты до исправления)

- [ ] Независимо собрать из фабрик полные наборы с OwnerC. Сравнить все 33 уникальные
  таблицы, имена, количества, SHA и общий хеш пути проверки с генератором и фиксированным
  снимком. Не подавать результат генератора как вход проверки. Для неизменённых таблиц
  допустим проверенный предшественник, для расширенных имитировать реальные проекции и
  агрегацию SELECT на всех строках, а не только новых. Живую проверку на B проведёт Codex.
  Ориентир: C4 format-proof/probe.cs под .artifacts/APP-MES-08C-GET-PROVISION-C4-codex.
- [ ] Для recipe (10) и recipe_version (12) оставить полную проверку SELECT предшественника.
  Генератор: соответствующий RecipeReadFixtureData encoder, Ordinal, внешний
  DeterministicRowEncoder.EncodeRow по всем строкам, SHA-256 UTF-8, как ReadFixtureData,
  не LF. Для app_user (3) в новом профиле заменить шестиколоночный хеш предшественника
  полным: ещё один AsNoTracking SELECT всех пользователей, без JOIN, WHERE и лишних полей.
  Явно проецировать Id, DisplayName, IsAdmin, CreatedAt, UpdatedAt, ConcurrencyVersion,
  ArchivedAt. Кодировать эти семь полей в этом порядке, Ordinal + LF как у новых таблиц.
  Отмена, владение соединением и лимиты клиентских запросов неизменны. Проверить SQL и
  список полей по модели. Сохранить остальные проекции, включая 18 полей сессии.
- [ ] Проверить перестановку, добавление и удаление строк и изолированную подмену поля
  каждой из трёх таблиц, включая только ArchivedAt для каждого владельца. Compose требует
  точное множество 30 имён: отказ при замене recipe неизвестной таблицей и прежнем числе,
  дублях, потере и лишних таблицах. Нельзя ослаблять Matches, сверки схемы, миграций,
  отпечатков и фиксированного снимка. Не переписывать общий механизм исторических профилей.
- [ ] Положительный пример: проверить связи владелец → сессия → выбор → замер → ревизия →
  CorrectionId → вход именно этого расчёта. Для ареометров задать температуры пробы
  и калибровки 20 °C, без смещения. Исправить синтетические Calculated по контракту 8B:
  hydrometer_temp_lyons и unit_conversion_volume версии 1.0.0. Для четырёх фактических
  входов проверить эквивалентность настоящему BrewMeasurementCorrectionService на исходных
  данных и отдельно по константам, включая статус, единицу, ключ, версию, зависимости.
  OG и отдельная PreBoilGravity 1.050 SG, FG 1.010 SG, 20 L → 20000 ml, 5.32% и 41.52 IBU.
  Не вычислять ожидания через будущий MES-09. Сохранить пропуски и причины старого снимка.
- [ ] Для исторического входа Role=null без снимка кипячения использовать уже существовавшую
  RevOg1 с нынешним явным выбором OG того же измерения. Оставить роль и поправку старого
  входа null, прежнюю невыбранную запись можно сохранить. Проверить отличие от сегодняшнего
  выбора через связи, а не только null. Отделить время правки исторического шага v2
  (после снимка v1 в 11:30, до 11:45) от исправленного конца 11:20. Не менять старый
  снимок v1, историческую FG, прогноз, указатель, порядок и равные даты. Чтение MES-09 позже.
- [ ] Обеспечить явный стабильный CRLF для JSON нового профиля независимо от ОС, UTF-8
  без BOM, как уже закреплено в Git (-text). Изолировать выбор формата от старых профилей.
  Проверить байты генератора и сериализации, отсутствие одиночных LF/CR; проверить
  независимость от платформенного разделителя, не заявлять запуск Linux без выполнения.
  Не менять ни одного старого файла данных, даже fixtureSourceSha256. Сверить все байты.
- [ ] Уточнить отрицательную проверку fixture.profile именно для пары inventory-history-v1
  и actual-results-v1 на A/B: подтвердить выбранный профиль и его успешный preflight,
  требовать точное различие структурных SHA или отказ SELECT на конкретной таблице разности
  без DML/DDL прав либо доказанное конкретное расхождение данных пары. Не принимать общий
  текст privileges/drift, произвольное исключение, нарушение прав всей БД, чужой SHA.
  Покрыть отрицательные примеры без живой БД. Не ломать проверки иных старых профилей.
  Сохранить существующие имена GET, атрибуты, сценарии и отсутствие утечек.
- [ ] После независимой сверки по строкам, группам и исходникам обновить только новый
  JSON, контрольные значения нового профиля и инструкции. Не брать ожидания из БД.
  Сверить причины каждой дельты и отпечаток исходников. Зафиксировать число SELECT.

## 2. Единственный allowlist Antigravity

Под server/tests/BrewBotApp.TestSupport/:

- Fixtures/Reads/ActualResultFixture{Data,Ids,Encoder,ProfileData}.cs,
  Fixtures/Reads/actual-results-fixtures.manifest.json.
- Postgres/Reads/{ActualResultFixtureQueries,ActualResultReadFixtureProfile}.cs,
  Postgres/Reads/ReadDatabaseManifest.cs только изолированный формат нового снимка,
  Postgres/Reads/ReadFixtureProfiles.md. Реализацию профиля держать в уже учитываемых
  исходниках. Допустим Program.cs лишь для выбора сериализации нового профиля при генерации.
- В унаследованном незакоммиченном provision только Postgres/Reads/ActualResultGetSnapshot.cs
  (новый SHA) и Postgres/Reads/ActualResultGetMaintenance.md (SHA и сопутствующая инструкция).

Дополнительно:

- server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixture{Data,Encoder,ProfileData,Projection,Parity,Correction}Tests.cs,
  там же ActualResultReadFixtureProfileTests.cs и ActualResultFixtureMismatchTests.cs.
- server/tests/BrewBotApp.Get.IntegrationTests/Queries/{ReadFixtureProfileReadTests,ActualResultFixtureIdentity}.cs
  (последний только новый SHA). Если для тестируемого предиката отказа нужен общий helper,
  разрешён server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultFixtureMismatch.cs
  только как тестовый предикат, не часть генератора.
- Отчёт docs/superpowers/reports/2026-12-17-brew-actual-results-get-profile-fix-antigravity.md.
  Временные файлы только .artifacts/APP-MES-08C-GET-PROFILE-FIX/ плюс вывод GET runner.
  Вне allowlist не менять ничего. STOP соблюдать. Не сбрасывать чужие изменения, не менять
  HEAD/индекс, прошлые отчёты, прочие части C4, продукт, старые профили, схему, роли, БД,
  настройки или реестр. Никакого admin, prepare, select, refresh, DDL/DML, mutating suites,
  commit, push или merge. При блокере остановиться и передать факты через RESULT.

## 3. Проверки и передача

- [ ] До правок проверить ветку, HEAD из назначения, STOP, CPU, состояние и 32 исходных SHA
  по .artifacts/APP-MES-08C-GET-PROVISION-C4-codex/files.csv. До реализации написать
  тесты, при необходимости только компилируемый каркас. Запустить узкий пакет, сохранить
  фактические поведенческие RED отдельно от зелёных контролей, затем повторить до GREEN.
  Не считать ошибку компиляции/конфигурации/отсутствие тестов RED.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$unit = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $unit -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~ActualResultFixture|FullyQualifiedName~ActualResultReadFixture|FullyQualifiedName~ActualResultGet" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

- [ ] Генерация на изолированный путь после RED. Повторить после форматирования, если
  затронуты байты исходников. Перед переносом сравнить независимые контрольные значения.

```powershell
dotnet build server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c Release -m --no-restore
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile actual-results-v1 .artifacts/APP-MES-08C-GET-PROFILE-FIX/actual-results-fixtures.manifest.json
```

- [ ] После последнего изменения целиком выполнить заключительный блок §4
  [GET-PROVISION](2026-12-16-brew-actual-results-get-provision.md), от dotnet tool restore
  до verify-get-queries.ps1 включительно. Одна итоговая сборка -m, два параллельных
  --no-build пакета, только пять заданных сценариев на старой A, SELECT only. Никакого §5.
  Сохранять stdout/stderr, коды процессов до TRX, проверять счётчики и время. Полный отчёт:
  пути, команды, версии, CPU, параметры, RED/GREEN, дельты, ограничения, очистка и сохранённые
  доказательства. Остановить все команды и записи до RESULT, продолжать scripted wait.
  Codex повторит независимые проверки и лишь после успеха выполнит §5 по одному действию.
