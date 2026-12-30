# Phase 3 — executable offline inventory dialogue baseline

Previous handoff accepted at 27d2cec: 18 red cases, then 40 focused, 1632 Application
and 3753 Infrastructure passed in Release with zero warnings. Reviewed temporary
p3recovery and p3recoveryc1 gates removed; durable reports retained. The fake store
does not establish PostgreSQL atomicity. No live registration.

## P3-DIALOGUE-BASELINE (Antigravity, file mode)

Change only server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/
and the assigned report. No production edits, project changes or seed rewrites.
Use the sibling 2026-12-30-phase3-inventory-dialogues.json as data (locate via
ancestors of AppContext.BaseDirectory, fail clearly if missing). Follow the roadmap
dialogue checks and existing InventoryTurnContextTests. Exercise all eight distinct
cases through the actual offline handler and adapter with recording fakes.

- Keep proposal scripts and synthetic domain fixtures independent of expect. Consume
  actual message and history; match historical tool_call_id to the right call,
  project trusted typed context only, select package B by identity in both orders.
  Never execute history. Check the model receives the relevant input.
- Compare ordered proposed calls and actual dispatches, key arguments, counts and
  reply semantics against the fixture. Include search then stock, 230 g, package ID,
  receipt amount and unit (1 kg equivalent to 1000 g), successful vs failed receipt,
  missing quantity vs ordinary answer with zero calls. Check trusted actor/key at write.
- Prove the harness detects wrong arguments/counts, unexpected writes, mismatched
  history and missing/duplicate cases with small negative controls. No live services.

## Evidence

Use ./scripts/run-task-gates.ps1 -OutDir .artifacts/p3baseline/red -Phase baseline
-SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDialogueBaselineTests'
for behavioral red (e.g. missing projection or deliberately incorrect scripted argument
before correction), then same filter -Phase final -OutDir .artifacts/p3baseline/final
with -SkipFull (test-only). Record evidence per verification.md, limitations and
paths; leave gates for Codex. If a real production gap appears report it, do not
weaken assertions. No database, network services, tokens, commits or live DI changes.

## Correction 1

The unsigned, unanchored regex interprets negative stock as positive (e.g. -230 g
passes 230 g), and can read an identifier suffix as a quantity. Add focused negative
controls for minus (ASCII and Unicode), embedded digits and malformed decimal tails
in both quantity helpers. Preserve legitimate 0,23 кг / 230 г. Keep the fix local to
tests, no new dependencies. Same filter and steps, use p3baselinec1/red and
p3baselinec1/final, report separately. No changes to prior evidence.