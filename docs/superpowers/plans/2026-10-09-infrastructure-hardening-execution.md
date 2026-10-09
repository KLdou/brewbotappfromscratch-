# Infrastructure Hardening — Small-Step Execution Plan

> **For agentic workers:** Use superpowers:subagent-driven-development for task-by-task handoff, adapted to the repository's external Antigravity file protocol. Codex owns plans, acceptance and commits. Gemini executes only the single READY assignment; it does not choose the next task or launch agents.

**Goal:** Выполнить исправления Infrastructure небольшими независимо проверяемыми заданиями.

**Architecture:** Сохранить scoped UoW/shared DbContext и принятую физическую схему. Исследовательские задания дают воспроизводимые evidence и отчёт; исправления включают RED/GREEN и релевантные gates. Связанные generator/model/manifest/snapshot изменения остаются одной атомарной правкой.

**Tech Stack:** SDK 10.0.401 / net10.0, EF Core 10.0.12, Npgsql/provider 10.0.3, PostgreSQL 18, VSTest/xUnit, Python.

**Spec:** [Основной план и контракты](2026-10-09-infrastructure-hardening.md), [проверка Sol](../reports/2026-10-09-infrastructure-review-verification.md), [проверка Antigravity](../reports/2026-10-09-antigravity-review-assessment.md).

Статус: **пользователь поручил выполнение через Antigravity/file**. Этот документ задаёт более мелкие handoff units основного плана; его функциональные требования и ограничения не отменяются. Корень всех transport files и изменений: `D:/Projects/brewbotappfromscratch/.worktrees/full-persistence`, ветка `feat/full-persistence`. Основной checkout не является вторым mailbox.

## Global Constraints

