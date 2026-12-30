# ER-ROLLBACK-INSPECTION — S2-018.01

Antigravity on feat/telegram-ai. AGENTS.md, handoff, test-first, database, C#, verification,
review-and-cleanup apply. Only server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs and
docs/superpowers/reports/2026-12-30-phase3-rollback-inspection-antigravity.md.

Codex verified on 345d91ead17d and current branch: RollbackCleanCoreAsync checks dirtiness
before protected cleanup. The small proposed inspection catch in the bundle fits the existing
preserving path. Implement independently; do not apply the diff. If session state inspection
throws, poison the unit, finish the handle and run rollback and transaction disposal exactly
once outside the gate via RollbackTransactionPreservingAsync; rethrow the identical primary
exception even if cleanup fails. Do not broaden the catch to access/ownership checks or
change cancellation, dirty, successful clean rollback or commit behavior.

First add behavioral RED with RecordingSession throwing on pending-change inspection.
Assert immediate cleanup before caller disposal, no retry on disposal, forbidden reuse,
exception identity even on secondary failures. Run scripts/run-task-gates.ps1
-Phase baseline -OutDir .artifacts/erinspect/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~CommitCleanupTests'
-SkipFull; final same focus -Phase final -OutDir .artifacts/erinspect/final without -SkipFull.
Offline only. Record RED and final tests_final evidence, cleanup and limitations per verification.md.
No commits. Stop all writes/commands before RESULT and resume file wait.

Previous acceptance: d7249c1, 38 focused, 1877 Application and 3822 Infrastructure passed.
Reviewed then removed temporary .artifacts/p3identity; report retained.
