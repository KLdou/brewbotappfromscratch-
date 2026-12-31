# P3-RECEIPT-BRIDGE — separate proposal, durable execution and reply staging

Base 7388fdb. Roadmap §3 no duplicate inventory receipt. See 2026-12-30-phase3-receipt-recovery
and 2026-12-31-phase3-receipt-journal. AGENTS/GEMINI + handoff/test-first/architecture/
csharp/verification/review-and-cleanup. Antigravity on feat/telegram-ai, no commits.
Application + offline tests only. No changes to persistence, DI, current runtime, production
settings or client tool schema. No network, DB or secrets. User authorized parallel Codex work. Sol owns only ignored .artifacts/p3-intent-sol/ for isolated intent guard development. Codex reserves .artifacts/p3-receipt-telegram.md for disjoint planning. Do not touch these paths.

## Allowlist
- server/src/BrewBotApp.Application/Communication/{Turns/InventoryTextTurn{Handler,Result},
  Recovery/{InventoryReceiptRecoveryCoordinator,InventoryReceiptRecoveryContracts,
  InventoryReceiptExecution*,IInventoryReceiptExecution*}}.cs
- server/tests/BrewBotApp.Application.Tests/Communication/{Recovery/InventoryReceipt*,
  Turns/InventoryReceipt*,Turns/InventoryTextTurn*}Tests.cs, Recovery/InMemoryInventoryReceiptRecoveryStore.cs
  (only extend test controls; never weaken prior assertions).
- docs/superpowers/reports/2026-12-31-phase3-receipt-bridge-antigravity.md

## Contract
- [ ] Add explicit server-only InventoryTextTurnHandler.ProposeAsync(envelope, controls, ct)
  returning InventoryTextTurnResult. Preserve HandleAsync, constructors, controls, existing
  enum numeric values and IInventoryTextTurnHandler. Share code, not a second turn loop.
  This path NEVER calls RecordReceiptAsync or any mutation. Preserve all actor, context,
  policy (including WritesEnabled, CanMutateDomain and usable server key), binder,
  canonical matching, budget, metering and rejection guards. Nonmutating queries and
  text behave as today. On otherwise valid bound receipt proposal stop BEFORE dispatch,
  append InventoryTurnOutcome.ReceiptProposed, expose exact typed InventoryReceiptArguments
  via new nullable init-only ProposedReceipt on result (no key/actor included). Never
  report commit, fabricate a model reply or count/trace the write as dispatched. Keep
  successful proposal trace and prior read dispatches. No model follow-up.
- [ ] Add a distinct public InventoryReceiptExecutionCoordinator(actorContext, store,
  toolAdapter) with ExecuteForOutboxAsync(InventoryReceiptPrepareRequest, ct) and
  RecoverForOutboxAsync(InventoryReceiptRecoveryRequest, ct) returning
  InventoryReceiptRecoveryResult. Share preparation/lookup/authorization/claim/execution/
  fencing/persistence logic with InventoryReceiptRecoveryCoordinator; no dummy delivery
  adapter, no flag supplied by model, no duplicate state machine. Preserve all old API
  signatures and semantics for immediate delivery. Execution-only coordinator has no
  delivery dependency: never claim/save delivery, send, or mark Delivered. On persisted
  successful execution with Pending delivery return NEW appended outcome ReadyForOutbox
  with winning EntryId, CorrelationId, typed Receipt, accurate ExecutedInThisCall, both
  delivery booleans false. Include exact winning arguments via nullable init-only
  PreparedArguments on result for this outcome only (needed for deterministic echo).
  Delivered -> Completed with DeliveryAlreadyCompleted=true, no new work. Other delivery
  states fail closed (no ready result). Preserve typed errors; unknown commit, busy,
  conflict, stale fencing, persistence errors, cancellation and invalid identities
  must never be represented as ready or delivered.
- [ ] Confirm winner matches requested owner/route/message before execution; update alias
  may legitimately differ. Ensure a claim/save cannot silently substitute different
  entry/identity/arguments/key/correlation or invalid persisted state. Recheck access
  before command and disclosure; no result on mismatch. Only explicit recovery retries
  unknown/expired execution with original key. Only NotFound indicates no prior intent.
  No network delivery or new domain writes beyond the existing adapter port.

## Verification
- [ ] Real behavioral RED (compile scaffold if needed). Tests real binder and metered
  model doubles: proposal exact fields, no writes, dispatch count/order, auth, budget,
  wrong canonical, read-only denial, ordinary reads and old commit path unchanged.
  Coordinator tests include passing proposal -> saved success -> replay after missed
  staging without model or second command, duplicate proposals with different arguments,
  unknown commit recovery in new scope, failed persistence, terminal failure, stale claim,
  owner/route/message mismatch, invalid returned snapshot, delivered or in-flight entry.
  Assert no delivery events/claims and no receipt on failures.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3bridge/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryReceipt' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3bridge/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication'
- [ ] Retain logs; report commands, RED, elapsed, CPU, TRX, limitations and tests_final.
  Stop all commands and writes before RESULT; scripted wait.

## Codex C1 — distinguish absent intent from a lost or inconsistent journal snapshot

Keep original scope. Only change Recovery/InventoryReceiptRecoveryCoordinator.cs and
Recovery/InventoryReceiptExecutionCoordinatorTests.cs in their respective projects and add
docs/superpowers/reports/2026-12-31-phase3-receipt-bridge-c1-antigravity.md. No other edits.
- [ ] At L332 claim NotFound after successful prepare/lookup still maps to NotFound. For
  both outbox APIs this must be ResultPersistenceFailed, never re-enter a fresh model turn.
  Only the initial lookup miss means NotFound. Preserve immediate delivery API behavior.
- [ ] At L1096-1101 Prepared/Executing/Unknown containing CommandError pass validation
  and can currently dispatch; Failed without a typed error is accepted. Enforce error shape.
  At L590 an Updated failure with null or substituted error snapshot is reported persisted.
  Require matching failure record/error. Require strictly advancing Version on successful
  execution claim vs loaded winner, and updated execution success/failure vs claimed record
  (tokens are separate and opaque). No result disclosure on inconsistent snapshots. Preserve
  access-denial precedence, legitimate replays and stale claim behavior.
- [ ] Regression RED against current code: both claim misses after prior intent, malformed
  error/state, missing or changed failed save, non-advancing claim and success/failure save.
  No command for invalid claim and no ready/delivered outcome for bad snapshots.
- [ ] Same baseline/final gates as plan with .artifacts/p3bridgec1/red and /final. Retain logs,
  report tests_final evidence, stop all writes/commands before RESULT. Scripted wait.
