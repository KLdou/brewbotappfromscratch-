# Unit of Work GetTable implementation

Status: implementation authorized by the user; Luna selected for this working session.
This is one bounded extension of the existing scoped UoW, on `feat/full-persistence`.

## Contract and scope

Add `IQueryable<T> GetTable<T>() where T : class` to `IUnitOfWork`. The Infrastructure
implementation returns the mapped EF set from the exact context already used for saves and
transactions, through the existing session adapter. LINQ remains provider-backed and deferred;
ordinary tracked queries and EF async/navigation/no-tracking extensions remain available.
No new context, eager materialization, EF dependency in Application, entity relocation,
repository framework, SQL/AI tool or CRUD API. Adding/removing entities continues through the
existing persistence context; this method supplies queries and tracked results.

Acquiring a query from a disposed or faulted UoW is rejected consistently with its lifecycle.
The returned query borrows the scope and is not safe to retain across scope disposal or execute
concurrently on the context. It does not extend the context lifetime or add automatic saves.
Existing save/transaction/callback semantics and provider cleanup remain unchanged.

## Task 1 — query access and affected verification

Source allowlist:

- `server/src/BrewBotApp.Application/Persistence/IUnitOfWork.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/IUnitOfWorkSession.cs`
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkQueryTests.cs` (new)
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkDependencyInjectionTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs`
- Other existing `IUnitOfWorkSession` test doubles only for the new method's compile compatibility.
- `docs/architecture/2026-10-08-unit-of-work.md`
- Full implementer report: `docs/superpowers/reports/2026-10-08-unit-of-work-get-table-luna.md`.

- [x] Write meaningful RED tests for the absent query API; retain failure evidence.
- [x] Implement the minimal adapter and query acquisition lifecycle checks.
- [x] Prove mapped-set/context identity without a live connection and disposed/faulted rejection.
- [x] Prove real runtime-role PostgreSQL LINQ filtering/ordering/projection and async execution.
- [x] Prove an entity queried through the UoW is tracked by its shared context: change it,
  save or commit through that same UoW, verify from a fresh independent context.
- [x] Prove queried changes flushed inside an explicit transaction still roll back without commit.
- [x] Document the direct LINQ usage, tracking/no-tracking and borrowed lifetime.
- [x] After the final source edit, build the Release solution once with bare `-m`; run the
  Infrastructure UoW query/phase/DI tests and PostgreSQL UnitOfWorkDatabaseTests concurrently
  with `--no-build --no-restore --framework net10.0` and both max0 runner settings.
- [x] Record actual CPU/concurrency/elapsed, build and TRX evidence, and run independent
  exact-owned cleanup even on verification failure. Use the existing secret env loader/harness.
- [x] Stop all writes/commands; root reviews actual diff/evidence and obtains one independent
  changed-feature review before committing. No merge until final user acceptance; no push.

Do not change schema, migrations, dependencies, identity/authorization, harness configuration,
ownership/interruption logic or previous completed feature scope. Unchanged schema/config/
ownership/round-trip suites are excluded: this adds query access without changing their write
lifecycle. Raw evidence stays under ignored `.artifacts/unit-of-work-get-table/`.

## Execution decisions

- The user approved the generic LINQ access discussed immediately before the request.
  `IQueryable<T>` is the minimal contract for that request; no repeated design approval.
- Existing isolated worktree is reused. The current primary-checkout collaboration policy
  and explicit session choice override its older Luna-only routing text; no unrelated policy
  synchronization or merge is part of this task.
- One task and one independent review cover task compliance and the whole changed feature;
  do not reopen the already completed full persistence or scoped-UoW review.

## Acceptance

Root accepted the implementation after actual diff/evidence inspection and independent review
with no findings. Final affected verification: 29 Infrastructure + 27 PostgreSQL tests passed,
build zero warnings/errors, owned cleanup empty. See the [verification record](../../architecture/2026-10-08-unit-of-work-verification.md#gettable-extension--subsequent-verification).

The user's query-loading clarifications are incorporated: project known property sets before
materialization and request known relationships explicitly; no implicit lazy-loading enablement.
Full entities remain suitable for tracked mutations or unknown downstream property requirements.
