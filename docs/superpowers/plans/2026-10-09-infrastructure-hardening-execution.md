# Infrastructure Hardening — Small-Step Execution Plan

> **For agentic workers:** Use superpowers:subagent-driven-development for task-by-task handoff, adapted to the repository's external Antigravity file protocol. Codex owns plans, acceptance and commits. Gemini executes only the single READY assignment; it does not choose the next task or launch agents.

**Goal:** Выполнить исправления Infrastructure небольшими независимо проверяемыми заданиями.

**Architecture:** Сохранить scoped UoW/shared DbContext и принятую физическую схему. Исследовательские задания дают воспроизводимые evidence и отчёт; исправления включают RED/GREEN и релевантные gates. Связанные generator/model/manifest/snapshot изменения остаются одной атомарной правкой.

**Tech Stack:** SDK 10.0.401 / net10.0, EF Core 10.0.12, Npgsql/provider 10.0.3, PostgreSQL 18, VSTest/xUnit, Python.

**Spec:** [Основной план и контракты](2026-10-09-infrastructure-hardening.md), [проверка Sol](../reports/2026-10-09-infrastructure-review-verification.md), [проверка Antigravity](../reports/2026-10-09-antigravity-review-assessment.md).

Статус: **пользователь поручил выполнение через Antigravity/file**. Этот документ задаёт более мелкие handoff units основного плана; его функциональные требования и ограничения не отменяются. Корень всех transport files и изменений: `D:/Projects/brewbotappfromscratch/.worktrees/full-persistence`, ветка `feat/full-persistence`. Основной checkout не является вторым mailbox.

## Global Constraints

### Closing direction, 2026-10-09 (supersedes automatic queue continuation)

The user directed us to retain existing working code, add no further complexity,
verify the current UoW and stop today. INF01-05 remain accepted; INF06 was safely
stopped, incomplete, with no accepted production design. INF07-13 are deferred and
must not be assigned automatically. No simplification or removal of existing guards.
See the [closing checkpoint](../../architecture/2026-10-08-unit-of-work-verification.md).
On 2026-10-10 the user selected the repository layer as the next step and authorized
closing/integrating accepted UoW work. No repository implementation is authorized
by this old hardening queue; its deferred tasks must not resume automatically.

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
| INF-01 | Живое воспроизведение false-success commit | Только ignored probe + полный report; production source без изменений; owned PostgreSQL proof и cleanup | baseline | Принят после correction 1 и independent replay Codex; actual SQL/cleanup proof в отчёте |
| INF-02 | Проверенный способ наблюдения query faults | Только ignored prototypes + report по Task 1 observation checkpoint; early/late/sync/async/cancellation/client controls, точные доступные EF hooks | INF-01 | Принят после correction 2 и independent replay; ограничения в разделе 13 отчёта |
| INF-03 | Минимальный query-fault guard и безопасный disposal | Task 1 runtime allowlist и named regressions: false commit, isolation, active poisoned handle cleanup; gate U | INF-02 и решение Codex по точным internal signatures | Accepted by Codex: Gate U95/95; independent replay13/13; exact catalog absence and runner failure cases verified. Report section11. |
| INF-04 | Доказательства позднего чтения и отмены | Task 1 named late-reader/server-cancel/sync/negative-control tests; исправления только выявленных пробелов observer, gate U | INF-03 | Accepted by Codex after correction1: Gate U110/110, independent25/25,13 runner smokes, exact catalog absence. Report section6. |
| INF-05 | Nonthrowing diagnostics | Task 2 helper + три regressions + локальная Trace collection isolation; gate U | INF-04 | Accepted by Codex: Gate U113/113, independent phase tests28/28, real sink invocation and cleanup order verified. Report section8. |
| INF-06 | Cleanup ownership prototype | Task 3 proof-only: ignored delayed-task/provider prototype + report; 5s bounds и DI ownership, без runtime edits | INF-05 | Stopped/incomplete per user. No ownership design accepted; report section7. No automatic continuation. |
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

## INF-02 — bounded observation checkpoint

**Goal:** Establish which pinned public EF hooks can reliably attribute execution failures to
the exact context, including later reader iteration and real server cancellation, while
preserving caller diagnostics and benign client-error behavior. This is research, not a runtime fix.

