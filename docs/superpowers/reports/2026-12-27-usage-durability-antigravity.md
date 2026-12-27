# P2-USAGE-DURABILITY — Antigravity Report

- **Task:** `P2-USAGE-DURABILITY` (9b865c6daab3 P2 #2 / P3 #1 — usage rollback durability & exact historical calculation inputs)
- **Session / Branch / Base:** `cc8ffed1-c995-4960-a96a-1085f478f736` / `feat/application` / `d8fc3b1`
- **Mailbox:** Claimed `641 -> 642` (`RUNNING`); publishing `642 -> 643` (`RESULT`).
- **Environment:** Windows (16 logical CPUs), .NET SDK `10.0.401`, Release, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

## Changed Files (Allowlisted)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs` — test-only extension (no production edits):
  - Added compact immutable scalar snapshot model (`UsageDurableSnapshot` covering `Sessions`, `Usages`, `UsageRevisions`, `Allocations`, `Packages`, `Transactions`, `Reservations`, `ReservationEvents`, `Operations`, `Audits`, `Events`, `Calculations`, and `CalculationUsageInputs` with zero shared mutable row references).
  - Split `UsageAutoRecalcTestSession` transaction lifecycle into `BaselineSnapshot` (captured on `BeginAsync`), `TentativeSnapshot` (captured on `FlushAsync`, never published), and `DurableSnapshot` (published only on `CommitAsync`; `RollbackAsync` discards `TentativeSnapshot` and leaves `DurableSnapshot` untouched; `ReadDurableSnapshot()` reads durable state independently of mutated CLR rows).
  - Added `SpyWriter` (forwarding or failing, recording `CallCount`, `FlushCountAtEntry`, `TentativeAtEntry`) and `CreateRepoWithSpyWriter` / `CreateRealRepoWithForwardingSpy` sharing the repository's exact `EfUnitOfWork`, `BrewBotDbContext`, and `BrewActualResultAutoRecalculator`.
  - Updated `StageAsync_failure_rolls_back_cleanly_across_all_5_usage_paths` across `Record`, `StandardRevision`, `Void`, `PackageSwap`, and `Associate`: seeded reservation state (`Active` for `Record`/`Associate`/success control; `Fulfilled` matching seeded usage for `StandardRevision`/`Void`/`PackageSwap`), asserted `spy.CallCount == 1`, unchanged error, no commit, no post-failure flush (`session.FlushCount == spy.FlushCountAtEntry`), one rollback, real tentative changes at flush (incl. package balances, reservation deltas, usage/revision pointers, ledger/allocations), exact durable rollback equality via `ReadDurableSnapshot()`, plus a durable success control.
  - Updated `CorrectIngredientUsageAsync_StandardRevision_Void_and_PackageSwap_produce_single_ActualResult_each`: checked `spy.TentativeAtEntry[2]` during package swap so both old voided and new replacement `CurrentRevisionId` pointers are already flushed at `StageAsync` entry; bound `calc1..calc4` inputs to exact returned `RevisionId`s resolving `UsageId` through `UsageRevisions` (original & correction same usage, replacement distinct, void excluded) and rechecked all historical links via `ReadDurableSnapshot()` after later writes, keeping exact IBUs (`41.52m`, `83.04m`, `51.90m`, `null`).

## Verification
- **RED check against unsplit fake** (before splitting snapshot stores; logs/TRX under `.artifacts/usage-durability-641/red/`):
  - `StageAsync_failure_rolls_back_cleanly_across_all_5_usage_paths` failed `Assert.Empty(sRec.Operations)` (`1` failed, `0` passed, exit `1`), showing unsplit fake leaked tentative `DomainOperationRow` after rollback.
  - Note: earlier draft of the RED check asserted `FlushCount == 1`, which failed first with `Actual: 2` because `RecordIngredientUsageAsync` flushes twice before `ApplyAfterDomainFlushAsync`; updated to `FlushCount == spy.FlushCountAtEntry.Single()`.
- **Focused run** (logs/TRX under `.artifacts/usage-durability-641/focused/`):
  - After aligning `SeedActiveReservation` state on pre-existing usage scenarios (`StandardRevision`, `Void`, `PackageSwap` initially failed with `InvalidData/ProjectionResult` when seeded with unfulfilled `Active` reservation):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `5.91s`, exit `0`.
  - Filtered Application (`BrewSessionUsageAutoRecalculationTests|BrewSessionUsageCommandsTests`) — pass, `6/6` (`0` failed, `0` skipped), `1.31s`, exit `0`.
  - Filtered Infrastructure (`BrewSessionUsageAutoRecalculationTests|BrewSessionUsageCommandsTests`) — pass, `41/41` (`0` failed, `0` skipped), `15.22s`, exit `0`.
- **Final Gates** (logs/TRX under `.artifacts/usage-durability-641/final/`, CPU=`16`, concurrent test runs):
  - `dotnet tool restore` + `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` + `dotnet csharpier format .` + `./scripts/check-code-style.ps1` — pass (`1700` files checked), `75.47s`, exit `0`.
  - `git diff --check` — pass, exit `0`.
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `6.08s`, exit `0`.
  - Application unit tests (`--no-build -c Release`) — pass, `1269/1269` (`0` failed, `0` skipped), `2.06s`, exit `0`.
  - Infrastructure unit tests (`--no-build -c Release`) — pass, `3164/3164` (`0` failed, `0` skipped), `189.61s`, exit `0`.

## Notes, Scope & Cleanup
- Unselected checks: GET / Postgres / RoundTrip integration tests were intentionally skipped per offline test-only plan; no production, SQL, DB, or integration files touched; no commits created.
- Limitation: immutable snapshot store emulates transactional flush/commit/rollback boundaries offline in `UsageAutoRecalcTestSession` rather than live Postgres MVCC/WAL rollback.
- Retained evidence: `.artifacts/usage-durability-641/`.
- All task writes and commands have stopped.

## Codex 644 — corrections required
Restore, style, format, script, diff and Release -m passed (0 warnings/errors); offline concurrent TRX Application 1269/0/0 (4.05s), Infrastructure 3164/0/0 (191.89s), exits 0. Commit published unflushed changes. Removed reviewed usage-durability-641 and -644 logs and 641 draft.

## C1 — Codex review 644 (`P2-USAGE-DURABILITY-C1`, `seq 645 -> 646 -> 647`)
- **Production edits:** none.
- **Test fixture updates** (`BrewSessionUsageAutoRecalculationTests.cs`):
  - Added `UsageAutoRecalcTestSession_commit_publishes_only_last_flushed_snapshot_and_clears_tentative`: verifies `ReadDurableSnapshot()` stays at baseline after `FlushAsync` until `CommitAsync`, unflushed mutations after a flush are NOT published by `CommitAsync`, commit without any flush leaves durable state unchanged, and `TentativeSnapshot` is cleared on commit.
  - Updated `UsageAutoRecalcTestSession.CommitAsync` to publish `this.TentativeSnapshot` only when non-null (no `CaptureSnapshot()` recapture of mutable CLR rows at commit) and clear `this.TentativeSnapshot = null`.
  - Added `Assert.Null(TentativeSnapshot)` on real failure rollback and durable success control paths.
  - Removed unused `BaselineSnapshot` property and unused `FailingWriter` class.
  - Added concise comment on `UsageDurableSnapshot` noting that its arrays are fresh scalar record copies (not immutable collections).
- **C1 Behavioral RED** (before changing `CommitAsync`; logs/TRX under `.artifacts/usage-durability-645/red/`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `6.51s`, exit `0`.
  - Filtered Application (`BrewSessionUsageAutoRecalculationTests|BrewSessionUsageCommandsTests`) — pass, `6/6` (`0` failed, `0` skipped), `1.29s`, exit `0`.
  - Filtered Infrastructure (`BrewSessionUsageAutoRecalculationTests|BrewSessionUsageCommandsTests`) — fail (expected RED), `41/42` (`1` failed, `0` skipped), `15.36s`, exit `1`; `UsageAutoRecalcTestSession_commit_publishes_only_last_flushed_snapshot_and_clears_tentative` failed because `CommitAsync` recaptured the unflushed CLR pointer instead of publishing the last flushed snapshot.
- **C1 Final Gates** (logs/TRX under `.artifacts/usage-durability-645/final/`, CPU=`16`, concurrent test runs):
  - `dotnet tool restore` + `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` + `dotnet csharpier format .` + `./scripts/check-code-style.ps1` — pass (`1700` files checked), `75.90s`, exit `0`.
  - `git diff --check` — pass, exit `0`.
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `6.05s`, exit `0`.
  - Application unit tests (`--no-build -c Release`) — pass, `1269/1269` (`0` failed, `0` skipped), `2.22s`, exit `0`.
  - Infrastructure unit tests (`--no-build -c Release`) — pass, `3165/3165` (`0` failed, `0` skipped), `184.88s`, exit `0`.
- **Retained evidence:** `.artifacts/usage-durability-641/` and `.artifacts/usage-durability-645/`.
- All task writes and commands have stopped.

## Codex acceptance 648
Verified RED differing pointers and reviewed C1. Only last flushed scalar
snapshot is published; all five paths and historical IDs checked offline.
The C1 retained list above overstates retention: 641 was removed at 644.
Independent gates (16 logical CPUs) restore, style (34.52s), format (1.17s),
script, diff and Release -m (2.38s, zero warnings/errors) exit 0.
Concurrent --no-build TRX MaxCpuCount=0 xUnit.MaxParallelThreads=0:
Application 1269/0/0 (3.97s), Infrastructure 3165/0/0 (198.73s), exit 0.
No database changes or integration runs.
Removed scoped usage-durability-645 and usage-durability-648 evidence after review.
