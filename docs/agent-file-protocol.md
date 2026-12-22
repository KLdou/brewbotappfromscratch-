# Файловый обмен существующих Codex и Antigravity/Gemini IDE-сессий

Применяется вместе с [политикой сотрудничества](agent-collaboration.md),
[AGENTS.md](../AGENTS.md) и [GEMINI.md](../GEMINI.md). Адаптирован из протокола старого
BrewBotApp; старые mailbox, task IDs, retry state и миграционные контракты не переносятся.

## Область и включение

Рабочий корень: `D:\Projects\brewbotappfromscratch`, обычная feature-ветка в основной папке.
По [решению 2026-10-11](decisions/2026-10-11-primary-checkout-workflow.md) linked worktree
не создаются без нового явного запроса пользователя. Поле `worktree` и аргумент `-Worktree`
означают согласованный корень checkout, включая основную папку; их названия не требуют linked
worktree. Все transport files находятся именно здесь. Никогда не использовать mailbox старого проекта.

Файловый режим требует явного включения пользователем в обеих существующих IDE-сессиях
и выбора Antigravity для рабочей сессии. Codex не может включить/разбудить чужой IDE turn записью файла.
Используются одна сессия Codex и одна сессия Gemini; agent CLI/API/UI automation/launchers запрещены.

Пути относительно согласованного корня:

| Путь | Назначение |
| --- | --- |
| `.agent-exchange/session.json` | Явный выбор и ID рабочей сессии из общей политики; меняет только Codex |
| `.agent-exchange/mailbox.json` | Текущая задача/результат, UTF-8 JSON |
| `.agent-exchange/STOP` | Существование означает остановку |
| `.agent-exchange/writer.lock` | Короткий exclusive lock для атомарной записи управления |
| `.agent-exchange/watchers/*.json` | Уникальные heartbeat records monitor; не право владения исходниками |
| `docs/superpowers/plans/` | Планы Codex |
| `docs/superpowers/reports/` | Полные отчёты; raw evidence отдельно в ignored `.artifacts/` |

`.agent-exchange/` уже исключён из Git. Документирование не создаёт живой mailbox.
Если mailbox отсутствует, Codex создаёт его только при активации и наличии подготовленной
разрешённой задачи. До этого Gemini ждёт; отсутствие файла не разрешает выбирать задачу самому.

## Запись mailbox

| Поле | Правило |
| --- | --- |
| `protocol_version` | 1; неизвестная версия требует решения пользователя |
| `sequence` | Целое, +1 при каждой опубликованной смене состояния; initial READY = 1 |
| `task_id` | Уникальный ID; correction имеет новый ID, принятые ID не повторяются |
| `state` | READY / RUNNING / RESULT / REVIEWING / BLOCKED / PAUSED / DONE |
| `sender`, `recipient` | Codex / Gemini / User; получатель определяет следующего участника |
| `worktree` | Точный согласованный абсолютный путь нового проекта |
| `plan_path`, `task`, `report_path` | Абсолютные пути текущего плана/отчёта и точный шаг |
| `prompt` | Полное ограниченное назначение; сохраняется до завершения приёмки |
| `result` | Null до передачи; затем outcome, message, report_path, commands_stopped |
| `review` | Null либо evidence/причины Codex, acceptance и commit hash после коммита |
| `resume_state` | Null либо предшествующая фаза при PAUSED/BLOCKED |
| `reason` | Null либо сохранённая причина паузы/блокера |
| `correction_round` | 0 для initial, затем 1..3 для одной семьи задачи |
| `poll_interval_seconds` | 10 для новых назначений; интервал чтения файлов, не запуск модели |
| `updated_at_utc` | Фактическое UTC-время последней публикации, ISO 8601 |

Для result: `outcome` = completed/incomplete/blocked; `commands_stopped` = true только
после фактической остановки всех task commands/writes. `report_path` точно совпадает
с назначенным. Отчёт описывает неполный результат честно; RESULT не означает acceptance.
Запрещены credentials, connection strings и tokens.