**Tracked write allowlist:** only `docs/superpowers/reports/2026-10-09-infra-02-antigravity.md`.
**Ignored writes:** `.artifacts/infrastructure-hardening/infra-02/<run-id>/`, existing owned
database bookkeeping/cleanup artifacts, normal bin/obj. No source/dependency/project/lock/migration,
plan, previous report, protocol or user-owned architecture-review edits; no commits/next task.

**Read/consume:** Task 1 observation checkpoint in the main hardening plan, accepted INF-01
report section 8, actual `EfUnitOfWork`, `EfUnitOfWorkSession`, `BrewBotDbContext`, DI and
`OwnedPersistenceFixture`, existing TestSupport owned harness and monitor protocol.
Public UoW contracts, timeout/unknown-outcome policy and physical schema stay unchanged.

**Deliverable:** A runnable ignored console prototype referencing the existing PG test project
and an evidence matrix/report. Use the pinned EF/Npgsql/provider assemblies, verify exact event
IDs/payload types/public extension points from actual source/runtime, and distinguish observations
from recommendations. Do not wrap every IQueryable or replace EF internals. DbDataReader wrapping
is allowed only for labelled deterministic late-reader fault injection in the prototype.

- [ ] Claim exact fresh READY task/session/worktree under writer.lock before edits. Record base,
  clean source baseline and exclusion of user-owned untracked external review. Honor STOP.
- [ ] Create one compact-GUID owned run, seed minimal valid user/inventory rows, and reuse its
  fixture sequentially with separate contexts/transactions per scenario. Register only probe-local
  observer/interceptors. Capture safe parameter-free event/command metadata; never retain context
  objects in long-lived evidence collections. No secret printing or old/application databases.
- [ ] Prove eight matrix rows: synchronous early server `22012`; asynchronous early `22012`;
  synchronous late-reader injected database/IO failure; asynchronous late-reader injected failure;
  actual in-flight server cancellation; already-cancelled token before execution; translation error
  before SQL; Single/SingleAsync result-count exception after successful SQL. For each record
  command/reader phase, exact exception/SQLSTATE, which hooks fired, public payload context identity,
  and whether observer state changed. Preserve original exception identity where observable.
- [ ] Gate late-reader injection after successful reader creation and at least one successful
  row read; distinguish injected provider/read failure from real PostgreSQL transaction abort.
  Early real-server `22012` remains separate proof. A command-error interceptor alone does not
  satisfy late iteration coverage. If the public hook cannot supply context identity, report that
  limitation rather than substituting ambient/global attribution or changing IQueryable semantics.
- [ ] For server cancellation, record owned backend PID before starting; use an independent owned
  admin catalog read/controlled gate to prove that backend entered the command, then cancel.
  Pre-cancel before SQL is a negative control, not server-abort evidence. Bound gates/queries and
  join every started task before disposing context/fixture; no arbitrary long sleeps/concurrent
  operations on one DbContext. Probe-local controlled read-only SQL is allowed in the owned DB.
- [ ] Prove context isolation and shared-context behavior: direct DbContext query and GetTable query
  are attributed to that same context, fault in context A does not mark context B, caller logging
  still receives events with the observer installed. For any global listener prove release of a
  disposed scope using bounded lifetime/weak-reference evidence; do not keep per-scope strong roots.
- [ ] Record the smallest feasible production candidate: exact proposed file paths/internal
  signatures, registration/lifetime for DI and directly constructed contexts, handling of both
  command and iteration events, negative controls, and disposal/unsubscription. These are proposals
  in the report only. Codex chooses and records the production contract before INF-03. If no public
  candidate meets constraints, return incomplete with evidence/options; do not invent a framework.
- [ ] After final probe source edit, build solution once Release bare `-m`; restore only the new
  ignored project with `--no-dependencies -p:RestoreLockedMode=false`, build it with `-m
  --no-dependencies --no-restore`, then run without rebuild. No unrelated test suites. Existing
  package locks must remain unchanged. Actual logical CPU count/concurrency/elapsed recorded.
- [ ] Use `BREWBOT_TEST_ENV_FILE=D:/Projects/brewbotappfromscratch/.env` via loader only. Runner must
  set run ID, ownership directory, runner PID/start ticks and schema evidence path. Compatible
  process stop/join (Windows PowerShell 5.1 has no Process.Kill(bool)), fail-closed exit propagation,
  independent finally runner cleanup, exact name <=63 bytes and catalog/resource absence proof.
  Do not reuse INF-01's original timeout runner unchanged or clear global pools.
