# P3-RUNTIME — Antigravity report

- Branch: `feat/telegram-ai` (base `bce323b46c3a8a8711eef95c52aa2eba43d65e75`, no commits)
- Scope: authenticated bounded Telegram webhook ingress and single-bot runtime composition
- `tests_final`: `true`
- `commands_stopped`: `true` (all task writes and commands stopped prior to `RESULT`)

## Changed files

- Modified: `server/src/BrewBotApp.Infrastructure/Telegram/TelegramPlainTextSender.cs` (`ValidateBotToken` made `internal`)
- Added: `server/src/BrewBotApp.Infrastructure/Telegram/ITelegramRuntime.cs`
- Added: `server/src/BrewBotApp.Infrastructure/Telegram/TelegramRuntimeOutcomes.cs`
- Added: `server/src/BrewBotApp.Infrastructure/Telegram/TelegramRuntimeConfiguration.cs`
- Added: `server/src/BrewBotApp.Infrastructure/Telegram/TelegramRuntime.cs`
- Added: `server/src/BrewBotApp.Infrastructure/Telegram/TelegramRuntimeServiceCollectionExtensions.cs`
- Added: `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramRuntimeTests.cs`

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `STEP_TIMEOUT_SECONDS=900`, `POLL_INTERVAL_MS=200`.

### RED baseline
- Attempt 1 (`.artifacts/p3runtime/red`): `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3runtime/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramRuntime' -SkipFull` — failed build (`CS1729` on `TelegramPlainTextSendRequest` test call site; `CorrelationId` is `init`), exit 1, 42.98s. Fixed test call site; retained dir for audit.
- Attempt 2 (`.artifacts/p3runtime/red-2`): `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3runtime/red-2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramRuntime' -SkipFull`
  - `build`: PASS (warnings=0, errors=0), 24.1s, exit 0
  - `focused` (`TelegramRuntime` on `infra`): FAIL (behavioral RED), 1/48/0 passed/failed/skipped, 9.43s, exit 1 — first failure: `AddTelegramRuntime_rejects_invalid_bot_token_safely_without_mutating_services` (`focused.log`).
  - TRX: `.artifacts/p3runtime/red-2/trx-focused/focused.trx`; summary: `.artifacts/p3runtime/red-2/summary.json`

### Final gates
- Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3runtime/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`
  - `diff-check` / `diff-check-staged` / `git-status`: PASS, 0.25s / 0.21s / 0.21s, exit 0
  - `build`: PASS (warnings=0, errors=0), 38.52s, exit 0
  - `focused` (`FullyQualifiedName~Telegram` on `infra`): PASS, 864/0/0 passed/failed/skipped, 11.26s, exit 0
  - `app` (`Application.Tests`): PASS, 1965/0/0 passed/failed/skipped, 5.53s, exit 0
  - `infra` (`Infrastructure.Tests`): PASS, 4673/0/0 passed/failed/skipped, 66.53s, exit 0 (`CONCURRENT_WALL=66.52s`)
  - Evidence: `.artifacts/p3runtime/final/{summary.json,env.txt,git-status.txt,build.log,focused.log,app.log,infra.log}` and `trx-{focused,app,infra}/*.trx`

## Contract summary

- Public surface is strictly `ITelegramRuntime`, `TelegramRuntimeReceiveOutcome` (`Forbidden`, `TooLarge`, `Ignored`, `Stored`), `TelegramRuntimeDispatchOutcome` (`Healthy`, `Degraded`, `Busy`), and `TelegramRuntimeServiceCollectionExtensions.AddTelegramRuntime`. All work types remain `internal`; no `InternalsVisibleTo` change; no hosted service or default activation.
- Eager validation derives canonical `telegram:<positive Int64 id>` queue key (reusing `TelegramPlainTextSender.ValidateBotToken`), rejects zero/leading zeros/Int64 overflow, validates webhook secret `[A-Za-z0-9_-]{1,256}`, rejects duplicate/conflicting actor/sender before mutating `services`, and keeps `botToken` solely inside the singleton `TelegramPlainTextSender.Create` (10s timeout) factory closure. `TelegramRuntime.ToString()` is redacted.
- `ReceiveAsync` compares exact ASCII header bytes via `CryptographicOperations.FixedTimeEquals` using a 256-byte `stackalloc` buffer before touching `body` or DI scopes; reads at most 1 MiB + 1 byte in cleared 16 KiB pooled chunks without inspecting `Length`/`Position`/`CanSeek` or disposing `body`; maps `null` -> `Ignored`, receipt (incl. duplicate) -> `Stored`; propagates cancellation and storage failures.
- `DispatchOnceAsync` enforces single-flight overlap (`Busy`, released in `finally`), runs one pass with batch 8 / 2 min leases per lane using independent ephemeral cursors (updated only on normal completion), maps discovery/item failures, `Ambiguous`, and `ReleasedForRetry` on either lane to `Degraded`, and propagates cancellation.

## Cleanup, limitations, pending checks

- Retained `.artifacts/p3runtime/{red,red-2,final}` for Codex review; no temporary files created outside `.artifacts/`.
- Offline verification only: no PostgreSQL, no live host, no outbound HTTP requests executed. Integration/API host wiring remains deferred to later steps per plan.
- No commits, formatting runs, or unrelated edits were performed. All writes and commands have stopped.
