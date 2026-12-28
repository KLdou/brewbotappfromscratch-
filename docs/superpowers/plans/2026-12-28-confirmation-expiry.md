# P2-CONFIRM-EXPIRY-35-56 — enforce expiry after final flush

Antigravity/file, primary checkout feat/application e3c4a45. Codex owns review, register, commit
and disjoint notes .artifacts/next-review-archive/. No staging, commit, push, schema or live DB.
Read AGENTS, file protocol, docs/agent-rules/{handoff,architecture,csharp,database,test-first,
verification,review-and-cleanup}.md. Context7 first for dependency docs per AGENTS.

## Validate first
Check ExternalReview/brewbot-review-24c5858c6159.md:15 (#35.2 record) and
brewbot-review-dd01b5d503dc.md:13 (#56.2 corrections) against those SHAs and HEAD.
Verify the same risk in cancellation added at e3c4a45. Distinguish the unrelated test snapshot
gap #56.4 (deferred). Do not change behavior on a false finding.
Reproduce behavioral RED on existing APIs before production edits: advance a deterministic clock
to expiry only inside the implicit final flush in real EfUnitOfWork with test session, showing
provider commit incorrectly reached despite caller expiry check. Not a compilation RED.

## Contract
- Keep current prechecks. Add a narrow guarded commit to IUnitOfWorkTransaction, e.g.
  TryCommitBeforeAsync(expiresAtUtc, timeProvider, cancellationToken) returning false on expiry.
  Override on EF handle; no production fallback that just checks before ordinary CommitAsync.
  Lightweight doubles with no implicit flush may check synchronously before commit.
- In EF check now < expiry after final awaited SaveCoreAsync and immediately before provider
  dispatch, no intervening async work. Expiry is a known abort: rollback once, no provider
  commit or unknown outcome, follow existing disposal/poison rules. Preserve failure handling,
  cancellation, reentry protections, timeouts, plain CommitAsync, and post-dispatch semantics.
- Use in confirmed usage record and all correction paths (including void/swap), and confirmed
  cancellation. Preserve exact existing conflict mapping, retries and unconfirmed paths.
  No global skipping flush, clock changes, unrelated migrations or public command changes.
- Test EF final-flush equality and beyond, just before success, provider and rollback counts,
  handle/scope state. Verify callers actually use guarded boundary and map false to conflict
  (record, corrections and cancellation); retain ordinary successes and prior expiry tests.

## Write scope only
- server/src/BrewBotApp.Application/Persistence/IUnitOfWorkTransaction.cs
- server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs and Repositories/
  BrewSessionUsageWriteRepository.CorrectionImpact.cs, BrewSessionPostBrewWriteRepository.Terminal.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs and Repositories/
  BrewSessionUsage{RecordImpact,CorrectionImpact,AutoRecalculation}Tests.cs,
  BrewSessionPostBrewCancellationConfirmationTests.cs
- docs/superpowers/reports/2026-12-28-confirmation-expiry-antigravity.md with per-finding evidence,
  files, commands, CPU/concurrency, times, totals, limits and cleanup. No plan edits.

## Gates from root; unique retry dirs
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/expiry3556/red -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~BrewSessionUsage|FullyQualifiedName~BrewSessionPostBrew'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/expiry3556/final -Phase final -Format -FocusedProject infra -FocusedFilter 'FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~BrewSessionUsage|FullyQualifiedName~BrewSessionPostBrew'
Full offline Application and Infrastructure required. Retain evidence. Stop writes/commands,
RESULT with Boolean tests_final and commands_stopped per verification, then scripted wait.
Escalate real blockers; do not silently broaden scope.
