# P2-COMMIT-CLEANUP-47 — timeout winner and late context disposal

Antigravity/file, primary feat/application 088c35e. Codex owns register, acceptance and commits.
No staging, commits, schema or live DB. Read AGENTS, protocol, docs/agent-rules/{handoff,
architecture,csharp,database,test-first,verification,review-and-cleanup}.md. Context7 first
for dependency docs per AGENTS. Scope: ExternalReview/brewbot-review-7cb835dc141e.md:15,25,33
(P2 #47.1/2/3 only), reviewed SHA and HEAD, docs/superpowers/plans/2026-12-23-commit-timeout.md
including C1. Validate each independently. Report false claims; no P3 work.

## Acceptance
- Behavioral RED first. Reproduce deadline winning the wait, provider completing before catch
  resumes (late success and fault), real EfUnitOfWorkSession delayed transaction disposal.
  Use controlled continuation ordering, fake time, bounded gates and finally releases, no sleeps.
  Check caller sees CommitOutcomeUnknownException before disposal gate opens; no rollback,
  no premature context/session disposal even after 5s timeout; cleanup exactly once in order.
- Distinguish actual wait cancellation from provider's own fault/cancellation; never infer
  winner solely from mutable provider IsCompleted at catch. Consider retaining the actual
  WaitAsync task and testing its cancellation vs provider completion. Preserve ordinary
  pre-deadline faults, pre-dispatch cancellation, success, expiry guard and redacted diagnostics.
  Deferred coordinator must own true disposal to completion, never just a cancelled wrapper.
- Check context Dispose/DisposeAsync requested before AND after coordinator drain, including
  base disposal failure. Keep primary unknown outcome visible; observe secondary safely once,
  retain idempotence and non-coordinated behavior. No callbacks under lock, sync-over-async
  deadlocks, unobserved faults or accidental blocking of pending provider completion.
- #47.3 is a test gap, not another confirmed production bug. Replace yield-count assumptions
  in C1 with proof of post-diagnostic ordering/real disposal completion before dependent
  operations. Verify regression sensitivity against old cancellable inner wait in isolated
  test double or temporary local mutation restored before final. No test-only public API.
- Exercise existing DI, both cleanup orders, late diagnostics and normal path. Preserve
  transaction/session/context ownership. No unrelated code or full rewrite.

## Allowed files
- server/src/BrewBotApp.Infrastructure/Persistence/{EfUnitOfWork,CommitCleanup,BrewBotDbContext,
  EfUnitOfWorkSession}.cs as needed.
- server/tests/BrewBotApp.Infrastructure.Tests/Persistence/{CommitCleanupTests,UnitOfWorkPhaseTests}.cs
- docs/superpowers/reports/2026-12-28-commit-cleanup-order-antigravity.md (per-ID evidence,
  files, exact commands, CPU/concurrency, times, totals, limits, cleanup). No plan edits.

## Gates from root; unique retry dirs
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/cleanup47/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~CommitCleanupTests|FullyQualifiedName~UnitOfWorkPhaseTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/cleanup47/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~CommitCleanupTests|FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~UnitOfWorkDependencyInjectionTests'
Full offline Application and Infrastructure. Style at Codex pre-commit only. Retain evidence.
Stop writes/commands then RESULT with Boolean tests_final and commands_stopped per verification,
then scripted wait. Escalate real blockers rather than silently expanding scope.
