# Phase 3 PostgreSQL command assertions — Luna

## Scope and contract check

Test-only changes in the two assigned command tests. The reminder contract describes the mash pH reminder as 10–20 minutes after actual grain addition; the seeded 15-minute point is exactly `mashInActualStartUtc.AddSeconds(900)`. Water-profile validation rounds to six decimal places with `MidpointRounding.AwayFromZero`, so the input `7.4567891m` normalizes to `7.456789m`. The test independently asserts this value on the created profile and both database reloads. No production files changed; no artificial RED was introduced.

## Verification

- `dotnet build server/BrewBotApp.slnx -c Release -m` — final build passed, 0 warnings/errors, 4.57 s. Evidence: `.artifacts/erdbassert/build-green.log`, `.artifacts/erdbassert/build-green.exit`, `.artifacts/erdbassert/build-green.elapsed`. Two earlier attempts failed on misplaced assertions in unrelated recipe tests (compile errors at lines 128 and 396); both placements were corrected before the passing build. Their logs/exits remain as `build.log` and `build-final.log` with matching `.exit`/`.elapsed` files.
- Focused PostgreSQL command tests — passed, 2 executed, 2 passed, 0 failed/skipped; 31.55 s, exit 0. Exact filter: `FullyQualifiedName~Expired_claim_reclaim_stale_token_fencing_one_use_permit_with_preflight_insert_and_suppression_work_in_postgres|FullyQualifiedName~Water_profile_commands_persist_normalization_patch_semantics_and_archive_on_postgresql`. Ran Release/net10.0 with `--no-build --no-restore`, `RunConfiguration.MaxCpuCount=0`, and `xUnit.MaxParallelThreads=0`.
- `git diff --check` — passed.

## PostgreSQL evidence and cleanup

The tests ran under owned run ID `314ea2ad344849ddb19f5b79518d0b12`, using the ignored local `.env` admin settings, a run-specific ownership directory, and runner PID/start-time metadata. Evidence is preserved at `.artifacts/erdbassertpg/314ea2ad344849ddb19f5b79518d0b12/`: focused TRX, redacted test log, runner metadata, and cleanup report/log. No credential values were printed.

The run-scoped `dotnet BrewBotApp.TestSupport.dll cleanup --report ...` completed with exit 0; cleanup report has no findings and `HasFailures=false`. No other database or test was accessed. No staging or commit was performed. `.agent-exchange/STOP` was absent at the final check. All commands and writes have stopped.
