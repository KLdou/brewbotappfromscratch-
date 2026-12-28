# P2-USAGE-SOURCE-10 — Implementer Report (Antigravity)

- **Task:** `P2-USAGE-SOURCE-10` (`10.4`) — historical usage provenance across inventory remapping
- **Branch / Base:** `feat/application` at `f65e70d`
- **Plan:** `docs/superpowers/plans/2026-12-28-actual-usage-provenance.md`
- **Status:** `completed` (`tests_final=true`, `commands_stopped=true`)

## Independent Validation (`10.4`)
- **Finding (`ExternalReview/brewbot-review-0257bd5181e3.md:37`, P2 at design `0257bd5181e3` vs `HEAD` `f65e70d`):** **Partially resolved already at `HEAD`, with one remaining writer-enforcement gap confirmed and closed.**
  - **Already fixed at `HEAD` (per `2026-12-18-brew-actual-results-calculation.md:152-164`):** `BrewActualResultWriter.Usages.cs` loads usage facts strictly from `BrewUsageRevisionRow` (`CanonicalAtUseId`, `AlphaAcidPercent`, `IngredientKind`, `Form`, `Amount`, `Unit`, `OccurredAt`) and never reads mutable root `BrewIngredientUsageRow.CanonicalIngredientId`. `BrewActualResultCalculator.Bitterness.CreateUsageInput` pins `CanonicalAtCalculationId = usage.CanonicalAtUseId` (including `null`), `IngredientReferenceId = null`, `EffectiveExtractAsIsPercent = null` (`"Unknown"`), `EffectiveColorEbc = null` (`"Unknown"`), and `EffectiveAlphaAcidPercent = hasValidAa ? usage.AlphaAcidPercent : null` (`"Snapshot"` vs `"Unknown"`). Unlike forecasts (`BrewSessionActualForecastCalculator`), `ActualResult` never reads today's inventory package/canonical dictionary or plan ingredients, and inventory remapping (`InventoryMappingRepository`) does not invalidate or mutate historical `ActualResult` snapshots.
  - **Remaining gap confirmed at `HEAD`:** `BrewActualResultWriter.Inputs.cs:160-180` previously checked only `IsNullOrWhiteSpace` on the three `*Source` tokens and never verified `EffectiveAlphaAcidPercent`, `EffectiveAlphaAcidPercentSource`, `EffectiveExtractAsIsPercent`, `EffectiveExtractAsIsPercentSource`, `EffectiveColorEbc`, or `EffectiveColorEbcSource` against the loaded revision facts.

## Changes Made (Strictly Within Allowlist)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Usages.cs` (+6/-2): Extended `ActiveUsageRevisionInfo` to carry `decimal? AlphaAcidPercent` from the loaded active `BrewUsageRevisionRow`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Inputs.cs` (+53/-6): Added `MatchesExpectedUsageInput` + `FitsNumeric18_6` matching `BrewActualResultCalculator.Bitterness.CreateUsageInput` line-for-line (`AlphaAcidPercent is >= 0m and <= 100m && FitsNumeric18_6(...)` -> `"Snapshot"` with exact revision AA, else `null` + `"Unknown"`; `IngredientReferenceId` null; `EffectiveExtractAsIsPercent` / `EffectiveColorEbc` null + `"Unknown"`). Fails closed with `CommandFailureKind.InvalidData` (`Field = "UsageInputs"`) and zero staged writes. (`BrewBotApp.Application.csproj` has no `InternalsVisibleTo` for `Infrastructure`, so no visibility/public APIs were added.)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterUsageProvenanceTests.cs` (new):
  - Real-calculator remapping tests (calculate with canonical A -> mutate only root `BrewIngredientUsageRow.CanonicalIngredientId = B` -> explicit recalculate; plus `null` historical canonical -> remap to B -> recalculate) verifying both old and new `CalculationUsageInputRow` rows retain historical `CanonicalAtUseId`, same revision, snapshot AA, `IngredientReferenceId == null`, and no mutation.
  - Fail-closed `StageAsync` tests (8 tampered effective/source cases + 4 null/invalid/over-scale AA cases) proving writer rejects tampered outputs with `InvalidData("UsageInputs")` and zero staged writes while accepting valid `null` + `"Unknown"` AA.

## Verification & Evidence
- **Behavioral RED (`.artifacts/source104/red2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/source104/red2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResultWriter'` -> `build` EXIT 0 (`0W/0E`, `19.86s`), `focused` EXIT 1 (`42/56` passed, `14` failed: all 12 tampered provenance/AA cases accepted by unfixed writer + 2 remapping tests that used `SessionConcurrencyVersion + 1` before fixing to `SessionConcurrencyVersion`; prior `.artifacts/source104/red` had test helper compile errors).
- **Final Offline Gates (`.artifacts/source104/final`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/source104/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResult'` -> `ALL_PASSED=True` (`cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true`):
  - `diff-check`: EXIT 0 (`0.10s`) | `git-status`: EXIT 0 (`0.10s`) | `build` (Release): EXIT 0 (`31.83s`, `0W/0E`)
  - `focused` (`BrewActualResult`): EXIT 0 (`9.80s`, `132/132` passed) — `.artifacts/source104/final/trx-focused/focused.trx`
  - `app` (`Application.Tests`): EXIT 0 (`4.56s`, `1307/1307` passed) — `.artifacts/source104/final/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): EXIT 0 (`61.41s`, `3461/3461` passed, `0` failed, `0` skipped) — `.artifacts/source104/final/trx-infra/infra.trx` | `CONCURRENT_WALL`: `63.53s`

## Cleanup, Limitations & Gaps
- No DB runs, staging, commits, schema/mapping/replay/calculation changes, or out-of-scope edits performed. Style check deferred to pre-commit per plan.
- All task writes and commands stopped prior to publishing `RESULT`.