- Актуальные `AGENTS.md`, `GEMINI.md`, collaboration/file protocol синхронизированы в worktree перед стартом. Выбор текущей сессии — Antigravity, transport file; прежний Luna session в основном checkout не является разрешением на работу.
- Единственный активный исполнитель; одна задача READY/RUNNING. Claim под exclusive lock до редактирования. После отчёта остановить все task commands/writes, затем RESULT. Во время RUNNING Codex читает только control/transport files. Не начинать следующую строку таблицы самостоятельно.
- После REVIEWING Codex сверяет actual diff/evidence, выполняет затронутые gates и делает focused Conventional Commit, фиксируя hash до нового READY. Для research-only задания коммитятся принятые документы; прототипы/логи остаются ignored. Нельзя коммитить tracked заведомо падающий тест как завершённый deliverable.
- Максимум три correction rounds на task family, не на checkbox. При blocker сохранить evidence, прекратить команды и сообщить; не ослаблять bounds/ownership/physical-schema contracts.
- Подписи public UoW, commit20s/rollback5s/transaction-dispose5s, независимый commit token, unknown-outcome/no-retry policy неизменны. Не включать lazy loading; известные поля через Select, необходимые связи явно. Cleanup fault не маскирует исходную ошибку.
- Frozen initial migration SHA256 `3fa60c15e8f940292292f448a292afdb5b54e4cf8b3d4cf08e1a3db860b44a2f`; шесть runtime FK exceptions/alias и физические ограничения неизменны. Генератор никогда не запускается с `--freeze-initial-migration`.
- Отчёт каждого шага: `docs/superpowers/reports/<execution-date>-infra-<step>-antigravity.md`; raw evidence/prototypes/runner scripts: `.artifacts/infrastructure-hardening/<step>/<run-id>/`. Отчёт содержит точные commands/exits, assertions, CPU/concurrency/elapsed, cleanup, limitations и STOP. Без secrets.
- После финальной правки production/test source один Release solution build с bare `-m`; независимые выбранные test projects параллельно с `--no-build --no-restore --framework net10.0 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Сохранить collection locks. Build и source edits не перекрываются.
- Только существующий owned PostgreSQL harness и `BREWBOT_TEST_ENV_FILE=D:/Projects/brewbotappfromscratch/.env`. Missing/malformed config — ошибка. Cleanup attempts всех подтверждённо owned ресурсов и runner cleanup после прерывания обязательны, без global pool clearing/чужих БД. Это разрешение использовать test harness, не менять production/старые данные.
- Документы/протокол сами не запускают IDE turn. Gemini начинает только после активации пользователем в его чате и успешного claim. Ни CLI/API/UI automation, ни daemon/launcher не добавляются.

## Review Focus

1. INF-01 доказывает реальный SQLSTATE 22012 после успешного flush, пустой tracking state перед commit и чтение результата свежим контекстом; exit 0 прототипа означает воспроизведение дефекта, не успех транзакционного контракта.
2. INF-02/04 разделяют early command, late reader, server cancellation и client/pre-cancellation; observer должен принадлежать контексту без утечки scope.
3. INF-03 отдельно разрешает cleanup active handle после нового observer fault, не разрешая новые writes и не маскируя исходную ошибку.
4. INF-06/07 различают прекращение ожидания и actual completion provider task; 5s deadline нельзя заменить неограниченным join.
5. INF-08/09 выводят unique subset независимо от generated manifest, не создают новые physical UNIQUE/index и сохраняют accepted aliases.

## Очередь из 13 небольших заданий

Каждая строка — отдельный assignment/report/acceptance/commit. Перед передачей Codex фиксирует exact base commit и уточняет source allowlist из указанной семьи; нет blanket permission на всю очередь. Исполнитель не редактирует план/checklist. Статусы меняет Codex после evidence review.

| ID | Deliverable | Scope / проверка | Зависимость | Статус |
| --- | --- | --- | --- | --- |
| INF-01 | Живое воспроизведение false-success commit | Только ignored probe + полный report; production source без изменений; owned PostgreSQL proof и cleanup | baseline | Подготовлен к передаче |
| INF-02 | Проверенный способ наблюдения query faults | Только ignored prototypes + report по Task 1 observation checkpoint; early/late/sync/async/cancellation/client controls, точные доступные EF hooks | INF-01 | Ожидает |
| INF-03 | Минимальный query-fault guard и безопасный disposal | Task 1 runtime allowlist и named regressions: false commit, isolation, active poisoned handle cleanup; gate U | INF-02 и решение Codex по точным internal signatures | Ожидает |
| INF-04 | Доказательства позднего чтения и отмены | Task 1 named late-reader/server-cancel/sync/negative-control tests; исправления только выявленных пробелов observer, gate U | INF-03 | Ожидает |
| INF-05 | Nonthrowing diagnostics | Task 2 helper + три regressions + локальная Trace collection isolation; gate U | INF-04 | Ожидает |
| INF-06 | Cleanup ownership prototype | Task 3 proof-only: ignored delayed-task/provider prototype + report; 5s bounds и DI ownership, без runtime edits | INF-05 | Ожидает |
| INF-07 | Исправление cleanup ownership | Task 3 exact reviewed internal contract + deterministic/unit and owned-provider proof; gate U | INF-06 и доказанное решение Codex | Ожидает |
| INF-08 | Независимая проверка nine cardinalities | Read-only catalog/model diagnostic в ignored evidence + report; exact 9, nullability, order, reduced FK/alias controls | INF-07 либо отдельный выбор Codex при cleanup blocker | Ожидает |
| INF-09 | Generator/model/cardinality correction | Task 4 generator + 9 inverse types/configs + manifest/snapshot/necessary consumer adaptations, independent assertion; gate M с actual catalog | INF-08 | Ожидает |
| INF-10 | Девять fresh-context inverse read proofs | Новый InverseCardinalityRoundTripTests и только нужная fixture/test adaptation; affected round-trip selection + model contract checks | INF-09 | Ожидает |
| INF-11 | Custom TimeProvider fallback | Task 5 small DI change и четыре clock regressions; gate C без PostgreSQL | INF-10 | Ожидает |
| INF-12 | Explicit public migrations history | Task 6 DI option + no-connection history SQL regressions + owned altered-search_path migration proof; gate H | INF-11 | Ожидает |
| INF-13 | Фактический input для Application-boundary design | Только ignored compile/prototype evidence + report вариантов/ограничений; никаких переносов Row, новых ports/CRUD API или business handlers | INF-12 | Ожидает |

INF-09 сохраняет изменения генератора и его outputs вместе: разбивать их на коммиты по одной таблице нельзя без нарушения детерминированности/согласованности модели. INF-10 добавляет отдельные runtime assertions поверх уже согласованной модели; его новый класс не обязателен для INF-09 gate, пока ещё не создан. Архитектуру после INF-13 пишет Codex и представляет пользователю до реализации новой границы.

INF-01/02/06/08/13 — ограниченные evidence deliverables. Их acceptance не объявляет runtime fix завершённым. Если гипотеза не воспроизводится, не подгонять результат: сохранить факты и RESULT incomplete/blocked. Все source исправления имеют RED/GREEN внутри одного bounded task, так что принятый коммит не оставляет solution с новым failing test.

## INF-01 — точное первое назначение

**Goal:** Воспроизвести на закреплённом runtime последовательность successful flush → caught server query error → no pending edits → provider commit returns success while earlier change is rolled back.

**Tracked write allowlist:** только `docs/superpowers/reports/2026-10-09-infra-01-antigravity.md`.
**Ignored write allowlist:** `.artifacts/infrastructure-hardening/infra-01/` и существующий harness ownership/evidence под `.artifacts/owned-test-databases/`, `.artifacts/postgres-cleanup/`.
**Read:** actual UoW/session/context, `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs` (public OwnedPersistenceFixture), `server/tests/BrewBotApp.TestSupport/Postgres/`, model/config of AppUserRow/InventoryItemRow, accepted contracts and runner scripts. Не читать/печатать connection string; использовать loader.

**Interfaces consumed:** `OwnedPersistenceFixture.InitializeAsync()`, `CreateRuntimeContext() -> BrewBotDbContext`, `Lease.RuntimeDataSource`, `DisposeAsync()`; `EfUnitOfWork(BrewBotDbContext, TimeProvider)`, `BeginTransactionAsync`, `GetTable<InventoryItemRow>()`, `SaveChangesAsync`, transaction `CommitAsync`. Fixture — существующая public test utility, её код не менять.

- [ ] Под lock claim свежий mailbox task ID/sequence; проверить session/worktree/STOP. Зафиксировать baseline commit/status, исключить из задачи внешний untracked Antigravity review.
- [ ] Создать ignored .NET console probe под `.artifacts/infrastructure-hardening/infra-01/<run-id>/probe/`, с ProjectReference на существующий PostgreSQL integration test project (Infrastructure/TestSupport зависимости уже закреплены). Не добавлять package versions, tracked project/solution entries или менять helpers. При обнаруженной невозможности безопасно использовать fixture — сообщить, не писать альтернативный ownership framework.
- [ ] Runner выставляет compact GUID run ID, ownership directory, runner PID/start ticks, schema evidence dir и env-file path как существующий verify runner. Record actual CPU count/concurrency/elapsed. После последней правки probe выполнить `dotnet build server/BrewBotApp.slnx -c Release -m`. Для нового ignored project создать его собственный lock: `dotnet restore <probe.csproj> --no-dependencies -p:RestoreLockedMode=false`; existing project locks/dependency versions не менять. Затем только компиляция console project `dotnet build <probe.csproj> -c Release -m --no-dependencies --no-restore`; отдельная сборка probe не является вторым solution build. Запуск `dotnet run --project <probe.csproj> -c Release --no-build --no-restore`. Сохранить точные resolved paths/commands/exits.
- [ ] Initialize fixture, seed минимальные valid user + InventoryItemRow через runtime role. Например CurrentAmount=100m, InitialAmount=100m, InitialUnit="g", PackageState="Unknown", уникальные Guid/OriginalName и необходимые timestamps/version. CanonicalIngredientId=null допустим принятой моделью. Проверить конфигурации; не использовать старые/пользовательские данные.
- [ ] В новом контексте и explicit UoW transaction загрузить item, поменять CurrentAmount на 80m и await SaveChangesAsync. Подтвердить успешный flush, new amount внутри транзакции и 100m извне до commit.
- [ ] Через тот же UoW выполнить LINQ `.Where(row => row.Id == itemId).Select(row => row.CurrentAmount / denominator)` с captured `decimal denominator=0m`. Await actual database query, поймать PostgresException SQLSTATE 22012. Убедиться, что это SQL division, не pre-evaluation; безопасная command instrumentation допустима только внутри probe.
- [ ] Не менять больше сущности. Зафиксировать `ChangeTracker.HasChanges()==false`, попытку CommitAsync, его return/exception и команды после query fault. Нужен normal return без SQL final-save update, а не иной сбой соединения/отмены.
- [ ] После освобождения transaction/UoW прочитать CurrentAmount через свежий independent runtime context с scalar Select. Если commit вернулся нормально, а значение осталось 100m, зафиксировать false-success reproduction. Если commit бросил исключение/значение другое, сохранить контрпример и outcome incomplete; не объявлять гипотезу подтверждённой по старым source reviews.
- [ ] В finally завершить все owned query/probe задачи и dispose fixture; после выхода процесса выполнить `scripts/cleanup-owned-test-databases.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env` из runner, включая failure/timeout path. Проверить cleanup report и exact owned resource identity/name length <=63 bytes. No global pool clear. Не выполнять параллельные операции на одном DbContext.
- [ ] Full report: task ID/base commit, список только собственных файлов, redacted exact commands/exits, server/provider versions, amount before/flushed/after, SQLSTATE, commit return, no-op-save evidence, CPU/concurrency/timing, retained artifact paths, cleanup identity/result, limitations. Указать, что нулевой exit probe подтверждает диагностический сценарий, а не исправление. Остановить все commands/writes, затем RESULT outcome с commands_stopped=true; не начинать INF-02.

**Acceptance by Codex:** проверить исходник retained probe, evidence и fresh-read/no-op-save sequence; при возможности независимо повторить точный probe без изменения гипотезы, с новым owned run identity и обязательным cleanup. Проверить tracked diff: только report. Коммитировать принятый research report, записать hash в review, затем отдельный READY для INF-02. Если есть blocker или cleanup failure — не считать шаг принятым.

## Handoff / execution ledger

- [x] Пользователь выбрал Antigravity и явно активировал файловый transport со стороны Codex; повторный вопрос об исполнителе не нужен.
- [x] Предыдущие native implementers/reviewers остановлены; текущих RUNNING mailbox в основном checkout/worktree на подготовке нет.
- [x] Сохранён существующий isolated worktree; production baseline не пересобирался ради документального handoff.
- [ ] Codex сохраняет новый session ID/executor/transport, после документационного коммита публикует ровно INF-01 READY с этим base commit.
- [ ] Пользователь активирует Gemini-side file mode в существующем Antigravity чате; только после этого Gemini claim READY. До фактического RUNNING получение задания исполнителем не заявляется.
- [ ] INF-01 RESULT → Codex REVIEWING → evidence/gates → commit/hash → следующая ограниченная передача.

При завершении Codex turn наблюдение за mailbox прекращается; файлы сохраняют задание, но не гарантируют постоянный мониторинг или автоматическое пробуждение IDE. После старта Gemini пользователь может возобновить Codex для приёмки. Никакого merge/push до соответствующей авторизации.
