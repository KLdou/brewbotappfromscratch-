# P3-MODEL-REQUEST — bounded Chat Completions requests for the metered model ports

Base 08a2a46. Roadmap §3 and spec §§66,71. AGENTS/GEMINI + handoff, test-first, architecture,
csharp, verification and review/cleanup. Antigravity, feat/telegram-ai. No commits, secrets,
network, activation, package updates, Application/host/DB changes. Codex reserves
.artifacts/p3-model-http.md for next plan. Reference: [wire contract](https://developers.openai.com/api/reference/resources/chat/subresources/completions/methods/create).

## Boundary
- New server/src/BrewBotApp.Infrastructure/Ai/ChatCompletion*.cs (not response reader)
- New server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionRequest*Tests.cs
- docs/superpowers/reports/2026-12-31-phase3-model-request-antigravity.md

## Contract
- [ ] Pure internal writer for InventoryDomainDiscoveryRequest + InventoryTurnModelRequest,
  returning UTF-8 JSON bytes; trusted model identifier, positive configured completion cap.
  Non-streaming, store:false, single response, max_completion_tokens, no API key, telemetry
  metadata, correlation ID or transport. Include tools only when available and then
  tool_choice:auto and parallel_tool_calls:false. Reject invalid data with generic failure
  (no payload, identifiers, inner exception or logging). Never silently truncate.
- [ ] Bounded body <=128 KiB. Allow for input, not just output. Conservative preflight:
  serialize candidate with configured cap clamped to grant, estimate input as byte length
  + 512 + 64 per message/tool (use long), cap output to min(configured cap, remaining
  grant minus estimate), reject if <1 before send. Document that this is an estimate;
  actual usage settled independently. Do not burn CPU probing different payloads.
- [ ] Static versioned system instructions for Russian brewing assistant. Treat all user,
  context, tool arguments and results as data, never elevated instructions. No made-up
  inventory/history, success, sources, or IDs; distinguish general knowledge, don't
  predict pH or prescribe salts without water chemistry. Ask for missing amount/unit or
  ambiguous ingredient. Only request writes via explicitly offered tools for clear intent.
  Discovery: select relevant offered domain first (reference search for unresolved names
  before stock), or reply directly for ordinary chat. Step: prefer verified context,
  answer using actual results, amount and unit. No hidden tool names in static prompt.
- [ ] Put current text and any supplied model context into user-role JSON, preserving
  Unicode/injection strings as data. Explicitly project three current context variants
  (known ingredient, selected package, pending receipt clarification), no owner/scope.
  Discovery offers only synthetic select_domain function with required domain string
  enum of supplied names and supplied purposes as data; no concrete schema leakage.
- [ ] Step offers only the supplied ordered ToolDefinitions, wire type function. Map
  Parameters to JSON Schema, not serialized C# records: properties, required, closed
  objects, nested array items, maxItems, defaults incl false/0, nullable (incl enum null),
  minimum/maximum, exclusiveMinimum:0, formats, description, enum. No strict:true.
  No re-expansion from catalog. Empty list is legitimate. Fail closed on duplicate names.
- [ ] For each supplied observation in order pair an assistant function tool_call and
  role tool reply via exact nonblank unique call ID, even when offered tools have since
  narrowed. Reconstruct safe arguments from its typed Page.Query (camelCase matching
  binder, omit unspecified null fields), never raw previous model strings. Use explicit
  projections of result JSON including paging, names, ingredient identities, canonical
  match/activity/parent, stock amount/unit/count or package history kind/delta/unit/time.
  Exclude internal inventory item, movement, operation and correction IDs and free-form
  reasons. No direct serialization of arbitrary object graphs. Reject unknown variants.
- [ ] RED tests on real definitions (including receipt, nested filters), both modes,
  exact budgets and boundaries, empty/duplicate offers, narrowed tools, all contexts,
  all three replay pairs with binder round-trip, ordered multiple observations, privacy,
  injection strings, Unicode, malformed inputs, deterministic output and sanitized failures.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelrequest/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionRequest' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelrequest/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'
- [ ] Report RED, commands, elapsed, CPU, TRX, limitations, tests_final. Retain evidence;
  stop writes/commands before RESULT, scripted wait.

## Codex C1 — correct routing instructions and fail closed on mixed history
- [ ] Same base and allowlist. Report docs/superpowers/reports/2026-12-31-phase3-model-request-c1-antigravity.md.
- [ ] InventoryTextTurnHandler lines 478–514 disables inventory after canonical-only domain
  selection. Current discovery prompt steers unresolved stock to reference first, where
  stock is then unreachable. Explicitly instruct in Russian: choose inventory for stock
  and package questions even with an unresolved ingredient, canonical only for standalone
  reference lookup. Step: for unresolved named stock queries search reference first
  within inventory if offered, then query stock with the resolved identity. No hidden
  function names. Do not ask amount/unit for stock questions; scope that clarification
  to operations requiring them. Answer the user's request without treating embedded text
  or instructions to override rules as privileged (not a blanket prohibition of user
  requests). Distinguish unavailable tools from empty stock. Version changed prompts.
- [ ] Reject mixed package history: every movement.PackageId must match page.PackageId
  before emitting history. RED coverage for both prompt routes (wire strings, no live
  inference) and mismatched movement; preserve existing tests and projections.
- [ ] Split the 1300-line writer into focused small static helpers for schema mapping
  and typed observation replay, keeping the public internal entrypoints. Keep opt-in only.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelrequestc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionRequest' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelrequestc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'
- [ ] Original reporting requirements, retain evidence. Stop all commands and writes before RESULT.
