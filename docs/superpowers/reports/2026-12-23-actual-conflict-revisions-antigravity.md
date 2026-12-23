# Report: P2-CONFLICT-REVISIONS (READY #473)

## Assignment

- **Task ID:** `P2-CONFLICT-REVISIONS`
- **Mailbox:** `READY #473` -> `RUNNING #474` (session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Base commit / branch:** `dccdffa401bd83a653df79af7f87903ff4f7d561` on `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-23-actual-conflict-revisions.md`
- **Report:** `docs/superpowers/reports/2026-12-23-actual-conflict-revisions-antigravity.md`

## Changed Files

Only files inside the task allowlist were edited:

1. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultInputBoundaryTests.cs`
2. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultBoilInputTests.cs`
3. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewActualResultTestData.cs`
4. `docs/superpowers/reports/2026-12-23-actual-conflict-revisions-antigravity.md`

Formatting/style commands introduced zero drift outside the allowlist.

## Summary of Changes

1. **Conflict snapshot `(UsageId, UsageRevisionId)` multiset assertion (`BrewActualResultInputBoundaryTests.cs`):**
   - In `Known_hop_step_conflict_inside_blocks_while_outside_hop_without_conflict_and_known_other_do_not`, retained all existing assertions (`USAGE_BOIL_STEP_CONFLICT`, `Ibu == null`, no Tinseth call, outside-step exclusion, known `Other` exclusion, positive controls, and `Count == 2`).
   - Added exact unordered multiset equality check comparing sorted `(UsageId, UsageRevisionId)` pairs from `conflictRes.Value.UsageInputs` against the expected pair multiset `[(hop1.UsageId, hop1.RevisionId), (hopInsideOtherStep.UsageId, hopInsideOtherStep.RevisionId)]`.
2. **Shared test helpers (`BrewActualResultTestData.cs`, `BrewActualResultInputBoundaryTests.cs`, `BrewActualResultBoilInputTests.cs`):**
   - Moved identical `CreateRecordingCalculator()` and `BaseFactsWithUsages(params BrewActualResultUsage[] usages)` methods to `BrewActualResultTestData` as `public static` helpers and removed the duplicate private copies from both test files.
   - Kept all expected values and scenario-specific fixtures local to each test.

## Negative-Control Sensitivity Evidence (Coverage-Only)

- **Honest TDD note:** This task is **coverage-only** (not a production RED); no production code was modified.
- **Environment:** `16` logical processors (`[Environment]::ProcessorCount = 16`); VSTest/xUnit flags `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Temporary negative control (test-only, then reverted):**
  - Temporarily replaced `hopInsideOtherStep.RevisionId` in `expectedConflictPairs` with `DeterministicGuid("wrong-conflict-rev")` while keeping the same `UsageId` and count (`2`).
  - Command: `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~Known_hop_step_conflict_inside_blocks_while_outside_hop_without_conflict_and_known_other_do_not" --logger trx --results-directory .artifacts/conflict-473/neg-control -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `NEG_CONTROL | total=1 passed=0 failed=1 skipped=0 | elapsed=6.34s | exit=1`
  - Failure cause: `Assert.Equal() Failure: Collections differ` on `(UsageId, UsageRevisionId)` pair mismatch (same `UsageId` `86337cfa-41c7-1a7f-bdc0-4fe5b8878044`, same count `2`, mismatched `UsageRevisionId`).
  - Evidence: `.artifacts/conflict-473/neg-control/neg-control.log` and `.artifacts/conflict-473/neg-control/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_23_42_net10.0.trx`
  - Reverted the temporary negative control immediately afterward.

## Final Verification Gates

All final gates were run after the final edit (one final `Release` build with bare `-m`, followed by `--no-build` tests; `16` logical CPUs):

| Gate | Command | Exit | Elapsed | Result / Evidence |
| --- | --- | ---: | ---: | --- |
| Tool restore | `dotnet tool restore` | 0 | 0.34s | `.artifacts/conflict-473/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 31.59s | `.artifacts/conflict-473/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | 0 | 1.38s | `.artifacts/conflict-473/gates/03-csharpier.log` |
| Code style check | `./scripts/check-code-style.ps1` | 0 | 37.94s | `.artifacts/conflict-473/gates/04-check-code-style.log` |
| Diff check | `git diff --check` | 0 | 0.06s | `.artifacts/conflict-473/gates/05-git-diff-check.log` |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 12.87s | `.artifacts/conflict-473/final/06-build.log` |
| Application tests | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/conflict-473/final/trx -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.59s | `total=1173 passed=1173 failed=0 skipped=0`; `.artifacts/conflict-473/final/07-app-tests.log` and `.artifacts/conflict-473/final/trx/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_25_40_net10.0.trx` |

## Limitations & Targeted Integration Policy

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the task plan, no production code, GET read path, or database schema was changed; no integration or DB suites were run.
- No commits, merges, or pushes were performed.

## Cleanup & Retained Evidence

- **Cleanup:** No temporary files were created outside ignored `.artifacts/conflict-473/`.
- **Retained under ignored `.artifacts/conflict-473/` for Codex acceptance:**
  - `neg-control/` (temporary negative-control failure log and TRX)
  - `gates/` (tool restore, format, csharpier, style check, `git diff --check` logs)
  - `final/` (final `Release` build log, full `Application.Tests` log and TRX)

## Handoff Confirmation

All task commands and file writes have stopped. No background task commands remain running.
