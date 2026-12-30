# P3-CANONICAL-TURN — resolve a name before stock lookup offline

Goal: the unresolved_magnum case in the phase 3 pilot. Implement opt-in read-only
canonical discovery/binding and dispatch inside the inventory pilot. No new DI in
production. No live model, PostgreSQL, network, providers or changes to domain APIs.

Paths under server/src/BrewBotApp.Application/Communication:
Tools/Binding/ (reuse existing typed parser helpers; avoid duplicating ingredient parser),
Turns/ (existing handler and turn contracts). Tests only under
server/tests/BrewBotApp.Application.Tests/Communication/Turns/ including
CanonicalInventoryTurnTests; update existing turn tests for constructor dependency.
Report docs/superpowers/reports/2026-12-30-phase3-canonical-turn-antigravity.md.
Use existing docs/agent-tools/canonical/ingredient-search.md as authority.

- Independent trusted CanonicalGroupEnabled (default false) in policy and controls;
  no implicit widening from inventory. Canonical-only discovery = one read, neither =
  none. No writes via canonical. Discovery, binding and dispatch use the same policy.
  Keep existing inventory tool names, groups, defaults and behavior when disabled.
- canonical_search_ingredients: required text trimmed 1..200 UTF16 code units, reject
  NUL; preserve punctuation and internal spaces. Optional ingredients same strict
  filters as detailed, includeInactive false, offset 0, limit 50 with same bounds.
  Exact ordinal keys, reject duplicate/escaped duplicates, malformed, extra or trusted
  fields, wrong types. Reuse common schema parts. No raw JSON outside binder.
- Inject ICanonicalIngredientQueries, call SearchAsync after actor checks with token.
  Trace typed proposal and dispatch under same limits, propagate typed query error.
  Never interpret exceptions as NoMatch. Model receives typed page for next step.
  Preserve last search page in result on budget stop. No guessing when ambiguous:
  for this pilot stop with typed clarification on Ambiguous, NoMatch or missing,
  inactive, invalid or inconsistent unique candidate. No more model or inventory calls
  then. Unique requires one active nonempty ID, total 1, no more results.
- This pilot supports one resolved ingredient at a time. If following that valid
  search with detailed stock, require exactly that canonical ID (no missing, extra,
  conflicting kind or foreign ID); reject mismatches before inventory dispatch with
  trace. No implicit conversion to PackageId or receipt. For a search-first chain
  restrict subsequent tools to detailed read, not history or mutation. Do not weaken
  binding checks if caller spoofs a second search. Discovery must reflect restriction.
- Test actual binder + handler + adapter against recording services. Assert both
  model-visible observations and actual service calls, IDs, units and quantities:
  "Сколько у меня Magnum?" => search text Magnum then detailed filtered by resolved
  ID 05df9845-6c03-4be8-ba7c-000000000001 returns 230 g; final reply is not a write.
  Check ambiguous, empty, inactive, untrusted args, permission, budget, malformed
  and spoofed proposals, failure, cancellation, disabled group and per-turn reset.
  No actor or raw input in traces. Keep code compact, lowerCamelCase private fields.
- TDD genuine RED via scripts/run-task-gates.ps1 -OutDir .artifacts/p3can/red
  -Phase baseline -SkipFull -FocusedProject app -FocusedFilter
  'FullyQualifiedName~CanonicalInventoryTurnTests'; final full Release same focus
  under .artifacts/p3can/final. Follow handoff, test-first, architecture, csharp,
  verification and review-and-cleanup. Give tests_final evidence, exits/durations/TRX,
  limitations and cleanup. Stop writes and commands before RESULT; use result.outcome
  and result.message. Continue full scripted Gemini wait.

Prior acceptance 40a92ae: 42 focused, 1511 app and 3753 infra passed.
Codex verified evidence and removed temporary p3turn and p3turnc1; reports retained.
