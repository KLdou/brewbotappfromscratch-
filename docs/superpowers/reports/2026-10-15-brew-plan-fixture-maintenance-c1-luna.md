# PREP-PLAN-GET-01E-C1 Luna report

## Assignment

Implemented correction 1 for `PREP-PLAN-GET-01E` on the primary checkout and feature branch. This remained code preparation only. I did not run the maintenance CLI, connect to PostgreSQL for this task, execute SQL, change a role or database, commit, push, or change HEAD.

The C1 plan and the original E plan govern the scope. Codex amended its cancellation test expectation during this same C1 after identifying that exact `OperationCanceledException` contradicted preserving the original exception thrown by `Task.FromCanceled`. The amended test accepts cancellation subtypes and asserts the same original exception instance. The foreign ownership test accepts `InvalidOperationException` or `AggregateException`; its no-LOGIN and fallback disposal assertions remain. No implementer test was removed or weakened.

## Changes

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureReaderGate.cs`: validate ownership before disabling LOGIN; treat a disable call as attempted before awaiting it; restore LOGIN with a bounded independent cleanup token; on primary proof or restore failure, open one fresh session, independently validate ownership, attempt restoration only after proof, and dispose the fresh session. The primary stays caller-owned. The original body or disable exception is rethrown after successful cleanup using `ExceptionDispatchInfo`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs`: integrate the gate in normal and recovery modes using private nonpooled Npgsql session/factory adapters. Validate fixed target identity before target-admin access. Both modes reject competing sessions and classify all 18 tables inside a finite-timeout transaction with locks. Recovery supports an already-NOLOGIN reader and never inserts. Normal execution binds the accepted `NpgsqlBatch`, executes it once, and validates each command's `RecordsAffected`. Reader verification uses `ReadTestDatabase.ValidateAsync` with an explicit profile and nonpooled connection. The ownership query uses a scalar subquery over `pg_control_system()`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateGuard.cs`: validate the existing, ignored root `.env.get-tests.local` through `ReadSettingsPublisher.ValidateTargetFilePath`, reject reparse paths, and reject unresolved BrewPlan or equipment recovery markers except the one matching marker in recovery mode.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs`: require saved before/after settings to match the independently supplied baseline, including generation, names, OIDs, server identity and nonce, both during preparation and validated recovery. Publication now uses a unique same-directory backup with `File.Replace`.
- `artifacts/reusable/update-brew-plan-get-fixtures.md`: document the root settings path and explicit Release DLL invocation for normal and recovery usage.

Codex-owned scaffolds and tests were left unchanged during implementation. No shared fixture profile, manifest, source fingerprint, SQL batch, settings file, or external knowledge file was edited.

## Verification

Host logical processor count was 16. Test concurrency used `RunConfiguration.MaxCpuCount=0` and `xUnit.MaxParallelThreads=0`.

| Command | Result | Elapsed |
|---|---:|---:|
| `dotnet tool restore` | passed | 0.38 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | passed | 16.23 s |
| `dotnet csharpier format .` | passed; 434 files formatted/checked | 1.14 s |
| `scripts/check-code-style.ps1` | passed; 434 files checked | 18.35 s |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | passed; 0 warnings, 0 errors | 3.42 s |
| `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --framework net10.0 --filter 'FullyQualifiedName~BrewPlanFixture|FullyQualifiedName~EquipmentFixture|FullyQualifiedName~EquipmentEvidence' --results-directory .artifacts/brew-plan-fixture-maintenance/luna-c1 --logger 'trx;LogFileName=c1-pure-infrastructure.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | passed; 559 passed, 0 failed, 0 skipped | 10.55 s host; 8 s test duration |

The filter includes the ReaderGate, correction, junction, recovery-store and maintenance-guard tests, plus the requested equipment fixture/evidence controls. The junction cases created and verified real Windows junctions for ancestor, target and descendant paths; their test disposers removed their owned links.

During implementation, an earlier compile attempt caught two compile errors, then one type-inference error in per-command affected-row collection; all were corrected before the final passing Release build. An early 559-test run exposed exact exception-type expectations: a cancellation surfaced as `TaskCanceledException`, and double ownership-proof failure surfaced as `AggregateException`. After Codex reconciled the cancellation contract, the gate preserves the original cancellation instance and the test accepts its valid subtype. The cleanup wrapper remains an `InvalidOperationException` with aggregate inner failures. The final amended run passed all 559 tests.

## Scope and limits

No GET or mutating integration suites were selected under the targeted integration policy. No valid maintenance invocation was run. Therefore the real PostgreSQL lifecycle, privileges, SQL execution, commit/recovery behavior, and live reader preflight remain unverified and require the separately authorized maintenance step. The PostgreSQL ownership query correction is based on the primary documentation lookup recorded in the Codex review, not an executed SQL reproduction.

## Cleanup and handoff

The only new test result artifact is `.artifacts/brew-plan-fixture-maintenance/luna-c1/c1-pure-infrastructure.trx`. After verifying its exact path and ownership, I attempted to remove that file with `Remove-Item`; automatic command review rejected the deletion, so the TRX remains. I did not retry through another deletion method. Test-owned junctions and fixtures were cleaned by their passing test disposers. The previously rejected Luna TRX cleanup targets and all earlier rejected resources were not touched or retried.

No commit was created. All task commands and writes are stopped.