Проверять JSON, версию, точный worktree, task ID, sequence, state, получателя и обязательные
поля перед действием. При повреждении один раз повторить чтение после короткого ожидания;
затем сообщить проблему без перезаписи. Не лечить неизвестное состояние сбросом READY.
Свежая задача требует подтверждённого для текущей рабочей сессии выбора `antigravity/file`;
уже начатая RUNNING задача сохраняет прежнего писателя до остановки/сверки по общей политике.

## Состояния и единственный писатель

| Состояние | Действие | Следующее состояние |
| --- | --- | --- |
| READY, Gemini | Под lock claim точного ID/sequence до первого редактирования | RUNNING, Gemini |
| RUNNING, Gemini | Исполнить задачу, сохранить отчёт, остановить все task commands/writes | RESULT, Codex |
| RESULT, Codex | Claim свежего результата до чтения diff/report | REVIEWING, Codex |
| REVIEWING, Codex | Независимая приёмка, gates, очистка и commit | Сразу подготовить и опубликовать READY следующей задачи текущего направления |
| REVIEWING, Codex | Существенное отклонение: evidence в отчёт/план, один follow-up, round +1 | READY correction с новым ID |
| REVIEWING, Codex | Разрешённый объём текущего направления исчерпан | DONE |
| RUNNING/REVIEWING | Настоящий blocker/решение: остановить команды, сохранить reason/resume_state | BLOCKED, User |
| Любое | STOP или пользовательская остановка: безопасно остановить команды, сохранить прогресс | PAUSED, User |
| PAUSED/BLOCKED/DONE | Только явное возобновление/решение/новый объём пользователя | Сохранённая допустимая фаза |

Во время RUNNING только Gemini пишет файлы задачи. Codex следит за её состоянием только
по transport/control files. Пока работает монитор, Codex готовит черновик следующего плана
по принятым коммитам согласно [правилам совместной работы](agent-collaboration.md).
Заранее записать раздельные пути и владельцев. Хранить черновик в ignored `.artifacts/`.
Черновик не публикуется в mailbox и не даёт права начать следующую реализацию.
При RESULT/REVIEWING Gemini не пишет реализацию; только Codex проверяет/исправляет её.
Lock защищает публикацию mailbox, состояние определяет длительное владение исходниками.
Во время READY Gemini ещё не имеет права редактировать до успешного claim.
`READY → RUNNING` выполняется до первого изменения файлов задачи, а не после её выполнения.
Перед `RUNNING → RESULT` обязательны полный отчёт и остановка всех task commands/writes.
Неуспешные gates не запрещают RESULT: записать `incomplete/blocked`, unmet criteria и cleanup
failures; не выдавать их за completed. Это позволяет Codex принять решение по фактам.
Явно порученная пользователем параллельная работа Codex над отдельными tooling/documents
не меняет владение файлами текущей задачи. До остановки Gemini не менять HEAD/live assignment
и не запускать build/review его частичной реализации.

Correction сохраняет review и прежнее evidence в отчёте/плане, очищает result, увеличивает round.
Перед round 4 остановиться и запросить решение пользователя. Новый принятый task family
начинается с 0. Не переносить старый round 3 из протокола миграции другого проекта.

