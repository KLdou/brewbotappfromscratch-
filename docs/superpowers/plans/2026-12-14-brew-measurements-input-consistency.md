# APP-MES-08A-INPUT · полная замена наблюдения и согласованность снимка

Отдельное задание по замечаниям 1–5 к плану 9177f6d. Реализация 8A принята
в a6ef7a0 до поступления разбора. Основной checkout `D:\Projects\brewbotappfromscratch`,
ветка `feat/application`, HEAD указан в READY. Работать только после claim.
Решения Codex ниже уточняют [план 8A](2026-12-14-brew-measurements-and-actual-results.md)
и [контракт](../specs/2026-12-14-brew-measurements-and-actual-results-design.md).
Прочитать их источники, AGENTS.md, GEMINI.md, docs/agent-collaboration.md и
docs/agent-file-protocol.md. Учитывать [проверку C1](2026-12-14-brew-measurements-slice8a-c1.md).
Не редактировать планы, реестр, отчёты предыдущих шагов или материалы ExternalReview.
Подтверждение входит в это задание. Этап 8B и последующие расчёты отдельно.

## 1. Полная замена и тесты

- [ ] Сначала поведенческий RED. Взять корректный JSON полного Observation для исправления
  с прибором, датой, временем, зоной, шагом, условиями, заметкой, стадией и контекстом.
  Поочерёдно убрать каждое из 13 полей. Текущий DTO принимает пропуски. Требуется JsonException
  на отсутствующем ключе при стандартной десериализации System.Text.Json с web defaults.
  Тест должен использовать реальный тип свойства ReviseBrewMeasurementCommand.Observation,
  чтобы компилироваться на базовой версии. Тестировать и Record, где defaults допустимы.
  Отдельно проверить присутствующий null там, где поле nullable, и отказ Application при
  пустых обязательных значениях. Отсутствующий rawValue на входе Record не должен превращаться
  в законный нулевой объём при десериализации. Ноль при явной передаче допустим.
- [ ] После RED ввести отдельный positional record BrewObservationReplacement без default
  ни у одного параметра. Те же имена, порядок и типы, что у BrewObservationInput, но
  RawUnit, Method и ObservedTimeZone обязательны и non-nullable. Все 13 ключей, включая
  DeviceId, ObservedAt, TemperatureC, StepId и Notes, должны присутствовать, nullable
  допускают явный null. Обеспечить и проверку присутствия при десериализации, например
  `[property: JsonRequired]`. Сохранить удобные defaults Record, обязательные три ключа
  Record также явно обозначить. Не вводить API, инструмент времени исполнения или зависимость.
  Не делать публичной перегрузки Revise или implicit conversion из неполного входа.
  Перевести существующие вызовы на полную форму, включая тесты и пример tool.
  Допустимо общее внутреннее отображение для нормализации и хеширования без потери полей.
  Сохранить прежний алгоритм request hash и успешно читать audit 8A для эквивалентного ввода.
- [ ] Проверить исходный замер с заполненными полями и изменением только числа. После
  переименования и перенастройки того же прибора у новой ревизии сохраняются снимок, метод,
  часы, зона, температура, точность, шаг и заметка. Явное снятие DeviceId очищает только
  поля прибора. R1 не меняется. Не смешивать самостоятельные исходные условия из замечания 4.
  Record с v4 создаёт R1 и v5 без роли, обычная правка даёт R2 и v6 без preview. Отдельная
  фикстура с заранее выбранной OG при v5 требует preview перед записью. Автоматического
  назначения нет. Для FG проверить матрицу Fermentation и Packaging с AlcoholPresent,
  явным BeforeAlcohol (оба допустимы) и Unknown (отказ) по решению пользователя.
- [ ] Границы numeric(28,12) для объёма 9999999999999999.999999999999 и 10000000000000000,
  numeric(18,6) для температуры образца 999999999999.999999 и 1000000000000. Первая
  величина в каждой паре допустима, вторая отклоняется. Лишний дробный ноль численно
  эквивалентен. 2026-12-13T22:30:00.123456Z и 2026-12-14T01:30:00.123456+03:00 в Europe/Minsk
  дают один хеш и дату 14 декабря. .1234561 отклоняется. Сохранить C1 и прежние проверки.

## 2. Согласованный снимок при параллельном изменении настроек

