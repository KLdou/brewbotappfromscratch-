# Query-fault observation — implementation contract

Date: 2026-10-09. Status: INF-04 accepted by Codex after correction1, independently checked Gate U110/110 and a fresh25/25 replay (10 PostgreSQL regressions and15 Infrastructure observer tests). Active-reader tracking via public command interception and context-local typed QueryCanceled observation established. See [INF-03 acceptance](../superpowers/reports/2026-10-09-infra-03-antigravity.md#11-codex-acceptance---minimal-inf-03-runtime-scope) and [INF-04 acceptance](../superpowers/reports/2026-10-09-infra-04-antigravity.md#6-codex-acceptance).
Evidence: [INF-02 acceptance and limits](../superpowers/reports/2026-10-09-infra-02-antigravity.md#13-codex-acceptance--bounded-research-not-a-runtime-fix).
Public interfaces and transaction phase rules remain those of the
[scoped Unit of Work](2026-10-08-unit-of-work.md).

## Decision

Use context-owned failure state and public EF command interception plus per-context
simple logging. Do not install a process-global DiagnosticListener or production
DbDataReader/IQueryable wrappers. A reader wrapper is permitted solely as a test injector.

BrewBotDbContext.OnConfiguring installs fresh observer objects for that context, preserving
caller options, interceptors and logger. This must work for DI and direct construction,
including two contexts created from the same original options object. It must not mutate
that shared original options instance or reuse another context's state.

QueryIterationFailed and QueryCanceled carry context types, not context instances. Bind the
composed IDbContextLogger to this context's state at attachment time; do not infer ownership from
the payload type, ambient state or a global registry. Prefer weak references from observer
objects to the state so retained options/loggers cannot keep a disposed scope alive.
The context itself owns its state strongly. No new singleton observer registration.

## Exact internal surface

Namespace BrewBotApp.Infrastructure.Persistence; new files under
server/src/BrewBotApp.Infrastructure/Persistence/:

- QueryFaultState.cs: internal sealed class QueryFaultState; internal bool IsFaulted
  getter; internal Exception? FirstFailure getter; internal void RecordFailure(Exception?
  failure); internal bool HasActiveReader getter; internal void ReaderOpened(Guid commandId);
  internal void ReaderClosed(Guid commandId). Record first relevant failure and an independent
  fault flag, so cancellation can be recorded without fabricating an exception. Maintains a
  lock-protected set of active reader command IDs without retaining commands, readers, contexts
  or tokens. Thread-safe, bounded and nonthrowing; no DB operation, asynchronous cleanup or
  logging in this callback.
- QueryFaultCommandInterceptor.cs: internal sealed class QueryFaultCommandInterceptor
  : DbCommandInterceptor; constructor QueryFaultCommandInterceptor(QueryFaultState state).
  Hold a weak state reference. CommandFailed/Async records the supplied actual exception;
  CommandCanceled/Async records cancellation without an invented exception. ReaderExecuted/Async
  registers an opened reader command ID; DataReaderClosing/Async and DataReaderDisposing
  remove the reader command ID idempotently.
- QueryFaultDbContextLogger.cs: internal sealed class QueryFaultDbContextLogger :
  IDbContextLogger; constructor QueryFaultDbContextLogger(QueryFaultState state,
  IDbContextLogger? innerLogger). Hold a weak state reference. Observe public typed
  QueryIterationFailed database/provider/transport failures independently of caller filters.
  Observe public typed QueryCanceled, recording a null-exception fault ONLY while its own
  state reports HasActiveReader.
- BrewBotDbContext.cs: internal QueryFaultState QueryFaultState getter, a fresh per-instance
  initializer, and protected override void OnConfiguring(DbContextOptionsBuilder builder).
  Compose via public CoreOptionsExtension.DbContextLogger/WithDbContextLogger and
  IDbContextOptionsBuilderInfrastructure.AddOrUpdateExtension; preserve other options.
- IUnitOfWorkSession.cs: add internal-port bool HasQueryFault { get; }.
  EfUnitOfWorkSession.cs implements it from the context-owned state.
- EfUnitOfWork.cs: consume that flag in availability checks, before save/begin/commit and
  new query acquisition. Keep the exact public signatures. A fault rejects reuse with
  InvalidOperationException; it is not an unknown commit outcome before provider COMMIT.

Small private helpers/fields implementing these classes are permitted. No public observer
API, new Application dependency or generic persistence framework is authorized.

## Classification, composition and cleanup

Command cancellation metadata has context and CommandId but no Exception property.
Remember cancellation already requested at async command entry by CommandId; suppress this
known pre-cancel on the corresponding cancellation callback. Remove metadata on every
terminal path tracked (reader, scalar and nonquery). Other cancellation is conservatively
faulting, not claimed proof of PostgreSQL abort. No SQL health check inside callbacks.

For QueryIterationFailed, classify DbException (including NpgsqlException),
IOException and TimeoutException as relevant execution/transport failures. Pure client
translation, cardinality and projection/materialization InvalidOperationException are
not automatically database faults. Preserve the original thrown exception.

For QueryCanceled, observe the event only during active reader enumeration (distinguishing
in-flight reader cancellation from pre-cancelled query execution before reader opening).
Pre-cancelled queries after earlier completed readers do not fault. Negative controls verify
that client-side errors (untranslatable LINQ, Single cardinality, client projections) do not
falsely claim server abort, allowing healthy transactions to commit.

Logger ShouldLog returns true for the observer's required events (QueryIterationFailed,
QueryCanceled) OR the inner logger's own decision. On Log, record observer state, then
invoke inner.Log ONLY if inner.ShouldLog(eventData.EventId, eventData.LogLevel) accepts it.
Do not reconstruct messages with ToString or change caller filtering/formatting. Observer
failures must not replace the query exception; do not change caller-logger exception
semantics speculatively.

Transaction-handle disposal needs a cleanup entry path distinct from strict write entry.
An active owned handle must be able to roll back/dispose after a query fault; preserve
busy/ownership/disposed checks and repeated-dispose idempotence. Cleanup must not permit
new business work or provider COMMIT. Preserve existing 20s commit and independent 5s
cleanup bounds, original escaping failure, confirmed-success and unknown-commit semantics.
Pending-cleanup ownership and throwing diagnostics remain separate INF-05/06/07 tasks.

## INF-03 implementation and gates

Allowed existing source: BrewBotDbContext.cs, IUnitOfWorkSession.cs,
EfUnitOfWorkSession.cs, EfUnitOfWork.cs. New source: the three exact observer files above.
No DependencyInjection change is required; report an actual attachment blocker rather
than expanding scope. Never alter schema, dependencies, frozen migrations or generated rows.

Allowed tests:
server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkQueryTests.cs,
UnitOfWorkPhaseTests.cs, UnitOfWorkDependencyInjectionTests.cs, new
QueryFaultObservationTests.cs; and
server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs.
Adapt the two existing session doubles for the new internal getter. Update only the
UoW guide and this note for implemented status/evidence; full executor report is
docs/superpowers/reports/2026-10-09-infra-03-antigravity.md.

Mandatory RED before runtime edit, then GREEN:
1. Caught_server_query_failure_after_flush_cannot_report_successful_commit: actual owned
   PostgreSQL division by captured decimal zero after a successful flush, SQLSTATE22012,
   clean tracking state; commit rejected before provider COMMIT and original value read
   in a fresh context after handle disposal. Use direct DbContext query in this proof.
2. Query_fault_is_isolated_between_scopes: same scope's GetTable/UoW observes the fault;
   another scope remains healthy, commits, and its mutation is read freshly.
3. Disposing_active_handle_after_observed_query_fault_rolls_back_without_masking_failure:
   preserve exact escaping body/query exception, one rollback/dispose, repeat disposal
   harmless; unit counters and real fresh-context rollback proof.
4. Attachment/composition tests: DI and direct contexts sharing original options get
   independent state; original options/interceptors remain valid. Observer-forced events
   must not bypass an inner logger's rejected filters. Existing caller logging receives
   its accepted events. State objects do not retain disposed scopes in global roots.
5. Save, begin, commit and GetTable acquisition reject an observed fault even without
   tracked changes. Pre-provider fault rejection is not CommitOutcomeUnknownException.

Final verification: build once Release bare -m after last source edit. Gate U in the
hardening plan: Infrastructure FullyQualifiedName~UnitOfWork OR QueryFaultObservationTests,
Postgres UnitOfWorkDatabaseTests OR ConstraintTests, all RoundTrip tests; run independent
projects concurrently with --no-build/--no-restore/net10.0 and maximum CPU settings.
Use existing owned-run identity/secret loader, runner stop/join and independent finally
cleanup; fail closed on absent/malformed configuration or cleanup failure. Retain RED/GREEN
TRX/counts/commands/versions/elapsed and confirm stopped writes before RESULT.
INF-04 supplies the separately bounded sync/late/cancel/negative-control regression set.
