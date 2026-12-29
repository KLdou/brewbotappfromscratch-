# P2-FORECAST-74 Implementation Report (Antigravity / Gemini)

- **Task:** `P2-FORECAST-74` (`#74.1`–`#74.3` + `#110.1` honest bitterness completeness and exact exclusions)
- **Branch / Base:** `feat/application` @ `f46af96`
- **Plan:** `docs/superpowers/plans/2026-12-29-forecast-74.md`
- **Outcome:** `completed` (`tests_final=true`)

## Changes (strictly within allowlist)
1. `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
   - **#74.1:** Added `knownNonHopIngredientKinds` (`Malt`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, `Other`, matching `BrewActualResultCalculator.Bitterness`). Any usage falling through to `else` whose `effectiveKind` (preserving `#68.1` and `#68.2`–`#68.4`) is null or unrecognized and whose `PlanStage` is not explicitly cold-side (`Fermentation` / `Packaging`; unknown stage cannot establish cold-side) sets `isBitternessIncomplete = true`, records `UnknownIngredientKind:<usageId>`, and excludes only its own `UsageId` without inferring `Hop` by name, incrementing `HopUsageCount`, or affecting independent metrics.
2. `server/src/BrewBotApp.BrewingCalculations/Recipes/BrewRecipeAndBatchCalculator.cs`
   - **#74.2 / #110.1:** Extracted `TryAddKnownZeroHopContribution(...)` and reused it in both the `!boilGravity.HasValue && requiresBoilGravity` branch and the main `CalculateBitterness` loop. Without boil gravity (Tinseth & Rager), zero-mass hops and flameout `0 s` hops without positive whirlpool retain `Calculated(0.00m IBU / 0.00000m ratio)` (with single targeted `FlameoutHopNotModeledWarning` for flameout) and are NOT excluded; only gravity-dependent hops (boil `> 0 s` or positive whirlpool) are excluded with `Unavailable` contributions and their missing-input diagnostics, preserving input order and known-gravity behavior.
   - **Callers reviewed:** `BrewActualResultCalculator.Bitterness.cs`, `BrewSessionActualForecastCalculator.cs`, `RecipePreviewQueries.cs`, `BrewRecipeAndBatchCalculator.cs` (hop substitution & summary); all remain compatible and benefit from exact exclusions.
3. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
   - **#74.3:** Tightened predicate-only `Assert.Single` on missing-alpha exclusions to `Assert.Equal([missingAaHop.UsageId], forecast.ExcludedUsageIds)`.
   - **#74.1, #74.2, #110.1:** Added public-query tests with real `BrewRecipeAndBatchCalculator` for unknown/unrecognized kinds (Boil/Whirlpool/unknown stage, alone, summary path with malt, known non-hops + `#68.1` recovered kind + explicit cold-side), hops-only no-gravity flameout+boil, and extended the `3750 ml` derived-gravity retry scenario with `H1 (3600 s) + H0 (0 s)` excluding only `H1` with `FlameoutHopNotModeledWarning`.
4. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs`
   - Added calculator-level test for unknown kind on non-cold stage withholding zero/partial IBU without affecting malt metrics.
5. `server/tests/BrewBotApp.BrewingCalculations.Tests/Recipes/BrewRecipeAndBatchCalculatorTests.cs`
   - Added `[Theory]` (`Tinseth` & `Rager`) covering A alone, B alone, A+B & B+A order/exclusions/warnings/missing-input diagnostics, zero-mass, positive whirlpool, and known-gravity control.
6. `docs/agent-tools/sessions/usage-and-analysis.md`
   - Documented `#74.1` unknown-kind bitterness incompleteness and `#74.2` / `#110.1` no-gravity flameout/zero-mass handling.

## Verification Evidence
- **Behavioral RED (`.artifacts/forecast74/red3`):**
  - App gate (`-Phase baseline -SkipFull`, filter `FullyQualifiedName~BrewSessionForecastInputs|FullyQualifiedName~BrewSessionActualForecast`): `diff-check` exit 0 (`0.10s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0/0` (`2.43s`), `focused` exit 1 (`2.88s`, `66/70` passed, `4` failed covering `#74.1`, `#74.2`, `#110.1`). TRX: `.artifacts/forecast74/red3/trx-focused/focused.trx`; log: `.artifacts/forecast74/red3/focused.log`.
  - Calc RED (`--no-build --filter FullyQualifiedName~BrewRecipeAndBatchCalculatorTests`): exit 1 (`2.47s`, `51/53` passed, `2` failed for Tinseth & Rager). TRX: `.artifacts/forecast74/red3/trx-calc/calc-red.trx`; log: `.artifacts/forecast74/red3/calc-red.log`.
- **CSharpier (final):** `dotnet csharpier format` (`1929ms`) + `dotnet csharpier check` (`1373ms`) on all 5 modified C# files -> exit 0.
- **Final Offline Gates (`.artifacts/forecast74/final`, `ALL_PASSED=True`):**
  - App/Infra gate (`-Phase final`): `diff-check` exit 0 (`0.21s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0/0` (`4.28s`), `focused` `70/70` (`2.75s`), `Application.Tests` `1363/1363` (`4.13s`), `Infrastructure.Tests` `3604/3604` (`58.94s`), `CONCURRENT_WALL=60.94s` (`workerCpu=not recorded` in TRX).
  - Full `BrewingCalculations.Tests` (`-c Release --no-build`): exit 0 (`2.59s`), `191/191` passed (`149ms` test duration).
  - Artifacts: `.artifacts/forecast74/final/summary.json`, `.artifacts/forecast74/final/trx-focused/focused.trx`, `.artifacts/forecast74/final/trx-app/app.trx`, `.artifacts/forecast74/final/trx-infra/infra.trx`, `.artifacts/forecast74/final/trx-calc/calc-final.trx`, `.artifacts/forecast74/final/calc-final.log`.

## Cleanup, Limitations & Handoff
- No DB read path, migration, fixture, or shared config changes; `#110.2` and `#86.1` untouched per plan.
- No staging/commit/push performed; `.agent-exchange/session.json` and `.artifacts/forecast-86-next.md` untouched.
- All task writes and commands stopped prior to publishing `RESULT`.

## Codex acceptance
Checked four app and two calculation behavioral failures (red3). Verified final
Release gate 16 CPUs, zero build warnings/errors, runner exits 0 and matching TRX
including calc-final.trx (no failures/skips). No reruns. Reviewed both shared paths,
contribution order and warning targets. Temporary .artifacts/forecast74 gate evidence
remains local under the same automatic deletion restriction; remove when permitted.
