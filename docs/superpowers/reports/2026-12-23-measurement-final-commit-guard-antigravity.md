# Report: P2-MEASUREMENT-SCOPE (READY #469)

## Assignment

- **Task ID:** `P2-MEASUREMENT-SCOPE`
- **Mailbox:** `READY #469` -> `RUNNING #470` (session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Base commit / branch:** `502beb8dc8df2c8bbc19ca1d8dab498b05baca4c` on `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-23-measurement-final-commit-guard.md`
- **Report:** `docs/superpowers/reports/2026-12-23-measurement-final-commit-guard-antigravity.md`

## Changed Files

Only files inside the task allowlist were edited:

1. `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8BDatabaseTests.cs`
2. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs`
3. `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Transaction.cs`
4. `docs/superpowers/reports/2026-12-23-measurement-final-commit-guard-antigravity.md`

Formatting/style commands introduced zero drift outside the allowlist.

## Summary of Changes

1. **Two-scope selection regression (`BrewMeasurementSlice8BDatabaseTests.cs`):**
   - Retained all prior stale-state and response checks in `Two_scopes_sharing_session_refresh_stale_identity_map_without_clearing_scope_A_tracker`.
   - Added a fresh isolated `AsNoTracking` `CreateRuntimeContext()` verification after Scope B commits (`commitB`), projecting `BrewMeasurementSelectionRow` for `(ownerId, seeded.SessionId, "OG")`, asserting a unique row pointing to `m2` and capturing `persistedOgVersionAfterB`.
   - Added a second fresh isolated `AsNoTracking` `CreateRuntimeContext()` verification after Scope A commits (`commitA`) without resetting Scope A/B trackers, asserting persisted `BrewSessionRow.ConcurrencyVersion == 7L`, unique OG selection pointing to `m3`, and persisted OG `ConcurrencyVersion == persistedOgVersionAfterB + 1L`.
2. **Single-pass change detection at transaction entry (`BrewMeasurementWriteScopeTests.cs`, `BrewMeasurementWriteRepository.Transaction.cs`):**
   - Added `[Theory]` test `Dirty_attached_clr_mutation_runs_single_change_detection_pass_at_entry_for_auto_enabled_and_disabled(bool autoDetectChangesEnabled)` covering both `true` and `false` across all four commands (`RecordAsync`, `ReviseAsync`, `ChangeSelectionAsync`, `CorrectAsync`).
   - Isolated guard observation via EF Core `ChangeTracker.DetectingAllChanges` attached/detached around each command call only (excluding setup `Attach`/mutation and post-call `Entry(...)` assertions).
   - Verified rejection with `InvalidOperationException` before `BeginTransactionAsync` (`BeginCount == 0`, `FlushCount == 0`, `CommitCount == 0`, no advisory locks), preservation of pending `EntityState.Modified` state and mutated CLR value, preservation of `AutoDetectChangesEnabled`, and recovery after detaching the caller's pending entity. Retained all existing dirty/cancellation/recovery/replay tests unchanged.
   - Updated `BeginCleanMeasurementTransactionAsync` to call `DetectChanges()` explicitly only when `!this.dbContext.ChangeTracker.AutoDetectChangesEnabled`, avoiding redundant double detection when `AutoDetectChangesEnabled` is `true` and without toggling `AutoDetectChangesEnabled`.

## TDD Evidence (RED -> GREEN)

- **Environment:** `16` logical processors (`[Environment]::ProcessorCount = 16`); VSTest/xUnit flags `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **RED (before production edit):**
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~Dirty_attached_clr_mutation_runs_single_change_detection_pass_at_entry_for_auto_enabled_and_disabled" --logger trx --results-directory .artifacts/measurement-scope-469/red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `RED | total=2 passed=1 failed=1 skipped=0 | elapsed=44.06s | exit=1`
  - Actual RED cause: `Dirty_attached_clr_mutation_runs_single_change_detection_pass_at_entry_for_auto_enabled_and_disabled(autoDetectChangesEnabled: True)` failed with `Assert.Equal() Failure: Values differ Expected: 1 Actual: 2` because `BeginCleanMeasurementTransactionAsync` called explicit `DetectChanges()` and then `HasChanges()` triggered a second automatic `DetectChanges()` pass.
  - Evidence: `.artifacts/measurement-scope-469/red/red-test.log` and `.artifacts/measurement-scope-469/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_09_56_net10.0.trx`
- **Targeted GREEN (after production edit):**
  - Note: an initial targeted run observed `AutoDetectChangesEnabled == false` inside `DetectingAllChanges` because EF Core internally disables auto-detect during `DetectChanges()` execution for re-entrancy protection; that test-only internal-state check was removed while keeping `detectCount == 1` and post-call `AutoDetectChangesEnabled == autoDetectChangesEnabled` assertions intact.
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewMeasurementWriteScopeTests" --logger trx --results-directory .artifacts/measurement-scope-469/green-2 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `GREEN_TARGETED | total=9 passed=9 failed=0 skipped=0 | elapsed=28.16s | exit=0`
  - Evidence: `.artifacts/measurement-scope-469/green-2/green-targeted.log` and `.artifacts/measurement-scope-469/green-2/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_11_34_net10.0.trx`

## Final Verification Gates

All final gates were run after the final source edit (one final `Release` build with bare `-m`, followed by `--no-build` tests; `16` logical CPUs):

| Gate | Command | Exit | Elapsed | Result / Evidence |
| --- | --- | ---: | ---: | --- |
| Tool restore | `dotnet tool restore` | 0 | 0.37s | `.artifacts/measurement-scope-469/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 33.27s | `.artifacts/measurement-scope-469/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | 0 | 1.49s | `.artifacts/measurement-scope-469/gates/03-csharpier.log` |
| Code style check | `./scripts/check-code-style.ps1` | 0 | 40.74s | `.artifacts/measurement-scope-469/gates/04-check-code-style.log` |
| Diff check | `git diff --check` | 0 | 0.07s | `.artifacts/measurement-scope-469/gates/05-git-diff-check.log` |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 14.94s | `.artifacts/measurement-scope-469/final/06-build.log` |
| Infrastructure tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/measurement-scope-469/final/trx -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 157.33s | `total=2987 passed=2987 failed=0 skipped=0`; `.artifacts/measurement-scope-469/final/07-infra-tests.log` and `.artifacts/measurement-scope-469/final/trx/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_13_29_net10.0.trx` |

## Limitations & Targeted Integration Policy

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the task plan, no GET read path or database schema was changed.
- `BrewMeasurementSlice8BDatabaseTests` was extended and verified to compile in the `Release` solution build; its execution against PostgreSQL is explicitly deferred (no integration tests or live DB runs were executed).
- No commits, merges, or pushes were performed.

## Cleanup & Retained Evidence

- **Cleaned:** Removed intermediate `.artifacts/measurement-scope-469/green/` directory from the first targeted test run.
- **Retained under ignored `.artifacts/measurement-scope-469/` for Codex acceptance:**
  - `red/` (RED test log and TRX proving `Expected: 1, Actual: 2`)
  - `green-2/` (targeted GREEN test log and TRX)
  - `gates/` (tool restore, format, csharpier, style check, `git diff --check` logs)
  - `final/` (final `Release` build log, full `Infrastructure.Tests` log and TRX)

## Handoff Confirmation

All task commands and file writes have stopped. No background task commands remain running.
