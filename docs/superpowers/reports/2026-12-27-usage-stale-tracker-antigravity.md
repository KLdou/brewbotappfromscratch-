# P2-USAGE-STALE-TRACKER — Antigravity Report

- **Task:** `P2-USAGE-STALE-TRACKER` (`sequence: 807 -> 808 -> 809`), branch `feat/application` (base `b388efc`)
- **Outcome:** `completed` | `tests_final: true` | `commands_stopped: true`
- **Changed files (allowlist only, characterization test-only):**
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAssociationImpactTests.cs`
  - `docs/superpowers/reports/2026-12-27-usage-stale-tracker-antigravity.md`

## Changes

- Added `Association_rejects_tracked_Unchanged_session_when_second_fresh_read_advances_version_and_allows_matched_version_control` and a narrow test-local `IUnitOfWorkSession` decorator (`FreshSessionReadUnitOfWorkSession`) in `BrewSessionUsageAssociationImpactTests.cs` exercising the real `AssociateStandaloneTransactionAsync`.
- **Stale tracked `Unchanged` case:** attaches the exact `BrewSessionRow` (`ConcurrencyVersion = 1L`, `EntityState.Unchanged`) to the repository `BrewBotDbContext`, sends a valid owned association request matching `ExpectedSessionConcurrencyVersion = 1L` (so `LoadOwnedSessionForUsageMutationAsync` succeeds), and returns a separate fresh `BrewSessionRow` on the second `GetTable<BrewSessionRow>()` query (`VerifySessionNotStaleAsync`) with identical owner/id/plan/revision/status/archive and `ConcurrencyVersion = 2L` (`N + 1`). Verifies second read (`SessionQueryCount == 2`), `Conflict("ExpectedSessionConcurrencyVersion")`, rollback (`RollbackCount == 1`), no flush/commit/additions (`FlushCount == 0`, `CommitCount == 0`, `AddCount == 0`), no recalculation (`SpyWriter.CallCount == 0`), `TentativeSnapshot == null`, and unchanged durable snapshot (`AssertSnapshotsEqual`).
- **Matched-`N` control:** independent identical setup returning a separate fresh `BrewSessionRow` with `ConcurrencyVersion = 1L` (`N`) on the second query. Passes `VerifySessionNotStaleAsync`, simulates `BrewBotDbContext.SaveChangesAsync()` version bump + `ChangeTracker.AcceptAllChanges()` on flush for the attached `Modified` session row, and asserts `Committed`, `SessionQueryCount >= 2`, `CommitCount == 1`, `RollbackCount == 0`, `SpyWriter.CallCount == 1`, `SessionConcurrencyVersion == 2L`, and single created usage + allocation. Kept the existing initial stale-request test (`ExpectedSessionConcurrencyVersion = 99L`).

## Verification

- **Final command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/usage-stale-tracker/final-3 -Phase final -Format -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests'`
- **Prior attempts (retained):** `.artifacts/usage-stale-tracker/final` and `.artifacts/usage-stale-tracker/final-2` failed `focused` (`55/56`) on the matched-`N` control (`Conflict("SessionConcurrencyVersion")` in `BrewActualResultWriter`) before the test decorator simulated `BrewBotDbContext` flush version increment and `AcceptAllChanges()`.
- **Environment:** `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `PS 5.1.26100.9168`, concurrent wall `213.52s`
- **Style & build (`final-3`):** `tool-restore` exit `0` (`0.39s`), `dotnet-format` exit `0` (`34.89s`), `csharpier` exit `0` (`1.54s`), `check-style` exit `0` (`41.7s`), `diff-check` exit `0` (`0.05s`), `git-status` exit `0` (`0.08s`), `build` exit `0` (`6.19s`, `0` warnings, `0` errors)
- **Test batches (`final-3`):**
  - `focused` (`BrewSessionUsageAutoRecalculationTests` in `Infrastructure.Tests`): `Passed` | `56/0/0` (executed `56`) | `19.04s` | exit `0`
  - `app` (`BrewBotApp.Application.Tests`): `Passed` | `1304/0/0` (executed `1304`) | `4.5s` | exit `0`
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Passed` | `3243/0/0` (executed `3243`) | `211.45s` | exit `0`
- **Retained evidence:** `.artifacts/usage-stale-tracker/final-3/` (`summary.json`, `env.txt`, `git-status.txt`, per-step `.log`/`.exit`/`.elapsed`, `trx-focused/focused.trx`, `trx-app/app.trx`, `trx-infra/infra.trx`).

## Limitations, cleanup, and stop confirmation

- **Gaps / unselected checks:** Offline in-memory UoW + attached `DbContext` entry characterization only; makes no claim of real EF SQL execution or PostgreSQL concurrency proof. Live DB / integration tests unselected per plan and targeted integration policy.
- **Cleanup & stop:** Only allowlisted test file and this report were edited; no production changes, commits, index edits, or stray files. No code/test/config edits occurred after `final-3` (`tests_final=true`). All task writes and commands have stopped.

## Codex acceptance
Reviewed all hunks, matched request and second-query control, and compared the
test flush simulation with BrewBotDbContext.AdvanceConcurrencyVersions.
Checked final-3 Release build, filter, exits and TRX including new case.
Gemini results verified without reruns. Prior setup failures resolved.
Removed raw runs, consumed draft and superseded prep; no cleanup failures.
