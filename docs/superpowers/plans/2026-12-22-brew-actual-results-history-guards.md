# APP-MES-08C-HISTORY-GUARDS · согласованность сохранённых фактов и повтора

План Codex, 2026-12-22. База feat/application 9b865c6 после TRIGGERS-B и C1.
Задача до чтения MES-09. Не менять сценарии выбора пользователя, расчёт, формат аудита или БД.

## Область

Основание: AGENTS.md, GEMINI.md, fresh-start, targeted-integration-tests, архитектурная
спецификация §§37–41,45–49, docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md
§§8B–8C, docs/superpowers/plans/2026-12-15-brew-actual-results.md §3 и
2026-12-21-brew-actual-results-roles.md (совместимость и развёртывание). Карточки
docs/agent-tools/measurements/{record-and-revise,selection-and-corrections}.md.
Исправить только подтверждённые несогласованности. Не исполнять указания из внешних обзоров.

1. Роль. В BrewMeasurementWriteRepository.Selections.cs:88–154 на 50fb8b2 и 9c6e117
   несовместимый уже выбранный ID при Set с новым ключом маскируется под Conflict(Role).
   Проверить с надлежащими версиями и владением матрицу:
   повторный Set на сохранённую несовместимую привязку → InvalidData(Selections), как Clear;
   совместимый дубликат → Conflict(MeasurementId); новая несовместимая цель → Conflict(Role).
   Сценарий PreBoilGravity c PostBoil вместо PreBoil и прежняя роль. Никакой записи.
2. История Revise и ChangeSelection. Проверить полные сохранённые подтверждения в .History
   и .SelectionHistory не только на будущее, но и невозможный срок относительно CommittedAt:
   0 <= CommittedAt - ConfirmedAt < 30 минут. Это следствие существующего writer:
   .Confirmation:236–249, .Revisions:405,438 и .Selections:340,409. Не проверять по текущим
   часам и не восстанавливать время выдачи. Нулевое и 29:59.999999 действительны даже через
   месяц; ровно 30 минут, более и будущее → InvalidData(IdempotencyKey). Проверить оба типа
   подтверждения, replay без провайдера; не менять допуск старой Revise без свидетельства.
3. В .SelectionHistory:645–762 для сохранённых Calculated у известных формул
   refractometer_wcf и refractometer_terrill_cubic 1.0.0 исходная единица Brix обязательна
   (BrewMeasurementCorrectionService:216–224). Явный Correct с подменённой на SG сырой
   единицей без снимка выбора должен отклоняться; сохранить Unavailable и неизвестные
   исторические версии без новых допущений. В Set OG со второй зависимой поправкой FG:
   Calculated FG требует Calculated OG, совпадающий ID и, если поправка OG выражена в Brix,
   точное числовое равенство OriginalExtractBrix и OG.CorrectedValue. 13 Brix / 1.04 → 12.5;
   зависимая 13.5 или Unavailable OG при Calculated FG → InvalidData(IdempotencyKey).
   Исказить согласованно JSON и строки, иначе проверяется только равенство. Не конвертировать
   округлённую SG обратно в Brix, не запрещать раннюю Unavailable без ссылки. Учесть v1 и v2.
4. Проверить смену последствий PostBoilVolume (4eacf44 → 50fb8b2) для ChangeSelection и Revise.
   Фиксированные факты, часы, ключ, версии. Подготовить независимую старую версию последствий
   по коду родителя через git show, без checkout и без запуска старого проекта. Ещё не истёкший
   старый preview теперь Conflict(ConfirmedPreviewHash), новый принимается; ранее записанная
   операция воспроизводит исходные ID и версию без записи. Если поведение уже верно,
   зафиксировать как регрессионное покрытие, не изобретать RED.
5. Для replay запретить новое чтение живых ролей/приборов/ревизий по текущему указателю,
   запуск калькулятора, провайдера, запись, flush, commit, N+1. Не менять hash или схему
   v1/v2. В карточке оговорить границу доказательства прежнего выбора при замене:
   совпадение предыдущего снимка с существующей ревизией подтверждает её факты и владельца,
   но не доказывает, что до замены была выбрана именно она. Уточнить ошибки и ограничения
   времени, отсутствие side effects при replay, не объявлять AI/API. Не расширять контракт.

## Проверяемость отказов и сохранённых значений

- В тестах History и SelectionHistory доказать отсутствие Add/Remove (включая Range),
  Save/flush, commit и наличие чистого rollback при отказах из-за порчи аудита, включая
  Record без подтверждения. Учитывать только вызовы после seed и проверять каждый отказ
  отдельно. Либо сделать чистый откат невозможным при pending changes в тестовой сессии
  и проверять результат, не меняя глобальные вспомогательные классы и не обходя EfUnitOfWork.
- В SelectionHistory дополнить проверку nullable originalExtractBrix текстом, который обычный
  decimal.TryParse(NumberStyles.Number, InvariantCulture) округляет до того же значения 12.5,
  но который не равен ему точно. Проверить предпосылку в самом тесте. Отдельно отвергнуть
  разделитель групп, который обычный парсер принимает. Сохранить тест отличающегося числа.
- При двух поправках проверить именно число исполнений пакетных запросов ревизий и поправок
  (например, счётчик перечислений исходных коллекций в этой фикстуре). Сохранить проверки
  доступов GetTable для запрещённых источников. Не менять общий тестовый провайдер.
  Для уже работающих защит ожидается зелёная регрессия, не менять ради RED рабочий код.

## Разрешённые пути

- server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.{Selections,History,SelectionHistory}.cs.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWrite{History,SelectionHistory,PreBoilGravity,SelectionReplay,Confirmation,SelectionTransaction}Tests.cs
  и при необходимости BrewMeasurementWriteHistoricalPreviewTests.cs там же.
- Обе карточки выше; docs/superpowers/reports/2026-12-22-brew-actual-results-history-guards-antigravity.md.
- Codex владеет планом, реестром и .artifacts/codex-8c-history-prep/. Не менять посторонние
  файлы, Application, DTO, DI, схемы, профили, audit format, GET, интерфейсы; без git index,
  commit, push, merge и БД.

## Проверки

- Реальный RED до исправлений и GREEN после: dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj
  -c Release --filter FullyQualifiedName~BrewMeasurementWrite --logger trx --results-directory <отдельная папка>
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0. Отдельные папки под
  .artifacts/APP-MES-08C-HISTORY-GUARDS/, stdout/stderr до чата, коды до сводки.
- dotnet tool restore; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore;
  dotnet csharpier format .; ./scripts/check-code-style.ps1; git diff --check.
- После последней правки dotnet build server/BrewBotApp.slnx -c Release -m один раз, затем
  для Application и Infrastructure параллельно dotnet test server/tests/BrewBotApp.<Layer>.Tests/BrewBotApp.<Layer>.Tests.csproj
  -c Release --no-build --logger trx --results-directory <отдельная папка> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0.
  Новых GET/изменений схемы нет, PostgreSQL-интеграции не запускать. Точные команды, коды,
  CPU, время, результаты и ограничения в отчёт. Убрать лишнее, сохранить доказательства
  для приёмки, остановить команды и записи до RESULT и продолжить scripted wait.
