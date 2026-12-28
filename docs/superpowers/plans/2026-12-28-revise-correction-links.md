# P2-REVISE-AUDIT-7 — correction links for Revise

Antigravity/file on primary feat/application 55e8a0e. Codex owns acceptance, tool cards,
register and commit. Read AGENTS and applicable handoff, architecture, test-first, csharp,
database, verification and review rules. Context7 first for dependency docs. No staging,
commits, schema, live DB, P3 or other findings.

## Validate independently
ExternalReview/brewbot-review-69e27540cb8b.md:11 P1 #1 only: design review before 8B,
compare reviewed SHA and current code. See 2026-12-25-external-reviews-followup-for-codex.md:87.
Separate existing preview/dependency protections (cite evidence) from missing operation links.
RED before production. If disproved report evidence rather than changing behavior.

## Contract
- Reuse BrewMeasurementCorrectionAuditLinks.CreateLinkRows like Selections/Corrections,
  same transaction before first flush, exact owner, operation ID, timestamp and correction
  IDs. No extra query/flush or timestamp lookup. Keep recalculation map, primary audit v1,
  DTO, request/preview hashes, confirmation and legacy replay unchanged.
- Through real repository: fixed clock, revise selected OG R1 -> R2 with dependent FG,
  assert exact two links to new corrections and correct input revisions; separate Correct FG
  same clock/inputs, ensure operation isolation, replay original with zero new writes.
  Independent FG must not be recalculated for OG change; unselected revision no links.
  Preserve legacy v1 replay without links; verify controls via existing or new tests.
  Check rollback and no accidental widening of replay query. Report evidence and limits.

## Allowed changes
- server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWrite*Tests.cs
  (only relevant tests/fixtures; do not weaken unrelated assertions).
- docs/superpowers/reports/2026-12-28-revise-correction-links-antigravity.md with validation,
  commands, timings, CPU, totals, files, cleanup and limitations.

## Gates from root; unique retry dirs and retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/revise7/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWrite'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/revise7/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWrite'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
