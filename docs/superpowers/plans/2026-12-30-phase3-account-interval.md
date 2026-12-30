# ER-ACCOUNT-INTERVAL — S2-008.01

Antigravity feat/telegram-ai. Handoff, test-first, architecture, C#, database, verification,
review-and-cleanup. Only server/src/BrewBotApp.Infrastructure/Repositories/AccountWriteRepository.cs
(UpdateSettingsAsync invalid effective RepeatSeconds exit only),
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReplayUnitOfWorkNonPoisoningTests.cs
(reuse real EfUnitOfWork, suppressed lock provider and fake session), report
docs/superpowers/reports/2026-12-30-phase3-account-interval-antigravity.md.

No external patch supplied. Retained interval outside current policy currently returns
InvalidData RepeatSeconds inside open transaction; implicit disposal poisons even clean
unit. Preserve locked read, error order, existing validation and all other branches.
Use existing guarded transaction.RollbackCleanAsync before this read-only refusal only.
Real owner already rejects pending/flushed/faulted session and poisons on failure; never
swallow these failures, detach/clear edits, move before lock, or change transaction contract.
Do not generalize to other exits or modify queries.

TDD prove clean retained interval refusal (unchanged settings/version, no flush/audit/commit,
one rollback) then explicit valid repair on SAME repository/unit succeeds and commits once.
Prove dirty scope rejects clean rollback, preserves unrelated edits, no flush or reuse;
cover fault/rollback failure non-reuse. Prefer small extensions to existing fixture, no
new parallel fake implementation. No database or network. No affected GET query.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erinterval/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests' -SkipFull; final
-Phase final -OutDir .artifacts/erinterval/final focus
'FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests|FullyQualifiedName~AccountWrite|FullyQualifiedName~UnitOfWorkPhaseTests'
without -SkipFull. Report tests_final, RED, TRX, cleanup, relative links. No commit.
Stop commands and writes before RESULT, resume scripted wait.
