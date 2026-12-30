# P3-SLASH-ROUTER — one offline entry point for brew-day commands

Roadmap §3 degradation mode. InventoryTextTurnHandler alone currently rejects
/status and /timers; BrewDayReadHandler alone cannot answer /stock. Compose
them without duplicating queries or allowing non-command text to reach a model.
Only new files in server/src/BrewBotApp.Application/Communication/BrewDay/
and server/tests/BrewBotApp.Application.Tests/Communication/BrewDay/.
Report docs/superpowers/reports/2026-12-30-phase3-slash-router-antigravity.md.
Apply architecture, test-first, csharp, verification, review-and-cleanup.

- Small sealed BrewDaySlashRouter with existing IBrewDayReadHandler and
  IInventoryTextTurnHandler. RouteAsync(InventoryVerifiedTurnEnvelope envelope,
  BrewDayReadTarget? target, bool inventoryGroupEnabled, CancellationToken
  cancellationToken = default). Return typed discriminated result carrying
  correlation ID and either original brew-day result, original inventory
  result, unsupported slash or not-a-command (never two payloads). Never
  echo text. No routing ordinary text to a handler. Unknown slash is terminal.
- Match existing trimmed semantics: /status and /timers ordinal ignore case,
  /stock ordinal exact. No arguments or bot suffixes. On recognized commands
  delegate once, passing original envelope/token and only relevant target.
  Inventory controls: preserve group flag; writes and canonical disabled,
  no mutation key, model and tool budgets zero. Trust neither supplied text
  nor prior context as permission. Preserve existing handler authorization,
  update validation, selection-required, typed failures, cancellation (also
  check before dispatch and after await); never fallback to another handler.
- RED via observable assertions before implementing (scaffold can report
  not-a-command, not throw NotImplementedException). Use real handlers and
  recording queries/model for positive paths, exact query counts and zero
  model calls/writes incl disabled group, unauthorized/mismatched owners,
  wrong thread, missing target, non-text, cancellation, errors, bad slash
  variants and ordinary text. No external providers, persistence, new
  syntax, DI, configuration, package or contract changes outside new files.
- scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3slash/red
  -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication.BrewDay'
  -SkipFull; same -Phase final -OutDir .artifacts/p3slash/final without
  -SkipFull. Preserve TRX/logs, tests_final evidence and stopped confirmation.

Prior acceptance: 7fda94d 122 focused / 1805 app / 3784 infra; temporary
gate outputs reviewed and removed, report retained.
