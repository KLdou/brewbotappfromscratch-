# P3-TEXT-DISPATCH — independent opt-in recovery of ordinary private text

Base 0c39390. Roadmap §3, spec §§65–71. AGENTS/GEMINI + handoff, test-first, architecture,
database, csharp, verification, review/cleanup. Antigravity, feat/telegram-ai, no commits,
secrets, schema/fixture changes, network calls, persistent DB or real service activation.
Codex reserves .artifacts/p3-model-codec.md. No API host or existing default behavior change.

## Allowlist
- server/src/BrewBotApp.Infrastructure/Repositories/TelegramDispatchCandidateReader.cs
- same Infrastructure/Telegram/{ITelegramOrdinary*,TelegramOrdinary*,TelegramRuntimeServiceCollectionExtensions}.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramOrdinaryDispatch*Tests.cs
- server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramDispatchDatabaseTests.cs
- docs/superpowers/reports/2026-12-31-phase3-text-dispatch-antigravity.md

## Contract
- [ ] New separate internal scoped ordinary candidate port. Reuse TelegramDispatchCandidateReader
  and same keyset projection, cutoff, page and argument guards as slash lane. Share the SQL
  safely (parameterized boolean for starts_with comparison, no raw concatenation).
  Ordinary = nonblank after .NET whitespace trimming and NOT a slash after leading trim,
  valid string text, same Received/expired Claimed eligibility, bot filter. Preserve
  existing slash and reply results. Never select text/routes into the worker.
- [ ] Add public ITelegramOrdinaryTextRuntime with DispatchOnceAsync(ct) returning
  TelegramRuntimeDispatchOutcome. Independent singleton, single-flight (Busy if overlapping,
  release gate even on throw), separate from slash/reply runtime so a model outage cannot
  block /stock, /timers, /status or deliveries. One ordinary candidate maximum per call.
  Use trusted bot key, TimeProvider UTC, existing lease duration, own ephemeral seek cursor.
  New async scope for candidate read, disposed before processing; call actual private
  ordinary processor with inventory enabled. No direct send. Validate QueueId==WorkId,
  nonempty, valid UTC creation. Advance cursor after valid candidate even on unavailable
  or per-item failure, reset on empty/end. Do not persist cursors. Keep cursor if read
  fails. No immediate retries. Expose only Healthy (including no work or lost claim),
  Busy or Degraded (bad page/read or unexpected processing exception), no sensitive
  exception strings. Propagate requested cancellation. Redact configuration/ToString.
- [ ] Existing AddTelegramRuntime(botToken, webhookSecret) remains opt-out. Explicit
  overload with trusted public ordinary settings mapped to internal TelegramOrdinaryTextBudgets (validate all positive budgets before modifying
  IServiceCollection), same bot key derived once for both, no provider credentials here.
  Require both model ports already registered; reject conflicting registration of ordinary
  runtime before partial changes. Wire real metered ordinary processor and scoped quota
  store, using existing slash read actor and Application registrations. No additional
  inventory mutation authority. ValidateScopes and ValidateOnBuild; no scoped capture or
  eager provider calls. No worker/host activation yet.
- [ ] RED offline deterministic tests include opt-in and disabled graphs, misconfiguration,
  real composition using scoped fake readers/stores and scripted model, stage through actual
  metered path, no live transport, contention and independent slash while model waits,
  cancellation, duplicate/stale/lost claims, failure isolation, cursor progress/reset,
  bot binding, no double call, sanitized outcomes. Extend existing owned PG suite for
  ordinary vs slash filtering, Unicode whitespace, cursor ties, wrong bot and lease,
  plus one real staged ordinary response through dispatch and fake successful send with a
  single delivered Assistant and no duplicate usage on webhook replay. Use synthetic data.
  Compile PG tests; explicitly defer execution to next authorized schema gate (no schema
  change or explicit integration request here; no GET path).
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3textdispatch/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramOrdinaryDispatch' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3textdispatch/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Report commands, RED, elapsed, CPU, TRX, limitations and tests_final. Retain evidence.
  Stop all commands and writes before RESULT; scripted wait.

## Codex C1 — registration and contract coverage
- [ ] Base 0c39390 + stopped P3-TEXT-DISPATCH changes. Modify only Infrastructure/Telegram/TelegramRuntimeServiceCollectionExtensions.cs,
  Infrastructure.Tests/Telegram/TelegramOrdinaryDispatchTests.cs, additionally allow
  server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramRuntimeTests.cs and
  docs/superpowers/reports/2026-12-31-phase3-text-dispatch-c1-antigravity.md.
- [ ] Confirmed prior RED TelegramRuntimeTests line 63. Update minimal public surface assertion
  to check exactly two AddTelegramRuntime overloads, their return and parameter types
  (original three + explicit settings for four). Do not weaken via Distinct.
- [ ] Both model dependencies use unkeyed GetRequiredService. A keyed-only registration is
  not sufficient: add behavioral RED tests for each keyed-only port with the other valid,
  checking no partial changes; then require unkeyed descriptors for both. Retain opt-out.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3textdispatchc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramOrdinaryDispatch' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3textdispatchc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Same restrictions and report requirements. No PG execution. Retain both evidence roots.
