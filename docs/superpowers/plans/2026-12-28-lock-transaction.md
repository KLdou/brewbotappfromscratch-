# P2-LOCK-TRANSACTION-6 — transaction-bound advisory locks

Antigravity/file on primary feat/application c68daa1. Codex owns acceptance, register and commit.
AGENTS and applicable handoff, architecture, test-first, csharp, database, verification and review
rules. Context7 first for dependency docs. No stage, commit, schema, live DB or P3.

## Validate first
ExternalReview/brewbotapp_feat_application.md:45 SEC-02 dated 2026-12-12, no invented SHA.
Check history, production DI and call paths for all cited helpers plus BrewSessionWriteLocks.
Distinguish an actually reachable production autocommit call from a missing defensive invariant.
Do not claim a demonstrated race or double spend without evidence. Verify EF session begins on
same scoped context. Document any mismatch. No SEC-03, lock order or key changes.

## Scope
- RED offline against all advisory acquisition methods: valid inputs without an EF transaction
  must fail before command execution/open (not just a fake provider error). Positive with active
  EF transaction on same context must execute same parameterized SQL, keys, cancellation token
  and leave ownership with caller. Include a transaction on another context not sufficient.
- If gap verified, centralize the precondition in one internal helper in Infrastructure/Repositories
  (AdvisoryTransactionLock.cs) used by all seven *WriteLocks.cs at the SQL boundary. Require
  Database.CurrentTransaction on the issuing context. No implicit begin/commit, key migration,
  provider switches, test exemptions, DI/API redesign or extra round trips. Keep input validation.
- Allowed tests: server/tests/BrewBotApp.Infrastructure.Tests/Repositories/AdvisoryTransactionLockTests.cs,
  shared offline transaction fixture and necessary adaptations to existing fake EF lock fixtures
  in that test project only. Many currently suppress SQL without an EF transaction. Model a real
  EF CurrentTransaction via test DbTransaction on dummy connection (UseTransaction or equivalent);
  avoid weakening assertions or hiding missing Begin calls. Preserve existing lock evidence,
  counts, disposal and negative paths. Minimize churn; no unrelated rewrites.
- Report docs/superpowers/reports/2026-12-28-lock-transaction-antigravity.md with verdict, trace,
  changes, exact commands, timings, CPU, totals, cleanup and offline limits. No plan edits.

## Gates; unique retry dirs, retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/lock6/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/lock6/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests|FullyQualifiedName~WriteLockTests|FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
