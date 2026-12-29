# P2-FORECAST-86-C1 Correction Report (Antigravity / Gemini)

- **Task:** `P2-FORECAST-86-C1` (correction round 1 for `#86.1`: mixed flameout + filtered whirlpool and unused applied assumptions on empty calculations)
- **Branch / Base:** `feat/application` @ `8c4c9d3` (preserving all prior `P2-FORECAST-86` changes and `docs/superpowers/reports/2026-12-29-forecast-86-antigravity.md`)
- **Plan:** `docs/superpowers/plans/2026-12-29-forecast-86.md` (C1 addendum)
- **Outcome:** `completed` (`tests_final=true`)

## C1 Changes (strictly within allowlist)
1. `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`
   - Added `hasSurvivingGravityDependentHop` (set only when a positive-duration boil or valid whirlpool hop is added to `hops`; explicit `0 s` boil flameout does not set it).
   - Replaced `hops.Count == 0` with `!hasSurvivingGravityDependentHop && hasConfirmedGravityDependentHop` in the summary path AND added the matching check after `CalculateBitterness` in the hops-only path, so rejected `101 C` whirlpool + valid `0 s` boil flameout (with or without malt, no gravity) preserves BOTH `MissingBoilGravity` AND `FlameoutHopNotModeledWarning` while excluding only the rejected whirlpool hop and keeping direct/derivable controls free of false `MissingBoilGravity`.
   - Guarded `BitternessVolumeMl` and `AppendAppliedInputAssumptions` with `hasCalculationInputs` (`fermentables.Count > 0 || hops.Count > 0`) so empty calculations (only invalid hot hop) never emit unused applied volume/attenuation assumptions while still preserving independent diagnostics (`OutOfRangeTemperature`, `MissingBoilGravity` / `SummaryVolumeUnavailable`).
2. `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs`
   - Extended `Forecast_public_query_preserves_out_of_range_whirlpool_and_missing_gravity_or_volume_diagnostics` with:
     - Rejected `101 C` whirlpool + valid `0 s` flameout without grain AND with malt (no gravity) -> `OutOfRangeTemperature`, `MissingBoilGravity`, `FlameoutHopNotModeledWarning`, exact exclusion `[invalidWp.UsageId]`.
     - Direct SG and derivable `PreBoilVolumeMl` controls -> no false `MissingBoilGravity`.
     - Only invalid hot hop with explicit `PreBoilVolumeMl: 25000m` and `YeastApparentAttenuationPercent: 75m` -> 0 calculator calls, independent diagnostics preserved, no `PreBoilVolumeMl` or `YeastApparentAttenuationPercent` applied assumptions.

## Verification Evidence
- **C1 Behavioral RED (`.artifacts/forecast86/c1-red`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/forecast86/c1-red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecastInputs|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisQueries'`
  - Results: `diff-check` exit 0 (`0.27s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0/0` (`3.35s`), `focused` exit 1 (`2.67s`, `76/77` passed, `1` failed: `Forecast_public_query_preserves_out_of_range_whirlpool_and_missing_gravity_or_volume_diagnostics`). TRX: `.artifacts/forecast86/c1-red/trx-focused/focused.trx`; log: `.artifacts/forecast86/c1-red/focused.log`.
- **CSharpier (final):** `dotnet csharpier format` (`1225ms`) + `dotnet csharpier check` (`1075ms`) on all 4 modified C# files -> exit 0.
- **C1 Final Offline Gates (`.artifacts/forecast86/c1-final`, `ALL_PASSED=True`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/forecast86/c1-final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecastInputs|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisQueries'`
  - Results: `diff-check` exit 0 (`0.20s`), `git-status` exit 0 (`0.07s`), `build` exit 0 `0/0` (`3.53s`), `focused` `77/77` (`2.64s`), `Application.Tests` `1367/1367` (`4.03s`), `Infrastructure.Tests` `3604/3604` (`56.18s`), `CONCURRENT_WALL=58.18s` (`workerCpu=not recorded` in TRX).
  - Artifacts: `.artifacts/forecast86/c1-final/summary.json`, `.artifacts/forecast86/c1-final/trx-focused/focused.trx`, `.artifacts/forecast86/c1-final/trx-app/app.trx`, `.artifacts/forecast86/c1-final/trx-infra/infra.trx`.

## Cleanup, Limitations & Handoff
- Original `docs/superpowers/reports/2026-12-29-forecast-86-antigravity.md` and all prior `P2-FORECAST-86` changes preserved intact.
- No DB, shared formula, shared config, stage, or commit changes; all task writes and commands stopped prior to publishing `RESULT`.

## Codex acceptance
Verified original four RED failures and C1 mixed-case RED. Verified c1-final Release
16 CPUs, runner exits 0, zero failures/skips per TRX, reviewed both forecast paths,
first attempt diagnostics, spy assertions and no-calculation controls. No reruns.
Temporary .artifacts/forecast86 logs remain under the automatic deletion restriction;
remove when permitted.
