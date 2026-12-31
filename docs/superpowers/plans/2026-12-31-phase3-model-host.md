# P3-MODEL-HOST — optional read-only model lane in the loopback Telegram host

Base 4cb85a5. Roadmap §3, spec §§65–71. AGENTS/GEMINI + handoff, test-first, architecture,
csharp, verification and review/cleanup. Antigravity on feat/telegram-ai. No commits,
real environment secrets, host activation against real services, external HTTP, persistent
database, package or schema changes. Codex reserves .artifacts/p3-model-dialogue.md.

## Boundary
- server/src/BrewBotApp.Api/TelegramHost*.cs, TelegramDispatch*.cs, TelegramOrdinary*.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramHost*Tests.cs
- docs/development/telegram-host.md
- docs/superpowers/reports/2026-12-31-phase3-model-host-antigravity.md

## Contract
- [ ] Keep webhook, loopback and slash-only defaults intact. Only after validating base
  config inspect BREWBOT_TELEGRAM_AI_ENABLED: absent or literal false disables AI, exact
  true opts in, all other supplied values fail sanitized. Disabled must not even read
  provider secrets or budgets. Enabled requires BREWBOT_OPENAI_API_KEY, BREWBOT_OPENAI_MODEL,
  BREWBOT_TELEGRAM_AI_TURN_TOKENS and BREWBOT_TELEGRAM_AI_DAILY_TOKENS. Require nonblank
  key and model; defer exact syntax to reviewed registration (before app start). Both
  budgets positive invariant ASCII decimal Int32 without whitespace or sign. Never
  echo input via diagnostics/ToString incl nested settings. No inherited config or URLs.
- [ ] Enabled BuildProductionApp uses existing AddChatCompletionModels (15s, max 1024
  output tokens) and matching AddTelegramRuntime ordinary overload (5 model steps, 3 tool
  calls, configured budgets). Keep single bot key + actor and registered TimeProvider.
  No mutation, migrations, provisioning, live queries or external calls at build.
- [ ] Only when ordinary runtime is registered add second independent hosted worker.
  Reuse dispatch loop, preserving existing testable delay constants and sanitized
  reporting. Each worker awaits each dispatch sequentially with host cancellation,
  healthy delay 1s, busy/degraded/unknown/exception backoff 5s. Do not couple workers or
  pass payloads to diagnostics. No unobserved loops on shutdown. No new endpoint.
- [ ] Document opt-in variables by name only, required model capabilities, quotas incl
  conservative preflight and unknown usage, current limitations and privacy implications:
  enabling also processes previously queued ordinary text; user text and selected domain
  data can be sent to external API. No recommendation to enable on real data. Keep
  current development-only warnings.
- [ ] RED tests injected env maps (no process secrets), all modes and invalid boundaries,
  redaction, unstarted production graph validation and worker counts, no models by default.
  Fake ordinary dispatch blocked while slash/reply progresses, failure recovery, exact
  delays under virtual time, shutdown incl cancellation mid-flight. Existing synthetic
  ephemeral loopback tests permitted; no calls to real APIs, Telegram or database.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelhost/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramHost' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelhost/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
- [ ] Report RED, commands, elapsed, CPU, TRX, limitations and tests_final. Keep evidence
  and stop all commands and writes before RESULT; scripted wait.