- [ ] Full report with exact commands/exits, eight-row facts, retained artifacts, versions, original
  exceptions, proposed hooks/signatures, limitations, resource identities and cleanup. Retain failed
  prototypes honestly. Stop ALL task commands/writes before RESULT, then use shared scripted wait
  with Role Gemini/last published RESULT sequence. No automatic implementation of INF-03.

**Codex acceptance:** Inspect source and evidence after stopped RESULT; replay the key public-hook
observations independently where feasible; reconcile hooks/payload attribution and negative controls.
Accept the bounded research report without declaring runtime fixed. Commit reviewed documents,
record hash, then prepare the exact internal-signature decision and separate INF-03 assignment.

## Handoff / execution ledger

- [x] INF-02 accepted as bounded research after correction round 2 and independent replay
  `ddc8e99dde7e4d49a1d1b4028625772d`; source unchanged. Exact INF-03 files/signatures,
  attachment/composition rules and gates: [query-fault contract](../../architecture/2026-10-09-query-fault-observation.md).

- [x] INF-02 first RESULT reviewed at sequence 14; initially not accepted. Correction round 1 was
  limited to independent late-fault observation, missing cancellation hooks/typed query
  diagnostics, exact identity, reconciled evidence and fail-closed cleanup gates. See
  INF-02 report section 9. Source and production contract remain unchanged/read-only.

- [x] Пользователь выбрал Antigravity и явно активировал файловый transport со стороны Codex; повторный вопрос об исполнителе не нужен.
- [x] Предыдущие native implementers/reviewers остановлены; текущих RUNNING mailbox в основном checkout/worktree на подготовке нет.
- [x] Сохранён существующий isolated worktree; production baseline не пересобирался ради документального handoff.
- [x] Codex сохранил session `447a8bcb-40b0-47cf-827c-bfacc9671255` (`antigravity/file`) и опубликовал INF-01 READY на base `b55a34713a968a783d04035738f7ec4ec9ce222a`.
- [x] Пользователь подтвердил активный Gemini-side file mode; INF-01 прошёл claim RUNNING и RESULT, затем Codex claim REVIEWING sequence 4. Получение первого задания подтверждено фактическим обменом.
- [x] INF-01 RESULT → REVIEWING → independent strict replay/owned cleanup completed. Accepted research
  report and INF-02 brief prepared for focused commit/hash before next READY; production remains unchanged.

При завершении Codex turn наблюдение за mailbox прекращается; файлы сохраняют задание, но не гарантируют постоянный мониторинг или автоматическое пробуждение IDE. После старта Gemini пользователь может возобновить Codex для приёмки. Никакого merge/push до соответствующей авторизации.


## INF-04 - exact bounded implementation assignment

Prerequisite: INF-03 accepted runtime commit5eef6dc569f2eabe32fd7fb10c03efc30e3e519d;
report section11 records the full95-test gate, independent13-test replay and cleanup.
This task completes the named Task1 regressions and only evidenced observer gaps.
No arbitrary cancellation races, provider teardown feature, cleanup lifecycle redesign,
new public API, schema/model/dependency changes or later task families are authorized.

Tracked source allowlist:
- server/src/BrewBotApp.Infrastructure/Persistence/QueryFaultState.cs
- server/src/BrewBotApp.Infrastructure/Persistence/QueryFaultCommandInterceptor.cs
- server/src/BrewBotApp.Infrastructure/Persistence/QueryFaultDbContextLogger.cs
Existing UoW/context/session files are read-only: report a required change there as a blocker.
Tests:
- server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs
- new server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/LateReaderFailureInterceptor.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Persistence/QueryFaultObservationTests.cs
Docs: UoW guide, query-fault architecture note, and the new executor report
docs/superpowers/reports/2026-10-09-infra-04-antigravity.md.
Plan/checklists, other source/tests/reports, user-owned review and old artifacts are read-only.
Ignored evidence belongs under .artifacts/infrastructure-hardening/infra-04/<run-id>/.

