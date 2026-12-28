# P2-RECALC-SCOPE-30 — next command after a post-flush refusal

Antigravity/file, primary feat/application f36d879. Codex owns register, acceptance and commits.
No staging, commits, production edits, schema or live DB. Read AGENTS, protocol and applicable
docs/agent-rules (handoff, architecture, csharp, database, test-first, verification, review and
cleanup). Context7 first for dependency docs per AGENTS. Validate only #30.2:
ExternalReview/brewbot-review-9c6e117ab6d2.md:13 at reviewed SHA and HEAD. No P3.

## Acceptance
- Trace ChangeSelection, Revise, Correct and ChangeBoilStep through ApplyAfterDomainFlushAsync
  to actual EfUnitOfWork rollback and guards. Check existing caller guarantees. Distinguish
  intentional protection from a bug or partial persistence. No host automation in this slice.
- Tests first: probe a valid subsequent independent command in the same scope after a normal
  InvalidData refusal following domain flush. Record red evidence against the reuse hypothesis
  (exact guard, not bad input or disposed fixture), then retain correct characterization.
  Preserve original domain error, rollback and durable assertions. Verify subsequent write
  rejected before mutation, and a real successful command/commit in a fresh unit/context
  from equivalent durable baseline (not mutated tracked state). Cover both repository families,
  reuse existing four failure cases and helpers where practical. No mock of EfUnitOfWork.
  Report simulated vs real DI/DB limits. If an actual unsafe write occurs stop and report.
- Clarify docs/architecture/2026-10-08-unit-of-work.md: command host owns a fresh scope for
  each independent write/tool invocation, even after expected post-flush refusal. Dispose old
  scope and resolve dependencies anew. Distinguish clean no-write exits; never reset poisoned
  UoW, promise automatic retries or imply an existing host. No weakened rollback rules.

## Only allowed edits
- Above architecture doc and server/tests/BrewBotApp.Infrastructure.Tests/Repositories/
  BrewMeasurementWriteAutoRecalculationTests.cs and BrewSessionBoilStepAutoRecalculationTests.cs.
- docs/superpowers/reports/2026-12-28-recalculation-scope-antigravity.md with validation, files,
  evidence, exact commands, CPU/concurrency, timings, totals, cleanup and limits. No plan edits.

## Gates from root; unique retry dirs
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/scope30/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWriteAutoRecalculationTests|FullyQualifiedName~BrewSessionBoilStepAutoRecalculationTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/scope30/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWriteAutoRecalculationTests|FullyQualifiedName~BrewSessionBoilStepAutoRecalculationTests|FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'
Full offline Application and Infrastructure. Style at Codex pre-commit only. Retain evidence.
Stop writes and commands; publish RESULT per protocol (lowercase completed, message, Boolean
tests_final and commands_stopped). Close and remove own writer.lock in finally; scripted wait.
