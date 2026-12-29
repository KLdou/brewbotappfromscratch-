# P2-FORECAST-86 Implementation Report (Antigravity / Gemini)

- **Task:** `P2-FORECAST-86` (`#86.1`, `#110.2`, `#110.3`, `#97.3`, `#92.1` independent failure codes and honest pre-boil provenance)
- **Branch / Base:** `feat/application` @ `8c4c9d3`
- **Plan:** `docs/superpowers/plans/2026-12-29-forecast-86.md`
- **Outcome:** `completed` (`tests_final=true`)

## Changes (strictly within allowlist)
1. `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
   - **#86.1:** Tracked `hasConfirmedGravityDependentHop` (positive whirlpool duration; distinct from unknown kind `#74`, cold-side, and explicit `0 s` flameout) and extended summary/volume gating to `fermentables.Count > 0 || hops.Count > 0 || hasRelevantHops`. When the last confirmed hot hop is filtered out locally (e.g. `OutOfRangeTemperature` at `101 C`), the invalid hop stays out of formulas and no empty calculator call is made; `MissingBoilGravity` is emitted when summary volume is available and neither direct nor derivable boil gravity is available, while `SummaryVolumeUnavailable` is emitted when volume is unavailable (e.g. `TargetVolumeMissing`).
   - **#110.2:** At `ShouldRetryWithoutDerivedBoilGravity`, preserved `summary.Errors`, `summary.MissingInputs`, and `summary.Warnings` from the first attempt before retrying with `PreBoilVolumeMl = null`, keeping deterministic `Ordinal` deduplication and excluding rejected `DerivedBoilGravitySg` assumptions.
   - **#97.3:** Emitted `MissingFermentableMass:<usageId>` when fermentable mass is unresolved, and passed `hasUnknownExtractContribution` into `AppendAppliedInputAssumptions` so explicit and selected `PreBoilVolumeMl` assumptions retain full provenance (`MeasurementId`, `RevisionId`, formula, raw reading) while qualifying `Notes` with `"Not applied to derive boil gravity because fermentable extract contribution is incomplete."` (distinct from SG supersession and retry).
2. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastCalculatorSpy.cs`
   - Added optional `summaryOverride` delegate on the existing reusable spy (zero breaking changes, no duplicate full calculator fakes).
3. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
   - Added public-query tests for `#86.1` (invalid whirlpool + malt without gravity; invalid whirlpool alone with null target volume), `#110.2` (injected first-attempt unique & duplicate `MissingInputs`/`Warnings` + `OutOfRangeGravity` on `BoilGravitySg` verifying 2 requests, second-attempt metrics, and no rejected `DerivedBoilGravitySg`), `#110.3` (`NumericOverflow` on `BoilGravitySg` -> no retry), `#97.3` (explicit & selected 25 L provenance + `Not applied` notes + `MissingFermentableMass:<id>` + 600 g density-restored control), and strengthened `#92.1` (`validMalt` and `validBoilHop` each once in `spy.LastSummaryRequest`).
4. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs`
   - Added calculator tests for `#86.1` including negative controls (explicit SG, derivable pre-boil volume, cold-side only, explicit flameout, and `#74` unknown kind alone).
5. `docs/agent-tools/sessions/usage-and-analysis.md`
   - Documented `#86.1`, `#110.2`, and `#97.3` user-visible diagnostics and `PreBoilVolumeMl` provenance notes.

## Verification Evidence
- **Behavioral RED (`.artifacts/forecast86/red`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/forecast86/red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecastInputs|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisQueries'`
  - Results: `diff-check` exit 0 (`0.08s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0/0` (`12.58s`), `focused` exit 1 (`3.00s`, `73/77` passed, `4` failed covering `#86.1`, `#110.2`, `#97.3`). TRX: `.artifacts/forecast86/red/trx-focused/focused.trx`; log: `.artifacts/forecast86/red/focused.log`.
- **CSharpier (final):** `dotnet csharpier format` (`1490ms`) + `dotnet csharpier check` (`1097ms`) on all 4 modified C# files -> exit 0.
- **Final Offline Gates (`.artifacts/forecast86/final`, `ALL_PASSED=True`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/forecast86/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecastInputs|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisQueries'`
  - Results: `diff-check` exit 0 (`0.09s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0/0` (`4.57s`), `focused` `77/77` (`2.74s`), `Application.Tests` `1367/1367` (`3.89s`), `Infrastructure.Tests` `3604/3604` (`60.97s`), `CONCURRENT_WALL=63.16s` (`workerCpu=not recorded` in TRX).
  - Artifacts: `.artifacts/forecast86/final/summary.json`, `.artifacts/forecast86/final/trx-focused/focused.trx`, `.artifacts/forecast86/final/trx-app/app.trx`, `.artifacts/forecast86/final/trx-infra/infra.trx`.

## Cleanup, Limitations & Handoff
- No DB read path, shared formula, shared config, migration, or fixture changes.
- No staging/commit/push performed; `.agent-exchange/session.json` and `.artifacts/gates-112-next.md` untouched.
- All task writes and commands stopped prior to publishing `RESULT`.
