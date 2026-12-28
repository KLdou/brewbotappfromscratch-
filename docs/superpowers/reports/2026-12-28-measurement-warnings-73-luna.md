# P2 Measurement Warning Propagation (7.3/7.4) — Luna

Base: `4c59b74b5db2109ba8501a2b9931d0aba5d3c9c6`. Implemented the assigned warning contract without changing positional constructors, SQL columns, request hashes, audit schema versions, or generalized read projections.

## Changes

- Added non-positional, default-empty `IReadOnlyList<string> WarningCodes` properties to correction outcomes and command correction DTOs.
- Successful calculator-backed hydrometer, refractometer, and volume corrections copy warning **codes only** from the real calculator result; unavailable outcomes remain empty. No helper ABV warnings/messages are exposed.
- Direct Correct and selection-driven correction DTOs now carry these codes. Correction audit serialization writes the codes in each correction; replay restores them. A missing field remains empty for legacy schema v1/v2; a present non-array or non-string/blank entry fails closed.
- Added service tests for both the original 6.24 Brix → 1.01117 SG Terrill scenario and the early-fermentation warning scenario, plus high-temperature hydrometer warnings and 21.45 L → 21450 ml for Volume methods Volumetric, Other, and Unknown without StepId. Kept invalid offset/stage and kind validation coverage.
- Added infrastructure coverage for selection and direct-correction fresh results, persisted audit and replay. Selection replay is asserted with warning codes present before the audit is changed to a legacy warning-free shape. The 6.24 Brix → 1.01117 SG selection scenario remains covered alongside the warning-producing input. Legacy v1/v2 warning-field absence returns empty and malformed warning fields reject replay.

## Verification

- RED: `.artifacts/warn73/red-1` showed the intended missing `WarningCodes` contract at compile time before production changes (3 test compile errors). An earlier gate invocation using invalid `FocusedProject=application` was rejected by parameter validation and did not run tests.
- Focused development gate `.artifacts/warn73/dev3`: build 0 warnings/errors; Application 21/21 and Infrastructure 99/99 passed.
- Behavioral negative control: in a reversible temporary edit, renamed the serialized `warningCodes` field so replay could no longer recover it. The focused selection tests failed at the audit-warning assertion (2 failed, 0 passed); the original file was restored before final verification.
- Correction final gate: `./scripts/run-task-gates.ps1 -OutDir .artifacts/warn73-c1/final-rerun -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewMeasurementCorrectionServiceTests|FullyQualifiedName~BrewMeasurementWrite'` — **passed**; build 0 warnings/errors, focused Application 22/22, focused Infrastructure 100/100, full Application 1345/1345, full Infrastructure 3574/3574. `ALL_PASSED=True`.
- No DB/live PostgreSQL tests, staging, or commit. Only assigned source/tests and this report were edited. All commands stopped; no running sessions remain.
