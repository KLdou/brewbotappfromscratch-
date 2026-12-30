# P3-TURN-CONTEXT — trusted context for synthetic text turns

Based on 0756c5c. See phase3-text-pilot and the eight cases in neighboring
2026-12-30-phase3-inventory-dialogues.json. Implement an offline typed context boundary,
not a history store, natural-language selector or provider. Use trusted selections
provided by the caller; never extract authority from a summary or model text.

## Scope

Only server/src/BrewBotApp.Application/Communication/Turns/ and
server/tests/BrewBotApp.Application.Tests/Communication/Turns/ plus
docs/superpowers/reports/2026-12-30-phase3-turn-context-antigravity.md.
Preserve existing default no-context pilot behavior. No DI registration, DB, network,
live credentials, production adapters, changes to other modules or build inputs.

- Add optional trusted context to verified envelope plus trusted conversation scope
  (bot, chat, channel/thread discriminator). Context carries source owner and scope.
  Never send owner, chat, bot, thread, server key or raw records to model. Require
  complete exact ordinal match with verified destination + current actor before use.
  Reject missing or mismatched scope/owner when context supplied before model/tool.
  /stock ignores prior context; remains fresh, authorized and independent of model.
- Minimal immutable typed projection for this turn: a known ingredient ID/kind/name;
  an explicit selected package ID from known package IDs (not positional);
  pending receipt clarification for a known ingredient without quantity.
  No unbounded chat log, stale stock amounts, trace arguments or summary privileges.
  Use distinct selection variants to avoid impossible combinations. Missing/invalid
  required selection (including no B among candidates) => clarification not guessing.
  Project only needed facts to model and never reuse across turns.
- Constrain dispatch as well as model input. For package context only history
  of the selected nonempty ID; never substitute A for B or switch to a mutation.
  For known ingredient read require the exact ID in stock filter, matching kind
  if supplied. For receipt context require matching canonical ID/kind; amounts
  must still come from the proposal, valid according to binder. No ID replacement,
  no new tool rights. Restrict discovery consistently. No automatic writes. A text
  reply can always end without a call. Use safe rejection trace; no secrets in trace.
- Exercise each seed with independent scripted steps in InventoryTurnContextTests;
  don't treat expected proposals as actual outcomes. No need to load JSON at runtime.
  Use actual handler + binder + adapter, verify model projection, calls, receipt
  result/key and quantity, stock 230 g, history B in both orders, missing quantity,
  thanks, follow-up 1 kg and unresolved Magnum (existing canonical tests can cover last).
  Add adversarial wrong-ID, missing selection, foreign owner, bot/chat/thread isolation,
  read-only, cross-turn reset and no stale stock replay. Test no silent writes when
  proposal violates context. No assertions about live model accuracy or durable replay.
- Follow handoff/test-first/architecture/csharp/verification/review-and-cleanup.
  Use scripts/run-task-gates.ps1 -OutDir .artifacts/p3context/red -Phase baseline
  -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryTurnContextTests'
  for genuine behavioral RED; same focus full final under .artifacts/p3context/final.
  Give tests_final evidence, exits/durations/TRX, limitations and cleanup.
  Stop all writes and commands before RESULT; result.outcome and result.message.
  Continue scripted Gemini wait.

Prior acceptance: 52 focused, 1563 app, 3753 infra passed. Codex verified and
removed p3can temporary evidence; durable report retained.
