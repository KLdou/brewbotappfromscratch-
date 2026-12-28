# P2-ACTUAL-CALIBRATION-23 — actual result evidence boundaries
Antigravity/file feat/application 26135d4. Read AGENTS, handoff, test-first, architecture,
database, csharp, verification and review rules. No DB or real settings, stages, commits,
P3, production behavior, migrations, manifest/seed or persistent fixture changes.
## Validate each at reviewed SHA and current HEAD
- ExternalReview/brewbot-review-e8eb984ebbcf.md:9 (23.1). OwnerC has manually set
  calibration without device. Limit conclusion explicitly in ActualResultGetMaintenance.md:
  arithmetic/seed parity not proof of a reachable write. Preserve frozen identities.
  Add dedicated owned PG test in existing 8A or 8B command suite, reuse seeded owner,
  equipment + 20 C hydrometer; actual write -> role selection/correction -> fresh context
  verify revision snapshot identity/name/calibration and persisted Calculated with method,
  contrast same reading explicit Hydrometer without device -> null calibration and
  Unavailable/MissingCalibrationTemperature. Inspect current command behavior first,
  avoid borrowed device or hand-filled revision. Build only, DO NOT execute mutating PG.
  Verify corresponding positive/negative cases offline in actual application correction
  service tests (add if absent). No pretend RED for a missing coverage scenario.
- Same :15 (23.2) audit historical plan vs actual paths. Distinguish authorized test
  outputs and repo edits; note current scope in report. Do not rewrite historical plans.
  Allow normal ignored build/test outputs, GUID temp folders under .artifacts/
  actual-results-profile-registration/{regeneration-tests,settings-tests} and seed
  tests' existing temp roots. No broad formatting; do not remove unrelated files.
- ExternalReview/brewbot-review-0257bd5181e3.md:43 (10.5): audit prior numeric(18,6)
  handling in real calculator, verify existing BrewActualResultVolumeTests. Add missing
  mixed case only if needed: valid OG/FG ABV retained independently when correction at
  1e12 ml is valid and result volume unrepresentable. Preserve input, stable reason.
## Allowed edits
server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8[AB]DatabaseTests.cs,
server/tests/BrewBotApp.Application.Tests/BrewMeasurements/{BrewActualResultVolumeTests.cs,
BrewMeasurementCorrection*Tests.cs}, server/tests/BrewBotApp.TestSupport/Postgres/Reads/
ActualResultGetMaintenance.md. Codex owns register. Report docs/superpowers/reports/
2026-12-28-actual-calibration-coverage-antigravity.md with verdicts, evidence, CPU,
timings, totals, cleanup and deferred PG boundary.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/cal23/baseline -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewActualResultVolume|FullyQualifiedName~BrewMeasurementCorrection'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/cal23/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewActualResultVolume|FullyQualifiedName~BrewMeasurementCorrection'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
