# P2-FORECAST-EXTRACT-972 — independent forecast inputs
Antigravity/file feat/application 8470b67. Follow AGENTS, handoff, test-first, architecture,
csharp, verification and review rules. No live DB, settings, migrations, staging, commits
or P3. Codex owns register. Check current contracts and existing tests before edits.
## Independently validate each claim vs reviewed SHA and HEAD; RED before each fix
- 97.1 ExternalReview/brewbot-review-987ead2060ec.md P2-1. Distinguish missing mass
  from unknown extract contribution for verified 0% AsIs adjunct lacking density. Compare
  same adjunct with density vs without; preserve lot over reference and pair integrity,
  unknown is not zero. Do not fabricate mass or clear unrelated incompleteness.
- 97.2 same review P2-2 and 106.1 brewbot-review-c3d7790ac52e.md P2. Validate separately
  direct SG/Brix and corrected SG. When extract contribution is missing, do not use a
  partial grist estimate as reliable IBU denominator. With usable direct gravity use
  independently normalized target (not preboil volume), trace source via existing
  assumption/diagnostic conventions. Without reliable volume mark incomplete and withhold
  misleading IBU. Check actual calculator request volume and numeric IBU against independent
  known-volume reference, include missing target and complete-grist control. Check existing
  predicted volume fields and constraints; don't silently change unrelated contracts.
- 63.1 brewbot-review-c32a67b03310.md first P2. Check current query attenuation override
  and existing paired tests before adding coverage. Exercise public forecast with real
  calculator and explicit query attenuation vs none, repository source null; verify IBU
  independent, FG/ABV available vs missing and reason. No new persisted attenuation source.
## Scope
Application BrewSessions/BrewSessionActualForecastCalculator.cs and targeted Application
BrewSessionForecast* tests only plus docs/superpowers/reports/2026-12-28-forecast-extract-972-antigravity.md.
No public shape changes. If claim false report evidence rather than forcing change.
Include separate verdicts, commands, CPU, timings, totals, cleanup, gaps.
## Gates (unique retries; adjust filters for changed tests)
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/extract972/red -Phase red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecast'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/extract972/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionAnalysis'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
