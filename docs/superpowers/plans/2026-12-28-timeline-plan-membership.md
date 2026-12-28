# P2-TIMELINE-PLAN-101 — frozen plan membership in typed corrections

Antigravity/file on primary feat/application 780f5b6. Codex owns acceptance, tool cards,
register and commit. Read AGENTS and applicable handoff, architecture, test-first, csharp,
database, verification and review rules. Context7 first for dependency docs. No staging,
commits, schema, live DB, P3 or other findings.

## Validate independently
ExternalReview/brewbot-review-b1be918105b0.md:14 P2 #3 only at b1be918105b0 and HEAD.
Compare writer and timeline read. This concerns typed metadata integrity not data disclosure.
RED before production. If disproved report evidence rather than changing behavior.

## Contract
- Public ListSessionTimelineAsync: otherwise valid v1 correction with foreign revision's
  real ingredient ID only on after side. Retain raw event but suppress entire typed
  correction. Validate both sides before adding claims so invalid events cannot suppress
  valid ones. Check other plan, owner, missing line and before-only cases.
- Use visible session BrewPlanId and PlanRevisionId, owner, no tracking; at most one extra
  bounded batched query on distinct metadata IDs when nonempty, cancellation propagated,
  no per-event queries. Test Npgsql SQL translation offline for new query.
- Historical transition between two genuine lines of same frozen plan remains visible
  irrespective of current usage line. Seed real lines in positive fixtures, preserve valid
  null/detach, legacy and conflict behavior, filtering, pagination and no writes.
  No change to detach rules, swap semantics, DTOs or unrelated issues.

## Allowed changes
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Timeline.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
- docs/superpowers/reports/2026-12-28-timeline-plan-membership-antigravity.md with validation,
  commands, timings, CPU, totals, files, cleanup and limitations.

## Gates from root; unique retry dirs and retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/timeline101/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/timeline101/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisRead'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
