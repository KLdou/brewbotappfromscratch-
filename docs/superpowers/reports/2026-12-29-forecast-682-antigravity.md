# P2-FORECAST-682 Implementation Report (Antigravity / Gemini)

- **Task:** `P2-FORECAST-682` (`#68.2`–`#68.4` independent moisture, deferred `CanonicalReference` attribution, and color-only `Adjunct`)
- **Branch / Base:** `feat/application` @ `659f658`
- **Plan:** `docs/superpowers/plans/2026-12-29-forecast-682.md`
- **Outcome:** `completed` (`tests_final=true`)

## Changes (strictly within allowlist)
1. `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
   - **#68.2:** Added `IsUsableDryBasisMoisture` (`[0, 100)`). Non-`DryBasis` (including `AsIs`) never depends on or forwards moisture (so catalog `100%` never poisons batch/summary). For `DryBasis`, observed lot moisture takes precedence: usable `[0, 100)` is forwarded, while unusable observed values (e.g. `100`) are treated as unavailable for this forecast only without guessing `0` or falling back to `ReferenceMoisturePercent`; usable `[0, 100)` reference moisture is used only when observed moisture is `null`.
   - **#68.3:** Deferred `CanonicalReference` assumptions (`PendingReferenceAssumptions`) until after `RecalculateBatchForGrainBillChange` and `CalculateRecipeSummary` execute; `Extract:<id>` / `Moisture:<id>` emit only if extract evaluation ran and did not exclude `id`, and `Color:<id>` emits only if color evaluation ran (`summary.Data.Color is not null`) and did not exclude `id`. Exclusion in one metric does not suppress a legitimately used field in another; used `0` values retain exact provenance.
   - **#68.4:** Included `effectiveKind == "Adjunct"` with `ColorEbc.HasValue || ReferenceColorEbc.HasValue` (preserving `#68.1` effective kind and recorded `Hop` branch, with no blanket classification of `Adjunct` lacking both extract and color). Retains existing partial-gravity withholding (no invented complete OG/density) while contributing independent color with exact provenance.
2. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs`
   - Added real-calculator tests for `#68.2` (`100` vs `null`, `99.999999`, `0`, observed vs reference, lot precedence, `AsIs` with `100`, measured-gravity IBU), `#68.3` (DryBasis missing moisture, missing basis, `MashExtraction` without loss, legitimately used `0% AsIs`/`0 EBC`), and `#68.4` (500 g 250 EBC reference/lot color-only `Adjunct` vs base-only and explicit 20 L control, lot `0` precedence, `ml` without density, neutral `Adjunct`, `#68.1` recovered kind).
3. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionAnalysisQueriesTests.cs`
   - Added public-query test (`ForecastActualCompositionAsync` with real `BrewRecipeAndBatchCalculator` and `BrewMeasurementCorrectionService` + `SelectedPreBoilGravity`) exercising returned fields for `#68.2`–`#68.4`.
4. `docs/agent-tools/sessions/usage-and-analysis.md`
   - Clarified `#68.2`–`#68.4` moisture `[0, 100)`, metric-specific exclusions, deferred `CanonicalReference` attribution, and color-only `Adjunct` contract.

## Verification Evidence
- **Behavioral RED (`.artifacts/forecast682/red2`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/forecast682/red2 -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisQueries'`
  - Results: `diff-check` exit 0 (`0.10s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0 warnings / 0 errors` (`4.11s`), `focused` exit 1 (`2.83s`): `34/38` passed, `4` failed (all 4 new `#68.2`–`#68.4` tests). TRX: `.artifacts/forecast682/red2/trx-focused/focused.trx`; log: `.artifacts/forecast682/red2/focused.log`.
- **CSharpier (final):** `dotnet csharpier format` (`895ms`) + `dotnet csharpier check` (`863ms`) on all 3 modified C# files -> exit 0.
- **Final Offline Gates (`.artifacts/forecast682/final3`, `ALL_PASSED=True`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/forecast682/final3 -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisQueries'`
  - Results: `diff-check` exit 0 (`0.08s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0 warnings / 0 errors` (`3.40s`), `focused` `38/38` (`2.48s`), `Application.Tests` `1360/1360` (`3.94s`), `Infrastructure.Tests` `3604/3604` (`59.97s`), `CONCURRENT_WALL=61.94s` (`Application.Tests` + `Infrastructure.Tests` concurrent; `workerCpu=not recorded` in TRX).
  - Artifacts: `.artifacts/forecast682/final3/summary.json`, `.artifacts/forecast682/final3/trx-focused/focused.trx`, `.artifacts/forecast682/final3/trx-app/app.trx`, `.artifacts/forecast682/final3/trx-infra/infra.trx`.

## Cleanup, Limitations & Handoff
- No DB, repository, shared calculator, migration, or fixture changes; no live DB/GET run required or executed.
- No staging/commit/push performed; `.agent-exchange/session.json` untouched; `.artifacts/forecast-74-next.md` untouched.
- All task writes and commands stopped prior to publishing `RESULT`.

## Codex acceptance
Verified red2 four new behavioral failures, final3 Release 16 CPUs, exit 0 per
build and runner, no failures or skips in all three TRX batches. Reviewed
per-metric consumption, incl. absence of complete gravity with unknown extract.
No repeated runs. Temporary gate logs under .artifacts/forecast682 remain local;
automatic policy blocks this cleanup operation. Remove when permitted.
