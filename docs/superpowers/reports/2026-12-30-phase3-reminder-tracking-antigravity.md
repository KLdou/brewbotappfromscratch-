# ER-REMINDER-TRACKING Antigravity Report

- **Task**: `ER-REMINDER-TRACKING` (S2-110.01 — reminder writers under EF `NoTracking`)
- **Plan**: `docs/superpowers/plans/2026-12-30-phase3-reminder-tracking.md`
- **Branch**: `feat/telegram-ai` (no commits or staging)
- **Outcome**: `completed`
- **tests_final**: `true`

## Files Changed (In Scope Only)
- `server/src/BrewBotApp.Infrastructure/Repositories/ReminderAcknowledgementWriteRepository.cs`: explicit `.AsTracking()` on `BuildTrackedNotificationQueryable` and `BuildAffectedUnsentDeliveriesQueryable` (read-only queries remain `.AsNoTracking()`).
- `server/src/BrewBotApp.Infrastructure/Repositories/ReminderDispatchRepository.cs`: explicit `.AsTracking()` on `BuildCandidateUnsentDeliveriesQueryable` (delivery reclaim; `BuildDeliveryItemsWithScopeQueryable` remains `.AsNoTracking()`).
- `server/src/BrewBotApp.Infrastructure/Repositories/ReminderReconciliationRepository.cs`: explicit `.AsTracking()` on `BuildTrackedNotificationsQueryable` and `BuildAffectedUnsentDeliveriesQueryable` (closures, repeat updates, delivery invalidations).
- `server/src/BrewBotApp.Infrastructure/Repositories/ReminderSendRepository.cs`: explicit `.AsTracking()` on `BuildDeliveryByIdQueryable` and `BuildNotificationsByIdsQueryable` (prepare/finalize; existing tracked-entry preservation intact).
- `server/src/BrewBotApp.Infrastructure/Repositories/SessionReminderWriteRepository.Projections.cs` & `SessionReminderWriteRepository.cs`: extracted `BuildTrackedSessionQueryable` with explicit `.AsTracking()` and wired it into shared `LoadOwnedWritableSessionAsync` (toggle + checkpoint; read-only projections remain `.AsNoTracking()`).
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderTrackingTests.cs`: offline EF/Npgsql query-shape + ChangeTracker materialization tests under both `NoTracking` and `TrackAll` for all 5 repositories, including shared session settings/checkpoint load.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/ReminderWorkerTestHarness.cs` & `ReminderWorkerDatabaseTests.cs`: parameterized the two authorized scenarios (`Simultaneous_workers_...` and `Acknowledge_one_grouped_member_...`) across `TrackAll` and `NoTracking` with pre-transport reservation verification, fresh stored status/version assertions, no double send, and per-case scope quiescing.

