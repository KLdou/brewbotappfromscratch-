# P2-USAGE-SOURCE-10 — historical usage provenance

Antigravity/file on feat/application f65e70d. Read AGENTS and handoff, test-first,
architecture, database, csharp, verification and review rules. No DB, staging, commits.
Codex owns acceptance, docs and register. Validate 10.4 independently against
ExternalReview/brewbot-review-0257bd5181e3.md:37 and design at that SHA vs HEAD.
See 2026-12-18-brew-actual-results-calculation plan:152-164; differentiate forecasts.

## Scope and tests
- Confirm what is already fixed. Exercise writer with real calculator, calculate A,
  change only root canonical to B (as inventory remap without changing revision),
  explicitly recalculate. Assert new and old input rows retain historical A, same
  revision and snapshot AA, no reference, no mutation. Cover null historical canonical.
  No new invalidation or changes to mapping, replay, calculation or schema.
- Check writer rejects calculator outputs substituting different AA or provenance,
  invented effective extract/color, wrong source tokens etc. RED against actual
  StageAsync before fixing; fail closed UsageInputs with zero staged writes.
  Match exactly BrewActualResultCalculator.Bitterness.CreateUsageInput including
  unknown AA for null/invalid and numeric limits. Do not change valid outcomes.
  Avoid divergent rules: may share pure Application projection/validation via
  existing internal visibility if available (no new visibility/public APIs).
- Allowed: server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.{Usages,Inputs}.cs,
  server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.Bitterness.cs
  only for sharing existing validation if appropriate; server/tests/BrewBotApp.Infrastructure.Tests/Repositories/
  BrewActualResultWriter*Tests.cs and BrewActualResultWriterTestData.cs.
  Report docs/superpowers/reports/2026-12-28-actual-usage-provenance-antigravity.md:
  verdict, commands, timings, CPU, totals, cleanup and gaps. No unrelated edits.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/source104/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResultWriter'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/source104/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResult'
Unique retries, preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
