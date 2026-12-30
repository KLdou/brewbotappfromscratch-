# Phase 3 occupancy ordering assertions — Luna

## Scope

Strengthened only `ListOccupancyAsync_returns_active_uses_excludes_ended_supports_filters_paging_and_isolation`: the unpaged equipment-use sequence is asserted against the independent kettle-then-fermenter fixture IDs, and offset 0/1 page items are each asserted directly against the corresponding named ID. No production code or database fixture was changed.

## Verification

- Release solution build: `dotnet build server/BrewBotApp.slnx -c Release -m` — passed, 0 warnings/errors, 17.78 s. Command output, exit and elapsed: `.artifacts/eroccupancy/build.log`, `.artifacts/eroccupancy/build.exit`, `.artifacts/eroccupancy/build.elapsed`.
- Targeted persistent GET: `powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile .artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local -Scenarios equipment.occupancy -NoBuild` — passed, 1 executed, 1 passed, 0 failed/skipped; runner total 15.127 s (discovery 2.481 s, test 10.418 s), process elapsed 17.27 s, exit 0.
- `git diff --check` — passed.

GET runner evidence remains in its original directory: `.artifacts/get-verification/dec37c1dd3f745baacd5ae607ea72828/` (`summary.json`, discovery and test logs). Captured command output and exit/elapsed are under `.artifacts/eroccupancy/`; no test evidence was copied or altered.

## Cleanup and limitations

Used only the approved `equipment-resources-v1` reader profile and the `equipment.occupancy` scenario; no credentials were printed. No database provisioning, refresh, fallback, writes, or non-GET tests were run. No cleanup was required; verification evidence was retained. No staging or commit was performed. `.agent-exchange/STOP` was absent at the final check. All commands and writes have stopped.
