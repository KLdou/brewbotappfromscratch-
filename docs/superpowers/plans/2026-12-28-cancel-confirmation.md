# P2-CANCEL-1-2 — bind new cancellations to reviewed consequences

Antigravity/file, primary checkout feat/application 938ed5a. Codex owns review, register, commit
and disjoint notes .artifacts/next-review-expiry/. No staging, commit, push, schema or live DB.
Read AGENTS, file protocol, docs/agent-rules/{handoff,architecture,csharp,database,test-first,
verification,review-and-cleanup}.md. Context7 first for dependency docs per AGENTS.

## Decision and validation
User decision 2026-12-28: enforce confirmation in Application + repository like usage. Reject NEW
cancellations without trusted confirmation of displayed consequences. Preserve historical retries.
Verify review 997868254e11 #2 against reviewed SHA and HEAD, BRE-18 in
docs/superpowers/specs/2026-12-14-brew-session-fermentation-packaging-completion-design.md:14,52-56,
tool card and existing usage confirmation. Boolean and version alone cannot establish consent.
Before production edits capture behavioral RED with existing API: direct true on otherwise valid
active session succeeds without proof; preview, change reservation remaining without changing
session version, then confirm. No compile-only RED. Distinguish possible stale tracked state from
proven behavior. No #1.1, #1.6, other commands, speculative migrations or adapter work.

## Contract
- Add trailing nullable ConfirmedPreviewHash default null to CancelBrewSessionCommand and prepared;
  Application rejects malformed (not canonical 64 lower hex) or preview + hash as InvalidRequest.
  Preserve null hash path for old committed replay only; never authorize a new write with it.
  Preserve original request hash byte-for-byte when absent. Version new request hash with supplied
  digest. Replay first after normal auth & header checks, before requiring live proof; preserve
  key conflict precedence and old audit reader. No fresh mutation for invalid or missing proof.
- Read-only preview returns existing consequences plus optional cancellation preview metadata
  (PreviewHash, IssuedAtUtc, ExpiresAtUtc), no operation or audit writes. Use stable canonical
  encoding like usage with domain separation, UTC micros, explicit nulls, counts, stable ordering.
  Bind owner, session/plan IDs, versions/status, normalized reason, notes, explicit cancelledAt
  (absence stable), times and all material displayed facts: nonvoid current usage IDs/revisions,
  amounts and stock facts; active reservation IDs, versions, quantities, units; open equipment
  uses and warnings. Preview and commit use different keys: bind commit key in trusted context,
  not preview key in digest. Never hash changing clock defaults as if explicit inputs.
- Add dedicated scoped IBrewSessionCancellationConfirmationContext with unavailable fallback
  and immutable confirmation like BrewSessionUsageConfirmation. No caller-supplied owner/provenance.
  After successful replay check and before mutation validate trusted owner, operation, commit key,
  session, hash, exactly one valid source (owned message or copied digest), 30 minute UTC microsecond
  lifetime and actual confirmation instant following usage. Missing/untrusted -> PermissionDenied;
  mismatch/stale/expired -> Conflict (ConfirmedPreviewHash; retain session version precedence).
  Require fresh preview on changes. Under existing idempotency/stock/plan/session lock order
  recompute from fresh facts, not stale tracked entities. Preview no tracking, preserve dirty guard.
  Persist confirmed hash/time/source on domain operation per usage; no raw callback data.
  Recheck expiry after final save before commit; rollback on expiry, no durable writes, never
  clean-rollback pending writes. Preserve actual consumption, release only reviewed reserves,
  leave equipment occupied. No new DB schema or global changes. No preview metadata in replay.
- Tests: valid preview/confirm + stored evidence + same-key replay without live context; legacy
  v1 replay unchanged; direct true, hash alone, wrong actor/key/source, expired and changed effects
  including reservation-only drift, usage revision and equipment; clean no-write negative paths,
  clock advanced during save, stale tracker. Preserve positive business assertions by supplying
  real preview/proof to fixtures; do not bypass production validation. Report any contract gaps.

## Exact allowlist (relative to each directory; use only necessary files)
- server/src/BrewBotApp.Application/BrewSessions/: Commands/BrewSessionPostBrewCommands.cs,
  Commands/BrewSessionCancelRequestHash.cs, Models/Commands/CancelBrewSessionCommand.cs,
  Models/Commands/PreparedCancelBrewSession.cs, Models/Results/CancelBrewSessionResult.cs,
  Models/Results/BrewSessionCancellationPreview.cs, BrewSessionCancellationConfirmation.cs,
  IBrewSessionCancellationConfirmationContext.cs, UnavailableBrewSessionCancellationConfirmationContext.cs.
- server/src/BrewBotApp.Infrastructure/: DependencyInjection.cs,
  Repositories/BrewSessionPostBrewWriteRepository.cs, Repositories/BrewSessionPostBrewWriteRepository.Terminal.cs,
  Repositories/BrewSessionPostBrewWriteRepository.CancellationConfirmation.cs.
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionPostBrewCommandsTests.cs;
  server/tests/BrewBotApp.Infrastructure.Tests/Repositories/: BrewSessionPostBrewWriteReplayTests.cs,
  BrewSessionPostBrewAutoRecalculationTests.cs, BrewSessionPostBrewCancellationConfirmationTests.cs;
  server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewSessionSlice7CDatabaseTests.cs
  (update callers, build only). docs/agent-tools/sessions/fermentation-packaging-completion.md.
- Report docs/superpowers/reports/2026-12-28-cancel-confirmation-antigravity.md. No plan edits.
  Include findings, changed files, exact commands, CPU/concurrency/times, counters, limits and cleanup.

## Gates from root; unique retry dirs
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/cancel12/red -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/cancel12/final -Phase final -Format -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'
Full offline Application and Infrastructure required. No GET endpoints changed or mutating DB runs.
Retain evidence. Stop writes/commands, RESULT with Boolean tests_final and commands_stopped per
verification, then scripted wait. Escalate real blockers, do not silently broaden scope.
