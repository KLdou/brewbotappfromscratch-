# APP-MES-08C-BOIL · Выбор фактического шага кипячения

База 50fb8b27a199336a05c7f75eb414310687abfa4a, feat/application, первичная рабочая копия.
[План 8C §2](2026-12-15-brew-actual-results.md),
[решения 15 и 21 декабря](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[схема](../../architecture/schema/modules/06-brewing.md),
[доверенное подтверждение 8B](../../agent-tools/measurements/selection-and-corrections.md),
[договор калькулятора](2026-12-18-brew-actual-results-calculation.md),
AGENTS.md, GEMINI.md, collaboration и политика целевых интеграций.
Исполнитель Antigravity, без коммита.

Цель: владелец указывает один фактический шаг для определения интервала варки хмеля.
Явная команда в Application + атомарная запись в Infrastructure, регистрация и
карточка будущего инструмента. Не угадывать кипячение по названию, положению или плану.
Ничего не запускать и не завершать выбором шага. Участвующие порции и IBU не определяются
этой командой. Как в выборе замеров, очищать CurrentCalculationId; вызов StageAsync будет
подключён вместе с остальными триггерами 8C §3 до публикации итогов. Не выдавать новый
расчёт, не менять результат или ссылки прошлых расчётов.

## 1. Разрешённые файлы

Под server/src/BrewBotApp.Application/BrewSessions/:
- Commands/IBrewSessionBoilStepCommands.cs, Commands/BrewSessionBoilStepCommands.cs,
  Commands/BrewSessionBoilStepHash.cs, BrewSessionBoilStepValidation.cs,
  IBrewSessionBoilStepWriteRepository.cs, IBrewSessionBoilStepConfirmationContext.cs,
  UnavailableBrewSessionBoilStepConfirmationContext.cs, BrewSessionBoilStepConfirmation.cs;
- Models/Commands/ChangeBrewSessionBoilStepCommand.cs, Models/Commands/PreparedChangeBrewSessionBoilStep.cs;
- Models/Results/BrewSessionBoilStepSnapshot.cs, Models/Results/BrewSessionBoilStepPreview.cs,
  Models/Results/BrewSessionBoilStepResult.cs.

Под server/src/BrewBotApp.Infrastructure/:
- DependencyInjection.cs, Repositories/BrewSessionBoilStepWriteRepository.cs,
  Repositories/BrewSessionBoilStepWriteRepository.Confirmation.cs,
  Repositories/BrewSessionBoilStepWriteRepository.Projections.cs,
  Repositories/BrewSessionBoilStepWriteRepository.Replay.cs,
  Repositories/BrewSessionBoilStepAuditSnapshots.cs.

Тесты и документы:
- server/tests/BrewBotApp.Application.Tests/BrewSessions/:
  BrewSessionBoilStepCommandsTests.cs, BrewSessionBoilStepHashTests.cs;
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
  BrewSessionBoilStepWriteTests.cs, BrewSessionBoilStepConfirmationTests.cs,
  BrewSessionBoilStepReplayTests.cs, BrewSessionBoilStepSqlTests.cs,
  BrewSessionBoilStepTransactionTests.cs, BrewSessionBoilStepRegistrationTests.cs,
  BrewSessionBoilStepTestData.cs, BrewSessionBoilStepTestSession.cs;
- docs/agent-tools/README.md и docs/agent-tools/sessions/boil-step.md;
- docs/superpowers/reports/2026-12-21-brew-actual-results-boil-antigravity.md, временные данные .artifacts/APP-MES-08C-BOIL/.

Не менять старые команды, тесты, хеши, схему, GET, клиент, БД, инструменты, UoW, API и
планы. Не вводить второй контекст, новые пакеты или свою систему авторизации.
Если требуется дополнительный путь, оформить остановленный отчёт с обоснованием.

## 2. Наблюдаемый контракт

- IBrewSessionBoilStepCommands.ChangeBoilStepAsync → CommandResult<BrewSessionBoilStepResult>.
  Как 8B: отмена, ICommandAccessService.CheckMutationAccess до разбора и replay; UserId
  только из доверенного контекста. Переиспользовать BrewSessionValidation.TryValidateIdempotencyKey
  (trim, 1..256 байтов UTF-8, без NUL). Вход: IdempotencyKey, BrewSessionId, положительная
  ExpectedSessionConcurrencyVersion (long), Action (trim, ordinal ignore case → Set или Clear),
  StepId, положительная ExpectedStepConcurrencyVersion (long), nullable ConfirmedPreviewHash
  (если задан: trim, ровно 64 символа [0-9a-f]). ID не пустые. Иначе InvalidRequest на поле.
  Не принимать статус, время, произвольное согласие или готовые результаты от клиента.
- Set указывает цель. Первый выбор — сразу, с присланным хешем Conflict(ConfirmedPreviewHash).
  Set уже выбранного или Clear без выбора/не того ID — Conflict(StepId). Clear указывает
  снимаемый шаг с его фактической версией. Замена и снятие — сначала preview,
  затем только с проверенным согласием. Предыдущий шаг при замене тоже входит в preview.
- Чужая/отсутствующая сессия либо цель вне своей сессии → NotFound(BrewSessionId/StepId)
  без раскрытия. Сессия Brewing/Fermenting/Packaging/Completed доступна; Cancelled или
  архив → Conflict(BrewSessionId). Несовпадение версий → Conflict на соответствующем
  Expected...ConcurrencyVersion, также при long.MaxValue сессии: нельзя продвинуть.
  Для шага только сравнение, он не продвигается. Не путать версии с RevisionNumber.
- Только Timed в Pending, Active, Completed для нового выбора. Другой вид либо
  Skipped/Cancelled → Conflict(StepId). Ранее выбранный Timed, ставший Skipped/Cancelled,
  можно снять или заменить с подтверждением, не «исправлять» его статус.
  Проверить UserId, BrewSessionId, BrewPlanId, PlanRevisionId и у прежнего, и у нового.
  Проверяется замороженная ревизия варки, не сегодняшняя ревизия плана. Висячая/чужая
  текущая ссылка, не-Timed в текущей ссылке, иная привязка плана при совпадающей варке,
  неверные данные → InvalidData(BoilStepId) без записи. Проверить версии >0, известные
  статусы, непустые имена и ID, фактические даты точностью 1 мкс, конец не раньше начала.
  Неполные или равные границы не дают IBU, но сами по себе не запрещают выбор.
- В ответе BrewSessionId, SessionConcurrencyVersion, Action, StepId, PreviousSelection,
  CurrentSelection, Committed, WasReplayed, nullable OperationId, CommittedAt, Preview.
  Снимок: StepId, ConcurrencyVersion, Kind, NameSnapshot, Status, ActualStartAt/ActualEndAt
  (nullable UTC). Preview — текущий выбор и предлагаемый (null при снятии), текущий
  CurrentCalculationId, последствия, IssuedAtUtc, ExpiresAtUtc, PreviewHash. В ответе
  на preview не выдавать предложенный выбор за текущий; Committed/WasReplayed=false,
  версия прежняя, нет ID операции/времени commit. После commit — снимки до/после,
  новая версия, Preview=null. Не раскрывать служебные поля доверенного провайдера.

## 3. Подтверждение, запись, replay

- Использовать существующий BrewSessionRequestHashWriter. Request: строка
  brew-session-boil-step-change:v1, GUID сессии, Int64 её ожидаемой версии, строка Action,
  GUID шага, Int64 его ожидаемой версии, WriteNullableString(ConfirmedPreviewHash).
  Без ключа идемпотентности. Для GUID 00000000-0000-0000-0000-000000000001, версии 7,
  Set, GUID 00000000-0000-0000-0000-000000000002, версии 3, null — независимо получено
  140 байт, SHA-256 21f93d4b011c29512d940dd9428de4a3b4430285d26a5b17ffc70a1c193e281a
  (PowerShell, Int32 длина UTF-8, big endian, D lower, null = байт 0).
- Preview: отдельный префикс brew-session-boil-step-preview:v1. Однозначно связать
  владельца, ключ, все поля намерения кроме ConfirmedPreviewHash, версию сессии,
  план/ревизию, оба полных снимка с явным null, CurrentCalculationId, стабильные коды
  последствий с количеством/порядком, выпуск и истечение UTC. Предупредить о смене
  фактического интервала, влиянии на порции и Tinseth IBU, отсутствии IBU при снятии
  либо без достоверного интервала, потере актуальности текущего результата при сохранении
  истории. Не обещать автоматический пересчёт на этом этапе.
- Отдельный scoped IBrewSessionBoilStepConfirmationContext.Current; по умолчанию недоступен
  (TryAddScoped), не выдавать StepId за MeasurementId. Правила как в 8B: доверенные
  UserId, OperationKind=BrewSessionBoilStepChange, IdempotencyKey, BrewSessionId, StepId,
  PreviewHash, IssuedAtUtc, ExpiresAtUtc, ConfirmedAtUtc и ровно один из SourceMessageId
  либо CallbackDigest (копия ровно 32 байт). Сообщение проверить по owner+id, Role=User,
  Kind=Text/VoiceTranscript и сессии null либо этой же. Нет доверия / иной владелец /
  неверный источник → PermissionDenied(ConfirmedPreviewHash). Иное намерение, подмена,
  просроченный или изменившийся preview → Conflict(ConfirmedPreviewHash). Время сервера
  TimeProvider UTC с усечением до микросекунды читать ПОСЛЕ асинхронной проверки фактов
  и источника, проверить границы без переполнения, точность свидетельства 1 мкс,
  issued <= confirmed <= now < expires = issued + 30 минут. Хеш пересчитать для этих
  границ по заново полученным данным. Не путать ConfirmedAt и время записи. Не хранить
  callback в аудите, событиях или логах.
- Один scoped UoW и DbContext, запрет чужих pending changes до транзакции, отмена.
  Порядок InventoryWriteLocks.AcquireIdempotencyLockAsync → lookup владельца/ключа →
  только для новой записи или preview BrewSessionWriteLocks.AcquireOwnerSessionLockAsync.
  Обновляемая сессия загружается свежей, не из устаревшего Unchanged tracker.
  AsNoTracking проекция шагов по owner/session/IDs пакетно (без заметок/плана/расписания);
  не грузить дерево или всё содержимое записей ради проверки. Проверить обе привязки.
  Переиспользовать применимые helpers без изменения 8A/8B. Никакого ChangeTracker.Clear.
- Preview, replay и отказ до изменений — RollbackCleanAsync без flush/commit. Запись:
  BrewSessionRow.BoilStepId, CurrentCalculationId=null и UpdatedAt, обеспечить одно
  продвижение версии сессии даже при совпавшем времени. Не менять шаг или его версию,
  состояние сессии, план, график, замеры, расходы и склад. Один committed DomainOperation
  с TargetSessionId и полями подтверждения только там, где они нужны, один BrewEvent
  BoilStepSelectionChanged (StepId действия, CreatedAt/OccurredAt = now, не время кипячения),
  один DomainAudit BrewSession с ID сессии, Action=BrewSessionBoilStepChange.
  Атомарный commit. Обработка DbUpdateConcurrencyException и только конкретного
  uq_domain_operation_idempotency по образцу 8B; откат также при отмене, несвязанные
  ошибки не скрывать. Зарегистрировать команды и репозиторий в DependencyInjection.
- Аудит schemaVersion 1 хранит исходный результат и связанные факты: точные снимки,
  версия сессии, намерение, время, данные для восстановления хеша подтверждения без
  digest. При повторе только факты владельца из сохранённых operation и audit, никаких
  текущих шагов, настроек, сессии и провайдера, даже если шаг уже изменён, сессия
  отменена или согласие истекло. Иное намерение/незавершённый ключ → Conflict(IdempotencyKey).
  Проверить статус, вид, request hash, TargetSessionId, идентичность, уникальность аудита,
  дату, версию +1 без переполнения, допустимость и соответствие снимков Set/Clear,
  обязательные и nullable-поля, для замены и снятия проверять сохранённое свидетельство
  (включая связь preview с обоими снимками) без выборки байтов digest. Первому выбору
  соответствует пустое свидетельство. Повреждение → InvalidData(IdempotencyKey), не
  реконструировать историю из текущих границ. При успехе тот же результат с WasReplayed=true.
  Освобождать материализованные JsonDocument, в том числе на ошибках.
- Карточка brew_session_change_boil_step со ссылкой из каталога, схемой входа/выхода,
  правами, ошибками и точными примерами, единицами, nullable, границами подтверждения,
  повтором и отложенными частями. Версии шагов доступны через get_progress. Не объявлять
  готовыми API/адаптер, выдачу текущего выбора в GET или автоматический расчёт.

## Обязательные сценарии

- Короткие тесты, параметризация и общие fixtures. Реальные обработчик, репозиторий,
  hash, audit и SQL builders, не копия алгоритма в тестах. Минимальный scaffold для
  компиляции, поведенческий RED (например допустимые Set/Clear не выполняются, контрольный
  request hash неверен), не засчитывать отсутствующие типы/NotImplemented.
- Доступ и отмена до проверки/replay, viewer, поля и границы нормализации (включая
  многобайтный ключ), контрольный вектор и отличие каждого значимого поля preview.
  ID чужого владельца/сессии, сломанные привязки и версии, конкуренция, архив,
  Completed/Cancelled. Timed до старта, во время и после завершения, одинаковые имена,
  неполные/равные границы, инверсия, неподходящие Kind и Status, смена ранее пропущенного.
- Выбор A, A → B, снятие B: каждое состояние, повторные preview в одном scope, stale tracker,
  тот же хеш без согласия, оба источника и нарушения, изменение прежнего шага/границы/версии,
  истечение именно при чтении сообщения, отказ на правой границе, commit до неё.
  Проверить исходный повтор после смены выбора и времени, подмену снимка/свидетельства,
  неизвестную версию, пропуск и дубликат аудита, иной hash. Включить режим пустой ссылки.
- Проверить атомарность, точный состав записей и неизменность соседних данных,
  dirty guard, отмену, сбой commit, уникальность и clean replay/preview через
  EfUnitOfWork с инструментированной сессией. Npgsql ToQueryString для фактических
  запросов: WHERE/составные ключи, минимальные проекции, отсутствие N+1 и утечки
  данных сообщения. Проверить DI, срок жизни и fail-closed default.

## 4. Проверки и отчёт

До реализации поведенческий RED, после GREEN для тех же случаев; компиляция, NotImplemented
и отказ конфигурации не RED. Сохранять логи, TRX и exit code каждого процесса до анализа
в отдельном каталоге задания. К тестам добавлять --logger и --results-directory перед --,
отдельные имена каждого этапа. Например, для RED --logger "trx;LogFileName=red.trx"
--results-directory .artifacts/APP-MES-08C-BOIL; для GREEN и финальных проектов
соответственно green.trx, infra.trx, app.trx.
Для целевых Application использовать red-app.trx и green-app.trx. Сверить число
тестов, отсутствие пропусков и код каждого процесса. Вывод по AGENTS.md. Все команды из корня.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewSessionBoilStep" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewSessionBoilStep" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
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
В отчёте перечислить пути, точные команды включая фильтры и параметры, результаты, ограничения, границы исторической совместимости
и результаты тестирования без сервера. Удалить лишние временные файлы, сохранить свидетельства
до приёмки. Остановить все команды и записи, вернуть краткий статус, Task ID, абсолютный путь к отчёту и подтверждение остановки всех команд и записей. Не изменять .agent-exchange/mailbox.json и не делать git commit/push.
