# Implementer Report: APP-MES-08C-HISTORY-GUARDS-C1

- **Task ID:** `APP-MES-08C-HISTORY-GUARDS-C1` (Correction round 1)
- **Executor:** Antigravity / Gemini (file mode)
- **Session ID:** `dc5e0e3a-e749-439e-b5f1-af69f6d96139`
- **Branch / Parent Commit:** `feat/application` / `9b865c6daab3b870635022c7b65ffcf43d60462a` (plus preserved `#386` WIP)
- **Plan Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-22-brew-actual-results-history-guards-c1.md`
- **Base Plan Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-22-brew-actual-results-history-guards.md`
- **Date:** 2026-12-22
- **Logical Processors:** `16`
- **Concurrency Settings:** `dotnet build ... -c Release -m`; `dotnet test ... -c Release --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (full `Application` and `Infrastructure` unit projects run in parallel via `System.Diagnostics.Process`)

## 1. Summary of C1 Fixes & Clarifications

1. **Historical `PostBoilVolume` preview & replay (`BrewMeasurementWriteHistoricalPreviewTests.cs`):**
   - Replaced the inaccurate consequence codes from `#386` with the exact ordered `4eacf44` consequence lists:
     - `Revise`: `PreviousCorrectionsStayOnPreviousRevision`, `SelectedRolesRetained`, `CurrentCalculationCleared`, `RoleVolumeCheckpointAffected:PostBoilVolume`.
     - `Set` replacement: `SelectionReplaced:PostBoilVolume`, `HistoricalCorrectionsPreserved`, `CurrentCalculationCleared`, `RoleVolumeCheckpointAffected:PostBoilVolume`.
   - Independently constructed the `50fb8b2` / `HEAD` expected set as `old4eacf44Codes + ["RolePostBoilVolumeAffectsIbu"]` at the **exact same** facts, key, versions, `issuedAt`, and `expiresAt`, and proved `Assert.Equal(expectedNewPreviewHash, freshPreview.Value.Preview.PreviewHash)` (not merely inequality against the old hash under a shifted clock).
   - Verified unexpired `4eacf44` preview hash is rejected (`Conflict("ConfirmedPreviewHash")`, 0 writes, clean rollback) and `expectedNewPreviewHash` is accepted and committed.
   - Separated historical `Set` replay into its own fresh fixture (`histUow`) with its own idempotency key (`"hist-sel-pbv-committed"`) hashed into `ComputeSelectionPreviewHash` (eliminating cross-key reuse and second-commit contamination). Disposed all created `BrewBotDbContext` instances (`using var db = ...`).
2. **Independent `v2`/`v1` dependent FG/OG tests & split `[Fact]` methods (`BrewMeasurementWriteSelectionHistoryTests.cs`):**
   - Corrected `v1` audit construction to keep `"schemaVersion":1` (instead of removing `schemaVersion`) while omitting `createdCorrectionCount` and correction link rows.
   - For both `v2` and `v1`, added a positive-control baseline replay verifying both corrections and their exact `CorrectionId`s BEFORE tampering, followed by separate consistent JSON + DB row tampering for FG `OriginalExtractBrix = 13.5` vs `12.5` and `Unavailable` OG with `Calculated` FG (asserting `InvalidData("IdempotencyKey")` and zero writes).
   - Split the combined `#386` `[Fact]` into 3 independent `[Fact]` methods:
     - `ChangeSelectionAsync_replay_enforces_confirmation_age_window_and_single_batch_executions`
     - `ChangeSelectionAsync_Set_OG_replay_enforces_dependent_FG_consistency_for_v2_and_v1_audits`
     - `CorrectAsync_replay_enforces_Brix_raw_unit_for_known_refractometer_1_0_0_formulas_including_hydrometer_bypass`
   - *Clarification on `#386` RED:* The prior `#386` report attributed the single failure of the combined test to all three sub-checks, whereas in that run it stopped at the 30-minute confirmation age boundary first; the split tests and C1 RED now verify each invariant independently.
3. **Production fix: known refractometer `1.0.0` `Brix` guard before early returns (`BrewMeasurementWriteRepository.SelectionHistory.cs`):**
   - Moved the `requiresBrixRawUnit` guard for `Calculated` corrections with `FormulaVersion == "1.0.0"` and `FormulaKey` in `{"refractometer_wcf", "refractometer_terrill_cubic"}` **above** the `Volume` and `Hydrometer` early returns inside `IsCorrectionSemanticallyValid`.
   - Proved real behavioral RED (`84 passed, 1 failed`) using a valid `Hydrometer` (`SG` raw unit, `SG` result, no dependency) `CorrectAsync` whose JSON and DB row `FormulaKey` were tampered to `refractometer_wcf` `1.0.0` (positive-control baseline replay passes; tampered replay failed to reject before the fix and now returns `InvalidData("IdempotencyKey")` with zero writes). Preserved `Unavailable` and unknown formula versions (`"2.0.0"`), as well as explicit `CorrectAsync` refractometer `SG` checks.
