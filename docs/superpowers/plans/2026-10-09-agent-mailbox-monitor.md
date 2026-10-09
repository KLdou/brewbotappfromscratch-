# Agent mailbox monitor implementation plan

**Goal:** Оба активных IDE-агента ждут mailbox обычным скриптом с опросом раз в 10 секунд.

**Authorization:** Пользователь одобрил этот подход и явно поручил Codex написать скрипты и
исправить формулировки параллельно текущей работе Gemini. Файлы реализации INF-01 и live
mailbox/session/lock не входят в эту работу. Выбор исполнителя INF-01 не меняется.

**Architecture:** Один PowerShell 5.1 script для Codex/Gemini, без LLM/CLI/API/SQL.
Скрипт читает control files и пишет только собственный уникальный heartbeat. Возвращает
одну JSON-запись через stdout в активный tool call; агент затем сам проверяет/claim событие.
Один запуск ограничен 50 секундами, его ожидают короткими host waits и повторяют после TIMEOUT.
Это не daemon и не механизм запуска завершённой IDE-сессии.

**Files:** `scripts/wait-agent-mailbox.ps1`, `scripts/tests/test_wait_agent_mailbox.py`,
`docs/agent-file-protocol.md`, `docs/agent-collaboration.md`, `AGENTS.md`, `GEMINI.md`.
В основном checkout синхронизируются только эти protocol documents и monitor/test scripts;
никакие domain/source/build/DB файлы не читаются и не меняются.

**Interface:** `-Worktree <absolute root> -SessionId <id> -Role Codex -TaskId <exact task>
-AfterSequence <publication sequence>` либо `-Role Gemini -PreviousTaskId <last task>`.
`-PollIntervalSeconds 10` default; `-TimeoutSeconds 50` default, range 1..50.
Exit codes: 0 matching RESULT/READY, 2 TIMEOUT, 3 STOP, 4 PAUSED/BLOCKED/DONE, 1 ERROR.
TIMEOUT требует повторного ожидания, а не завершения рабочего цикла.

- [x] Сначала тестировать реальные отдельные PowerShell processes на synthetic control roots
  внутри ignored `.artifacts/agent-mailbox-tests/`; увидеть RED при отсутствии скрипта.
- [x] Проверить delayed RESULT, новый READY, exact task/session/worktree/sequence/recipient,
  stopped/result path, malformed JSON, STOP priority, terminal states, heartbeat и неизменность mailbox.
- [x] Написать monitor с immediate first check, bounded sleeps до timeout, retry одного
  malformed read, проверкой свежести/identity и без захвата writer.lock.
- [x] Исправить READY claim before edits; stopped report before RESULT even for incomplete/blocked.
  Единый полный контракт в file protocol, короткие ссылки в остальных трёх документах.
- [x] Запустить независимые smoke cases параллельно с actual available logical CPU count,
  record elapsed; PowerShell AST, относительные links и `git diff --check`. .NET/PG gates не нужны.
- [x] Проверить только собственный diff; не принимать/коммитить частичный INF-01. При RUNNING
  HEAD и live mailbox не менялись. Task writer остановлен (RESULT sequence 7), Codex отдельно
  claim REVIEWING sequence 8. Все gates выполнены; отдельный protocol commit/hash записывается
  в mailbox review после коммита, до следующей передачи.

**Heartbeat:** `.agent-exchange/watchers/<role>-<pid>-<unique id>.json`, atomic replacement
собственного файла. Содержит session/task expectation, PID, timestamps, poll/deadline, last observed
state/sequence, active flag and final event. Stale heartbeat не разрешает удаление lock,
переназначение задач или перехват исходников. Watcher не читает task source/отчёты/secrets.

**Limitations:** Максимальная задержка обнаружения обычного события — poll interval плюс I/O
и планирование. STOP обнаруживается на следующем опросе. Actual thread wake/resume зависит
от active IDE tool continuation; скрипт не запускает агента и не обещает нулевые model tokens.
