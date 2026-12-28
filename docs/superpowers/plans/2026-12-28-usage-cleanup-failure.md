# P2-USAGE-CLEANUP-102 — preserve independent cleanup failures

Antigravity/file, primary feat/application 8bf860d. Codex owns review, register and commits.
No staging, commits, schema or live DB. Read AGENTS, file protocol and docs/agent-rules/
{handoff,architecture,csharp,database,test-first,verification,review-and-cleanup}.md.
Context7 first for dependency docs per AGENTS.

## Validate and reproduce
Check ExternalReview/brewbot-review-b21bd38c4a7b.md:11 and :19 against b21bd38c4a7b,
HEAD and docs/superpowers/plans/2026-12-27-usage-save-conflict.md:14-26. Only #102.1
and #102.2 P2. Distinguish actual diagnostics loss from missing tests. No P3 refactoring.
Reproduce #102.1 behavioral RED first in existing real EfUnitOfWork usage fixture:
both DbUpdateConcurrencyException and exact idempotency 23505 during explicit save,
plus independent rollback or transaction disposal failure. Check primary exception identity,
attached secondary failure(s), one rollback and dispose attempt each, no provider commit,
poisoned UoW. Include late explicit save and both cleanup failures together. Never log secrets.

## Behavior
If confirmed, do not map a failed save to a typed Conflict when EfUnitOfWork attached
PersistenceCleanupFailure. Preserve original exception and diagnostics, including multiple
failures. Keep normal exact conflict mapping, no retry, second rollback, broad catch or
provider changes. Scope to Usage; avoid duplicating magic key by using a small internal
persistence helper or constant shared with the existing writer of that key as needed.
For #102.2 verify boundary with tests (not a demand for production changes): Record explicit
flush 2 maps, implicit flush 3 and recalculation faults propagate unchanged, provider commit
failure becomes CommitOutcomeUnknownException. Assert calls, rollback and disposal per real
contract. Retain existing negative controls and add actual caller cancellation if relevant.
If a claim does not hold report it rather than changing behavior.

## Allowed files only
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs
- server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs (cleanup key/helper only)
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageSaveConflictTests.cs
- docs/superpowers/reports/2026-12-28-usage-cleanup-failure-antigravity.md: findings by ID,
  exact commands, files, CPU/concurrency, times, totals, limitations, cleanup. No plan edits.

## Gates from root; unique retry dirs
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/usage102/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageSaveConflictTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/usage102/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage|FullyQualifiedName~UnitOfWorkPhaseTests'
Full offline Application and Infrastructure. Style at Codex pre-commit only. Retain evidence.
Stop writes/commands then RESULT with Boolean tests_final and commands_stopped per verification,
then scripted wait. Escalate real blockers, do not silently expand scope.
