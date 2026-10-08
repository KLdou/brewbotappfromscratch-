# Scoped Unit of Work

Status: user approved the design in chat and explicitly authorized implementation2026-10-08.
Supersedes the mandatory one-shot callback contract in the earlier full-persistence design.
Work stays in the existing isolated full-persistence worktree; no merge/push is authorized.

## Contract

One DI scope has one IUnitOfWork and one BrewBotDbContext, shared by participating services.
Separate scopes have independent instances. API/agent adapters eventually invoke the same
Application command; the Application command decides the save/transaction boundary.
No HTTP middleware, API/auth scaffold, repositories or business services are added here.

IUnitOfWork extends IAsyncDisposable and exposes:
- Task SaveChangesAsync(CancellationToken cancellationToken = default).
- Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default).

IUnitOfWorkTransaction extends IAsyncDisposable and exposes:
- Task CommitAsync(CancellationToken cancellationToken = default).

SaveChangesAsync without an explicit transaction uses ordinary EF atomic SaveChanges behavior.
Several successful saves are allowed in one scope. Without a started explicit transaction,
earlier saves are already committed and cannot be rolled back by a later operation.
No automatic retries are added, including for provider failures during implicit saves.

BeginTransactionAsync opens a real provider transaction before returning the handle; no new
context is created. Saves inside it flush SQL without commit. CommitAsync performs a final
SaveChangesAsync and COMMIT. Nested/concurrent transactions and overlapping use are rejected.
Successful commit permits later saves or a subsequent transaction in the same DI scope.
Repeated commit and use after transaction/UoW disposal are rejected; disposal is idempotent.

Leaving an uncommitted handle, or disposing a DI scope with an active transaction, attempts
rollback and transaction disposal. Uncommitted disposal/rollback or any persistence failure
invalidates the UoW for further writes, preventing rolled-back tracked state being saved later.
Caught SaveChanges failure must never permit Commit to persist remaining work.

Preserve commit20s, rollback5s and transaction-dispose5s independent bounds. Cancellation
before commit starts rolls back. Once COMMIT starts, errors are conservatively reported as
CommitOutcomeUnknownException; never retry or compensate. Confirmed success survives late
cancellation/transaction disposal failure. Begin/save/commit cleanup preserves the primary
failure and retains secondary cleanup failures as existing code does.
Any cleanup fault invalidates further writes even when a confirmed commit result is returned;
successful scope reuse assumes transaction cleanup also succeeded.

Implicit DisposeAsync cannot discover an exception already escaping the caller's await-using
body. It must therefore report rollback/disposal faults through safe diagnostics without
throwing over that body exception; fault the UoW and make the cleanup failure observable.
This best-effort policy and the distinction from explicit Commit errors must be documented/tested.

Existing ExecuteAsync/IUnitOfWorkScope may remain as OPTIONAL compatibility for accepted
fixtures, with one-shot callback semantics preserved there. Delegate to the same new lifecycle,
not a second transaction implementation. New application usage and new behavioral proofs use
the direct API. No caller must wrap work in ExecuteAsync to use the new contract.

## Acceptance

Unit tests: saves without Begin, multiple saves, phase ordering, transaction final save,
uncommitted disposal, forgotten-handle DI disposal, nested/reused/disposed/concurrent rejection,
poisoned caught save, cancellation, unknown/confirmed commit, primary/secondary cleanup faults.
DI test: two small consumers resolve the same UoW/context in one scope; a new scope differs.

Real runtime-role PostgreSQL: changes made by independent consumers persist on one final save;
explicit transaction flush is invisible outside until commit; disposal after flush rolls back;
caught database failure cannot commit; stock/ledger atomicity and row-lock release still hold;
real-commit/lost-response remains persisted with unknown outcome. Adapt/use existing concrete
worker cleanup protocol; no new generic concurrency framework or timeout changes.

Verification is changed-area/dependency based: UoW unit/DI tests, PostgreSQL UoW+Constraint classes,
and all-model round trips (their existing ExecuteAsync writes consume the changed lifecycle).
Schema, migration, catalog comparer, owned-resource/config/kill suites are unchanged and excluded.
One final Release bare-m solution build (shared interface spans the projects), then selected three
projects concurrently --no-build --no-restore/net10.0/max0. Actual CPU/concurrency/elapsed/TRX and
exact-owned runner cleanup are retained. User .env remains outside Git; no credentials in reports.

## Execution decisions

- The user's explicit implementation approval covers the design and routine interface details;
  no second approval pause. Cost: those details are reviewed in the resulting diff.
- Reuse the existing isolated branch/worktree; no merge/publish. Cost: main checkout waits for
  later integration. The completed prior persistence plan is not reopened.
- Optional callback compatibility protects existing fixtures while direct callers avoid it.
  Cost: a small compatibility surface; lifecycle duplication is forbidden.
- Implicit cleanup faults are diagnostic rather than thrown, preserving an escaping body error.
  Cost: the diagnostic channel must remain observable and a faulted UoW needs a fresh scope.
- Confirmed commit remains successful after cleanup fault, but that UoW cannot write again.
  Cost: fresh scope required; no unsafe reuse or automatic retry.
- Test selection includes RoundTrip consumers of the changed UoW, excludes unchanged schema/
  ownership/config tests. Cost: explicit dependency analysis rather than a blanket full run.
- This plan has one bounded component task. One independent most-capable review covers task
  compliance and consistency of the whole changed feature, plus root diff/evidence acceptance.
  Cost: one independent assessment instead of repeating the identical stopped diff in two reviews.
- Review corrections remove redundant callback saves and duplicate lifecycle cleanup attempts,
  and add the literal real-PostgreSQL two-consumer/one-final-save proof. Cost: a bounded correction
  and affected verification rather than treating green partial coverage as complete acceptance.
