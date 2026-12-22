# APP-MES-08C-TRIGGERS-B-C1 · replay без записи и корректный отказ транзакции

Correction 1 после RESULT #378, на feat/application, HEAD 9c6e117ab6d27a3eb81c2605e9051e9fb1b4e976
с сохранённым WIP. Не откатывать изменения и не повторять этап с нуля.
Основание: [TRIGGERS-B](2026-12-21-brew-actual-results-triggers-b.md),
[8C §3](2026-12-15-brew-actual-results.md#3-автоматический-пересчёт-и-атомарность)
и [отчёт](../reports/2026-12-21-brew-actual-results-triggers-b-antigravity.md) §1.
Обязательны ссылки исходного плана, AGENTS.md, GEMINI.md и targeted integration policy.

## Что блокирует приёмку

1. Четыре проверки replay на отсутствие commit и flush заменены счётчиками строк.
   Счётчики важны, но не доказывают отсутствие записи: EfUnitOfWork.CommitCoreAsync:387–413
   всегда вызывает SaveCoreAsync и сохраняет pending changes всего scope. BeginCoreAsync не
   запрещает dirty tracker. В коде 7A при d306c3c6a929 и 9c6e117 это строки 166/321/679
   BrewSessionWriteRepository.cs и 652 .Steps.cs. В WIP аналогично .Steps:652,
   BrewSessionPostBrewWriteRepository:115, BrewSessionUsageWriteRepository.Helpers:103.
   Пункт 1 обзора d306c3c6a929 подтверждён по коду; это относится и к preview дефицита.
2. Пункт 1 обзора 997868254e11 подтверждён в исходном коммите и 9c6e117.
   В WIP BrewSessionPostBrewWriteRepository:924,940 при отказе flush происходит второй
   RollbackCleanAsync. EfUnitOfWork:309–334,588–613 уже откатил транзакцию и пометил UoW
   неисправным. Повторный вход :720,766,836 подменяет Conflict на InvalidOperationException.
   Это не проверяется отказом StageAsync, возвращающим доменную ошибку без исключения.

### RED Codex · замороженные ожидания

Возвращены проверки FlushCount и CommitCount в четырёх replay-блоках трёх новых тестовых
файлов, плюс сохранены все проверки количества записей. Не удалять, не менять ожидаемые
значения и не обходить реальный EfUnitOfWork. CPU=16. Доказательство под
`.artifacts/APP-MES-08C-TRIGGERS-B-C1-codex-red/`. Команды из корня:
`dotnet build server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -m --no-restore` (exit 0, 14.91 s).
`dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --results-directory .artifacts/APP-MES-08C-TRIGGERS-B-C1-codex-red --logger "trx;LogFileName=red.trx" --filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests|FullyQualifiedName~BrewSessionUsageAutoRecalculationTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

    Replay RED · FAIL passed=11 failed=4 skipped=0 elapsed=9.59s exit=1
    CorrectStepTimingAsync: ожидается 16 flush, получено 17
    .artifacts/APP-MES-08C-TRIGGERS-B-C1-codex-red/red.log

Также подтверждён один лишний flush для StartStepAsync, TransitionStageAsync и RecordIngredientUsageAsync.
Это обязательный RED данной коррекции, не отчёт о прохождении первого этапа.

## Требуемая коррекция

- Только три репозитория B со своими partial. Как у BrewSessionBoilStepWriteRepository:
  после обычных проверок отмены и аргументов до BeginTransactionAsync явно обнаружить
  изменения в scoped DbContext, включая выключенный AutoDetectChanges. При pending changes
  отклонить InvalidOperationException, ничего не сохранить, не очищать tracker, не отсоединять
  чужие сущности, не создавать новый scope. Покрыть все входы трёх репозиториев.
- На успешном replay всех ветвей этих репозиториев и preview подтверждения дефицита — чистый
  RollbackCleanAsync перед возвратом без flush, commit и автопересчёта. Не менять данные ответа,
  исходные ID, порядок доступа, блокировки, версию, остатки и аудит. Не откатывать чистым
  rollback после flush или при грязном состоянии. Сохранить реальные commits новых операций.
- Убрать повторный rollback после неудачного flush в общем post-brew mapper, включая вызовы
  упаковки и терминальных переходов. Сохранить точные ошибки для конкуренции и уникальности
  ключа операции. Не маскировать посторонние ошибки, отмену и неопределённый исход commit.
  Не править EfUnitOfWork или глобальную политику ошибок. Не расширять на другие подсистемы.
- Дописать тесты ДО исправления, доказать дополнительный поведенческий RED на каждом из
  трёх dirty tracker путей, preview и отказе flush. На реальном EfUnitOfWork с управляемой
  IUnitOfWorkSession проверить отсутствие повторного rollback и точную ошибку, включая
  DbUpdateConcurrencyException и uq_domain_operation_idempotency, сохранить отмену и
  непредусмотренное исключение, не вызывать auto-recalc при ошибке первой фазы.
  Для replay проверить, что нет pending изменений на момент закрытия транзакции, а не только
  счётчики списка. Подтвердить, что реальная операция делает один commit. Старые тесты,
  требовавшие commit именно на preview/replay, заменить строгой проверкой clean rollback и
  отсутствия flush с явным обоснованием в отчёте; это единственное согласованное изменение
  устаревших ожиданий. Не ослаблять проверки фактических записей.
- Карточки: явно описать возможные ошибки автопересчёта и повтор без записи у затронутых
  команд. Уточнить формулировки о смене упаковки (обе ссылки устанавливаются, а не обнуляются)
  и заменить смешанные англо-русские обороты в новых абзацах. Не менять DTO и публичные API.

## Разрешено и проверка

Разрешены ровно файлы 1–17 исходного плана, дополнительно
`server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Packaging.cs`,
`server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Terminal.cs`,
`server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionTransactionGuard.cs` (если нужен
общий внутренний статический helper), и новый отчёт
`docs/superpowers/reports/2026-12-22-brew-actual-results-triggers-b-c1-antigravity.md`. Весь остальной WIP оставить без изменений.
Планы, реестр, прежний отчёт и .artifacts/codex-8c-history-prep/ принадлежат Codex.
Не изменять старые логи, сохранённый RED и чужие файлы. Без commit, stage, push, merge, БД.

Выполнить gates 1–7 исходного плана с его полным фильтром шести классов и актуальными
правилами AGENTS.md. Для dotnet format style добавить --no-restore. Сохранять новые логи,
команды, коды и TRX под .artifacts/APP-MES-08C-TRIGGERS-B-C1/; отдельные имена для
RED/GREEN. Запускать Release unit-проекты Application и Infrastructure параллельно
после одной итоговой сборки -m, все runner exit codes обязательны. GET и mutating
интеграции не запускать: схема и чтение не меняются. Сохранить доказательства для Codex,
остановить все команды и записи, новый RESULT и scripted wait.
