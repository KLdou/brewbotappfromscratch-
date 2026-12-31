# P3-MODEL-DIALOGUE — offline transport-to-Application dialogue regressions

Base 88798bd. Roadmap §3 seed cases and safeguards, spec §§65–71. AGENTS/GEMINI + handoff,
test-first, architecture, csharp, verification and review/cleanup. Antigravity,
feat/telegram-ai, no commits. Tests only. No API credentials, network, activation, DB or
package changes. Codex reserves .artifacts/p3-receipt-journal.md for next-plan prep.

## Allowlist
- New server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionDialogue*.cs
- docs/superpowers/reports/2026-12-31-phase3-model-dialogue-antigravity.md

## Offline scenarios
- [ ] Use real 7-argument metered InventoryTextTurnHandler with both ports implemented
  by the same real ChatCompletionHttpModel with scripted fake handler. Real tool binder,
  recording inventory adapter and canonical query, explicit synthetic actor/context and
  recording quota meter. Exercise actual request JSON / response decoding together;
  assert observed requests after invocation (handler exceptions can be sanitized).
  Use deterministic synthetic model envelopes/admissions and stable assertions on
  messages, tools, ID pairing, usage and arguments, not entire JSON snapshots.
- [ ] Five scripted seed dialogues: known Magnum -> exact canonical ID stock in kg,
  selected package -> history by exact package; standalone Pilsner 1kg receipt enabled
  ONLY with trusted test actor and write controls -> one command with exact bound quantity,
  unit, canonical ID, server key; no model followup on commit; failure never reports
  successful commit. Missing quantity/unit -> clarification, no write. Спасибо ->
  direct reply with no domain tool. Test existing supported context projections, not
  invented raw prior chat. Do not claim live evaluation or Telegram write support.
- [ ] Unresolved Magnum -> select inventory, canonical search, stock then answer:
  verify actual discovery offers only select_domain, step tools dynamically narrow,
  canonical and stock observations remain paired in order with exact call IDs, usage
  admitted and settled at every step, quantities/units preserved in final text.
- [ ] Guards: wrong package, hidden mutation in read-only mode (despite proposal), denied
  identity and exhausted quota, malformed multi-call with known usage. Assert no
  unauthorized command, no extra requests, accurate outcome and metering. Distinguish
  scripted correctness from live inference and report any production defect separately.
- [ ] Test-only change on already implemented behavior: establish green regression
  evidence; no contrived production RED. Use a meaningful negative control (e.g. wrong
  call ID or unit in a local expectation, observe failure, then restore correct fixture).
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3dialogue/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionDialogue' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3dialogue/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'
- [ ] Report commands, negative control, elapsed, CPU, TRX, limitations and tests_final.
  Retain evidence. Stop commands and writes before RESULT; scripted wait.