Codex коммитит только в REVIEWING после gates, до следующего READY. Stage только проверенные
файлы, исключив transport/секреты/временное evidence. После приёмки Codex фиксирует hash и scope
в отчёте приёмки или сохраняет принятую запись в архиве обмена под writer.lock. Codex сразу
сверяет подготовленный план с принятым коммитом и проверяет ExternalReview по [политике автопродолжения](agent-collaboration.md#автоматический-переход-к-следующей-задаче),
пока mailbox остаётся в REVIEWING, а монитор Gemini продолжает ждать. Даже если назначения
заранее не было, Codex выбирает и готовит следующий ограниченный шаг текущего направления.
Затем публикует READY с новым task ID и очередным sequence в той же сессии и продолжает
scripted wait. Дополнительная команда пользователя и промежуточный DONE между задачами не нужны.
Gemini никогда не коммитит. После явной окончательной приёмки фичи
пользователем Codex может вмержить её проверенные изменения в основную ветку (`main`, «мастер»)
без отдельного разрешения на merge; непринятая работа в merge не включается.
Push/publication отдельно разрешает пользователь.

## Атомарная публикация

1. Проверить STOP перед claim, изменением task files и публикацией. При STOP разрешена только
   безопасная остановка и фиксация PAUSED; не публиковать новое назначение или success вместо паузы.
2. Создать writer.lock через exclusive create (`FileMode.CreateNew`). При наличии ждать,
   не удаляя чужой lock. Записать владельца/сессию для диагностики, без секретов.
3. Под lock повторно прочитать запись и сравнить ожидаемые ID/state/sequence, проверить STOP.
   Несовпадение отменяет публикацию. Перед первым mailbox creation проверить его отсутствие
   и корректность session.json. Не сбрасывать существующий mailbox.
4. Записать полный JSON в собственный уникальный temp file в той же папке. Для существующего
   mailbox использовать `System.IO.File.Replace`; в Windows PowerShell передать уникальный
   backup path в этой папке, а не `$null`, который может стать пустой строкой. Для initial
   creation — atomic move собственного temp в ещё отсутствующий target, без overwrite.
   Увеличить sequence и записать фактическое UTC-время.
5. В finally удалить только собственные temp/backup и собственный lock. Никогда не truncate
   mailbox на месте. Lock не удерживается всё время исполнения или ожидания.
6. Lock после сбоя сообщить пользователю. Удаление разрешено только после подтверждения,
   что прежние сессии завершились; возраст lock не доказывает этого.

## Ожидание, STOP и восстановление

### Scripted wait

После публикации READY (Codex) или RESULT (Gemini) активный агент запускает общий
[scripts/wait-agent-mailbox.ps1](../scripts/wait-agent-mailbox.ps1). Опрос выполняет обычный
PowerShell 5.1+ process: первый сразу, последующие по умолчанию раз в **10 секунд**. Отдельный
LLM watcher не нужен. Скрипт не вызывает модели/SQL/CLI агентов и не читает task source,
отчёты или credentials. Он не меняет mailbox/session, не берёт writer.lock и не делает claim.

Примеры вызова из согласованного worktree; переменные session/task/sequence берутся из
**собственной успешной публикации**, а не из нового чтения уже изменившегося mailbox:

```powershell
# Codex: exact task just published READY.
powershell -NoProfile -NonInteractive -File scripts/wait-agent-mailbox.ps1 `
    -Worktree $worktree -SessionId $sessionId -Role Codex `
    -TaskId $taskId -AfterSequence $publishedSequence

# Gemini: wait for a different task ID after its own RESULT.
powershell -NoProfile -NonInteractive -File scripts/wait-agent-mailbox.ps1 `
    -Worktree $worktree -SessionId $sessionId -Role Gemini `
    -PreviousTaskId $taskId -AfterSequence $publishedSequence
```

Сохранять identity/task ожидания между TIMEOUT окнами. Начальный AfterSequence — собственная
publication sequence; после TIMEOUT можно поднять его до возвращённого observed sequence,
не уменьшая и не заменяя новым чтением mailbox. Скрипт проверяет session version/ID/executor/
transport, protocol version, абсолютный worktree, монотонный sequence, task ID и роли.
Codex получает только свежий RESULT своей задачи с valid outcome, `commands_stopped=true`
и совпадающим report path. Gemini получает свежий READY другого task ID в той же сессии.
Повреждённый JSON перечитывается один раз, затем ERROR; содержимое ошибки/control не печатается.
В stdout одна JSON-запись с metadata; prompt/result message не копируются.

| Exit | Event | Действие основного агента |
| --- | --- | --- |
| 0 | RESULT / READY | Повторно проверить свежий control под lock и claim REVIEWING / RUNNING; событие само не приёмка |
| 2 | TIMEOUT | Немедленно повторить monitor с теми же ожиданиями; не завершать рабочий цикл |
| 3 | STOP | Безопасно остановить свою работу и действовать по процедуре PAUSED |
| 4 | PAUSED / BLOCKED / DONE | Сохранить состояние; не выбирать следующую задачу автоматически |
| 1 | ERROR | Сообщить ограничение/ошибку; не сбрасывать mailbox и не переключать исполнителя |

Один запуск ограничен `-TimeoutSeconds 3600` (default: один час, range 1..3600). Это срок
ожидания события внутри одного процесса, а не период опроса или обязательная задержка ответа.
`-PollIntervalSeconds 10`
можно явно переопределить, но пользовательский выбор сейчас 10. Legacy `poll_interval_seconds=180`
в уже RUNNING assignment не меняет этот выбор; поле обновляется при следующей разрешённой публикации.
Не изменять активное задание только ради интервала. Следующее событие/STOP обнаруживается на
очередном опросе: задержка обычно до 10 секунд плюс I/O и планирование, а не «немедленно».

Каждый запуск пишет atomic heartbeat только в собственный уникальный
`.agent-exchange/watchers/<role>-<pid>-<watch-id>.json`: ожидания, PID, timestamps, observed
state/sequence, interval/deadline, active flag и terminal event. `active=false` означает, что
этот запуск завершён; при TIMEOUT основной агент запускает следующий. Stale heartbeat сам
по себе не доказывает остановку исполнителя и не разрешает удалять lock или перехватывать задачу.

Использовать доступный IDE shell tool с yield/session handle; возвращённый JSON доставляется
в активный tool call основного агента. Не ограничивать `yield_time_ms` искусственно 55–60
секундами: для `exec`/`wait` в Codex передавать `yield_time_ms: 600000` (10 минут, либо
максимум, поддерживаемый хостом) и крутить 30-секундные `tools.write_stdin` внутри JS-цикла
`exec` (V8), чтобы один процесс `scripts/wait-agent-mailbox.ps1` не дробился на десятки
пустых API-пробуждений. Сам опрос не требует model calls, но каждое tool continuation/status
пробуждение расходует токены всего контекста.

**Экономия квоты при ожидании (Codex):**
- **Автономный режим (длинный `wait`):** запускать один `scripts/wait-agent-mailbox.ps1` с
  `yield_time_ms: 600000` (10 минут), **без** промежуточных `exec`-проверок между
  `wait`-циклами. Если контекст перед ожиданием >50k (или если хост принудительно режет
  `yield_time_ms` до ~60с) — предварительно выполнить `/compact` либо делегировать ожидание
  минимальному субагенту с пустым контекстом (`wait_agent`).
- **Максимальная экономия (0 токенов на ожидание):** если автономное ожидание не требуется,
  после публикации `READY` (и подготовки черновика следующего плана) Codex завершает свой turn
  без запуска `wait`, а `RESULT` отслеживается внешним запуском `scripts/wait-agent-mailbox.ps1`
  в терминале пользователя.

Один агент не запускает перекрывающиеся
monitor processes; после прерывания сначала сверить собственный process/session handle.

Это механизм ожидания **активного** IDE turn, не daemon и не запуск завершённой модели.
Если host завершил ход, инструменты недоступны или IDE требует continuation, явно сообщить
остановку мониторинга и сохранить mailbox. Пробуждение после завершения требует отдельно
поддерживаемого и проверенного механизма среды; запись файла сама его не гарантирует.
Не завершать активный рабочий цикл только из-за TIMEOUT или передачи следующего шага.

STOP не удалять без явного resume. Публикующий PAUSED/BLOCKED сохраняет предыдущую фазу
в resume_state и reason. Если пауза/блокер уже сохранены, не затирать их повторной паузой.
На stop запрос Codex не захватывает исходники у работающего Gemini: ждёт подтверждённой
остановки; до этого запрещены review/edit/переназначение.

При restart сначала проверить STOP, session и mailbox, затем:

- READY: Gemini claim только с подтверждённым выбором текущей рабочей сессии; Codex ждёт.
- RUNNING: Codex ждёт, Gemini продолжает тот же task ID после подтверждения завершения
  предыдущей Gemini-сессии; сверяет сохранённые шаги без повторного исполнения вслепую.
- RESULT: Codex claim/review, Gemini ждёт.
- REVIEWING: Codex продолжает ту же проверку после подтверждения завершения прежней
  Codex-сессии, Gemini ждёт.
- PAUSED/BLOCKED: сохранить причину, ждать явного resume и решения blocker.
- DONE: серия завершена. При новом разрешённом объёме Codex публикует свежий READY с новым
  task ID и следующим sequence. Если Gemini уже завершил IDE turn, нужен запуск ожидания в
  существующем чате после публикации READY.

После явного resume Codex под lock восстанавливает resume_state и сохраняет assignment/result;
Gemini ждёт этого восстановления. Если требуется удалить STOP, это отдельно разрешено
командой resume. При смене исполнителя сначала подтвердить остановку старого, сохранить
review/evidence и закончить/приостановить его assignment; только затем новый ID новому исполнителю.

## Команды запуска

В чат Codex, после выбора Antigravity для рабочей сессии:

```text
Включи файловый режим как Codex в D:\Projects\brewbotappfromscratch.
Прочитай AGENTS.md, GEMINI.md, docs/agent-collaboration.md и docs/agent-file-protocol.md.
Используй только .agent-exchange этого проекта, сохрани текущую задачу/статус и выбор рабочей сессии.
При RESULT независимо прими результат и выполни gates; после полной приёмки коммит и hash.
Во время реализации и исправлений готовь следующий план по принятым коммитам, оставляя монитор активным.
После приёмки и коммита сверь план, проверь ExternalReview и сразу передай следующий READY. Не жди команды «продолжай».
Используй DONE, когда разрешённые задачи текущего направления исчерпаны. Correction ограничен тремя раундами.
В ожидании используй общий scripts/wait-agent-mailbox.ps1 по scripted-wait контракту; после TIMEOUT повторяй ожидание.
Merge выполняй только после явной окончательной приёмки фичи пользователем по AGENTS.md.
Не выполняй push без отдельного разрешения. Если ожидание завершилось, сообщи об этом явно.
```

В существующий чат Gemini в Antigravity:

```text
Включи файловый режим как Gemini в D:\Projects\brewbotappfromscratch.
Прочитай AGENTS.md, GEMINI.md, docs/agent-collaboration.md и docs/agent-file-protocol.md.
Используй только .agent-exchange этого проекта, сохрани текущую задачу и статус.
При READY claim ровно назначенную задачу; при RUNNING продолжи её после сверки восстановления.
Выполни только назначенный шаг, все gates и полный отчёт; останови все task commands/writes.
Опубликуй короткий RESULT с абсолютным report path, затем используй scripts/wait-agent-mailbox.ps1 по scripted-wait контракту до свежего READY.
Не коммить, не запускай agent CLI/API. Если IDE не может продолжать ожидание, сообщи явно.
```

Остановить: `Останови файловый режим` в обоих чатах либо создать STOP.
Возобновить в обоих чатах: `Возобнови файловый режим; разрешаю удалить STOP и продолжить
сохранённую задачу`; сохранённый blocker требуется явно разрешить. Удаление STOP само по себе
не является resume. Для другого worktree заменить корень в обеих командах согласованно.

## Проверка настройки

Для документальной настройки проверить пути/ссылки, согласованность state/role/lock/retry,
валидность JSON-примеров и `git diff --check`. Не создавать READY для superseded-плана.
Не запускать приложение/БД/исполнителя ради изменения этой документации. End-to-end файловый
обмен подтверждается отдельно только после реальной передачи и независимой приёмки.