Required cases and assertions:
1. Synchronous_database_query_failure_faults_the_same_unit_of_work: real SQL22012
   using synchronous LINQ materialization after successful flush and clean tracker.
   Catch the original PostgresException, reject same-UoW commit before provider COMMIT,
   dispose handle and read the original amount through a fresh context.
2. Late_reader_database_failure_faults_the_same_unit_of_work: cover sync and async
   enumeration. A test-only tag-targeted interceptor wraps an actual PostgreSQL reader,
   permits successful creation and first real row, then throws an exact supplied
   NpgsqlException from the next Read/ReadAsync. Assert first-row/read/injection evidence,
   exact caught exception identity, independently observed same-context fault, no provider
   COMMIT and fresh-read rollback. The injector MUST NOT mark QueryFaultState or invoke
   production observer callbacks itself. Label injected late failure separately from
   the real-server22012 proof; do not claim a physical socket failure.
3. Database_command_cancellation_faults_the_same_unit_of_work: start an EF SQL query
   with pg_sleep on the exact active/flushed context. Capture its owned backend PID and
   use a separate connection to prove pg_stat_activity reports that backend in the owned
   database actively waiting in PgSleep before cancelling the query token. Await/join the
   query in finally even if observation/assertion fails; never issue another command on
   that context concurrently. Preserve the query cancellation; distinguish observed
   server57014/transaction25P02 proof from conservative UoW fault classification. Verify
   commit rejection/no COMMIT and original amount in a fresh context after cleanup.
   Reuse PostgresWorkerGroup where appropriate to avoid stranding query tasks.
4. Pre_cancelled_query_does_not_fault_active_transaction: after prior successful reads
   and a successful flush, execute a query with an already-cancelled token, catch OCE,
   then commit using a fresh/uncancelled token. The UoW remains healthy; fresh context
   sees the flushed amount. This proves completed earlier readers do not cause a false
   fault for later pre-cancellation.
5. Client_query_error_does_not_claim_server_transaction_abort: separate controls for
   untranslatable predicate, Single cardinality and allowed top-level client projection
   throwing InvalidOperationException after SQL. Verify command-execution/no-execution
   evidence as appropriate, no query fault or unknown-COMMIT classification, successful
   commit of previously flushed data, fresh persisted value. Known-field reads use Select.
6. Late_reader_cancellation_faults_the_same_unit_of_work: deterministic test-only
   OperationCanceledException after actual reader creation and first row, with sync/async
   variants where supported. Assert exact thrown reference and original query cancellation
   survives; same UoW cannot commit its prior flush; cleanup/fresh rollback works. This
   is injected late cancellation, not proof of real PostgreSQL transaction abort.

RED/checkpoint and exact conditional runtime fix:
- Run new affected tests on INF-03 runtime first, retaining actual outcomes. Cases already
  satisfied need no artificial RED. The late QueryCanceled path is expected to reveal
  the current logger gap; retain its failing assertion before any production edit.
- Pinned public metadata has been checked: CoreEventId.QueryCanceled reports context TYPE,
  without the failed query exception. DbCommandInterceptor has DataReaderClosing/Async
  (DataReaderClosingEventData) and DataReaderDisposing (DataReaderDisposingEventData);
  these payloads carry CommandId. No inferred Exception property or global listener.
- If and only if deterministic late cancellation reveals the gap, permit this minimal
  context-local extension to the existing three observer files: QueryFaultState stores
  a lock-protected HashSet<Guid> of currently active reader CommandIds, exposes internal
  HasActiveReader getter and ReaderOpened(Guid)/ReaderClosed(Guid) methods. Do not retain
  readers, commands, contexts or tokens in that set. ReaderExecuted/Async records an open
  reader; DataReaderClosing/Async and DataReaderDisposing remove its ID idempotently.
  QueryFaultDbContextLogger also observes typed QueryCanceled and records a null-exception
  fault ONLY while its own state has an active reader. This distinguishes cancellation
  during reader iteration from pre-cancelled query acquisition, including contexts with
  earlier completed reads. Preserve weak state references and caller ShouldLog filtering.
- Prove actual public callback ordering with the real-reader/injected test. If closing
  occurs before QueryCanceled or typed data cannot establish this bounded distinction,
  stop with evidence/incomplete report for Codex design review instead of inventing a
  production reader/IQueryable wrapper or silently broadening the contract.
