# P3-RECEIPT-RECOVERY — offline prepared action and delivery replay

See 2026-12-30-phase3-delivery-recovery.md. Build a provider-independent offline
proof of the receipt boundary, not a live inbox, storage schema, real sender or DI.
Paths: server/src/BrewBotApp.Application/Communication/Recovery/ for contracts and
coordinator; server/tests/BrewBotApp.Application.Tests/Communication/Recovery/ for
in-memory atomic fake store, recording delivery and InventoryReceiptRecoveryTests.
No edits to existing handler, DI, database, other modules or providers. Report
docs/superpowers/reports/2026-12-30-phase3-receipt-recovery-antigravity.md.

Design: call coordinator at the already bound receipt boundary, NOT after the current
handler has executed a write. Offline test composition may wrap IInventoryToolAdapter
to send typed receipts to coordinator. Use existing typed arguments and results; no raw
updates, plaintext transcript, model, new persistence implementation or production writes.
Hold no shared database transaction across calls. Do not inject IServiceProvider.

- Trusted identity: owner, bot, chat, thread, UpdateId and Telegram MessageId plus
  stable correlation. Require allowed active verified actor matching current
  IApplicationActorContext and mutation rights before preparation or command.
  Verify current route/owner/access before exposing results and delivery; never
  route to caller-supplied replacement address. No persisted authorization.
- Use typed journal port with atomic prepare-or-get: dedupe by (bot, update) and
  (bot, chat, message). Same message on second update aliases original entry.
  Fail closed on route/owner mismatch or conflicting keys. Winner fixes exact immutable
  arguments, correlation, server idempotency key before any invocation. Only the
  trusted winner key is valid; an existing prepared action is never rewritten.
  Caller supplies a unique server key per new message. Do not derive from text.
- Explicit recovery by identity without new proposal or model. Conditional claim
  with fencing token for execution, then separate claim for delivery; allow explicit
  expired-claim takeover in test store. Stale completion must not overwrite current
  result. Return busy on overlap; no blind retries. Always use IInventoryToolAdapter
  in current fresh scope to execute winning arguments/key. CommitOutcomeUnknownException
  must surface as unknown with no success or delivery; only a later explicit recovery
  in fresh scope retries the SAME key. Typed failure is not success, no key rotation.
- Save result before delivery. Send typed committed receipt only to trusted route
  via separate port. A failed delivery leaves retryable result; subsequent delivery
  never calls model/command. Completed delivery not resent on duplicate. Do not
  promise exactly-once network delivery. Avoid leaking exception bodies or keys.
- Prove ordering and identity using recording doubles. Tests: initial success and
  duplicate; second update same message, new message same text, same update different
  bot; ambiguous alias collision; concurrent workers with different proposals (barrier,
  not sleeps), stale token after takeover; unknown commit and rollback in separate
  scopes (one actual simulated transaction, original ID, WasReplayed true vs false);
  failure after domain commit before save; delivery failure then fresh retry; conflict;
  access revoked, owner or chat changed; pre-cancel. Assert actual port calls, arguments,
  key, operation and route, no changes on denial. In-memory evidence is not PG proof.
- Keep design compact; test fakes only under tests. No live registration. Standard
  handoff/test-first/architecture/csharp/verification/review-and-cleanup; behavioral RED
  scripts/run-task-gates.ps1 -OutDir .artifacts/p3recovery/red -Phase baseline -SkipFull
  -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryReceiptRecoveryTests'.
  Full final Release same focus under .artifacts/p3recovery/final. Report tests_final
  proof, exits/durations/TRX, limitations and cleanup; stop writes/commands before
  RESULT, use result.outcome and result.message then scripted Gemini wait.

Prior acceptance 9931c29: 29 focused, 1592 app and 3753 infra passed. Verified
red-behavioral and final; p3context transient output removed; durable report retained.

## Correction 1 — fail closed across the journal and transport boundary

Use original scope and same gates under .artifacts/p3recoveryc1. First demonstrate
real RED on non-Updated delivery save, unsafe failure body and duplicate unknown.

- SaveDeliverySucceededAsync NotFound or InvalidState currently reports Completed.
  Require Updated on ALL journal saves. Keep stale fencing distinct. Other rejected
  saves => ResultPersistenceFailed with no receipt or success. Preserve indeterminate
  commit semantics on unknown. Do not pretend failed delivery is durably recorded.
  Require a valid positive claim token and the correct non-null claimed entry
  (entry ID, owner and route) before any side effect. No fallback to unclaimed entry.
- DeliveryAttempt.FailureCode is arbitrary. Do not persist it verbatim even trimmed;
  use safe fixed code or enum. Test it contains a fake token and arbitrary message.
  Reject noncanonical whitespace-padded routes rather than silently merging distinct
  scopes. Test bot, chat, thread variants including on recovery.
- Unknown commit may be retried ONLY by explicit RecoverAsync in fresh scope. Duplicate
  ExecutePreparedAsync must not retry an unknown action; enforce atomically with
  claim in store including races. Same for lost execution lease after possible commit.
  Test duplicate with new proposal/key before explicit recovery: no additional calls.
  Keep successful duplicate and safe delivery retry semantics. Test both unknown paths.
- Add focused negative tests for rejected transitions and malformed claims, verify
  no disclosure/false success. No DB. Continue scripted Gemini wait after RESULT.
