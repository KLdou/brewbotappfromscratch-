# ER-GET-FILES — S2-034.01 and S2-033.03

- Task ID: `ER-GET-FILES` | Session: `f42561e0-2648-4cfc-9950-6dfb299687af` | Branch: `feat/telegram-ai` (HEAD `636debf`, no commits)
- Scope: only the 3 allowed files (`ReadDatabaseRegistry.cs`, `SessionAnalysisGetMaintenanceRegistryHistoryTests.cs`, `ActualResultGetRollbackRecheckTests.cs`). Offline temporary fixtures only; no real DB, real registry, or real marker files accessed.
- `tests_final`: `true` (all final checks passed on unchanged final inputs; no code/test/build/config/fixture edits after the final gate).

## Changes

- **S2-034.01** (`ReadDatabaseRegistry.cs`): set `AllowDuplicateProperties = false` on `strictCentralJsonOptions` only; no other loader changes.
- **S2-034.01** (`SessionAnalysisGetMaintenanceRegistryHistoryTests.cs`): added `Rejects_isolated_creation_when_central_record_contains_duplicate_stage_without_echoing_value` inserting contradictory earlier `"stage": "CleanedUp"` before authoritative `"stage": "Ready"` in raw `registry.json`; verifies ordinary `LoadEntries` still returns `"Ready"`, strict `PrepareAsync` refuses with `preflight-registry` / `UnreconciledRegistryHistory`, does not call provisioning, does not echo `"CleanedUp"` in `Message`/`ToString()`, and preserves all bytes with no `B`/recovery marker created.
- **S2-033.03** (`ActualResultGetRollbackRecheckTests.cs`): added `[InlineData("whitespace")]` to `Interrupted_rollback_A_equals_R_fails_when_marker_drifts_during_async_A_validation_without_clearing_marker`, appending one ASCII space (`(byte)' '`) to the valid marker during async A validation; verifies `UnresolvedRecoveryState` refusal, preserved A/R/B, retained exact drifted marker bytes, and no live B validation.

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `STEP_TIMEOUT_SECONDS=900`, `POLL_INTERVAL_MS=200`, `PS_VERSION=5.1.26100.9168`.

- **RED baseline** (`./scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetMaintenanceRegistryHistoryTests|FullyQualifiedName~ActualResultGetRollbackRecheckTests' -Phase baseline -OutDir .artifacts/ergetfiles/red -SkipFull`):
  - `diff-check` / `diff-check-staged` / `git-status`: pass, exit `0`, `0.25s` / `0.21s` / `0.22s`.
  - `build`: pass, warnings=`0`, errors=`0`, `44.39s`, exit `0`.
  - `focused` (infra): FAIL (expected behavioral RED), `25/1/0` (executed `26`), `6.95s`, exit `1`.
  - First failure: `SessionAnalysisGetMaintenanceRegistryHistoryTests.Rejects_isolated_creation_when_central_record_contains_duplicate_stage_without_echoing_value` — `Assert.False(provisioned)` failed (`Actual: True`, line 408; strict loader accepted duplicate stage and entered provisioning). Log: `.artifacts/ergetfiles/red/focused.log`.
  - S2-033.03 `whitespace` case passed in baseline as expected (coverage only).
- **Final gate** (`./scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetMaintenanceRegistryHistoryTests|FullyQualifiedName~ActualResultGetRollbackRecheckTests' -Phase final -OutDir .artifacts/ergetfiles/final`):
  - `diff-check` / `diff-check-staged` / `git-status`: pass, exit `0`, `0.26s` / `0.22s` / `0.22s`.
  - `build`: pass, warnings=`0`, errors=`0`, `9.19s`, exit `0`.
  - `focused` (infra): PASS, `26/0/0` (executed `26`), `6.52s`, exit `0`.
  - `app` (`BrewBotApp.Application.Tests`): PASS, `1945/0/0` (executed `1945`), `5.56s`, exit `0`.
  - `infra` (`BrewBotApp.Infrastructure.Tests`): PASS, `4011/0/0` (executed `4011`), `64.33s`, exit `0` (`+2` vs prior `1856dfa` 4009).
  - Concurrent wall: `64.32s`; `all_passed=true`, `tests_final_candidate=true`, `stopped=false`, `timed_out=false`.

## Evidence paths (retained)

- RED: `.artifacts/ergetfiles/red/{summary.json,env.txt,git-status.txt,diff-check.log,diff-check-staged.log,build.log,focused.log,*.exit,*.elapsed}` and `.artifacts/ergetfiles/red/trx-focused/focused.trx`.
- Final: `.artifacts/ergetfiles/final/{summary.json,env.txt,git-status.txt,diff-check.log,diff-check-staged.log,build.log,focused.log,app.log,infra.log,*.exit,*.elapsed}` and `.artifacts/ergetfiles/final/{trx-focused/focused.trx,trx-app/app.trx,trx-infra/infra.trx}`.

## Pending / unselected checks & limitations

- Style/formatting (`csharpier` / IDE0009): skipped by gate runner (runs at pre-commit).
- PostgreSQL integration suites: unselected (offline task; no schema or SQL query path changed).
- Cleanup: all test fixtures used per-test temp directories cleaned in `Dispose`; no DB resources created; retained `.artifacts/ergetfiles/{red,final}` for Codex review.
- No commits made; no unrelated files modified. Pre-existing untracked files untouched.

## Stop confirmation

All task writes and commands are stopped before publishing `RESULT`.
