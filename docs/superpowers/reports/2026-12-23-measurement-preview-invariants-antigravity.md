# Report: P2-PREVIEW-INVARIANTS (READY #481)

## Assignment

- **Task ID:** `P2-PREVIEW-INVARIANTS`
- **Mailbox:** `READY #481` -> `RUNNING #482` (session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Base commit / branch:** `2ae179007e863b62fcb3beb2b7a970e753e0d5f2` on `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-23-measurement-preview-invariants.md`
- **Report:** `docs/superpowers/reports/2026-12-23-measurement-preview-invariants-antigravity.md`

## Changed Files

Only files inside the task allowlist were created or edited:

1. `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementNumeric.cs` (new internal static pure helper)
2. `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementRoleRules.cs`
3. `server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.cs`
4. `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementCorrectionService.cs`
5. `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementWriteValidation.cs`
6. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementPreviewConsequencesTests.cs`
7. `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementNumericTests.cs` (new public-behavior boundary test suite)
8. `docs/superpowers/reports/2026-12-23-measurement-preview-invariants-antigravity.md`

`BrewMeasurementCorrectionServiceTests.cs` and `BrewMeasurementValidationTests.cs` required no edits and passed baseline and final runs unchanged. Formatting/style commands introduced zero drift outside the allowlist.

## Summary of Changes

1. **Shared ordered preview consequence decisions (`BrewMeasurementRoleRules.cs`, `BrewMeasurementPreviewConsequencesTests.cs`):**
   - Characterized all public preview consequence and code branches first with independent explicit ordered expected code lists and description lists covering: `ArgumentNullException` for null `sortedRoles`, `OG` with dependent vs independent vs missing `FG`, `FG` entering/leaving/retaining dependence with/without `OG`, `Set` vs `Clear`, `currentCalculationId` present vs absent, `PreBoilGravity`, `PostBoilVolume`, `PreBoilVolume`, `IntoFermenterVolume`, `PackagedVolume`, and multi-role revisions.
   - Refactored `BrewMeasurementRoleRules` so `BuildRevisionConsequences`/`BuildRevisionConsequenceCodes` share one ordered `CollectRevisionDecisions(...)` decision pass (without taking or fabricating a `currentRevisionId`), and `BuildSelectionChangeConsequences`/`BuildSelectionChangeConsequenceCodes` share one ordered `CollectSelectionChangeDecisions(...)` decision pass.
   - Preserved all public method signatures, exception behavior, literal strings, ordering, role-specific formatting, revision IDs, and persisted operation compatibility.
2. **Shared pure PostgreSQL numeric-fit helper (`BrewMeasurementNumeric.cs`, `BrewActualResultCalculator.cs`, `BrewMeasurementCorrectionService.cs`, `BrewMeasurementWriteValidation.cs`, `BrewMeasurementNumericTests.cs`):**
   - Extracted invariant, no-rounding `BrewMeasurementNumeric.FitsPostgresNumeric(decimal value, int precision, int scale)` and `FitsNumeric18_6(decimal value)` into `internal static class BrewMeasurementNumeric` without changing assembly visibility.
   - Delegated `BrewActualResultCalculator.FitsNumeric18_6`, `BrewMeasurementCorrectionService.FitsPostgresNumeric`, and `BrewMeasurementWriteValidation.FitsPostgresNumeric` to `BrewMeasurementNumeric` (preserving existing wrappers).
   - Added `BrewMeasurementNumericTests.cs` exercising public APIs (`BrewMeasurementWriteValidation.TryValidateRawValueForUnit`, `BrewMeasurementWriteValidation.TryValidateRecord`, `BrewActualResultCalculator.Calculate`, `BrewMeasurementCorrectionService.ComputeCorrection`) across `(18, 6)` trailing zeros `12.0000000` vs excess precision `12.0000001`/`12.0000004`, `(28, 12)` scale 12 vs 13, max integral digits vs overflow for both scales, negatives, zero, and culture independence (`""`, `de-DE`, `tr-TR`).

## Characterization & Refactoring Evidence

- **Honest TDD note:** This task is a behavior-preserving internal refactor with no observable changes; verified via baseline + characterization GREEN before production edits, then post-refactor GREEN (no fake RED).
- **Environment:** `16` logical processors (`[Environment]::ProcessorCount = 16`); VSTest/xUnit flags `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Baseline + characterization GREEN (before production edits):**
  - Command: `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~BrewMeasurementPreviewConsequencesTests|FullyQualifiedName~BrewMeasurementNumericTests|FullyQualifiedName~BrewMeasurementCorrectionServiceTests|FullyQualifiedName~BrewMeasurementValidationTests" --logger trx --results-directory .artifacts/preview-481/baseline -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `BASELINE_CHAR | total=102 passed=102 failed=0 skipped=0 | elapsed=11.50s | exit=0`
  - Evidence: `.artifacts/preview-481/baseline/baseline-char.log` and `.artifacts/preview-481/baseline/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_46_04_net10.0.trx`
- **Post-refactor targeted GREEN:**
  - Command: same filter with `--results-directory .artifacts/preview-481/post-refactor`
  - Result: `POST_REFACTOR | total=102 passed=102 failed=0 skipped=0 | elapsed=15.66s | exit=0`
  - Evidence: `.artifacts/preview-481/post-refactor/post-refactor.log` and `.artifacts/preview-481/post-refactor/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_47_17_net10.0.trx`

## Final Verification Gates

All final gates were run after the final source edit (one final `Release` build with bare `-m`, followed by `--no-build` tests; `16` logical CPUs):

| Gate | Command | Exit | Elapsed | Result / Evidence |
| --- | --- | ---: | ---: | --- |
| Tool restore | `dotnet tool restore` | 0 | 0.36s | `.artifacts/preview-481/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 32.73s | `.artifacts/preview-481/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | 0 | 1.46s | `.artifacts/preview-481/gates/03-csharpier.log` |
| Code style check | `./scripts/check-code-style.ps1` | 0 | 39.23s | `.artifacts/preview-481/gates/04-check-code-style.log` |
| Diff check | `git diff --check` | 0 | 0.06s | `.artifacts/preview-481/gates/05-git-diff-check.log` |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 30.87s | `.artifacts/preview-481/final/06-build.log` |
| Application tests | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/preview-481/final/trx -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.84s | `total=1199 passed=1199 failed=0 skipped=0`; `.artifacts/preview-481/final/07-app-tests.log` and `.artifacts/preview-481/final/trx/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_49_25_net10.0.trx` |

## Limitations & Targeted Integration Policy

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the task plan, this is an internal Application refactor with no GET read path, schema, adapter, or tool contract changes; no integration or DB suites were run.
- No commits, merges, or pushes were performed.

## Cleanup & Retained Evidence

- **Cleanup:** Removed superseded first-attempt baseline TRX before recording the clean baseline TRX; no temporary files exist outside ignored `.artifacts/preview-481/`.
- **Retained under ignored `.artifacts/preview-481/` for Codex acceptance:**
  - `baseline/` (baseline + characterization GREEN log and TRX)
  - `post-refactor/` (post-refactor targeted GREEN log and TRX)
  - `gates/` (tool restore, format, csharpier, style check, `git diff --check` logs)
  - `final/` (final `Release` build log, full `Application.Tests` log and TRX)

## Handoff Confirmation

All task commands and file writes have stopped. No background task commands remain running.
