# P2-FORECAST-READ-CONSISTENCY — Antigravity Report

- **Task / Session / Branch / Base HEAD:** `P2-FORECAST-READ-CONSISTENCY` (`seq 737 -> 738 -> 739`), session `cc8ffed1-c995-4960-a96a-1085f478f736`, `feat/application`, base `be2ce45`.
- **Outcome:** Completed within exact allowlist; zero commits, pushes, DB writes, or edits outside allowlist. `.agent-exchange/STOP` absent.

## Files Changed (`git diff --numstat`)
- `100 / 25` — `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs`
- `678 / 9` — `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`
- `1 / 0` — `docs/agent-tools/sessions/usage-and-analysis.md`

## Implementation Summary
- Extracted `LoadForecastSourceAttemptAsync` (iterative loop `maxAttempts = 2`, no recursion) and `internal static BuildSessionConcurrencyVersionQuery` (`AsNoTracking`, owner/session/archive scoped nullable `long?` scalar) in `BrewSessionAnalysisReadRepository`.
- Initial scoped read projects `s.ConcurrencyVersion`. After `LoadPreBoilMeasurementsAsync` and before returning success, rechecks `ConcurrencyVersion`:
  - Missing or newly hidden/archived session (`includeArchived = false`) returns `QueryFailureKind.NotFound` on `BrewSessionId` without retry.
  - Version mismatch discards the entire attempt and retries once fresh (never returns mixed `U1/G2`).
  - Second mismatch returns `QueryFailureKind.InvalidData` on `BrewSessionId` with no partial value (Application forwards repository errors unchanged).
- Confirmed writer assumptions in code: `BrewSessionUsageWriteRepository` (`AdvanceSessionRowVersion`) and `BrewMeasurementWriteRepository` (`AdvanceSessionVersionOnce` for revisions, corrections, selections) mark `BrewSessionRow.UpdatedAt` modified so `BrewBotDbContext.AdvanceConcurrencyVersions` increments `ConcurrencyVersion` on flush; `SuppressConcurrencyVersionAdvance` is used only for subsequent pointer/audit/auto-recalculation fixups.
- Updated only the `brew_session_forecast_actual` card in Russian in `docs/agent-tools/sessions/usage-and-analysis.md` with retry, terminal errors, marker scope, and limitations.
- Extended local `CountingUnitOfWork` with optional `onMeasurementQuery` and `WriteCount`; added 5 offline tests (mid-read `U2`/`G2` retry, 2-attempt `InvalidData`, archived/deleted `NotFound`, stable single execution + foreign owner/session isolation, cancellation preserved) plus Npgsql `ToQueryString()` check for `BuildSessionConcurrencyVersionQuery`.

## Verification Evidence
Host: `cpu=16`; test args: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Logs/TRX under `.artifacts/forecast-read-consistency-737/`.

| Gate | Command / Scope | Exit | Elapsed | Result / TRX Counters |
| --- | --- | --- | --- | --- |
| RED build | `dotnet build Infrastructure.Tests -c Release -m` | 0 | 9.45s | Green build after fixing 4 record property names |
| RED tests | 5 new consistency tests (`red/trx`) | 1 | 3.74s | `total=5 passed=2 failed=3` (no retry, no `InvalidData`, no `NotFound`) |
| Focused build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 12.84s | `0 Warning(s) / 0 Error(s)` |
| Focused App | Forecast/AnalysisRead filter (`focused-app/trx`) | 0 | 2.9s | `total=83 passed=83 failed=0` |
| Focused Infra (1) | Forecast/AnalysisRead filter (`focused-infra/trx`) | 1 | 9.84s | `total=20 passed=18 failed=2` (`RepositoryTestUnitOfWork.RegisterTable` copies via `.ToList()`; fixed tests to re-register updated lists) |
| Focused Infra (2) | Forecast/AnalysisRead filter (`focused-infra-2/trx`) | 0 | 9.96s | `total=20 passed=20 failed=0` |
| Style & diff | `dotnet tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check` | 0 | 77.59s | All passed; `git status --short` shows only 3 allowlist modified files |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 6.45s | `0 Warning(s) / 0 Error(s)` |
| Final App | Full `Application.Tests` (`final-app/trx`, concurrent) | 0 | 3.65s | `total=1303 passed=1303 failed=0 executed=1303` |
| Final Infra | Full `Infrastructure.Tests` (`final-infra/trx`, concurrent) | 0 | 196.89s | `total=3181 passed=3181 failed=0 executed=3181` |
| Final GET | Child B SELECT-only `sessions.forecast|sessions.forecast.analysis` (`final-get/trx`, concurrent; `BREWBOT_TEST_READ_ENV_FILE` set for child only, secrets unprinted) | 0 | 19.09s | `total=3 passed=3 failed=0 executed=3` |

## Limitations & Gaps
- Not snapshot isolation for independent dictionary/reference edits or inventory remapping.
- No live concurrent PostgreSQL multi-session race test was run; consistency behavior is verified deterministically offline plus SELECT-only GET smoke on existing child B.
- Mutating PostgreSQL integration suites and other GET scenarios were intentionally unselected.

## Cleanup & State
- Retained evidence: `.artifacts/forecast-read-consistency-737/` (logs and TRX).
- No changes made to `.artifacts/phase2-*-prep/`, `.artifacts/persistent-get-databases/`, or database state.
- All task writes and commands are stopped before publishing `RESULT` (`sequence=739`, `outcome="completed"`, `commands_stopped=true`).

## Codex acceptance 740
Reviewed the scoped nullable version query and both writer version advances,
complete retry including usage and selection projections, cancellation,
missing/hidden session and bounded conflict paths. Checked the initial RED
and table re-registration fix for copied lists. Interleaving is simulated:
live GET covers stable reads, not concurrent commits or dictionary changes.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), all exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.19s), Infrastructure 3181/0/0 (191.05s).
GET B sessions.forecast + sessions.forecast.analysis SELECT only: 3/0/0 (13.21s).
Removed scoped forecast-read-consistency-737 and forecast-read-consistency-740 evidence after review.
