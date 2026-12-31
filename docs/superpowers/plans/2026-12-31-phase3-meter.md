# P3-METER — enforce daily token allowance on actual model calls

Base 1e8850e; build on IAiQuotaReservationStore. Roadmap §3 quotas; f433acc discovery. Follow
AGENTS/GEMINI, handoff/test-first/architecture/csharp/verification/review-and-cleanup.
Antigravity, feat/telegram-ai. Codex reserves .artifacts/p3-text-lane.md. No provider,
host activation, new packages, DB/schema/fixture/config changes, external calls or commits.

## Allowlist
- server/src/BrewBotApp.Application/Communication/Turns/{InventoryTextTurnHandler,
  IInventoryTokenMeter,InventoryToken*,InventoryMetered*}.cs
- server/src/BrewBotApp.Infrastructure/Telegram/TelegramInventoryTokenMeter.cs
- server/tests/BrewBotApp.Application.Tests/Communication/Turns/InventoryMetered*Tests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramInventoryTokenMeterTests.cs
- docs/superpowers/reports/2026-12-31-phase3-meter-antigravity.md

## Contract
- [ ] Preserve existing 5/6 argument offline modes. New explicit 7th dependency
  IInventoryTokenMeter (non-null) only with dynamic discovery. No global registration,
  no identity, ledger id or daily policy in model payloads. One shared admission and
  settlement path around BOTH discovery and each concrete step; keep token arithmetic
  and usage validity in one place. Avoid growing a second tool loop. Application owns a
  typed meter port and immutable admission (denied or attempt ID + grant); Infrastructure
  implements via IAiQuotaReservationStore on a clean independent scoped store per operation (not
  the business context), trusted positive daily limit injected in composition. New
  nonempty internal attempt GUID per model call, same trusted owner and correlation across
  the turn, Tokens only. ReserveAsync must explicitly validate Granted, IsGranted,
  day and exact bounds; only DeniedExhausted is exhaustion. Only successful Settled
  or AlreadySettled with matching amount and reservation day permit consuming the step.
  Keep day on admission for verification, internal only (no UTC re-evaluation on settle). No model for a failed or ambiguous grant.
- [ ] Existing authentication, owner/permission/selection checks, input, slash bypass,
  step limit and remaining budget come FIRST. Immediately before a paid model call,
  reserve at most the remaining per-turn budget. No daily capacity -> TokenBudgetExhausted
  without model step increment, tool or retry. Invalid grant (id, amount, >requested),
  conflict, unavailable store or other failure -> ModelFailed, not a quota denial.
  Pass actual grant to the model as RemainingTokenBudget; no time-of-check bypass.
- [ ] On valid returned actual or estimated usage settle full long input+output before
  using any content, including malformed selection/proposal and overrun. Compare
  overspend against actual grant, not original remaining. Keep existing outcome and
  proposal traces for invalid/overbudget calls; do not use the reply or dispatch on
  settlement failure (ModelFailed, usage still recorded). Exact grant may yield text or
  a valid tool call. Re-reserve before any next model call, no caching, no free retry.
  Provider failure, null/missing/invalid usage or cancellation with uncertain cost leaves
  entire reservation outstanding (never refund speculatively). Propagate cancellation
  even during reserve/settle; check after an awaited grant before invoking a model. A late cancellation must never dispatch a proposal.
  No surrounding transaction across calls; preserve committed results.
- [ ] Behavioral RED first. Scripted tests via the real handler: both stages, exhausted
  before discovery and before concrete call, capped grants (remaining 20 grant 5, usage
  6 rejects even valid receipt without adapter, settle 6), mixed actual/estimated, huge
  usage, malformed replies, exact-last-token success, failed/invalid grants and failed
  settlement, exception/cancellation, no paid work on invalid auth or slash, no retry,
  two actors and multiple turns. Verify Infra port via fake store, scope isolation,
  trusted args, fresh attempt IDs and outcome mapping. No live I/O.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3meter/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryMetered' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3meter/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication'
- [ ] Report exact commands, RED, elapsed, CPU, TRX, limitations, cleanup, tests_final boolean.
  All commands and writes stopped before RESULT; scripted wait.
