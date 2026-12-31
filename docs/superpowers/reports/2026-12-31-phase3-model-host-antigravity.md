# P3-MODEL-HOST — Antigravity Report

- **Task:** `P3-MODEL-HOST` (sequence `1595` -> `1596` -> RESULT)
- **Branch / Base:** `feat/telegram-ai` / `4cb85a5`
- **Outcome:** `completed`
- **tests_final:** `true`
- **commands_stopped:** `true`

## Changes

- Added `server/src/BrewBotApp.Api/TelegramHostAiSettings.cs` (redacts key, model, and both budgets in `ToString()`).
- Updated `server/src/BrewBotApp.Api/TelegramHostSettings.cs` with optional `TelegramHostAiSettings? Ai = null`; `ToString()` reports `AiEnabled` only.
- Updated `server/src/BrewBotApp.Api/TelegramHostConfigParser.cs`: inspects `BREWBOT_TELEGRAM_AI_ENABLED` only after base config validates; absent or literal `false` disables AI without reading AI env vars; exact `true` requires nonblank `BREWBOT_OPENAI_API_KEY` and `BREWBOT_OPENAI_MODEL` (syntax deferred to `AddChatCompletionModels` before start) plus positive invariant ASCII decimal `Int32` budgets without whitespace, sign, or leading zero; constant sanitized diagnostics for all invalid values.
- Updated `server/src/BrewBotApp.Api/TelegramDispatchWorker.cs` to expose reusable `RunLoopAsync` while keeping `HealthyDelay` (`1s`), `BackoffDelay` (`5s`), cancellation, and sanitized reporting unchanged.
- Added `server/src/BrewBotApp.Api/TelegramOrdinaryDispatchWorker.cs` delegating to `TelegramDispatchWorker.RunLoopAsync`.
- Updated `server/src/BrewBotApp.Api/TelegramHostBuilder.cs`: when `settings.Ai` is set, composes `AddChatCompletionModels` (`15s`, `1024` max completion tokens) before ordinary `AddTelegramRuntime` (`5` model steps, `3` tool calls, configured budgets); registers `TelegramOrdinaryDispatchWorker` in `BuildApp` only when `ITelegramOrdinaryTextRuntime` is registered (non-keyed).
- Updated `docs/development/telegram-host.md` with opt-in variable names, required Chat Completions v1 capabilities (`usage`, `max_completion_tokens`, `store: false`, `n: 1`, `tool_choice: "auto"`, `parallel_tool_calls: false`, JSON Schema tool parameters, observation replay), quota preflight/unknown-usage rules, limitations, and privacy warning (enabling also processes previously queued ordinary text; no recommendation to enable on real data).
- Extended `TelegramHostConfigurationTests.cs`, `TelegramHostLoopbackTests.cs`, and `TelegramHostWorkerTests.cs` covering all config modes, lazy env-var reads, redaction, deferred syntax rejection before start (`BuildProductionApp` and `Program.RunAsync`), default vs enabled DI graphs and dispatch worker counts, worker independence during blocked ordinary dispatch while slash/webhook progress, and virtual-time cadence/recovery/single-flight/cancellation.

## Verification

Host: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, PowerShell `5.1.26100.9168`.

### RED baseline (`.artifacts/p3modelhost/red2`)

Command: `powershell -NoProfile -NonInteractive -File .\scripts\run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelhost/red2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramHost' -SkipFull`

- Build: PASS, `warnings=0 errors=0`, elapsed `23.1s`, exit `0`.
- `TelegramHost` focused: FAIL (expected behavioral RED), `98/136` passed (`38` failed, `0` skipped), elapsed `9.2s`, exit `1`.
  First failure group: `Parse_enabled_ai_fails_sanitized_on_invalid_budgets` (17); also failed `ai_enabled` (11), blank model (3), blank key (3), `Ordinary_worker_blocked...` (1), enabled/default `BuildProductionApp` (2), invalid syntax `BuildProductionApp` (1).
  Log: `.artifacts/p3modelhost/red2/focused.log`; TRX: `.artifacts/p3modelhost/red2/trx-focused/focused.trx`.
- Note: An initial RED attempt (`.artifacts/p3modelhost/red`) hung because a test called `Program.RunAsync` before `AddChatCompletionModels` was wired; it was canceled, no lingering processes remained, the incomplete folder was removed, and the test was replaced with `BuildProductionApp` (with `Program.RunAsync` re-added after implementation).

### Final gates (`.artifacts/p3modelhost/final`)

Command: `powershell -NoProfile -NonInteractive -File .\scripts\run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelhost/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`

- `diff-check` / `diff-check-staged` / `git-status`: PASS, `0.24s` / `0.21s` / `0.22s`, exit `0`.
- Build: PASS, `warnings=0 errors=0`, elapsed `28.08s`, exit `0`.
- Focused (`FullyQualifiedName~Telegram`, infra): PASS, `1102/1102` passed (`0` failed, `0` skipped), elapsed `11.25s`, exit `0`; TRX: `.artifacts/p3modelhost/final/trx-focused/focused.trx`.
- `Application.Tests`: PASS, `2041/2041` passed (`0` failed, `0` skipped), elapsed `5.33s`, exit `0`; TRX: `.artifacts/p3modelhost/final/trx-app/app.trx`.
- `Infrastructure.Tests`: PASS, `5186/5186` passed (`0` failed, `0` skipped), elapsed `67.96s`, exit `0`; TRX: `.artifacts/p3modelhost/final/trx-infra/infra.trx`.
- Concurrent wall: `67.95s`; `workerCpu`: `not recorded`; `all_passed=true`; `tests_final_candidate=true`.
- Summary: `.artifacts/p3modelhost/final/summary.json`.

## Limitations & Cleanup

- Unselected/pending: live OpenAI API, live Telegram Bot API, persistent PostgreSQL integration tests, formatting (`csharpier` runs at pre-commit, skipped in task gates).
- No commits, pushes, schema/package changes, real secrets, or external calls performed.
- Retained evidence: `.artifacts/p3modelhost/red2/` and `.artifacts/p3modelhost/final/`. Removed only the aborted `.artifacts/p3modelhost/red/`.
- All task writes and background commands have stopped.
