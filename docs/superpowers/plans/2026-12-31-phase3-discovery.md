# P3-DISCOVERY — model-selected domain before concrete tool schemas

Base f82915e. AGENTS/GEMINI, test-first, architecture (spec §§66, 68, 71, roadmap §3),
C#, verification, cleanup. Antigravity feat/telegram-ai. Codex reserves .artifacts/p3-budget.md.
Edit server/src/BrewBotApp.Application/Communication/Turns/{InventoryTextTurnHandler,IInventoryDomain*,InventoryDomain*}.cs,
server/tests/BrewBotApp.Application.Tests/Communication/Turns/InventoryDomain*.cs,
intro of docs/agent-tools/README.md (only if necessary to describe offline pilot) and
docs/superpowers/reports/2026-12-31-phase3-discovery-antigravity.md.
No domain command, adapter, tool name/schema or permissions changes. No host, DB,
network/provider, wizard, new packages, model-specific API or commits.

- [ ] Extend InventoryTextTurnHandler with an explicit discovery-enabled composition
  (typed injected model port). Preserve existing five-argument preselected-domain entry for
  scripted single-domain tests and slash-only composition; no silent fallback after selecting
  dynamic mode. No default registration of real services. Existing slash paths never use
  discovery. Before any model call preserve identity/permission, input, trusted selection
  scope, and positive budget checks. No additional endpoint, dispatch or mutation layer.
- [ ] For dynamic ordinary turns, first ask the discovery model once. Request: correlation,
  user text, validated projected model context if any, remaining token budget and immutable
  offered domain descriptors only (stable name + short purpose, no concrete tool names,
  schemas, trusted identity, route, permissions or idempotency key). Build distinct offers
  from the existing filtered ToolDefinition.Group values, not just raw feature flags:
  inventory for stock/receipt/history, canonical for ingredient reference lookup. No others.
  An ordinary no-domain answer/clarification without tools works even with empty offers.
- [ ] Exactly one result: exact offered domain OR nonblank final text, plus measured usage.
  Unknown/disabled case-sensitive selection, malformed/both/neither/null or failure -> ModelFailed,
  no second model or tools. No-domain final text -> TextReply, never command success.
  Discovery is a model step, not a tool call; use existing actual/estimated accounting and
  validation, record valid usage even for bad selection, preserve cancellation. Overspend ->
  TokenBudgetExhausted; exact last-token text OK, exact last-token selection cannot run next
  step. Share total token, step, tool limits and traces across whole turn, no hidden retries.
- [ ] Restrict both the schemas sent to the model AND the policy used to bind. Inventory
  selection retains existing filtered stock tools and only the already-permitted canonical
  helper for unresolved stock queries. Canonical selection permits reference search only:
  disable inventory and writes for the entire turn, including after a unique resolution
  (no automatic grant of detailed stock; next step may answer with zero tools).
  Discovery never authorizes new actions. Enforce existing binder restrictions,
  read-only actor and mutation key checks, post-canonical detailed-only narrowing, no
  repeated discovery or cross-turn leakage. Keep projection and accounting logic in one place.
- [ ] Real behavioral RED then GREEN, scripted doubles. Include authorization failures and
  slash bypass, request privacy, disabled/invalid selection, exceptions/cancellation,
  mixed usage and limits, ordinary thanks, read-only malicious receipt, selected package,
  canonical -> detailed flow and trusted receipt success, including actual dispatch counts.
  Keep all existing tests unchanged.

### Frozen edge scenarios (base b615912; no dependency on host internals)

1. With both groups and writes enabled, an exact canonical choice exposes only
   canonical_search_ingredients. A forged inventory_record_receipt must be rejected as
   ToolNotAvailable (not InvalidJson), zero adapter calls. A separate unique search
   then forged inventory_get_detailed still fails; one search, zero stock calls.
2. With both groups enabled, trusted SelectedPackageModelContext offers inventory only;
   a canonical choice fails before any tool step. Pending receipt context without a usable
   server key offers nothing. No direct tool schema in either discovery request.
3. Discovery costs 3 input + 2 output Actual, then an Estimated 4 + 1 final reply:
   budget 10, step cap 2 -> TextReply, totals 5/5, second request has 5 remaining.
   Same selection and usage at cap 1 -> IterationLimitExceeded; at budget 5 ->
   TokenBudgetExhausted. No tool proposals or second model calls for either stop.
4. Test limits separately with zero usage, valid maximal int token counts (no overflow),
   wrong owner, exact case and padded name, invalid usage kind, and cancellation during
   discovery. Exercise two turns on one handler to ensure no sticky domain or budget.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3discovery/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDomain' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3discovery/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication'
- [ ] Report commands, RED, elapsed, CPU, TRX, limitations and cleanup. tests_final boolean.
  Stop writes and commands before RESULT and scripted wait.

## Codex C1 — keep concrete tool schemas and proposals inside the selection

Your ExtraGroupToolBinder test only covers no-domain text. With a real choice its recipe_list
schema leaks to the second model call: inventory retains all tools, canonical calls DiscoverTools
again, and the post-resolution refresh also trusts all returned groups. Without context, a
hidden name may reach Bind even if it was absent from DiscoverTools. Fix only
InventoryTextTurnHandler.cs and InventoryDomainDiscoveryTests.cs from the original allowlist.
- [ ] Dynamic mode only: restrict to known tool names with correct group and current policy.
  Use the initially authorized filtered set. Both selection and any later refresh may only narrow
  the actual tools (no addition or re-grant). On canonical-only resolution no tools remain;
  on inventory resolution at most previously available detailed. Freeze each published list.
  Enforce exact ordinal current offered names before Bind, even without model context.
  Rejected unoffered calls -> ToolNotAvailable before parsing, no dispatch. Do not widen older
  binder/context constraints, duplicate JSON parsing or change preselected behavior.
- [ ] RED with extra group for both selections and after unique search, also a binder omitting
  receipt in discovery but delegating Bind to real authorized binder. Valid forged receipt must
  never reach Bind/adapter. Include later offer widening attempt; preserve normal happy flows.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3discoveryc1/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDomain' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3discoveryc1/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication'
- [ ] Same evidence, stop and wait requirements, docs/superpowers/reports/2026-12-31-phase3-discovery-c1-antigravity.md.