- Infrastructure tests must exercise the new active-reader state through real installed
  callbacks, reader-close idempotence, QueryCanceled filter composition, pre-cancel after
  closed reader, and continued weak-reference behavior. Existing cases must remain valid.

Verification and execution:
- Read .artifacts/infrastructure-hardening/infra-03-c2/codex-run-targeted-c2.ps1 and
  codex-smoke.ps1 as runner-lifecycle references (preserve them). Worker older runners
  were not sufficient in failure paths. Retain a new ignored Gate U runner, track/drain
  children immediately, STOP/deadline, join every child before independent finally
  cleanup; withhold cleanup if a test child cannot be stopped. No cleanup while queries
  are alive, no global pool clearing/foreign databases/processes.
- Existing loader BREWBOT_TEST_ENV_FILE=D:/Projects/brewbotappfromscratch/.env; no secrets
  in outputs. New run GUID, exact runner PID/startticks, isolated ownership directory,
  capture owned lease records before disposal; names <=63UTF8bytes; direct catalog
  absence verification for each exact database/role against matching server after join.
- After final source edit build solution Release once with bare -m, preserve build log.
  Run exact Gate U concurrently, Release/net10.0 --no-build --no-restore:
  Infrastructure filter FullyQualifiedName~UnitOfWork|FullyQualifiedName~QueryFaultObservationTests;
  PostgreSQL filter FullyQualifiedName~UnitOfWorkDatabaseTests|FullyQualifiedName~ConstraintTests;
  all RoundTrip. Use RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0; preserve
  collection locks. Record available16CPUs, exact discovery/results per project, process
  exits, TRX outcome/counters/RunInfo, actual elapsed and migration hash unchanged.
- Fail closed on zero/missing/aborted/failed runs or cleanup/catalog gaps. Do not claim
  expected test counts as actual. All task commands/writes stopped before RESULT with
  matching full report. No commit/merge/push, no next-task self-selection.

Codex reviews the new diff, actual typed event/cancellation proof and relevant gate evidence,
then records an independent acceptance and focused commit before any INF-05 handoff.

## INF-04 correction 1 - complete the existing acceptance evidence

Codex review of initial task `20261009-infra-04-75cc431dd1`:
- Actual TRX/discovery names agree: Infrastructure43, PostgreSQL56, RoundTrip10;
  all109 results Passed, summaries Completed, no RunInfo errors or failed/aborted counters.
  Actual RED under `infra-04/red-baseline/3463cb1bd1824024adb7edd2cf75caba/`
  has8 passed and2 late-cancellation failures; post-fix run has10 passed.
- The minimal active-reader extension is within the authorized three runtime files.
  Acceptance is pending the gaps below; do not treat the initial report as approval.
- Sequence38 RESULT omitted outcome/message and left an unowned zero-byte writer.lock.
  After the user confirmed Gemini is waiting, Codex preserved the original mailbox/lock
  in ignored `.agent-exchange/recovery/20261009-infra-04-seq38/`, normalized the explicit
  completion statement, and claimed REVIEWING39. No task acceptance was inferred.

One bounded correction, retaining the original assignment's exclusions and allowlist:
1. In Database_command_cancellation_faults_the_same_unit_of_work, assert BOTH state=active
   and wait_event=PgSleep for the exact owned backend/database before cancellation.
   Join/await the query unconditionally in finally, even if it already completed while
   the observation/assertion failed. Keep the observation failure as the primary failure;
   do not swallow it into a generic cancellation classification. After the query is joined,
   separately prove real PostgreSQL cancellation: find57014 in the caught exception chain,
   or use a bounded SELECT1 on the same connection/transaction and assert25P02. This raw
   ADO probe is test evidence only and must not be the source of the UoW fault flag: assert
   that flag BEFORE the probe. No concurrent command on the sleeping context, no health
   probe in production, no broadened cancellation/lifecycle redesign.
2. For the three Client_query_error modes, add a test-only command-execution counter in
   the same allowed test file. Capture the baseline after flush; assert no reader SQL for
   translation failure and actual reader SQL for Single cardinality/client projection.
   Keep successful fresh-token provider commit and fresh-context persisted-value checks.
   Project only CurrentAmount in every newly added verification read; retain complete
   tracked entities where they are deliberately modified.