- [ ] До изменения репозитория написать RED на перехват фактических ключей блокировок.
  Устаревшую проверку ровно двух блокировок при чтении зоны из настроек обновить с причиной
  из пункта 3 ревью. Сохранить проверку конкретных ключей в порядке получения, включая replay.
  Использовать контрольные SHA-256 от UTF-8 строк `brewbot:account:v1:{ownerId:N}`
  и `brewbot:equipment:v1:{ownerId:N}`, первые 8 байт signed big endian.
- [ ] Порядок для обоих путей — idempotency, проверка replay, затем при необходимости
  Account, затем при необходимости Equipment, затем Session. До чтения зависимых фактов
  получить блокировки через действующие AccountWriteLocks, EquipmentWriteLocks,
  BrewSessionWriteLocks в текущей транзакции. Record берёт Account при использовании
  настроек зоны, метода или единицы. Equipment нужен при явном DeviceId либо возможности
  получения default device (плотность без метода и прибора). Revise не подставляет defaults,
  берёт Equipment при указанном DeviceId до Session, даже если под блокировкой выяснится,
  что ID не изменился. В последнем случае не перечитывать калибровку. Для полностью явно
  заданного Record без прибора и без defaults остаются idempotency → Session. При replay
  только idempotency. Не менять другие репозитории, lock keys и общий UoW.
- [ ] Доказать смену параметров нового прибора после preview → конфликт со старым хешем
  без R2 и без потребления ключа. Свежий preview отражает новые параметры. У прежнего
  прибора изменение текущей калибровки не меняет исторический снимок. Проверить точный
  replay после смены настроек. Добавить компилируемые PostgreSQL-тесты с двумя контекстами
  с управляемой синхронизацией, без произвольных пауз. При смене defaults и калибровки
  одновременно сохраняется только согласованная комбинация. Две конкурирующие одинаковые
  команды с одним ключом дают одну запись и один повтор. Тесты PostgreSQL не запускать.

## 3. Доверенное подтверждение выбранной правки

Этот раздел уточняет предыдущий план, где сохранялся лишь отпечаток в аудите.
См. [правила сервера](../../architecture/2026-10-07-system-design.md) и
[свидетельство согласия](../../architecture/2026-10-07-database-design.md), раздел domain_operation.

- [ ] RED на старом поведении. Получить реальный preview выбранной OG, вернуть его хеш
  без доверенного свидетельства в новую команду. Ожидается PermissionDenied без записей.
  Клиентский hash означает совпадение намерения, не даёт доступа к записи. Доступ
  проверять до replay, совпавший committed replay возвращать до проверки свежести согласия.
- [ ] Добавить scoped интерфейс IBrewMeasurementConfirmationContext с nullable Current
  типа BrewMeasurementConfirmation. Зарегистрировать через TryAddScoped реализацию
  UnavailableBrewMeasurementConfirmationContext, возвращающую null. Поставщик доверенного
  подтверждения подменяется в тестах через DI. До появления доверенного адаптера выбранные
  правки через обычный DI могут получить только preview, подтверждение закрыто по умолчанию.
  Интерфейс передать через конструктор репозитория. Новые параметры не поступают из команды,
  JSON клиента или LLM. Не создавать Telegram-адаптер, не имитировать доказательство в runtime.
- [ ] В preview добавить IssuedAtUtc и ExpiresAtUtc (TimeProvider, UTC до микросекунд,
  +30 минут по ответу пользователя). Включить время выдачи и истечения в новую версию
  хеша preview, однозначные коды последствий вместо локализованного текста. Сохранить
  читабельные предупреждения. Подтверждающая команда возвращает тот же ключ и хеш.
  Доверенный контекст содержит проверенные адаптером UserId, OperationKind, IdempotencyKey,
  BrewSessionId, MeasurementId, PreviewHash, IssuedAtUtc, ExpiresAtUtc, ConfirmedAtUtc,
  Guid? SourceMessageId и byte[]? CallbackDigest. Сопоставлять цель, ключ, владельца,
  вид операции и время. Пересчитать хеш по фактическим данным под блокировками со временем
  из доверенного контекста. Не брать для пересчёта новый момент выдачи.
