# APP-MES-08A-C1 · исправления по независимой проверке

Раунд 1 из 3, Antigravity/file. Основной checkout `D:\Projects\brewbotappfromscratch`,
`feat/application`, HEAD `9177f6df36edef088fcdaa4a1688f868c4579b71`. Продолжить существующий
незакоммиченный diff 8A после claim нового READY. Не сбрасывать и не индексировать файлы.
Обязательны [исходный план](2026-12-14-brew-measurements-and-actual-results.md),
[контракт](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[исходный отчёт](../reports/2026-12-14-brew-measurements-slice8a-antigravity.md), правила и
проверки из исходного плана. Отчёт round 0 сохранить без изменений.

## Что выявлено при проверке и что нужно исправить

1. **Ошибка записи скрывается повторным откатом.** В RecordAsync и ReviseAsync общий catch
   и обработчики ошибок CommitTwoPhaseMeasurementRevisionAsync вызывают RollbackCleanAsync.
   По IUnitOfWorkTransaction он допустим только для чистого чтения. Реальный EfUnitOfWork.SaveCoreAsync
   при сбое уже закрывает транзакцию с rollback и запрещает повторный доступ. RollbackCleanCoreAsync
   отвергает pending/flushed changes. Текущий fake всегда разрешает clean rollback, имитирует
   гонку при Commit и ошибочно требует clean rollback после второго Save.
   - [ ] Сначала воспроизвести RED через настоящий EfUnitOfWork с тестовой IUnitOfWorkSession
     (см. UnitOfWorkPhaseTests) и существующим перехватом advisory locks без подключения к БД.
     Ошибка версии именно на FlushAsync → Conflict(ExpectedSessionConcurrencyVersion).
     Исключение при втором flush → исходная ошибка с тем же объектом, без повторного отката.
     Проверить отмену во время записи, один rollback, ноль commit и отсутствие использования
     сломанного UoW. Каждый сценарий получает независимый scope. Покрыть запись и исправление.
   - [ ] Исправить обработчики. Для незавершённой записи полагаться на штатный lifecycle
     EfUnitOfWork и await using. Сохранить чистый откат для ранних отказов и preview и
     доказать, что scope после preview пригоден для подтверждения. Исправить ошибочное
     ожидание fake о clean rollback после flush с пояснением причины в отчёте. Не убирать
     проверку атомарности и не менять общий UoW. Убедиться в корректном отображении конфликта
     уникального ключа и сохранении исключений при отмене/сбое чтения или коммита.
2. **PostgreSQL-тест не дойдёт до команды.** В SeedSessionAsync сейчас FrozenRevisionId ссылается
   на ещё не вставленную ревизию. В 20261007192548_InitialFullSchema.cs связь
   fk_brew_plan_user_id_id_frozen_revision_id немедленная. У Equipment.Kind записано
   MeasurementDevice, а ck_equipment_value_kind допускает MeasuringDevice.
   - [ ] В транзакции сначала создать план без заморозки с отложенной ссылкой CurrentRevisionId,
     затем ревизию, только после неё заморозить план и перейти в Started, затем создать сессию.
     Исправить тип оборудования, сверить остальные начальные данные с обязательными столбцами,
     FK и проверками. Убрать ненужное создание глобального ингредиента. Не менять схему.
   - [ ] Отсутствующий тест двухфазного отката добавить в BrewMeasurementSlice8ADatabaseTests.
     Через CreateCommandTestSession с имеющимся параметром interceptors намеренно прервать второе
     сохранение после успешной первой фазы. Проверить из нового контекста отсутствие операции,
     замера, ревизии, события и аудита этой команды, неизменность версии сессии. На успешном
     пути проверить версию якоря 1 и затем 2, версии сессии, привязки и неизменность при replay.
     Эти PostgreSQL-тесты только компилируются, проверка ограничений по миграции статическая.
3. **Контроль целостности replay.** Сейчас читается только Details без сверки EntityId,
   допустима любая положительная версия сессии, wasConfirmed и confirmedPreviewHash
   записываются, но совсем не проверяются. Возможен возврат искажённого снимка как успеха.
   - [ ] Написать RED на валидном исходном replay, изменяя по одному признаку. Проверить
     несовпадение EntityId/MeasurementId, версию ответа, отличную от expected + 1, неверный номер
     (record только 1, revise >1), потерю или несовпадение признака/хеша подтверждения,
     некорректные TimePrecision и ObservedAt, несовместимые вид/единицу и подмену явно заданного
     значения. Ожидается InvalidData(IdempotencyKey) без новых записей. Сверять с исходным
     намерением и сохранённым аудитом, без обращения к текущей сессии, настройкам и приборам.
     Для подтверждённого исправления проверить успешный повтор после ещё одной правки.
     Проверить stale preview при изменённом значении или новом снимке прибора (тот же ключ
     и старый hash), отказ без мутации и возможность повторного preview.
4. **Граница MES-02 и документация.** По контракту PH в 8A относится к Mash. Валидация сейчас
   разрешает произвольную стадию, включая Packaging, хотя MES-15 вне объёма. Сначала RED
   для обеих команд с явно не-Mash и Unknown, затем InvalidRequest(Stage), без обращения
   к хранилищу. Не назначать Mash молча. Для исправления уже имеющихся показаний не менять GET.
   Проверить запрет ReviseAsync в Cancelled, чужой или чужой для сессии step, прибор
   другого владельца и архивного родителя, поддержку позднего Completed. Проверить необходимые
   фильтры владельца и сессии в SQL-тестах, не ограничиваться названием таблицы.
   Обновить карточку записи и исправления, указать диапазон точного времени по BrewSessionValidation,
   сделать обычные заголовки `## brew_measurement_record` и `## brew_measurement_revise` для ссылок
   каталога без дублирования текста в якоре. Описать повтор подтверждения на примере.

## Права записи и проверки

Внутри исходного allowlist изменять только следующие пути, включая тесты.

- `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementWriteValidation.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository{,.Revisions,.Projections}.cs` и `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementAuditSnapshots.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/{BrewMeasurementCommandsTests,BrewMeasurementValidationTests}.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWrite{Replay,Repository,SqlTranslation,Transaction}Tests.cs` (TransactionTests можно создать)
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8ADatabaseTests.cs`
- `docs/agent-tools/measurements/record-and-revise.md`
- Новый отчёт `docs/superpowers/reports/2026-12-14-brew-measurements-slice8a-c1-antigravity.md` и свои временные файлы в `.artifacts/APP-MES-08A-C1/`.

Сначала оба узких тестовых запуска раздела 3 исходного плана на существующем коде с новыми
тестами, записать поведенческие RED, затем исправления и GREEN. Повторить точные команды
форматирования, проверок, одной финальной сборки и трёх параллельных тестовых проектов из
раздела 3. Известен внешний сбой общего CSharpier в чужом Calculators. Если он сохраняется,
зафиксировать все пути ошибок, продолжить с `dotnet csharpier check server` и
`dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore`,
финальной сборкой и тестами. Не менять чужие файлы или исключения. Не запускать интеграционные
тесты и не обращаться к БД. Сверить git status и git diff --check. Остановить команды и записи
после отчёта и очистки, передать RESULT, затем scripted wait по протоколу. Не коммитить.