3. Match the approved typed-event contract: QueryCanceled handling in the existing logger
   must require DbContextTypeEventData (public pinned metadata constructor exists). Do not
   derive context ownership from ContextType or invent exception metadata. Use this typed
   payload in unit tests and prove a generic EventData cannot fault an active state.
   Exercise active-reader open/close/cancellation through the observer/logger actually
   installed by BrewBotDbContext.OnConfiguring (two contexts sharing options), rather than
   only constructing a disconnected interceptor manually. Keep weak-reference/filter/
   idempotent-close controls. No context/UoW/public API/DI changes.
4. Correct the ignored Gate U runner before using it again. Its initial ExpectedTests
   argument is never compared, theory parameters are stripped, and discovery/test child
   exit codes are not validated. Fail closed on exact full discovery/result names and
   multiplicities, result count and total/executed/passed equality, every required counter,
   summary/RunInfo errors, and actual exit codes of discovery/build/test/cleanup/verifier.
   Retain stdout/stderr and process exits in summary. Preserve STOP/deadline, immediate
   drain, actual identity-checked joins of ALL started children before cleanup, and
   per-run lease ownership validation. Use the already reviewed Codex runner helpers as
   references; do not replace them with weaker success-only checks. Add ignored runner
   smoke evidence for missing theory case, nonzero child exit, and aborted/error results.
5. Amend the INF-04 report without concealing the original review findings: the cleanup
   CLI report has Findings=[] and does NOT prove it dropped11 databases/roles. State that
   it found no remaining registry entries; independent matching-server catalog queries
   establish absence of11 exact captured database/role pairs. Correct the mistyped frozen
   migration digest and ShouldLog description (ShouldLog is unconditional for required
   events; the active-reader check is in Log), and label injected failures separately from
   real-server cancellation. State Codex acceptance pending until independent review.

Verification: the same original Gate U after the final source edit, one Release solution
build with bare -m and retained log, then independent projects concurrently with --no-build
--no-restore, net10.0 and both maximum-CPU settings. Keep old artifacts read-only; new run
under ignored `.artifacts/infrastructure-hardening/infra-04-c1/<run-id>/`. Actual counts
may change when adding meaningful observer tests; report discovery instead of hardcoding.
Capture exact runner identity/lease records, join before cleanup, verify database/role
absence directly on the matching PostgreSQL server, frozen migration hash, and diff check.
Write the same assigned full INF-04 report with a correction section, limitations and
commands_stopped=true. Stop all task commands/writes before publishing RESULT with
result.outcome=completed/incomplete/blocked, result.message, exact report_path/task_id and
commands_stopped. Release ONLY your own writer.lock in finally, before scripted waiting.
No commits, source changes outside this allowlist, INF-05 work, merge or push.

## INF-05 - exact bounded diagnostics implementation assignment

Prerequisite: INF-04 Codex acceptance recorded in its report section6 and committed before
handoff. Implement only Task2 of the main plan: a broken diagnostic sink must not change
confirmed commit success, replace an escaping body exception or prevent remaining cleanup.

Tracked allowlist:
- Modify server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs ONLY at its three
  current cleanup Trace call sites and the now-unused using directive if appropriate.
- Create server/src/BrewBotApp.Infrastructure/Persistence/PersistenceDiagnostics.cs.
- Modify server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs.
- Create server/tests/BrewBotApp.Infrastructure.Tests/Persistence/TraceListenerCollection.cs.
- Update docs/architecture/2026-10-08-unit-of-work.md and write the assigned executor report
  docs/superpowers/reports/2026-10-09-infra-05-antigravity.md.
All other tracked files are read-only, including plans/old reports/user review/query observer
files/context/session/DI/public APIs/dependencies/schema/migrations/generated artifacts.
Ignored new evidence and runner copies: .artifacts/infrastructure-hardening/infra-05/.

Exact helper: internal static class PersistenceDiagnostics, internal static void
ReportCleanupFailure(string operation, Exception failure). Best-effort sanitized Trace
output contains only a controlled operation/phase and exception type. Wrap formatting and
delivery in a catch that prevents diagnostic sink exceptions from escaping. Do not log
failure.Message/ToString/SQL, retain resources, perform DB work, add ILogger/framework/DI
registrations, or change exception attachment. For the collected failure list, report each
original exception via this helper; one broken sink must not skip the next failure/resource.
Keep poison state, exact primary exception identity,20s commit and independent5s cleanup
bounds, confirmed/unknown outcome semantics and existing public signatures unchanged.
No cleanup lifetime/deadline ownership redesign (INF-06/07 are separate checkpoints).

