# P2-FG-DEPENDENCY-27 — historical FG correction and selected OG

Antigravity/file on primary feat/application 8540dba. Codex owns acceptance, tool cards,
register and commit. Read AGENTS and applicable handoff, architecture, test-first, csharp,
database, verification and review rules. Context7 first for dependency docs. No staging,
commits, schema, live DB or P3.

## Validate independently
ExternalReview/brewbot-review-17df85455de1.md:13 P2 #2 only at 17df85455de1 and HEAD;
compare BrewActualResultWriter.Inputs.cs IsValidOriginalExtractDependency, FK and reader.
See docs/superpowers/plans/2026-12-22-brew-actual-results-read.md:31-40. No #27.1.
RED before production. If disproved report evidence rather than changing behavior.

## Contract
- Real public current and detail reads. Same owner and session, valid OG revisions R1 and
  R2, explicit OG input R2 but dependent FG correction references R1. Return
  InvalidData(MeasurementInputs) without a partial result after visibility checks.
- Validate dependency against historical inputs of that exact calculation, not current
  selection or latest revision. Preserve nullable legacy roles (including existing mixed
  null OG / explicit FG fixture), independent FG with no dependency, and intentionally
  different Brix readings with matching revision IDs. Explicit roles must not silently
  accept a missing or ambiguous referenced OG. Do not infer role by Brix, time or order.
- No new round trips, mutations, tracking or changes to visibility, history summary,
  status or unrelated fields. Cover reversed input order, missing and mismatch, compatible
  legacy and positive controls; assert zero writes. Report malformed vs valid cases.

## Allowed changes
- server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultReadRepository.Inputs.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultReadRepositoryTests.cs
- docs/superpowers/reports/2026-12-28-fg-original-dependency-antigravity.md with validation,
  commands, timings, CPU, totals, files, cleanup and limitations.

## Gates from root; unique retry dirs and retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/fg27/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResultReadRepositoryTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/fg27/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResultRead|FullyQualifiedName~BrewActualResultHistoryRead'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
