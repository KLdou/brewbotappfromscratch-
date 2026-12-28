# P2-ARCHIVE-FILL-1-6 — serialize equipment archive and session fills

Antigravity/file, primary feat/application fb32895. Codex owns review, register, commits and
disjoint notes .artifacts/next-review-rollback/. No staging, commits, schema, live DB or pushes.
Read AGENTS, protocol and docs/agent-rules/{handoff,architecture,csharp,database,test-first,
verification,review-and-cleanup}.md. Context7 first for dependency docs per AGENTS.

## Scope and proof
Validate only ExternalReview/brewbot-review-997868254e11.md:66 against that SHA, HEAD,
docs/agent-tools/equipment/commands.md:167 and 7C. Archive may leave active uses open but
must report them. Verify that no existing transaction/row lock serializes these reads.
Reproduce behavioral RED before edits: capture actual advisory SQL parameters in offline
repository tests (existing SuppressLockInterceptor seam), compare owner equipment key with
EquipmentWriteLocks and order relative to session lock. Exercise both direct transfer to target
and stage transition with fill. Do not rely on textual source assertions or timing sleeps.

If confirmed, use existing transaction-scoped OwnerEquipment after idempotency replay check
and BEFORE OwnerSession (see BrewMeasurementWriteRepository), only for new commands with
a target including transfers and transitions. Ensure active target and occupancy reads are
fresh under lock. Preserve replay without additional owner locks, release of previously archived
equipment, non-fill paths and stock/plan order. No unrelated changes. Update 7C lock order.
Test both serial outcomes: archive first rejects new fill; fill first archive reports open use.
Add deterministic two-scope barrier PostgreSQL coverage for both entrance paths and orders
using existing isolated fixtures (build only; no DB authorization). Bound waits and release
barriers on failure. Explicitly distinguish offline evidence from unrun live coverage.

## Allowed files
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.cs
  (optional equipment flag for shared helper; no unrelated caller changes).
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewWriteReplayTests.cs
  and EquipmentWriteReplayTests.cs; server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/
  BrewSessionSlice7CDatabaseTests.cs.
- docs/superpowers/specs/2026-12-14-brew-session-fermentation-packaging-completion-design.md
  (lock order only); docs/agent-tools/sessions/fermentation-packaging-completion.md if applicable.
- docs/superpowers/reports/2026-12-28-archive-fill-antigravity.md: evidence, files, commands,
  CPU/concurrency, times, totals, limitations, cleanup. No plan edits.

## Gates from root; unique retry dirs
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/archive16/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~EquipmentWriteReplay'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/archive16/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~EquipmentWriteReplay'
Full offline Application and Infrastructure. Style now runs at Codex pre-commit ONLY (a254ea7).
Retain evidence. Stop writes/commands, RESULT with Boolean tests_final and commands_stopped
per verification, then scripted wait. Escalate blockers rather than expanding scope.
