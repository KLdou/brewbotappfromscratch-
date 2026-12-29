# P2-GATES-112-C1 Correction Report (Antigravity / Gemini)

- **Task:** `P2-GATES-112-C1` (correction round 1: exceptional launch/wait cleanup, creation-time-verified PID ownership, disposed-event callback guard, and mirror Git environment isolation)
- **Branch / Base:** `feat/application` @ `fd1e917` (preserving prior `P2-GATES-112` scope and `docs/superpowers/reports/2026-12-29-gates-112-antigravity.md`)
- **Plan:** `docs/superpowers/plans/2026-12-29-gates-112.md` (Codex C1 addendum)
- **Outcome:** `completed` (`tests_final=true`)

## C1 Changes (strictly within allowlist)
1. `scripts/TaskGateProcess.ps1`
   - Captured `StartTimeUtc` on `TaskGateProcessHandleV2` at process start; guarded `stdoutDone.Set()` / `stderrDone.Set()` and `Dispose()` under `writeLock` (catching `ObjectDisposedException`) so async stream callbacks never set disposed events after drain timeout; added `DisposeProcess()` and `processDisposed`/`InvalidOperationException` guard in `HasExited`.
   - Replaced bare PPID/numeric-PID termination with creation-time-verified ancestry (`Get-OwnedDescendantEntries` requiring `CreationUtc >= parentUtc - 1s`) and `Stop-OwnedProcessTree -Handle <TaskGateProcessHandleV2>`: kills the owned root OS `Process` handle directly, re-verifies each descendant's `StartTime` (`<= 2s` tolerance) before `Kill()` (no unchecked numeric `taskkill`/`Stop-Process` fallback), waits boundedly up to `GraceMs`, and returns `{ Succeeded; SurvivingPids }` so teardown failures surface explicitly.
   - Updated `Wait-TrackedGateProcesses` `finally` to unconditionally terminate any still-running owned process handle (covering STOP, timeout, and unexpected exceptions) before draining and disposing, surfacing `TeardownFailed`.
2. `scripts/run-task-gates.ps1`
   - Wrapped both single-step (`Invoke-GateCommand`) and concurrent `app` + `infra` launch/wait in `try/finally` so an exception during `infra` launch (or wait) immediately stops, drains, and disposes `app` and its owned descendants, reporting failure (`all_passed=false`, `tests_final_candidate=false`, nonzero exit); cleared `$handles` after `Wait-TrackedGateProcesses` completes cleanly; surfaced `TEARDOWN_FAILED` if teardown fails.
3. `scripts/tests/test-task-gates-process.ps1`
   - Isolated and restored all Git repository-override environment variables (`GIT_DIR`, `GIT_WORK_TREE`, `GIT_INDEX_FILE`, `GIT_OBJECT_DIRECTORY`, `GIT_ALTERNATE_OBJECT_DIRECTORIES`, `GIT_COMMON_DIR`, `GIT_CONFIG_GLOBAL`, `GIT_CONFIG_SYSTEM`, `GIT_CONFIG_PARAMETERS`, `GIT_CONFIG_COUNT`) before mirror `git init/config/add/commit`, checking `$LASTEXITCODE` and `.git` creation fail-fast (using `git config --local`).
   - Added deterministic `infra-launch-throws` case (fake `build` creates `<outDir>\infra.log` directory, `app` spawns grandchild and sleeps 30s) asserting fast nonzero exit (`< 10s`), `all_passed=false`, `tests_final_candidate=false`, and neither `app` nor grandchild survives.

## Verification Evidence
- **C1 Behavioral RED (`.artifacts/gates112/c1-red`):**
  - `powershell -NoProfile -NonInteractive -File scripts/tests/test-task-gates-process.ps1`: exit 1 (`69.66s`), failed on `infra-launch-throws: exit=1 elapsed=33.51s` (unstopped sleeping `app`). Log: `.artifacts/gates112/c1-red/test-task-gates-process.log`.
- **C1 Synthetic GREEN (`.artifacts/gates112/c1-synthetic-green2`):**
  - `scripts/tests/test-task-gates.ps1`: exit 0 (`2.54s`, `Passed: 6 runner checks`).
  - `scripts/tests/test-task-gates-process.ps1`: exit 0 (`38.94s`, `Passed: 10 synthetic process/mirror checks`).
  - Logs: `.artifacts/gates112/c1-synthetic-green2/test-task-gates.log`, `.artifacts/gates112/c1-synthetic-green2/test-task-gates-process.log`.
- **C1 Real Final Gate (`.artifacts/gates112/c1-real-final`, `ALL_PASSED=True`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/gates112/c1-real-final -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisReadRepository'`
  - Results: `diff-check` exit 0 (`0.25s`), `diff-check-staged` exit 0 (`0.21s`), `git-status` exit 0 (`0.22s`), `build` exit 0 `0/0` (`2.68s`), `focused-app` `37/37` (`2.46s`), `focused-infra` `37/37` (`10.26s`), `app` `1367/1367` (`3.91s`), `infra` `3604/3604` (`64.14s`), `CONCURRENT_WALL=64.13s` (`workerCpu=not recorded` in TRX).
  - Artifacts: `.artifacts/gates112/c1-real-final/summary.json`, `.artifacts/gates112/c1-real-final/trx-focused-app/focused-app.trx`, `.artifacts/gates112/c1-real-final/trx-focused-infra/focused-infra.trx`, `.artifacts/gates112/c1-real-final/trx-app/app.trx`, `.artifacts/gates112/c1-real-final/trx-infra/infra.trx`.

## Cleanup, Limitations & Handoff
- Live `.agent-exchange/STOP` (`False`), live Git config/index, `scripts/TestRunEvidence.ps1`, `.agent-exchange/session.json`, and original report untouched; synthetic mirror removed automatically.
- No staging/commit/push performed; all task writes and commands stopped prior to publishing `RESULT`.

## Codex acceptance
Verified RED launch failure, synthetic results and all final exits/TRX. Tightened
creation-time tolerance to 1 ms, held the process handle across validation and
removed test cleanup by numeric PID. Re-ran the process suite: 10 passed, exit 0.
Whitespace checks cover tracked edits and staged additions, not untracked artifacts.
Ignored gates112 evidence retained under the session cleanup policy restriction.
