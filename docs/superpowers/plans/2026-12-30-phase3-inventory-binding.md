# Phase 3 — inventory tool discovery and strict binding

Prerequisite: accepted P3-INVENTORY-PORT. No provider, model, network or Telegram SDK.
The pilot is offline. Do not expose live domain writes. Follow the accepted cards under
docs/agent-tools/inventory and the pilot plan. Do not change Application inventory APIs.

## P3-INVENTORY-BINDING

Scope: server/src/BrewBotApp.Application/Communication/Tools/Binding/ for inventory
definitions, binding results, parser and interface; server/src/BrewBotApp.Infrastructure/DependencyInjection.cs
for typed registration only; server/tests/BrewBotApp.Application.Tests/Communication/Tools/Binding/
for InventoryToolBindingTests and test helpers; report docs/superpowers/reports/2026-12-30-phase3-inventory-binding-antigravity.md.
No other files or dependencies. Use System.Text.Json, isolate provider wire concerns outside domain services.

Expose provider-neutral definitions for loaded groups and a non-executing binder of a single
tool name + JSON arguments into one of the three typed inputs. Disabled and unknown names
must never resolve through reflection or default to another action. The same trusted caller
selection controls discovery and binding (inventory enabled? mutations permitted?).
Keep schema and accepted argument names aligned; use typed definitions or JSON Schema
fragments describing names, types, required fields, strict objects, arrays and defaults.
Do not expose actor identity, authorization or idempotency metadata. Do not execute the port.
Binding failures return stable errors without echoing payload. No mutable shared caller state.

### Required independent cases

- No groups => no definitions; inventory read-only => exactly inventory_get_detailed and
  inventory_list_package_history; inventory + mutation permission adds inventory_record_receipt.
  A call omitted by policy cannot be bound even when its name is known. Repeated discoveries
  cannot expand a different turn. Match names ordinally.
- Root must be one JSON object. Reject malformed, trailing values, null, array, unsupported
  tool, unknown keys, duplicate keys (including equivalent escaped names), wrong case, wrong
  JSON types and attempts to inject userId, idempotencyKey, rights, confirm or nested extras.
  No silent coercion of numeric strings or null flags. No unhandled parse/overflow exceptions.
- Detailed: ingredients absent/null/[] all allowed. Objects use ingredientKind and/or
  canonicalIngredientId, preserving both when present and order across filters. Reject
  null element, empty identity, malformed or empty UUID, >100 filters. Preserve card flags.
- History requires nonempty packageId, never substitute a canonical ID. Common paging defaults
  offset 0, limit 50, includeArchived false. Detailed alone accepts includeEmpty, default false.
  Accept offset int.MaxValue and limit 1/200, reject negative offset, 0/201 limit or overflow.
- Receipt: required originalName string, amount decimal number, unit string. Missing input
  does not produce a bound write. Reject blank required strings, nonpositive/overflowing amount.
  Optional canonicalIngredientId, ingredientKind, purchasedOn nullable, parse exact calendar day.
  Preserve original values incl. punctuation and decimal, no unit conversion or domain lookups.
  Domain semantic validation remains in Application. Key comes separately at dispatch.
- Verify actual discovery metadata recursively vs accepted fields and absence of trusted fields.
  Include at least one case for all three tools showing valid parsed values remain usable after
  parser resources are disposed. No side effects during binding.

TDD: behavior RED via scripts/run-task-gates.ps1 -Phase baseline -SkipFull -FocusedProject app
-FocusedFilter 'FullyQualifiedName~InventoryToolBindingTests'; final -Phase final same focus,
full Release. Use unique paths under .artifacts/p3binding. Read handoff, test-first,
architecture, csharp, verification, review-and-cleanup. No DB. Report tests_final with gates,
commands, paths, durations, exits and limitations. Stop commands and writes before RESULT.


Use lowerCamelCase for all private fields including static readonly. Reject malformed
Unicode escapes without leaking exceptions, and reject amounts that require rounding
to fit decimal. Never silently round a proposed receipt. Do not hardcode any live policy.

## Prerequisite acceptance

473fcc3: final Release 1433 app and 3753 infra passed; 15 adapter tests passed again
after private-field naming and formatting only (p3portstyle final -SkipFull build 0 warnings).
01181f2: verified exact byte substitutions against Git. Codex removed reviewed temporary
gate output p3inventoryport, p3inventoryportc1, p3inventoryportc2 and p3portstyle;
durable reports retained. Live persistence and delivery remain out of scope.

## Correction 1 — strict raw Unicode and bounded decimal parsing

Same scope. Encoding.UTF8.GetBytes uses replacement fallback: the catch is ineffective.
First test a valid receipt containing an actual isolated UTF-16 surrogate constructed in
memory in originalName (NOT the JSON escape) => InvalidJson with no bound write, no leak.
Show behavioral RED, then use strict UTF8Encoding(false, true). Keep valid non-BMP pairs.
Also avoid unbounded BigInteger construction and repeated division of attacker-controlled
digits. Compare normalized significant digits and scale with parsed invariant decimal
in linear time, ignoring insignificant trailing zeros; use a safe wide exponent and
avoid Math.Abs(int.MinValue). JSON reader already validates numeric grammar.
Test 10k trailing zeros after 1.0 (exact) and same followed by 1 (reject), 1e-2147483648
(reject without throwing), valid exponent and decimal max. No timing assertions.
Separate decimal helper and definition builders out of the 1350-line parser into
focused files, avoid new dependencies. Keep public surface. Same gates under
.artifacts/p3bindingc1. No changes outside binding files/tests and C1 report.
