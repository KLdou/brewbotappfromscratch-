# P2-ASSOCIATION-31 — v2 standalone transaction replay (31.2 P2)
Antigravity/file, primary checkout feat/application b6a9dc0. Codex owns acceptance, register,
commit and disjoint .artifacts/next-review-cancellation/. Read AGENTS.md, file protocol,
docs/agent-rules/{handoff,architecture,csharp,database,test-first,verification,review-and-cleanup}.md.
Context7 first if library docs needed. Only 31.2, no staging, commit, DB, push or unrelated edits.

## Check the observation, not just its priority
Compare 01b8c0bf807d with HEAD, prepared command/hash, writer and
docs/agent-tools/sessions/usage-and-analysis.md (brew_session_associate_transaction).
Helpers returns parsed result after clean rollback, v2 parser validates package, amount bounds
and internal consistency but receives neither requested transaction ID nor amount.
Independently mutate ONE nonempty inventoryTransactionId A to B, or usage.amount 60 to 59
within remaining allocation on a valid v2 audit with original key/hash/command. Prove both
behavioral RED before changes, reject unsupported claims with evidence. No weakening assertions.

## Only edits
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageWriteReplayTests.cs:
  concise parameterized repository regressions; assert InvalidData/IdempotencyKey, clean rollback,
  no saves, writes, stock or version changes. Reuse existing positive coverage, original allocation
  despite later changes, legacy v1 null preview, hash conflict, other commands unchanged.
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs:
  only AssociateStandaloneTransactionAsync. Bind successful v2 replay preview.InventoryTransactionId
  and usage.Amount to prepared values before returning. No current-state reads, no duplicate rollback,
  no v1 preview requirement, no writer/schema, hash or shared parser changes.
- docs/agent-tools/sessions/usage-and-analysis.md: sync v2 consistency checks.
- docs/superpowers/reports/2026-12-28-association-31-antigravity.md: evidence, paths, commands,
  exits, CPU/concurrency/times, counters, scope limits, cleanup. Retain runner evidence until review.

## Gates (unique retry dirs; no GET endpoint changes)
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/association31/red -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageWriteReplayTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/association31/final -Phase final -Format -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageWriteReplayTests'
Full offline Application + Infrastructure. Stop all writes and commands, RESULT commands_stopped
and Boolean tests_final per verification then scripted wait.
