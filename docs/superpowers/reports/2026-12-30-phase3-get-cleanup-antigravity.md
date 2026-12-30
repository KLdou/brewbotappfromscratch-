# ER-GET-CLEANUP Report — S2-032.02 (Antigravity)

- Branch: `feat/telegram-ai` (base `7a05782b0b4ea34538b68344ea496af6f42b3e25`)
- Task: `ER-GET-CLEANUP` (sequence `1408` -> `1409` RUNNING -> RESULT)
- `tests_final`: `true`
- Commits: none

## Changes

- Added [ReadProvisioningCleanupException.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadProvisioningCleanupException.cs): `internal sealed class` subclassing `AggregateException` with fixed neutral `Message` and `ToString()` (no inner error text/paths/identifiers), preserving exact `InnerExceptions` for protected diagnostics.
- Updated [ReadProvisioningReadyTransition.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadProvisioningReadyTransition.cs): wrapped only the verified in-flight non-Ready cleanup call (line 159) in `try`/`catch`, throwing `ReadProvisioningCleanupException(provisioningError, cleanupError)`. Ready retention, incomplete cleanup outcome handling, and identity checks are unchanged.
- Updated [ReadProvisioningReadyTransitionTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadProvisioningReadyTransitionTests.cs): added `[Theory]` `Cleanup_throw_on_confirmed_non_Ready_preserves_primary_and_cleanup_errors_with_neutral_output(bool faultedTask)` on an `AclConfigured` temp fixture verifying sync throw and faulted task, 1 cleanup call, 0 saves/no `Failed` rewrite, unchanged `AclConfigured` stage, exact original exception references in order (`[primaryError, cleanupError]`), neutral fixed `Message`/`ToString()`, and sentinel/path/nonce exclusion.

## Environment and concurrency

- Host CPU: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`, `STEP_TIMEOUT_SECONDS=900`.
- Offline only; per-test temp directories cleaned on `Dispose`; no real registry, DB, or external calls.

## Verification

### RED baseline (`baseline`, `-SkipFull`)

Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningReadyTransitionTests' -Phase baseline -OutDir .artifacts/ergetcleanup/red -SkipFull`
Summary: `.artifacts/ergetcleanup/red/summary.json` (`all_passed=false`, `tests_final_candidate=false`)

- `build`: PASS, warnings=0, errors=0, 45.17s, exit 0 (`.artifacts/ergetcleanup/red/build.log`)
- `focused` (`ReadProvisioningReadyTransitionTests`): FAIL (expected behavioral RED), 11/2/0 (executed 13), 4.1s, exit 1 (`.artifacts/ergetcleanup/red/trx-focused/focused.trx`, `.artifacts/ergetcleanup/red/focused.log`)
  First failure: `Cleanup_throw_on_confirmed_non_Ready_preserves_primary_and_cleanup_errors_with_neutral_output(faultedTask: True)` — Expected `ReadProvisioningCleanupException`, Actual `System.InvalidOperationException` (`Simulated cleanup failure: CLEANUP_SENTINEL_ERROR_MARKER.`). Both `True` and `False` cases failed identically for the intended behavioral reason.

### Final (`final`, full offline gates)

Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningReadyTransitionTests' -Phase final -OutDir .artifacts/ergetcleanup/final`
Summary: `.artifacts/ergetcleanup/final/summary.json` (`all_passed=true`, `tests_final_candidate=true`, `concurrent_wall_sec=62.85`)

- `diff-check` / `diff-check-staged` / `git-status`: PASS, exit 0, 0.25s / 0.21s / 0.22s
- `build`: PASS, warnings=0, errors=0, 9.08s, exit 0 (`.artifacts/ergetcleanup/final/build.log`)
- `focused` (`ReadProvisioningReadyTransitionTests`): PASS, 13/0/0 (executed 13), 3.49s, exit 0 (`.artifacts/ergetcleanup/final/trx-focused/focused.trx`)
- `app` (`Application.Tests`): PASS, 1961/0/0 (executed 1961), 5.96s, exit 0 (`.artifacts/ergetcleanup/final/trx-app/app.trx`)
- `infra` (`Infrastructure.Tests`): PASS, 4034/0/0 (executed 4034), 62.86s, exit 0 (`.artifacts/ergetcleanup/final/trx-infra/infra.trx`)

## Cleanup, limitations, and stop confirmation

- Retained ignored evidence under `.artifacts/ergetcleanup/red` and `.artifacts/ergetcleanup/final` (logs, `.exit`, `.elapsed`, `summary.json`, `env.txt`, TRX).
- No DB/integration suites run (offline task, no DB schema or read path change). Style formatting (`csharpier`) deferred to pre-commit per repo policy; `git diff --check` passed.
- Unrelated pre-existing untracked files in working tree left untouched.
- Confirmed: all task writes and commands have stopped prior to publishing `RESULT`.
