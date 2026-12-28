# P2-LOCK-BOUNDARIES-63 — validate actual lock contract
Antigravity/file feat/application 54c1757. Follow AGENTS, handoff, test-first, architecture,
database, csharp, verification and review rules. No live DB, settings, migrations,
staging, commits or P3. Codex owns register.
## Independently validate each claim from ExternalReview/brewbotapp_feat_application.md
- 6.3 SEC-03 :57. Database uq_domain_operation_idempotency is (user_id,idempotency_key)
  across domains, so do NOT split or change current key namespace/encoding. Preserve
  valid keys byte for byte; document why shared at helper. Null context already guarded.
  RED on actual InventoryWriteLocks entrypoints using existing offline fixture for
  empty owner (both), null/empty/whitespace idempotency key, no open or SQL, valid
  input continues to current transaction guard. Add targeted fail-fast validation
  consistent with other helpers, validate before hashing. Verify current cross-domain
  ordering, e.g. idempotency before stock before plan, account before equipment.
  Report concrete reverse path if found; do not redesign locks on speculation.
- 6.15 PLAN-04 :182. Audit only: compare actual direct SQL with UoW lifecycle, current
  AdvisoryTransactionLock, existing same-context tests, repository transaction ownership
  and architecture contracts. Distinguish direct SQL vs reachable gate/poison bypass.
  If real gap found, report exact path and separate proposal; no UoW rewrite.
## Scope
server/src/BrewBotApp.Infrastructure/Repositories/InventoryWriteLocks.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/AdvisoryTransactionLockTests.cs
and docs/superpowers/reports/2026-12-28-lock-input-boundaries-antigravity.md with
separate verdicts, evidence, commands, CPU, timings, totals, cleanup, gaps.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/lock63/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/lock63/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests|FullyQualifiedName~WriteLockTests|FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