Required meaningful regressions in the existing phase tests:
1. Throwing_diagnostic_sink_cannot_replace_confirmed_commit_success: deterministic session
   transaction-disposal failure AFTER confirmed provider commit and an enabled throwing
   TraceListener. Assert the callback still returns its committed result, no rollback,
   and subsequent session cleanup is attempted. Sink invocation must actually be observed;
   do not pass the test because TRACE or the listener was inactive.
2. Throwing_diagnostic_sink_cannot_replace_escaping_body_failure: original exception thrown
   from a direct await-using body with an active UoW transaction; cleanup failures and a
   throwing listener during disposal must preserve the exact escaping exception reference.
   Assert rollback, transaction-dispose and session-dispose attempts and sink invocation.
3. Throwing_diagnostic_sink_cannot_skip_remaining_cleanup: deterministic failures in all
   three cleanup stages; throwing diagnostics must not prevent session disposal, idempotent
   repeated UoW disposal or expected disposed-state rejection. Assert exact cleanup order
   and real listener invocation, not merely successful method return.

Keep throwing listeners/test doubles local to UnitOfWorkPhaseTests. Restore the original
global Trace listeners/settings in finally on success AND failure. Introduce
[CollectionDefinition("Trace listeners", DisableParallelization = true)] in the new
TraceListenerCollection, and [Collection("Trace listeners")] on UnitOfWorkPhaseTests.
Only this diagnosed global-Trace collection is isolated; preserve other test parallelism.
Record TRACE availability for the tested Release configuration and proof of actual sink calls.

TDD: add tests/collection first, run the three named tests against the accepted runtime and
retain actual RED failures. If they do not expose the sink problem, diagnose/report before
editing runtime. Apply only the tiny helper/routing fix, then verify GREEN. No failing tests
are committed as a finished result. Keep raw RED/GREEN evidence under new ignored run IDs.

Verification: after the last source edit, build Release solution once with bare -m and keep
the log. Full Gate U uses independent projects concurrently, Release/net10.0,--no-build,
--no-restore and both maximum-CPU0 settings: Infrastructure UnitOfWork|QueryFaultObservationTests;
PostgreSQL UnitOfWorkDatabaseTests|ConstraintTests; all RoundTrip. Actual discovery, complete
theory names/multiplicities, total/executed/passed/result-count equality, all required counters,
RunInfo/outcomes and actual process exits are required. Unknown exits are failures, never0.
Use the root-reviewed INF-04-C1 codex-run-gate-u.ps1 as a reference, preserving old files;
replace its previous-build reference with this task's real final-source build evidence.
The earlier worker runners with unknown-exit fallbacks are not approved runner references.
Preserve immediate drain, STOP/deadline, all-child identity-checked join BEFORE cleanup,
exact run/PID/startticks/isolated ownership and captured leases, <=63byte names, independent
matching-server catalog absence verification, no global pools or foreign resources. Secret
loader remains BREWBOT_TEST_ENV_FILE=D:/Projects/brewbotappfromscratch/.env; never print secrets.
Record available16CPUs/concurrency/actual elapsed, actual commands/exits/cleanup/limitations,
frozen migration SHA256 and diff check. Stop ALL task writes/commands before RESULT with
outcome/message/exact report_path/task_id/commands_stopped=true. Release own writer.lock in
finally BEFORE the shared one-hour/poll10 wait. No commits/merge/push/next-task self-selection.

## INF-06 - exact bounded cleanup ownership proof assignment

Prerequisite: accepted/committed INF-05 (report section8). This is the Task3 architecture
checkpoint, NOT permission for a runtime fix. Only two tracked deliverables are writable:
- new docs/architecture/2026-10-09-cleanup-operation-ownership.md;
- new docs/superpowers/reports/2026-10-09-infra-06-antigravity.md.
All existing tracked source/tests/configuration/dependencies/plans/reports/schema/migrations
are read-only. New prototypes, scripts and raw evidence belong only under ignored
.artifacts/infrastructure-hardening/cleanup-ownership/<run-id>/ and supporting ignored
prototype directories there. Preserve previous artifacts. No source links/copies may silently
claim to exercise the accepted runtime: identify whether each probe calls the actual assembly,
uses a test double, injects an EF callback gate or demonstrates only a candidate model.

