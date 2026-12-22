# ER-R1-NOFLUSH · приёмка Codex 23.12.2026
[План](../plans/2026-12-23-replay-no-flush.md) · [Реализация](2026-12-23-replay-no-flush-antigravity.md)
База 17df854, RESULT #407 stopped, REVIEWING #408. Отдельно принят документальный 09c6451.

Сверил 1b01f23 и базу: InventoryWaste, Account и Equipment использовали CommitAsync на
успешном повторе, списание также на нехватке и запросе подтверждения. SaveCoreAsync
вызывает flush общей сессии. В 12 репозиториях проверены все 33 точечные замены:
31 повтор и два предварительных исхода. Настоящие commit, проверки hash и владельца,
SQL и отказы не изменены. RollbackCleanCoreAsync при pending changes вызывает отказ,
rollback и блокирует UoW, не очищая tracker. Проверки повторов учитывают счётчики
отдельно от предыдущих записей; receipt содержит отрицательные случаи. Фикстуры
используют подавление команд блокировок, не доказывают запись в живой PostgreSQL.

- Antigravity RED ReplayUnitOfWorkNonPoisoningTests: 0/14/0, 26,87 с, exit 1.
  TRX: 8 лишних flush и 6 отсутствующих отказов. Тестовая session считает flush, не сохраняет в БД.
- Antigravity GREEN ReplayUnitOfWorkNonPoisoningTests: 14/0/0, 8,72 с, exit 0.
- Codex Infrastructure Release: PASS 2942/0/0, 166,90 с, exit 0 (включая все 14).
- 16 CPU, команды по плану, MaxCpuCount=0, MaxParallelThreads=0. Восстановление 0,64 с,
  format style 31,07 с, CSharpier 1,16 с, check-code-style 42,04 с, build Release -m 4,72 с
  (0 предупреждений, 0 ошибок), exit 0. git diff --check чисто.
- Только Infrastructure; запросы чтения и схема без изменений. GET не выбран,
  мутирующие интеграционные проверки не запускались. Удаление er-r1-noflush и er-r1-codex
  из .artifacts заблокировано политикой среды до выполнения. 22 файла остались вне Git.
