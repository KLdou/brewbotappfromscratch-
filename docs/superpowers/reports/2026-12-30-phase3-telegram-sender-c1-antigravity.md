# P3-TELEGRAM-SENDER-C1 — Antigravity report

- Branch: `feat/telegram-ai` (base `daf96a7`, no commits made)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f` | Task: `P3-TELEGRAM-SENDER-C1` (correction round `1`)
- Outcome: `completed` | `tests_final: true` | `commands_stopped: true`

## Files changed (allowlist only)

- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramPlainTextSender.cs` (guarded `using var response`, removed `await using` on cached body stream and unguarded `finally`)
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramPlainTextSenderTests.cs` (added `faultOnDispose` on `TrackedContent`, 3 throwing-dispose test cases, asserted `StreamDisposeCalls == 1`, moved timeout token cancellation assertions outside sender)
- `docs/superpowers/reports/2026-12-30-phase3-telegram-sender-c1-antigravity.md` (this report)
- Prior `TelegramReplyDeliveryWorkerTests.cs` (+192 lines) and `2026-12-30-phase3-telegram-sender-antigravity.md` preserved unchanged.

## C1 changes

- Replaced nullable `response` + unguarded `finally { response?.Dispose(); }` with `using var response` inside the guarded `try` so exceptions thrown from `response.Dispose()` / `content.Dispose()` are redacted to `Ambiguous/null` or replaced with a fresh `OperationCanceledException(callerToken)` with no inner exception when caller cancellation is requested.
- Removed `await using` from `response.Content.ReadAsStreamAsync(...)` so response/content owns its cached read stream and disposes it once (all 6 cached-stream assertions tightened from `>= 1` to `Assert.Equal(1, content.StreamDisposeCalls)`).
- Added synthetic throwing `content.Dispose()` tests covering valid 200 response (`Ambiguous/null`) and caller cancellation during send (`cancelDuringRead: false`) and during body read (`cancelDuringRead: true`).
- Removed `Assert.True(token.IsCancellationRequested)` from inside `OnSend` and `onReadWithToken` callbacks in timeout tests; captured `observedToken` and `canceledAfterAdvance` and asserted both outside the sender so `catch (Exception)` cannot swallow assertion failures.

## Verification

Environment (`.artifacts/p3senderc1/final/env.txt`): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `STEP_TIMEOUT_SECONDS=900`, `PS_VERSION=5.1.26100.9168`, `CONCURRENT_WALL=63.03s`.

- Behavioral RED (`p3senderc1/red`):
  - Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3senderc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramPlainTextSender|FullyQualifiedName~TelegramReplyDeliveryWorker' -SkipFull`
  - `build`: PASS, `warnings=0 errors=0`, `8.28s`, exit `0`
  - `focused`: FAIL (expected behavioral RED), `91/106 passed, 15 failed, 0 skipped`, `4.3s`, exit `1`
  - Failures matched scope exactly: 3 new throwing `Dispose` tests (valid response leaked `HttpRequestException` with synthetic URI and inner secret; both caller-cancellation cases threw `HttpRequestException` instead of `OperationCanceledException`) plus 12 existing body-read tests failing `Assert.Equal(1, content.StreamDisposeCalls)` due to double disposal.
- Final run (`p3senderc1/final`, unchanged final inputs, `ALL_PASSED=True`, `tests_final_candidate=true`):
  - Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3senderc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`
  - `diff-check` / `diff-check-staged` / `git-status`: PASS, `0.26s`/`0.21s`/`0.22s`, exit `0`
  - `build`: PASS, `warnings=0 errors=0`, `12.45s`, exit `0`
  - `focused` (`infra`, `FullyQualifiedName~Telegram`): PASS, `744/744 passed, 0 failed, 0 skipped`, `10.99s`, exit `0`
  - `app` (`Application.Tests`): PASS, `1965/1965 passed, 0 failed, 0 skipped`, `4.94s`, exit `0`
  - `infra` (`Infrastructure.Tests`): PASS, `4542/4542 passed, 0 failed, 0 skipped`, `63.04s`, exit `0`

## Retained evidence

- C1 RED: `.artifacts/p3senderc1/red/{summary.json,build.log,focused.log,trx-focused/focused.trx}`
- C1 Final: `.artifacts/p3senderc1/final/{summary.json,env.txt,git-status.txt,build.log,focused.log,app.log,infra.log,trx-focused/focused.trx,trx-app/app.trx,trx-infra/infra.trx}`
- Prior evidence preserved untouched: `.artifacts/p3sender/{red-4,final-2}/summary.json` verified present.

## Limitations, unselected checks & cleanup

- Same host requirement applies: disabling sensitive HTTP tracing middleware, request logging, and diagnostic listeners that could capture request URIs containing bot tokens.
- No DB, network, real sockets, DI activation, live credentials, or commits performed; `csharpier` runs at pre-commit, not in task gates.
- Cleanup: no stray files, DBs, or background processes; all task writes and commands stopped before `RESULT`.