4. **Complete no-write & clean-rollback proofs (`BrewMeasurementWriteHistoryTests.cs`, `BrewMeasurementWriteSelectionHistoryTests.cs`):**
   - Strengthened shared `AssertInvalidDataNoWrites` in both files to assert `AddCalls == 0`, `RemoveCalls == 0`, `SaveCalls == 0`, `CommitCalls == 0`, and `RollbackCleanCalls == 1`.
   - Updated the 4 `unconfMutations` in `BrewMeasurementWriteHistoryTests.cs` to reset counters after seed and call `AssertInvalidDataNoWrites` for each failure individually.
   - Added `uow.ResetCounters()` before every independent `AssertInvalidDataNoWrites` call in `BrewMeasurementWriteSelectionHistoryTests.cs` so every legacy and new negative test proves zero mutations and exactly 1 clean rollback independently.

## 2. Files Modified in C1 (Strictly Within C1 Allowlist)

1. `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.SelectionHistory.cs`
2. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoricalPreviewTests.cs`
3. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoryTests.cs`
4. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionHistoryTests.cs`
5. `docs/superpowers/reports/2026-12-22-brew-actual-results-history-guards-c1-antigravity.md`

Prior `#386` report, `.artifacts/APP-MES-08C-HISTORY-GUARDS/`, plans, review register, and `.artifacts/codex-8c-history-prep/` were left untouched.

## 3. Verification Gates & Exact Results

All C1 artifacts are preserved under `.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/`.

1. **C1 Behavioral RED (`.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/red/red.trx` & `red.log`):**
   - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter FullyQualifiedName~BrewMeasurementWrite --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-HISTORY-GUARDS-C1/red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - Result: `HISTORY_GUARDS_C1_RED status=Failed passed=84 failed=1 skipped=0 elapsed=27.49s exit=1`
   - Single failing test: `CorrectAsync_replay_enforces_Brix_raw_unit_for_known_refractometer_1_0_0_formulas_including_hydrometer_bypass` (`Assert.False() Failure Expected: False Actual: True` — proving the Hydrometer SG bypass succeeded before the production fix).
2. **C1 Targeted GREEN (`.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/green/green.trx` & `green.log`):**
   - Command: same filter → `--logger "trx;LogFileName=green.trx" --results-directory .artifacts/APP-MES-08C-HISTORY-GUARDS-C1/green`
   - Result: `HISTORY_GUARDS_C1_GREEN status=Completed passed=85 failed=0 skipped=0 elapsed=24.75s exit=0`
3. **Formatting & Style (`.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/style/style.log`):**
   - `dotnet tool restore` → `exit=0`, `elapsed=0.46s`
   - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0`, `elapsed=32.58s`
   - `dotnet csharpier format .` → `exit=0`, `elapsed=1.68s`
   - `./scripts/check-code-style.ps1` → `exit=0`, `elapsed=37.04s`
   - `git diff --check` → `exit=0`, `elapsed=0.24s`
4. **Single Release Build (`.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/build/build.log`):**
   - Command: `dotnet build server/BrewBotApp.slnx -c Release -m`
   - Result: `exit=0`, `0 Warning(s)`, `0 Error(s)`, `elapsed=24.79s`
5. **Parallel Full Unit Tests (`-c Release --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, 16 logical CPUs, wall clock `159.26s`):**
   - `BrewBotApp.Infrastructure.Tests` (`.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/infra/infra.trx` & `infra.log`): `status=Completed passed=2887 failed=0 skipped=0 elapsed=158.92s exit=0`
   - `BrewBotApp.Application.Tests` (`.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/app/app.trx` & `app.log`): `status=Completed passed=1149 failed=0 skipped=0 elapsed=159.08s exit=0`
6. **Targeted Integration Policy:**
   - No GET read paths and no DB schema/migrations changed. Per `docs/decisions/2026-10-11-targeted-integration-tests.md`, no persistent GET or mutating PostgreSQL suites were executed; PostgreSQL test projects compiled cleanly via `server/BrewBotApp.slnx`.

## 4. Limitations, Exclusions & Cleanup

- **Exclusions honored:** No changes outside the C1 allowlist, no hash/consequence/contract/DTO/schema changes, no git index/commit/reset/checkout/push/merge, and no live DB/integration runs. No Context7 lookups were required.
- **Cleanup:** No stray temporary or lock files left behind. All C1 artifacts under `.artifacts/APP-MES-08C-HISTORY-GUARDS-C1/` and prior `.artifacts/APP-MES-08C-HISTORY-GUARDS/` are intentionally retained for Codex acceptance.

## 5. Stopped Confirmation

All task writes, builds, tests, and background commands have completely stopped. No files will be modified until a fresh `READY` assignment is claimed.
