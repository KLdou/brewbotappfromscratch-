# P2-REPLAY-40 — v2 actual result OG/FG dependency integrity (Antigravity / Gemini)

- **Task ID:** `P2-REPLAY-40` | **Branch:** `feat/application` (`9bb3209`) | **Plan:** `docs/superpowers/plans/2026-12-28-replay-40.md`
- **Outcome:** `completed` | **tests_final:** `true`

## Independent Validation (`#40.1`)

- **Confirmed (`ExternalReview/brewbot-review-406cd18d34bf.md:8`):**
  - `BrewMeasurementCorrectionService.ComputeHydrometerCorrection` and `ComputeRefractometerCorrection` (`BeforeAlcohol`) set `DerivedExtractBrix` only when `[0, 100]` and `FitsPostgresNumeric(brix, 18, 6)`.
  - `ComputeRefractometerCorrection` (`AlcoholPresent`) copies `ogOutcome.DerivedExtractBrix.Value` verbatim into `OriginalExtractBrix` alongside `OriginalExtractRevisionId = selectedOg.RevisionId`, matching `measurement_corrections.original_extract_brix` (`numeric(18,6)`) with no precision loss.
  - `BrewActualResultCalculator.EvaluateSelections` and `BrewActualResultWriter.IsValidOriginalExtractDependency` bind `FG` (`Refractometer` + `AlcoholPresent`) to the same snapshot's `OG` revision.
  - Before this fix, `BrewActualResultWriteRepository.Replay.cs` validated each measurement row independently against its own audit entry, allowing v2 replay to return contradictory `OG.CorrectionOutcome.DerivedExtractBrix` (including `0`, `100`, or `null`) while `FG.CorrectionOutcome.OriginalExtractBrix` held the real non-null extract for the same `OG` revision.

## Changes

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Replay.cs`: Added `HasConsistentOriginalExtractDependency(built)` in `TryBuildMeasurementInputs` for `schemaVersion == CurrentSchemaVersion` (v2 only). When `FG` has `OriginalExtractRevisionId` and non-null `OriginalExtractBrix`, requires `OG` in the same snapshot with `og.MeasurementRevisionId == fg.CorrectionOutcome.OriginalExtractRevisionId.Value` and exact decimal equality `og.CorrectionOutcome.DerivedExtractBrix == fg.CorrectionOutcome.OriginalExtractBrix`; mismatch or missing evidence returns `false` -> `InvalidData("IdempotencyKey")` with no writes, no new reads, and no recalculation. Preserves `Unavailable` outcomes with null `OriginalExtractBrix`, v1 compatibility, unrelated inputs, request hashing, and historical replay after live OG changes.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandReplayIntegrityTests.cs`:
  - Kept `OG` SG boundary tests (`0`, `100`, `12.345678`, `12.345678000`, `null`) in a genuinely independent fixture (standard Hydrometer `FG`, no `OriginalExtract` dependency).
  - Added `RecalculateAsync_v2_replay_cross_checks_og_derived_extract_against_fg_original_extract_dependency` covering linked `OG`/`FG` tamper rejection (differing `0`/`100`/perturbed and `null` `OG` `derivedExtractBrix`, `FG` non-null `derivedExtractBrix`, and `OriginalExtractRevisionId` mismatch), trailing-zero exact decimal match, and valid historical replay after live `OG` revision + newer recalculation without live table reads.
  - Added `RecalculateAsync_v2_replay_preserves_unavailable_fg_with_missing_original_extract` verifying `Unavailable` `FG` with `OriginalExtractRevisionId != null` and `OriginalExtractBrix == null` replays cleanly.
- `docs/agent-tools/measurements/actual-results.md`: Clarified the v2 `DerivedExtractBrix` replay caveat for linked `FG` (`OriginalExtractRevisionId` + non-null `OriginalExtractBrix`) vs independent `SG`, `Unavailable`, and `v1`.

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`.

- **RED (`scripts/run-task-gates.ps1 -OutDir .artifacts/replay40/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResult'`):**
  - `diff-check`: exit `0` (`0.1s`) | `git-status`: exit `0` (`0.07s`) | `build`: exit `0`, `0 warnings / 0 errors` (`21.07s`)
  - `focused`: exit `1`, `133/134 passed, 1 failed` (`11.19s`, behavioral failure on tampered `OG` `derivedExtractBrix = "0"` in linked `OG`/`FG` test) — `.artifacts/replay40/red/focused.log`, `.artifacts/replay40/red/trx-focused/focused.trx`, `.artifacts/replay40/red/summary.json`
- **FINAL (`scripts/run-task-gates.ps1 -OutDir .artifacts/replay40/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResult'`):**
  - `diff-check`: exit `0` (`0.08s`) | `git-status`: exit `0` (`0.07s`) | `build`: exit `0`, `0 warnings / 0 errors` (`31.9s`)
  - `focused`: exit `0`, `134/134 passed` (`10.61s`) — `.artifacts/replay40/final/trx-focused/focused.trx`
  - `Application.Tests`: exit `0`, `1350/1350 passed` (`4.63s`) — `.artifacts/replay40/final/trx-app/app.trx`
  - `Infrastructure.Tests`: exit `0`, `3591/3591 passed` (`62.07s`) — `.artifacts/replay40/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=64.31s`, `ALL_PASSED=True` — `.artifacts/replay40/final/summary.json`
- **Style check (read-only after final tests):** `dotnet csharpier check` on both edited `.cs` files — exit `0` (`Checked 2 files in 766ms`). `git diff --check` — exit `0`.

## Cleanup, Limitations & Status

- **Retained evidence:** `.artifacts/replay40/red/` and `.artifacts/replay40/final/` (superseded compile/setup-error RED runs removed before clean RED capture).
- **Unselected / out-of-scope:** Live PostgreSQL/DB migrations and integration tests, staging, commits, and P3 items from the review (not authorized / out of scope).
- **Stopped confirmation:** All task writes and commands have stopped (`commands_stopped = true`). No files were modified after final verification.
