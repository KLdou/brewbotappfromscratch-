# P2-NTF-PG-C1 Antigravity Report

- **Task**: `P2-NTF-PG-C1` — focused owned PostgreSQL worker proofs (C1 addendum)
- **Plan**: `docs/superpowers/plans/2026-12-29-ntf-pg.md`
- **Outcome**: `completed`
- **tests_final**: `true`

## Files Modified (In Scope Only)
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/ReminderWorkerTestHarness.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/ReminderWorkerDatabaseTests.cs`
- `docs/superpowers/reports/2026-12-29-ntf-pg-c1-antigravity.md` (new)

No production files, shared test support files, or git staging/commits were modified.

## C1 Proof Gaps Closed
1. **Bounded barrier synchronization**: both worker `Barrier.SignalAndWait` calls in `ReminderWorkerConcurrencyAndRepeatDatabaseTests` are bounded with `TimeSpan.FromSeconds(10)` and asserted `true`.
2. **Overdue plan reservation/stock immutability & post-repeat assertions**: `SeedOverdueDatePlanWithReservationAsync` seeds an active `InventoryReservationRow` and `InventoryItemRow` for ownerB's overdue local-day plan; both owners' stock, reservations, session, and steps are freshly asserted unchanged after the keyset sweep and again after the repeat tick.
3. **Preflight MashPh & permit invariants**: before `PrepareAsync`, `MashPh` is asserted absent and `MashIn.ActualStartAt` is set to `clock.GetUtcNow()` (now, not future); after `PrepareAsync`, the inserted `MashPh` row is asserted `Pending` with `BasisActualStartAt == mashInActualStartUtc` and `PlannedAt > mashInActualStartUtc`, and the persisted delivery `ConcurrencyVersion` matches `permitB.ConcurrencyVersion > freshClaimB.ConcurrencyVersion`; replaying `PrepareAsync(freshClaimB)` before `FinalizeAsync` is asserted `StaleClaim`.
4. **Wrong-owner error, fresh acknowledged row, and read-only SQL proof**: wrong-owner acknowledgement is asserted `CommandFailureKind.NotFound` on field `"NotificationId"`; after replay, a fresh runtime context asserts `NotificationRow` status `"Acknowledged"`, `AcknowledgedAt`, and `ConcurrencyVersion == waterSaltsVersion + 1`; `ISessionReminderReadQueries.GetSessionRemindersAsync` runs through `CreateCommandTestSession(..., interceptors: [readOnlyGuard])` using `ReadOnlySqlGuardInterceptor` (rejecting non-query and non-read SQL, asserting `ExecutedCommandCount > 0`).

## Final Verification Evidence
- **Run ID**: `ed973a3ea4064dfe95475fca8a062159`
- **Attempt directory**: `.artifacts/ntfpg/ed973a3ea4064dfe95475fca8a062159/`
- **CPU / Concurrency**: 16 logical CPUs; `dotnet build -c Release -m`; `dotnet test -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Commands, Exits & Timings**:
  - `scripts/check-code-style.ps1` -> exit `0` (`47.167s`), exit file: `code-style.exit.txt`, log: `code-style.log`
  - `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0` (`4.39s`), exit file: `build.exit.txt`, log: `build.log`
  - `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj --filter FullyQualifiedName~ReminderWorker --framework net10.0 -c Release --no-build --no-restore --logger trx;LogFileName=reminder-worker.trx --results-directory ... -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> exit `0` (`44.765s`, `3/3` passed, `0` failed, `0` skipped), exit file: `test.exit.txt`, TRX: `trx/reminder-worker.trx`, log: `test.log`
  - `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll cleanup --report ...` (in `finally`) -> exit `0` (`0.159s`), `HasFailures: false`, `Findings: []`, exit file: `cleanup.exit.txt`, report: `cleanup-report.json`, log: `cleanup.log`
- **Total elapsed**: `96.889s`

## Prior Attempts & Limitations
- Note from original P2-NTF-PG run: two pre-test configuration-rejected cleanup attempts occurred before tests or leases were created.
- During C1, attempt `c85d2f2e17dd4e7b82477445f291e0b7` failed fast (`ConfigurationRejected`, no leases created) before `BREWBOT_TEST_ENV_FILE` was pointed to `.env`; all logs/exit files are preserved.
- Unfiltered `Postgres.IntegrationTests`, `RoundTrip.IntegrationTests`, `Get.IntegrationTests`, and offline unit suites were not run per plan scope.
- All task writes and commands have stopped prior to publishing `RESULT`.
