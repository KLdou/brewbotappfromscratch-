# P2-SESSION-AUTODETECT — Antigravity report

- **Task:** `P2-SESSION-AUTODETECT` (9b865c6daab3 P2 #1 — reject disabled EF `AutoDetectChangesEnabled` before session writes)
- **Session:** `cc8ffed1-c995-4960-a96a-1085f478f736` (`seq 661 -> 662 -> 663`)
- **Branch / Base:** `feat/application` at `5024718` (no commits, no pushes, no DB/SQL/API changes)
- **Allowlist files changed:**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionTransactionGuard.cs` (+7)
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs` (+165)
  - `docs/superpowers/reports/2026-12-27-session-autodetect-antigravity.md` (this report)
- **Plan:** `docs/superpowers/plans/2026-12-27-session-autodetect.md`

## Changes

- Added an actionable `InvalidOperationException` guard in `BrewSessionTransactionGuard.BeginCleanTransactionAsync` when `!dbContext.ChangeTracker.AutoDetectChangesEnabled`, placed **after** explicit `DetectChanges()` and pending-change rejection and **before** `unitOfWork.BeginTransactionAsync(cancellationToken)`. Error message explicitly names `ChangeTracker.AutoDetectChangesEnabled` and instructs enabling it before brew session writes. No flags mutated, nothing detached or cleared, no version/write semantics changed.
- Added theory `CorrectStepTimingAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable` with `[InlineData("Brewing")]` and `[InlineData("Cancelled")]` in `BrewSessionStepsAutoRecalculationTests`:
  - Seeds valid prior `ActualResult` and `CurrentCalculationId` via successful `CompleteStepAsync` under default settings; for `Cancelled`, sets `Status = "Cancelled"` and `CancelledAt = baseNow`.
  - Attaches an unrelated clean `BrewSessionRow` (`EntityState.Unchanged`, `HasChanges() == false`), captures independent `beforeWorking = session.CaptureSnapshot()` and `beforeDurable = session.ReadDurableSnapshot()`, then sets `db.ChangeTracker.AutoDetectChangesEnabled = false`.
  - Asserts `InvalidOperationException` containing `AutoDetectChangesEnabled`, caller flag still `false`, zero new `Begin`/`Flush`/`Commit`/`Rollback`, unchanged working and durable snapshots, unchanged `CurrentCalculationId`/versions/timing, and unrelated entity still tracked `Unchanged` with clean tracker.
  - Explicitly re-enables `AutoDetectChangesEnabled = true` and retries the exact same valid command on the same UoW: asserts success, `ConcurrencyVersion + 1`, step version `+ 1`, updated timing, new `ActualResult` and pointer (higher IBU) for `Brewing`, cleared `CurrentCalculationId` without new calculation for `Cancelled`, committed durable snapshot parity, and unrelated entity still tracked `Unchanged`.
  - Existing dirty-tracker test (`Dirty_DbContext_tracker_with_AutoDetectChanges_disabled_rejects_all_entry_points_without_saving_or_clearing_tracker`) remains intact and green.

## Evidence (CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)

- **Behavioral RED** (`.artifacts/session-autodetect-661/red/`): build `exit=0 elapsed=36.83s`; test `CorrectStepTimingAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable` `exit=1 elapsed=9.26s`, TRX `total=2 executed=2 passed=0 failed=2 skipped=0` — neither `Brewing` nor `Cancelled` threw `InvalidOperationException` against the unmodified guard.
- **Focused build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=8.49s`.
- **Focused concurrent tests** (`--filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests|FullyQualifiedName~BrewSessionUsageAutoRecalculationTests|FullyQualifiedName~BrewSessionStepCommandsTests"`, `.artifacts/session-autodetect-661/focused/`):
  - Application.Tests: `exit=0 elapsed=3.14s total=7 executed=7 passed=7 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=17.75s total=63 executed=63 passed=63 failed=0 skipped=0`
- **Style & diff gates** (`.artifacts/session-autodetect-661/style/`, wall `78.81s`): `dotnet tool restore` `exit=0 (0.45s)`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` `exit=0 (34.20s)`, `dotnet csharpier format .` `exit=0 (1.50s)`, `./scripts/check-code-style.ps1` `exit=0 (42.53s)`, `git diff --check` `exit=0`.
- **Final build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=2.78s`, `0 Warning(s)`, `0 Error(s)`.
- **Final concurrent unit tests** (`.artifacts/session-autodetect-661/final/`):
  - Application.Tests: `exit=0 elapsed=4.08s total=1269 executed=1269 passed=1269 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=201.75s total=3169 executed=3169 passed=3169 failed=0 skipped=0`
- **`git status --short`:** only the two allowlisted source/test files modified (+ pre-existing untracked docs/assets and plan).

## Limitations & Unselected Checks

- Guard covers only callers going through `BrewSessionTransactionGuard.BeginCleanTransactionAsync` (other guards like boil/measurement were explicitly out of scope per plan).
- Offline tests verify guard ordering and fake store state; no live PostgreSQL/integration/GET/RoundTrip tests run (out of scope per plan).
- Retained evidence: `.artifacts/session-autodetect-661/` (`red`, `focused`, `style`, `final`). Did not touch `.artifacts/phase2-661-prep/`.
- Cleanup: none needed (no temp DBs or leftover processes). All task writes and commands have stopped.

## Codex acceptance 664
Reviewed guard and both cases during independent verification. Confirmed
14 shared entry points, preserved dirty rejection priority and no transaction
on disabled clean tracker. Verified two RED failures, 7 + 63 focused passes,
independent working and durable baselines and same-scope retry after explicit
re-enable (new pointer vs clearing). Separate transaction guards not covered.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1269/0/0 (4.08s), Infrastructure 3169/0/0 (205.43s).
Removed scoped session-autodetect-661 and session-autodetect-664 evidence after review.
