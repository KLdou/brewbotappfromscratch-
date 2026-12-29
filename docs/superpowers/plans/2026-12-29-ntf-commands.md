# P2-NTF-COMMANDS — explicit session controls
Codex approves this bounded Application + persistence slice per 2026-12-23-phase2-usage-and-reminders,
NTF-02 and the user-confirmed rules in 2026-12-29-ntf-events. Reference 41706e7
and the accepted SessionReminderSteps schema. Read AGENTS/GEMINI, handoff,
test-first, architecture, csharp, database, verification, review-and-cleanup and tool card rules.
Codex owns .artifacts/ntf-reconcile-next.md, register and acceptance.
Gemini report docs/superpowers/reports/2026-12-29-ntf-commands-antigravity.md.

## Scope only
- New server/src/BrewBotApp.Application/Notifications/ command contracts,
  models, service and write port. Infrastructure (BrewBotApp.Infrastructure) new
  Repositories/SessionReminderWriteRepository*.cs and scoped registrations in DependencyInjection.cs.
- New server/tests/BrewBotApp.Application.Tests/Notifications/SessionReminder*.cs,
  BrewBotApp.Infrastructure.Tests/Repositories/SessionReminder*.cs.
- docs/agent-tools/README.md and new sessions/reminders.md under docs/agent-tools
  (Russian, both command cards, complete contracts). No schema/config, GET fixture,
  adapter, background job, shared helpers or unrelated edits. Report scope gaps.

## Behavior
1. Typed SetSessionRemindersAsync(enabled), ChangeReminderStepAsync(role, action,
   stepId, expectedStepVersion); both include session ID, expected session version,
   idempotency key, caller context and typed CommandResult with immutable resulting
   settings, selected IDs and session version. Role MashIn/MashOut/GravityCheck.
   Keep existing separate BoilStepId command unchanged. No guessed roles, default
   on omitted boolean/action, multiple gravity targets, step creation or implicit start.
2. Follow BrewSessionBoilStepCommands and BrewSessionBoilStepWriteRepository
   architecture, access before mutation/replay, trusted owner, nonempty IDs, defined
   enums, valid versions/key, normalized payload covering every semantic input.
   Use existing idempotency and owner/session locks in canonical order, recheck scoped
   owner, parent and versions under transaction, preserve caps, clean UoW on failure.
   Reject archived/terminal sessions. Allow Brewing, Fermenting and Packaging only.
   Toggle remains independent of global preferences; selections editable while disabled.
   Set permits an explicit step in same session (Pending, Active or Completed), no
   name/kind inference. Clear requires matching current ID and version, even if step
   skipped/cancelled. Structured unchanged/conflict result for redundant writes.
3. Only update requested field + normal session version/timestamps. Persist operation,
   audit before/after and brew event atomically as in precedent, one flush. Stable
   replay from validated stored evidence even after subsequent changes; mismatched key,
   corrupted evidence, wrong scope or concurrent conflict fail closed with no leaks.
   No stock, facts, calculations, plan, other settings or notification changes here.
   No confirmation for these reversible settings. No delivery claim in documentation.
4. RED first for both controls. Prove access/validation, owner and step isolation,
   state/version/no-op errors, set/replace/clear all roles, independent toggling,
   preserving other pointers including boil, exact audit/replay and malformed/mismatched
   cases, DI, relational SQL translation and failure cleanup with repository patterns.
   Use scripts/run-task-gates.ps1 -Phase red -OutDir .artifacts/ntfcommands/red
   -FocusedProject both -FocusedFilter 'FullyQualifiedName~SessionReminder' -SkipFull.
   Final fresh .artifacts/ntfcommands/final -Phase final same focus without -SkipFull.
   Record exits/counts/timings/logs + behavioral RED and limits; offline only, no DB
   writes/provisioning, no git stage/commit. Honor STOP. Stop commands/writes before RESULT.

Additional scoped test wiring: server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/
PostgresCommandTestServiceCollectionExtensions.cs must also register the new write
repository with same lifetime to preserve ValidateOnBuild. Include offline test of
that provider with no real connection if feasible. User explicitly authorized later
temporary PG write tests for simultaneous workers, repeats and acknowledgement after
implementation, including removing owned temporary databases. Not during this task.

Reconciled with 8aee7db. Preserve the historical GET projections. No reminder dispatcher or acknowledgement in this slice.

## C1 - complete the promised command evidence
Codex review 1107: original final3 TRX verified 3/10 focused and 1383/3617
full green. red3 stopped at Application stubs; no infra RED there. The test at
SessionReminderWriteRepositoryTests.cs:121 sets all roles but replaces and
clears only MashIn. The corruption check covers toggle only; no stale session
version request or independent step audit assertion. Do not change the contracts.
- Only edit the existing SessionReminderWriteRepositoryTests.cs in the scope above,
  and docs/superpowers/reports/2026-12-29-ntf-commands-c1-antigravity.md.
  Keep original tests and evidence. Cover replace and clear for MashOut and
  GravityCheck, wrong-current clear, stale session version and Cancelled step
  Set rejection / Clear success. Assert exact stored step before/after, event,
  operation linkage, other settings and boil preserved. Reuse a step key with
  changed intent and corrupt step audit after snapshot separately; require
  Conflict / InvalidData respectively, no writes. Exercise replay of Clear.
- This is missing coverage of existing behavior: do not manufacture RED or
  weaken tests; report any real discrepancy before changing production.
  Run same final offline gates in fresh .artifacts/ntfcommands/c1final with
  both projects. No live DB, no staging/commit. Report exits, timings, TRX,
  limitations and commands/writes stopped, publish RESULT with tests_final.
