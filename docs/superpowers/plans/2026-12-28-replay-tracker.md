# P2-REPLAY-GUARD-50 — clean rollback safety

Antigravity/file, primary feat/application 9ab0c07. Codex owns register, acceptance and commits.
No staging, commits, schema or live DB. Read AGENTS and applicable rules (handoff, architecture,
csharp, database, test-first, verification, review and cleanup). Context7 first for dependency docs.
Validate each independently at reviewed revision where identifiable and HEAD. No P3.

- 5.4 ExternalReview/brewbotapp_code_review.md:49 MAJOR-04 (dated audit; do not invent SHA):
  compare historical Account exit before 1b01f23 and later b8bf587 with current replay. Verify
  a real second repository command succeeds in same clean scope after Account profile replay,
  not merely Begin. Reuse existing evidence or add targeted characterization. No empty commit fix.
- 2.1 ExternalReview/brewbot-review-d306c3c6a929.md:22 P1: trace each cited replay/shortage
  preview at d306c3c6a929 and HEAD including preflight guard and RollbackCleanAsync. Verify
  relevant dirty and clean cases via existing tests; report concrete coverage and any gaps.
  No session repository edits. If still vulnerable report separately.
- 50.1 ExternalReview/brewbot-review-b8bf5871f224.md:5 P2: validate HasPendingChanges at
  b8bf5871f224 and HEAD. RED first: AutoDetectChangesEnabled=false, attach unrelated AppUser,
  mutate CLR property without prior detection, valid Account replay. Use real EF tracker,
  EfUnitOfWork and PRODUCTION EfUnitOfWorkSession.HasPendingChanges via delegating observed
  session (do not duplicate predicate). Assert dirty rejected with expected guard, zero flush
  and commit, one rollback, tracker edit preserved, subsequent Save/Begin rejected even after
  re-enable. Clean disabled tracker must still replay and remain usable. Preserve setting.
  Only if reproduced explicitly DetectChanges when disabled before HasChanges in EF session.
  No extra normal scans, no tracker clearing, no changes to other transaction semantics.

## Only allowed edits
- server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReplayUnitOfWorkNonPoisoningTests.cs
- docs/superpowers/reports/2026-12-28-replay-tracker-antigravity.md with separate verdicts,
  evidence, commands, files, CPU/concurrency, timings, totals, cleanup and limitations.

## Gates from root; unique retry dirs
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/replay50/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/replay50/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests|FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~EfUnitOfWorkTests'
Full offline Application and Infrastructure; style at pre-commit only. Retain evidence.
Stop commands and writes. Publish RESULT including result.report_path equal to top-level absolute
report_path, lowercase completed, message, Boolean tests_final and commands_stopped. Release and
remove own writer.lock in finally; scripted wait.
