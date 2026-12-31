# P3-MODEL-HTTP — Antigravity report

- Task: `P3-MODEL-HTTP` (base `d340122`, branch `feat/telegram-ai`)
- Status: `completed`
- `tests_final`: `true`
- Commands stopped: `true`

## Changes (new files only; no tracked files modified)

- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionHttpException.cs` — internal fixed sanitized exception (no inner exception).
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionHttpConfiguration.cs` — eager validation (RFC 6750/9110 `token68` bearer key `<=512`, model `[A-Za-z0-9._:-]` length `1..128`, positive token cap, `timeout <= 60s`), fixed endpoint `https://api.openai.com/v1/chat/completions`, `MaxResponseBytes = 128 * 1024`, `MaxResponseHeadersLengthKb = 16`.
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionHttpModel.cs` — internal stateless disposable adapter implementing `IInventoryDomainDiscoveryModel` and `IInventoryTextTurnModel` over one owned `HttpMessageInvoker` (`disposeHandler: true`), HTTP/1.1 exact POST, per-request headers, no retry/fallback/redirects/proxy/cookies/credentials/decompression/tracing headers, finite pooled connection lifetime (`2m`, idle `30s`), single `TimeProvider`-linked deadline covering send, headers, and bounded stream read, late-success rejection with unconditional abandoned-task disposal, and redacted `ToString()`.
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionModelServiceCollectionExtensions.cs` — explicit opt-in `AddChatCompletionModels(string apiKey, string model, int maxCompletionTokens, TimeSpan timeout)` with eager validation, unkeyed conflict rejection without partial mutation, lazy singleton aliases for both ports, no config/env/hosted services/HttpClient registrations.
- `server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionHttpModelTests.cs` — fake-handler/canned-stream tests covering both modes, exact wire request, real discovery -> step -> replay flow, valid usage on unusable choice, local preflight zero usage vs unsettled HTTP failure via `InventoryTextTurnHandler`, non-200/content-type/charset/encoding/declared-length/oversized-stream/malformed-response/transport/provider-cancel handling, caller cancellation, virtual timeout incl. body and late-success disposal race, concurrency isolation, disposal, canary redaction, and `SocketsHttpHandler` policy.
- `server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionHttpDiTests.cs` — public surface, invalid config/lengths/timeouts without mutation or leaks, unkeyed conflict rejection and keyed coexistence, lazy singleton alias/no extra services/idempotent disposal, and opt-in composition with Telegram ordinary runtime under `ValidateScopes`/`ValidateOnBuild`.

## Local preflight vs unknown usage

- Confirmed `ChatCompletionRequestException` before any HTTP send (e.g. tiny token grant or invalid request input) returns `(null, null, Actual(0, 0))` with zero handler invocations so `InventoryTextTurnHandler` settles `0` tokens and returns `ModelFailed` (no dangling reservation).
- After any attempted HTTP send, unknown usage (non-200 status, bad/duplicate content-type or non-UTF-8 charset, any content-encoding, declared `Content-Length > 128 KiB`, stream read/parse error, transport error, internal deadline timeout, or provider cancellation) throws sanitized `ChatCompletionHttpException` with no inner exception (leaving the reservation unsettled). Only requested caller cancellation propagates `OperationCanceledException(callerToken)`. Valid envelopes with known usage on unusable choices preserve `Actual` usage intact.

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- Baseline RED (`./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelhttp/red-2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionHttp' -SkipFull`): build exit 0 (0w/0e, 26.08s); `focused` exit 1, 1 passed / 88 failed / 0 skipped (4.51s) — behavioral `NotImplementedException`/assertion failures on scaffolds. TRX: `.artifacts/p3modelhttp/red-2/trx-focused/focused.trx`. (Prior `.artifacts/p3modelhttp/red` had a single raw-string typo CS9007 in test fixture, fixed before `red-2`.)
- Final (`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelhttp/final-3 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'`):
  - `diff-check`: pass, exit 0, 0.25s; `diff-check-staged`: pass, exit 0, 0.21s; `git-status`: pass, exit 0, 0.21s.
  - `build`: pass, exit 0, 0 warnings / 0 errors, 33.56s.
  - `focused` (`ChatCompletion`): pass, 237 passed / 0 failed / 0 skipped, 4.1s, exit 0. TRX: `.artifacts/p3modelhttp/final-3/trx-focused/focused.trx`.
  - `app` (`Application.Tests`): pass, 2041 passed / 0 failed / 0 skipped, 5.57s, exit 0. TRX: `.artifacts/p3modelhttp/final-3/trx-app/app.trx`.
  - `infra` (`Infrastructure.Tests`): pass, 5118 passed / 0 failed / 0 skipped, 66.98s, exit 0 (concurrent wall 66.97s). TRX: `.artifacts/p3modelhttp/final-3/trx-infra/infra.trx`.
  - Summary: `.artifacts/p3modelhttp/final-3/summary.json` (`all_passed=true`, `tests_final_candidate=true`).
- Interim fix before `final-3`: raised test token budgets from 4000/5000/6000 to 20000 (Russian UTF-8 prompts exceeded conservative byte-based preflight), fixed `charset=""` raw header test setup and `NoContent`/request-disposal test checks, and removed the `if (!pendingTask.IsCompleted)` guard in `AwaitWithDisposalOnCancel` so racing late completions are always observed and disposed (fixing the leak caught by the virtual-timeout test).

## Cleanup, limitations & unselected checks

- Removed diagnostic `--blame-hang` dump (`server/tests/BrewBotApp.Infrastructure.Tests/TestResults` and temp dump folder). Retained `.artifacts/p3modelhttp/{red,red-2,final,final-2,final-3}` for Codex review.
- Offline fake-handler/canned-stream tests only; no live OpenAI/Telegram/DB calls, no formatting/pre-commit hook check, no commit/push.
- Host-level logging/diagnostic listener suppression and opt-in host wiring remain outside this task.
- All task writes and commands have stopped.