Read EfUnitOfWork, EfUnitOfWorkSession, IUnitOfWorkSession, BrewBotDbContext and
DependencyInjection, existing DI/phase tests and the exact pinned EF10.0.12/Npgsql10.0.3
public cancellation/disposal implementation. Record source/API evidence; do not infer that
cancel, timeout, connection close or backend termination joins the original .NET operation.
Use public provider/EF APIs, not unverified reflection into provider private stop methods.

Required deliverables, one bounded proof task:
1. Ownership/lifetime map: caller deadline, actual task completion, transaction, borrowed
   context/connection and DI async scope, including disposal ordering. Identify both current
   WaitAsync wrappers and the loss of a live transaction/task reference when _transaction
   is cleared. Distinguish confirmed fact from a possible provider/network failure scenario.
2. Deterministic controlled-gate reproduction: a cleanup task acknowledges entry, remains
   incomplete after cancellation/deadline and later faults. Show the accepted runtime's
   existing next-cleanup/context-disposal overlap path, including actual DI scope ordering
   where possible. Use a controllable TimeProvider/gates for logical deadlines, plus an
   independent real-time watchdog. No sleeps as proof, no universal provider-leak claim.
   Always release every owned gate and join/observe every started task in finally.
3. Evaluate a concrete public provider stop/abort-and-join sequence and/or an explicitly
   owned deferred cleanup lifetime. Candidate evidence must show WHO retains the actual
   pending task and its context until completion, HOW remaining cleanup/DI disposal are
   prevented from overlapping it, HOW late exceptions are observed without replacing the
   caller's primary failure or confirmed commit success, and WHO owns the one deadline.
   A continuation alone, a cleared field, an unbounded caller join, an increased timeout
   or merely removing one WaitAsync is insufficient.
4. Real pinned Npgsql proof in an exactly owned PostgreSQL database: exercise the candidate
   ordering with controlled execution/cancellation gates, prove backend/transaction lock
   release and actual task completion, and record an event trace showing no overlapping
   operations on the candidate-owned resource. If an injected EF gate is used, label it
   separately from actual provider I/O and do not claim a physical socket stall was tested.
   Observe exact owned backend/database identity before cancellation or any owned-backend
   stop; never target another database/process. Observe and join tasks before lease teardown.
5. Preserve independent5-second caller cleanup deadlines and20-second commit policy. A
   candidate deferred lifetime must explicitly account for the current DI registration of
   the raw disposable BrewBotDbContext: a background reference does not prevent the request
   scope from disposing it. Identify any required DI/context-access contract change and
   actual affected consumers. Do not implement that change in production during this task.

The architecture note must distinguish Proposed/Proven/Unproven/Rejected candidates and
name exact proposed production file paths/internal signatures/ownership/disposal sequence
and the four named Task3 acceptance tests for the later Codex checkpoint. It is a proposal
until independently accepted. Do not promise a bounded stop if only a bounded caller wait
was proved. If safe ownership and the accepted caller bounds cannot both be demonstrated,
report the precise conflicting contracts/options and outcome=incomplete/blocked for a
design decision; a failed probe does not complete the checkpoint. No runtime self-selection.

Verification is proof-specific: build only the ignored prototype with bare-m as needed,
record pinned versions/actual16CPUs/concurrency/elapsed. No unchanged full solution rebuild
or113-test rerun is required for documents/prototypes alone. Use the existing secret loader,
new run GUID/exact runner PID/startticks/isolated ownership and capture lease identities
before teardown. Retain actual commands/exits/event traces/assertions, finally attempts for
ALL owned tasks/resources, runner cleanup after joins and direct matching-server catalog
absence for exact owned database/role names <=63UTF8bytes. The reviewed previous runner
helpers may be copied into new ignored files; unknown exits/errors fail closed. No global
pool clearing, application data, foreign tasks/databases or credential output.
Stop ALL task commands/writes before RESULT, full report with exact task ID, limitations,
cleanup and outcome/message/report_path/commands_stopped=true. Release own writer.lock in
finally BEFORE shared one-hour/poll10 waiting. No commits/merge/push, no INF-07 edits.
