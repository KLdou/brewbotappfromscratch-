# P2-PACKAGE-SWAP-101 — reject contradictory package history
Antigravity/file feat/application d5adc25. Follow AGENTS, handoff, test-first, architecture,
database, csharp, verification and review rules. No live database or settings, staging,
commit, P3, schema or writer changes. Codex owns register and integration selection.
## Validate each at reviewed SHA and HEAD
- ExternalReview/brewbot-review-b1be918105b0.md:7 (101.1). Writer rejects same item.
  RED on repository timeline for typed and legacy: distinct usages P->P, P->null must
  not produce trusted PackageSwap. Preserve raw event, don't infer missing legacy fields,
  support null->P and P->Q, avoid confusing unloaded usages with null. Keep conflict
  and ambiguity tests meaningful (make positive fixture identities writer-valid).
- Same :10 (101.2). Confirm repeated full predecessor scans. Index once on exact
  (UsageId, RevisionNumber), retain distinct nonvoid revision IDs and ambiguity, cover
  missing predecessors loaded later. Reuse legacy structural predicate. Test multiple
  independent swaps and exact histories, deterministic enumeration/lookup count not
  wall time. Avoid extra round trips, per-event scans, query regressions, no new
  public APIs. Check both void filters and preserve 101.3 frozen-plan verification.
- ExternalReview/brewbot-review-7b608e110f0b.md:9 (46.1). Existing Slice7B test
  name overclaims, only 20->15g on A, no reservation. Separate coverage gap from
  previously fixed FK/PropertyBasis setup. Keep existing example, correct label/comment.
  Add dedicated owned PG test with actual reservation, packages A and B, real active
  brew usage fulfillment then A->B correction via commands. Verify durable balances,
  usage/revision links, reservation, ledger and event IDs and history via fresh contexts,
  replay same key with no duplicate rows. Check actual writer rules before asserting.
  Build only (solution includes integration); DO NOT RUN mutating tests. No fake PG claim.
## Scope
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Timeline.cs
and optional internal timeline index helper there; server/tests/BrewBotApp.Infrastructure.Tests/
Repositories/BrewSessionAnalysisReadRepository*Tests.cs; server/tests/BrewBotApp.Postgres.IntegrationTests/
Commands/BrewSessionSlice7BDatabaseTests.cs. Report docs/superpowers/reports/2026-12-28-package-swap-history-antigravity.md
with individual verdicts, RED, commands, CPU, TRX, timings, cleanup, deferred checks.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/swap101/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepository'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/swap101/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepository|FullyQualifiedName~BrewSessionUsage'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