- [ ] Условия времени IssuedAtUtc ≤ ConfirmedAtUtc ≤ now < ExpiresAtUtc и срок ровно
  30 минут. Границы проверять без переполнения, старый preview по истечении выдавать
  заново по запросу без подтверждения. Никаких открытых транзакций между вызовами.
  Требовать ровно одно свидетельство. Для SourceMessageId проверить принадлежность
  conversation_message тому же владельцу и Role=User, Kind=Text или VoiceTranscript,
  без противоречия известному BrewSessionId. Для callback нужен 32-байтовый дайджест
  проверенного адаптером ответа, копировать массив. Никаких токенов или дайджеста в tool,
  логах и JSON-аудите. В одной транзакции перенести в DomainOperationRow ConfirmedAt,
  ConfirmedPreviewHash и ровно одно из ConfirmationSourceMessageId/ConfirmationCallbackDigest.
  Для обычной записи без выбора поля остаются null.
- [ ] Тесты с фиксированными часами проверяют обе формы свидетельства, отсутствие,
  обе сразу, 31/33 байта, чужое сообщение, неверную цель/ключ/владельца, изменённое значение,
  повторный preview при смене калибровки, 29:59.999999 и ровно 30 минут, будущее время,
  повтор после истечения срока и отзы́в права записи до replay. Неверный или устаревший
  отпечаток/истёкшее подтверждение → Conflict(ConfirmedPreviewHash), нет доверенного
  согласия или неверный субъект → PermissionDenied. Подтверждённый успех ровно один раз.
  Проверить неизменность операции и полного свидетельства при replay, сохранность старых
  снимков. Существующие позитивные тесты подтверждения снабдить отдельным доверенным
  поставщиком, включая PostgreSQL-фикстуру. Не давать согласие автоматически во всех тестах.
  Обновить карточку, явно описать границу доверия и срок.

## Границы файлов

Внутри `server/src/BrewBotApp.Application/BrewMeasurements/` разрешены
`Models/Commands/{BrewObservationInput,BrewObservationReplacement,ReviseBrewMeasurementCommand}.cs`,
`BrewMeasurementWriteValidation.cs`, `BrewMeasurementRoleRules.cs`, `Commands/BrewMeasurementRequestHash.cs`,
`Models/Results/BrewMeasurementChangePreview.cs`, `IBrewMeasurementConfirmationContext.cs`,
`BrewMeasurementConfirmation.cs`, `UnavailableBrewMeasurementConfirmationContext.cs`.
В `server/src/BrewBotApp.Infrastructure/Repositories/` только
`BrewMeasurementWriteRepository.cs`, `BrewMeasurementWriteRepository.Revisions.cs`,
`BrewMeasurementWriteRepository.Confirmation.cs` и `BrewMeasurementWriteRepository.Projections.cs`.
Регистрация в `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` и настройка
тестового провайдера только в `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`.
Разрешённые тесты под `server/tests/` перечислены ниже.

- `BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurement{Commands,RequestHash,Validation,Replacement}Tests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWrite{Replay,Repository,Transaction,Lock,Confirmation,Registration,SqlTranslation}Tests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/TestBrewMeasurementConfirmationContext.cs`
- `BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8ADatabaseTests.cs`

Карточка `docs/agent-tools/measurements/record-and-revise.md` и строка каталога
`docs/agent-tools/README.md` должны соответствовать контракту. В примере Revise передать
все 13 полей, пояснить nullable и невозможность пропуска. Другие файлы не менять.
Отчёт `docs/superpowers/reports/2026-12-14-brew-measurements-input-consistency-antigravity.md`.
Собственные временные материалы только в `.artifacts/APP-MES-08A-INPUT/`.

## Проверки

- [ ] Сначала `dotnet restore server/BrewBotApp.slnx --locked-mode`. Зафиксировать CPU,
  оба поведенческих RED, затем GREEN с именами новых тестов, причинами и кодами завершения.
  Узкие команды для обоих прогонов

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurement" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

- [ ] Выполнить раздел 3 исходного плана, включая dotnet tool restore, format style,
  CSharpier из корня и scripts/check-code-style.ps1. Папка Calculators убрана из корня,
  исключение принято в 13d5c83. Никаких исключений из gates. После последней правки
  одна `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore`. При ненулевом
  коде остановить проверку до исправления причины. После успешной сборки запустить
  одновременно три проекта с --no-build точным блоком плана 8A. GET и схему не меняем,
  интеграционные запуски не выбраны. Никаких реальных обращений к БД.
- [ ] Проверить diff, ссылки, JSON, очистить собственные материалы, указать все результаты,
  ограничения и очистку в отчёте. Подтвердить остановку работ, передать RESULT и продолжить
  scripted wait. Только Codex выполняет независимую приёмку и commit.
