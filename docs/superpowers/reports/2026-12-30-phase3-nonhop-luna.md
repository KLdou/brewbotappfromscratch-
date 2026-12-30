# Phase 3 shared non-hop classification — Luna

## Scope and correction

Replaced the two identical six-value ordinal non-hop sets with internal `BrewIngredientClassification.IsKnownNonHop`, and updated both existing calculation paths. The helper recognizes exactly `Malt`, `Yeast`, `WaterAddition`, `Adjunct`, `FiningOrProcessingAid`, and `Other`. It owns null handling; the callers no longer have redundant null guards. Surrounding unknown-kind, Hop, legacy-resolution, and cold-side behavior remains unchanged.

The initial version added reflection-based tests because the Application test assembly has no `InternalsVisibleTo` access. Per correction review, that new test file was removed. Coverage now uses a public forecast behavior theory in `BrewSessionActualForecastCalculatorTests`: exact `Adjunct` on a non-cold stage remains known; wrong-case `adjunct`, padded ` Adjunct`, `Unrecognized`, and null remain unknown. Existing forecast-input coverage already exercises the recognized non-hop category set. No visibility change was made.

## Verification

Earlier RED evidence (retained): `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/ernonhop/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewIngredientClassification' -SkipFull` built successfully (0 warnings/errors, 14.52 s) and produced the intended scaffold behavior failure: 14 executed, 8 passed / 6 failed / 0 skipped, focused 3.09 s, exit 1. Those six failed positives belonged to the subsequently removed reflection test. Earlier pre-correction final evidence is retained in `.artifacts/ernonhop/final/` and is superseded by the correction run.

Correction final command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/ernonhopc1/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewActualResultBitterness|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionForecastInputs'`.

- Build: passed, 0 warnings/errors, 5.80 s, exit 0.
- Focused App tests: passed, 93/93, 0 failed/skipped, 3.26 s, exit 0.
- Full App suite: passed, 1,965/1,965, 0 failed/skipped, 4.75 s, exit 0.
- Full Infrastructure suite: passed, 4,434/4,434, 0 failed/skipped, 63.62 s, exit 0.
- Concurrent gate wall: 63.61 s. `git diff --check` passed.

Current evidence is under `.artifacts/ernonhopc1/final/` (summary, logs, exit/timing records, and TRX). No database checks were needed or run. No cleanup was required; no staging or commit was performed. `.agent-exchange/STOP` was absent at the final check. All commands and writes have stopped.
