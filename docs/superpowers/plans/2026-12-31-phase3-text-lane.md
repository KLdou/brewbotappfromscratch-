# P3-TEXT-LANE — verified ordinary private text to read-only inventory and durable reply

Base 712a5e5. Roadmap §3; spec §§65–71. AGENTS/GEMINI + handoff, test-first, architecture,
csharp, verification, review/cleanup. Antigravity; feat/telegram-ai. Codex reserves
.artifacts/p3-text-dispatch.md. No commits, schema, persistence changes, packages,
registration, runtime switch, real provider/bot I/O or live data. New path is NOT active yet.

## Allowed files
- server/src/BrewBotApp.Infrastructure/Telegram/{TelegramPrivateSlashProcessor,
  TelegramPrivateTextPreparation,TelegramPrivateOrdinary*,TelegramOrdinary*,TelegramSlashExecutor,
  TelegramBoundTextValidation}.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Telegram/Telegram*Ordinary*Tests.cs
- docs/superpowers/reports/2026-12-31-phase3-text-lane-antigravity.md

## Contract
- [ ] RED then share (extract, don't duplicate) the existing validated private claim,
  bind and append sequence used by TelegramPrivateSlashProcessor. Keep slash constructors,
  scope lifetimes, validations and behavior intact. Internal TelegramPrivateOrdinaryTextProcessor
  accepts IServiceScopeFactory and explicit immutable trusted positive budgets
  (per-turn model steps, tool calls, tokens, per-user daily tokens); no service locator outside
  this composition boundary. TryProcessAndStageAsync(botKey,inboxId,leaseDuration,inventoryGroupEnabled,ct)
  returns true only after affirmative staging/completion. DuplicateUpdate goes straight
  to existing ITelegramSlashReplyStagingStore.TryCompleteDuplicateAsync in isolated scope,
  no model/tool. Only Inserted/SameInbox valid for ordinary processing. No send.
- [ ] Before spending, in fresh scope use ITelegramInboxBoundReader, validate nonempty
  receipt, message CorrelationId == fence.InboxId, verified owner match, positive message,
  sender and chat IDs, sender == private chat, no contradictory verified bot key, valid
  nonblank Telegram private text, never TrimStart().StartsWith('/'). Reject before paid
  work if not eligible. No transport DTO or chat IDs exposed to models. Use separate
  execution scope, initialize TelegramSlashReadActorContext exactly once with the trusted
  owner before resolving adapters. Use actual 7-arg InventoryTextTurnHandler (no fallback
  to a non-metered handler) with real TelegramInventoryTokenMeter backed by isolated scoped
  IAiQuotaReservationStore, both model interfaces via DI, real binder and adapter ports.
  Envelope TextMessage with exact untrimmed text, trusted owner, allowed/active after
  verified bind, same correlation. No trusted selection yet. Both read groups enabled
  when inventoryGroupEnabled, WritesEnabled=false, null mutation key, no write dispatch.
- [ ] Only stage after fresh re-read with same receipt and exact original verified values
  (including text, Telegram message, sender/chat, trusted owner and correlation) and a
  matching result correlation. Never hold a transaction over model calls. Reuse generic
  private text checks in existing staging store, unchanged. Return false on invalid/stale
  state, auth failure, unknown result, impossible mutation or mismatches. No retries.
  Pass cancellation throughout and observe after awaited reads/model and before staging.
  Do not log text/IDs, do not swallow exceptions or report success on ambiguous commit.
- [ ] Success TextReply -> safe bounded plain text only. Reject malformed UTF-16/NUL
  and avoid bidi controls; use existing TelegramPlainTextSendRequest validation and
  normalizer. Fixed Russian fallback for blank, invalid or oversized output; no leaking
  traces/errors. Deterministic concise Russian replies for ModelFailed, TokenBudgetExhausted,
  IterationLimitExceeded, ProposalRejected, ClarificationRequired and ApplicationFailed.
  Do not claim actions or speculate about quota vs per-turn budget. No model retry.
- [ ] Offline behavioral tests use real processor and handler + fake scoped stores,
  models and recording application boundary. Include happy discovery -> inventory read
  -> final text -> staging, budget propagation and usage settlement; no write schema nor
  mutation even if proposed; isolation/order, stale bind or source, duplicate, same inbox,
  whitespace-prefixed slash, changed permissions, refusal to stage, cancellation, malformed
  and oversized output, quota exhausted before first step, provider outage, no secrets
  in errors. No database, network or provider calls. Preserve all existing slash behavior.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3textlane/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~OrdinaryText' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3textlane/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Report commands, RED, elapsed, CPU, TRX, limitations and tests_final. Retain evidence.
  Stop all writes and commands before RESULT; scripted wait.
