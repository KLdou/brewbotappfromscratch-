# P2-REGISTRY-95-107 — isolated session-analysis GET registry history
Antigravity/file feat/application 955e252. Read AGENTS, handoff, test-first, architecture,
csharp, database, verification and review rules. Offline synthetic files only. No DB,
real lifecycle/settings, staging or commits. Codex owns docs/register. No P3.
## Independently validate at reviewed SHAs and HEAD
- 95.1 ExternalReview/brewbot-review-93ea38581383.md:9. Reconcile can erase
  same-stage contradictory cleanup evidence before SessionAnalysisGetGuard sees it.
  Before merging, check each physical central/journal entry matching BOTH target
  schema and fixture against existing Ready/Failed/CleanedUp date-presence rules.
  RED both directions missing date Failed/CleanedUp and Ready unexpected date;
  controls consistent and unrelated manifest. Do not change other profiles.
- 107.1 ExternalReview/brewbot-review-d2b6d17de77a.md:9. Guard isolated creation
  against loss of unknown central fields on DTO rewrite (operatorNote in A).
  Reject before creation, do not echo field or data. Do not change ordinary
  registry load/recovery, existing B reuse or other profiles. Preserve JSON
  formatting/order tolerance. Prefer scoped strict options in same central read.
- 107.2 same file:11. Distinguish missing tests from production bug. Same stage
  CleanedUp with matching dates but central DatabaseOid=0 vs journal=821:
  expect UnreconciledRegistryHistory. On positive reordered case inspect typed
  prior A/C directly from central after successful B and unchanged journal bytes.
  Do NOT use merged load as oracle. If already green document, no fake RED.
## Contract
Use production PrepareAsync with fake reader/provisioner and temporary files.
Negative cases require zero provisioner calls and unchanged registry/marker/settings.
Preserve full typed comparison, ownership and identity checks, no implicit repairs,
no schema or manifest changes. Behavioral RED before fixes, one combined final.
Only server/tests/BrewBotApp.TestSupport/Postgres/Reads/{ReadDatabaseRegistry,
SessionAnalysisGetGuard,SessionAnalysisGetMaintenance}.cs and
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenance*Tests.cs.
Report docs/superpowers/reports/2026-12-28-session-registry-history-antigravity.md
with separate verdicts, commands, timings, CPU, totals, cleanup and gaps.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/reg95107/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetMaintenance'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/reg95107/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGet|FullyQualifiedName~ReadDatabaseRegistry|FullyQualifiedName~ReadProvisioning'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
