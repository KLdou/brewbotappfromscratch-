# P3-INVENTORY-TURN — offline Telegram text pilot

Accepted 473fcc3 and 86ffae2. 36 focused, 1469 app, 3753 infra green. Codex verified
the raw Unicode RED and final evidence; temporary p3binding and p3bindingc1 removed.
See 2026-12-30-phase3-text-pilot.md. Implement the first offline vertical slice, NOT
live transport, persistence, environment/config defaults or a production write path.

## Scope

- server/src/BrewBotApp.Application/Communication/Turns/ only, with typed contracts
  and stateless InventoryTextTurnHandler. Constructor inject IApplicationActorContext,
  IInventoryToolBinder, IInventoryToolAdapter and an interface for the model step.
  Do NOT register in production DI yet: real dispatch needs durable replay first.
- server/tests/BrewBotApp.Application.Tests/Communication/Turns/ only, including
  InventoryTextTurnTests, scripted model + recording services. Use real binder and adapter.
- docs/superpowers/reports/2026-12-30-phase3-inventory-turn-antigravity.md.
No changes elsewhere. No providers, live calls, EF, new dependencies, logging or databases.

## Contract and acceptance

1. Accept trusted verified envelope (allowed + active identity, resolved internal Guid,
   correlation Guid, text/update kind), server turn controls (group enabled, write enabled,
   key, positive maximum model steps/tool calls and total token budget). These controls
   come from caller, not model. Reject missing/empty actor, owner mismatch, inactive or
   blocked sender, unsupported kind, missing text/correlation before model or tools.
   Pre-cancellation throws. Per-turn state only. Pass correlation and cancellation through.
2. Deterministic exact /stock bypasses model and token quota, still requires access and
   inventory read; return typed fresh InventoryDetailedPage or failure via adapter.
   Other slash commands unsupported for now. Never route unknown commands to mutations.
3. Ordinary text: model receives text, discovered definitions, remaining token cap and
   prior typed tool observations for THIS turn only, no actor/key/rights. No retrieval yet.
   Step returns one proposal (call ID, name, JSON) OR terminal reply, and nonnegative usage
   with actual vs estimated indicator. Bound iterations independently of token usage.
   No model calls with exhausted budget, no tool call if usage exceeds remaining tokens,
   invalid usage or depleted tool allowance. Avoid integer overflow. Track actual vs
   estimated totals separately. No hardcoded deployment thresholds.
4. Discover and bind with same trusted policy (mutations also require CanMutateDomain
   and usable key). Reject blank or repeated call ID, disallowed tool or bad arguments
   before dispatch. Trace proposals separately from actual dispatch with correlation,
   ordinal, safe fixed tool enum/name or unknown and outcome only. No untrusted names,
   IDs, text, arguments, keys or exception bodies in diagnostics.
5. Dispatch only typed calls. Preserve selected package and canonical filters. Propagate
   Application errors as typed failures, no blind retries. After successful read return
   typed observation to model; preserve last read if budget then exhausted. On successful
   receipt terminate immediately with authoritative result including amount, unit,
   OperationId, WasReplayed, not a model's claim. At most one attempted mutation;
   server key never sent to model. A final text alone is NOT a committed action.
   No automatic execution after model error/cancellation. No cross-turn data reuse.
6. Independent test assertions on model inputs, proposal/dispatch trace AND recorded
   Application calls. Include permission denied, unsupported, /stock with model unavailable,
   default reads, selected package B, successful receipt and replay, read-only write proposal,
   forged key, inaccessible package, looping zero-cost model, estimate/actual totals,
   overspend, duplicate call, cancellation between proposal and service, privacy and isolation.
   Do not assert durable deduplication from fakes. Trusted history, recovery and
   canonical search are separate increments. Keep contracts compact and avoid raw JSON
   downstream of binding. Private fields lowerCamelCase including static.

Use scripts/run-task-gates.ps1 -OutDir .artifacts/p3turn/red -Phase baseline -SkipFull
-FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryTextTurnTests' with genuine
failing assertions before implementation. Final full Release same focus under .artifacts/p3turn/final.
Read test-first, architecture, csharp, handoff, verification and review-and-cleanup.
Give tests_final evidence, exits/durations/TRX, limitations, cleanup. Stop writes and commands
before RESULT; use result.outcome and result.message. Continue scripted Gemini wait.

## Correction 1 — trace malformed proposals and simplify turn state

Behavioral RED: step with both a receipt proposal and nonblank final text currently
drops the proposal trace. Return ModelFailed with ONE safe rejected-malformed proposal,
usage accounted, no text/dispatch/service calls. Neither proposal nor text stays failed.
Test cancellation during model returning terminal text: check cancellation immediately
after await too. Never lose already committed receipt due to late cancellation.
Reduce the repeated 15-argument BuildResult calls: local per-turn state or local Finish
capturing it with named optional payloads/errors. No shared mutable state. Remove
unreachable mutationAttempted branch (receipt always terminates). Preserve the separate
proposal vs dispatch diagnostics. Keep API stable except additive outcome.
Same scope and gates in .artifacts/p3turnc1. Use C1 report. No external calls or DB.
