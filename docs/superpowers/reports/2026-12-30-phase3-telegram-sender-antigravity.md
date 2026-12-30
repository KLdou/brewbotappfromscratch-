# P3-TELEGRAM-SENDER — Antigravity report

- Branch: `feat/telegram-ai` (base `daf96a7`, no commits made)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f` | Task: `P3-TELEGRAM-SENDER`
- Outcome: `completed` | `tests_final: true` | `commands_stopped: true`

## Files changed (allowlist only)

- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramPlainTextSender.cs` (new)
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramPlainTextSenderTests.cs` (new)
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramReplyDeliveryWorkerTests.cs` (+192 lines: composed worker + real sender tests)
- `docs/superpowers/reports/2026-12-30-phase3-telegram-sender-antigravity.md` (this report)

## Implementation summary

- `internal sealed class TelegramPlainTextSender : ITelegramPlainTextSender, IDisposable` bound to one bot key/token and finite positive timeout `<= 5 min`.
- `Create(...)` validates config before allocating `SocketsHttpHandler` (`AllowAutoRedirect=false`, `UseCookies=false`, `Credentials=null`, `DefaultProxyCredentials=null`, `PreAuthenticate=false`, `AutomaticDecompression=None`) wrapped in `HttpMessageInvoker` (`disposeHandler: true`). Internal ctor accepts owned `HttpMessageHandler` and optional `TimeProvider` for deterministic offline tests.
- Token validation strictly enforces ASCII digits, `:`, then one or more ASCII letters/digits/`_`/`-`; bot key uses `TelegramInboxLockedRow.ValidateBotKey`. Safe exception messages and redacted `ToString()` never expose key, token, URI, request, or response.
- `SendPlainTextAsync` checks caller cancellation first, validates non-null request, bot key, ordinal bot match, codec encoding (`TelegramSendMessageCodec.Encode`), and disposed state, then issues exactly one `POST https://api.telegram.org/bot{token}/sendMessage` with `application/json` bytes and no extra headers.
- Entire attempt (send + stream read) is bounded by linked `CancellationTokenSource` (`caller` + `timeoutCts` on `TimeProvider`). Non-200/redirect returns `Ambiguous/null` without reading body. HTTP 200 streams into `DecodeAsync`. Caller cancellation throws fresh `OperationCanceledException(callerToken)` with no inner error. All other failures (timeout, unrelated cancel, transport fault, malformed/oversized/wrong chat) return `Ambiguous/null`; never `RetryableNotSent`. Request, response/content, body stream, and linked CTS are disposed on all outcomes.

## Verification

Environment (`.artifacts/p3sender/final-2/env.txt`): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `STEP_TIMEOUT_SECONDS=900`, `PS_VERSION=5.1.26100.9168`, `CONCURRENT_WALL=66.68s`.

- RED baseline (`red-4`, compilable behavioral stub, no `NotImplementedException`):
  - Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3sender/red-4 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramPlainTextSender|FullyQualifiedName~TelegramReplyDeliveryWorker' -SkipFull`
  - `build`: PASS, `warnings=0 errors=0`, `7.71s`, exit `0`
  - `focused`: FAIL (expected behavioral RED), `32/103 passed, 71 failed, 0 skipped`, `4.3s`, exit `1` — first failure: `TelegramPlainTextSenderTests.SendPlainTextAsync_RedirectOrNon200_ReturnsAmbiguousWithoutReadingBodyOrRetrying(statusCode: InternalServerError)`; log: `.artifacts/p3sender/red-4/focused.log`
  - Earlier stub attempts failed to compile and were discarded in `.artifacts/p3sender/{red,red-2,red-3}`: `UseDefaultCredentials` absent on `SocketsHttpHandler`, raw string `$$"""...}}}` CS9007, and `HttpRequestMessage.RegisterForDispose` absent.
- Prior final attempt (`final`, before test-only `StreamDisposeCalls` fix):
  - `build`: PASS (`warnings=0 errors=0`, `12.37s`, exit `0`); `focused`: FAIL `729/741 passed, 12 failed, 0 skipped`, `10.9s`, exit `1` (all 12 were `Assert.Equal(1, content.StreamDisposeCalls)` returning `2` because both `await using var body` and `response.Dispose()` dispose the cached content stream; updated to `>= 1`).
- Final run (`final-2`, unchanged final inputs, `ALL_PASSED=True`, `tests_final_candidate=true`):
  - Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3sender/final-2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`
  - `diff-check` / `diff-check-staged` / `git-status`: PASS, `0.25s`/`0.21s`/`0.22s`, exit `0`
  - `build`: PASS, `warnings=0 errors=0`, `7.04s`, exit `0`
  - `focused` (`infra`, `FullyQualifiedName~Telegram`): PASS, `741/741 passed, 0 failed, 0 skipped`, `10.28s`, exit `0`
  - `app` (`Application.Tests`): PASS, `1965/1965 passed, 0 failed, 0 skipped`, `5.77s`, exit `0`
  - `infra` (`Infrastructure.Tests`): PASS, `4539/4539 passed, 0 failed, 0 skipped`, `66.69s`, exit `0`

## Retained evidence

- RED: `.artifacts/p3sender/red-4/{summary.json,build.log,focused.log,trx-focused/focused.trx}`
- Final: `.artifacts/p3sender/final-2/{summary.json,env.txt,git-status.txt,build.log,focused.log,app.log,infra.log,trx-focused/focused.trx,trx-app/app.trx,trx-infra/infra.trx}`

## Limitations, unselected checks & cleanup

- Hosts activating this sender must also disable sensitive HTTP tracing middleware, request logging, and diagnostic listeners that could capture request URIs containing bot tokens.
- No DI activation, live Telegram HTTP call, real sockets, credentials, or DB/integration tests were performed (none in scope).
- Code formatting (`csharpier`) runs at pre-commit, not in task gates.
- Cleanup: no stray files, DBs, or processes; no task writes or commands remain running.