## RED Evidence (Unmodified Production)
- **Offline RED** (`.artifacts/ertracking/red-7`): `scripts/run-task-gates.ps1 -OutDir .artifacts/ertracking/red-7 -Phase baseline -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Reminder'` -> `build` exit `0` (`23.77s`, 0 warnings/0 errors), `focused` exit `1` (`10.85s`, `121 passed / 5 failed / 0 skipped`); all 5 `TrackAll` controls passed, all 5 `NoTracking` cases failed (`Detached` / empty modified sessions). TRX: `.artifacts/ertracking/red-7/trx-focused/focused.trx`, log: `.artifacts/ertracking/red-7/focused.log`. (Prior attempts `red`..`red-6` fixed test-harness compile/table-name/parameter/assertion issues.)
- **Owned PG RED** (`.artifacts/ertracking/pg-red-4`, run `0f1fe4c7f51f4daf824d31d379429c5e`): `dotnet test ... --filter 'FullyQualifiedName~ReminderWorkerConcurrencyAndRepeatDatabaseTests.Simultaneous_workers|FullyQualifiedName~ReminderWorkerAcknowledgementAndReadDatabaseTests.Acknowledge_one_grouped_member' -c Release --framework net10.0 --no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> `build` exit `0`, `test` exit `1` (`28.192s`, `2 passed / 2 failed / 0 skipped`); both `TrackAll` controls passed, both `NoTracking` cases failed pre-transport reservation (`ConcurrencyVersion` remained `1` instead of `2`). Cleanup in `finally`: exit `0`, `HasFailures=false`, `Findings=[]` (`.artifacts/ertracking/pg-red-4/cleanup-report.json`). Note: `pg-red` hit `ConfigurationRejected` before `BREWBOT_TEST_ENV_FILE=.env` was set (no leases created); `pg-red-2`/`pg-red-3` added missing `ICommandAccessService` registration in test harness (`pg-red-2` cleanup exit `0`, `HasFailures=false`).

## Final Verification Evidence (`tests_final=true`, No Edits After Build)
- **Environment**: 16 logical CPUs; `Release` / `net10.0`; `dotnet build -m`; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Offline Final** (`.artifacts/ertracking/final`): `scripts/run-task-gates.ps1 -OutDir .artifacts/ertracking/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Reminder'` -> exit `0`, `ALL_PASSED=True` (`summary.json`).
  - `diff-check` exit `0` (`0.25s`), `diff-check-staged` exit `0` (`0.22s`), `git-status` exit `0` (`0.21s`).
  - `build`: exit `0` (`35.36s`, 0 warnings, 0 errors), log: `.artifacts/ertracking/final/build.log`.
  - `focused` (`Infrastructure.Tests`, `FullyQualifiedName~Reminder`): Completed, `126 passed / 0 failed / 0 skipped`, `11.06s`, exit `0`, TRX: `.artifacts/ertracking/final/trx-focused/focused.trx`, log: `.artifacts/ertracking/final/focused.log`.
  - `app` (`Application.Tests`): Completed, `1757 passed / 0 failed / 0 skipped`, `5.97s`, exit `0`, TRX: `.artifacts/ertracking/final/trx-app/app.trx`, log: `.artifacts/ertracking/final/app.log`.
  - `infra` (`Infrastructure.Tests`): Completed, `3778 passed / 0 failed / 0 skipped`, `69.75s` (concurrent wall `69.74s`), exit `0`, TRX: `.artifacts/ertracking/final/trx-infra/infra.trx`, log: `.artifacts/ertracking/final/infra.log`.
- **Owned PG Final** (`.artifacts/ertracking/pg-final`, run `16bc7749315746c88e5c54eb9edf9443`): same Release build (`--no-build --no-restore`), exact two authorized methods filter (`FullyQualifiedName~ReminderWorkerConcurrencyAndRepeatDatabaseTests.Simultaneous_workers|FullyQualifiedName~ReminderWorkerAcknowledgementAndReadDatabaseTests.Acknowledge_one_grouped_member`).
  - `pg-final`: Completed, `4 passed / 0 failed / 0 skipped`, `29.993s`, exit `0`, TRX: `.artifacts/ertracking/pg-final/trx/pg-final.trx`, log: `.artifacts/ertracking/pg-final/pg-test.log`.
  - Owned DB cleanup (`finally`): `BrewBotApp.TestSupport.dll cleanup --report` -> exit `0`, `HasFailures=false`, `Findings=[]`, report: `.artifacts/ertracking/pg-final/cleanup-report.json`, log: `.artifacts/ertracking/pg-final/cleanup.log`.

## Limitations, Unselected Checks & Cleanup
- Filter note: plan text abbreviated class names as `ReminderWorkerDatabaseTests.*`; actual classes in `ReminderWorkerDatabaseTests.cs` are `ReminderWorkerConcurrencyAndRepeatDatabaseTests` and `ReminderWorkerAcknowledgementAndReadDatabaseTests`, matched explicitly via `|`.
- Unselected per plan: `ReminderWorkerLeaseAndSuppressionDatabaseTests`, unfiltered `Postgres.IntegrationTests`, `RoundTrip.IntegrationTests`, `Get.IntegrationTests`, and live DB tests for session settings (covered offline).
- All owned disposable PG resources cleaned with zero failures; all temporary evidence retained under `.artifacts/ertracking/`.
- All task writes and commands have stopped prior to publishing `RESULT`.
