# P3-MODEL-HTTP-C1 — Antigravity report

- Task: `P3-MODEL-HTTP-C1` (correction round 1, base `d340122`, branch `feat/telegram-ai`)
- Status: `completed`
- `tests_final`: `true`
- Commands stopped: `true`

## Changes (assigned files only; prior files & evidence preserved)

- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionHttpModel.cs`:
  - `ExecuteAsync` (`ReadAsStreamAsync` await): pass `static lateStream => lateStream?.Dispose()` to `AwaitWithDisposalOnCancel` so a stream completing after timeout/caller cancellation is disposed even after `response` has been disposed, while normal completion continues to rely on `response` owning and disposing the cached stream once. Late faults remain observed by `ObserveAndDisposeLater`.
  - `HasSingleJsonContentType`: replaced `.CharSet` first-match check (`IsUtf8OrAbsent`) with `HasValidOptionalUtf8Charset(contentType)` + `IsUtf8`, iterating every `charset` parameter (case-insensitive) to reject duplicate, conflicting, or valueless `charset` parameters before reading the body while preserving optional single quoted/unquoted `utf-8`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionHttpModelTests.cs`:
  - Added `DeferredStreamContent` (returns deferred `Task<Stream>`, ignores cancellation, tracks disposal).
  - Added pending stream acquisition tests: virtual timeout, caller cancellation (both verifying prompt failure, single call/no retry, content disposed before stream completion, late stream disposed once, zero bytes read), late fault observation via `UnobservedTaskException` filtered by exact exception reference, and deferred stream completing before timeout (response disposes stream once, body read).
  - Added raw `Content-Type` header theories: 11 ambiguous/invalid cases (duplicate/conflicting/valueless/empty/quoted-space `charset`) and 7 valid optional single quoted/unquoted `utf-8` cases (including extra non-charset parameter).

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`, `STEP_TIMEOUT_SECONDS=900`.

- Baseline RED (`./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelhttpc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionHttp' -SkipFull`):
  - `diff-check`: pass, exit 0, 0.24s; `diff-check-staged`: pass, exit 0, 0.22s; `git-status`: pass, exit 0, 0.22s.
  - `build`: pass, exit 0, 0w/0e, 25.45s.
  - `focused` (`ChatCompletionHttp`): fail (expected RED), 101 passed / 10 failed / 0 skipped, 7.17s, exit 1. TRX: `.artifacts/p3modelhttpc1/red/trx-focused/focused.trx`; log: `.artifacts/p3modelhttpc1/red/focused.log`.
  - RED failures: all 8 duplicate/conflicting/valueless raw `charset` cases read the 2-byte body instead of rejecting (`Expected: 0, Actual: 2`); both pending stream timeout and caller-cancel cases did not dispose the late stream (`Expected: True, Actual: False`).
- Final (`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelhttpc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'`):
  - `diff-check`: pass, exit 0, 0.27s; `diff-check-staged`: pass, exit 0, 0.21s; `git-status`: pass, exit 0, 0.21s.
  - `build`: pass, exit 0, 0w/0e, 38.36s.
  - `focused` (`ChatCompletion`): pass, 259 passed / 0 failed / 0 skipped, 4.31s, exit 0. TRX: `.artifacts/p3modelhttpc1/final/trx-focused/focused.trx`.
  - `app` (`Application.Tests`): pass, 2041 passed / 0 failed / 0 skipped, 4.72s, exit 0. TRX: `.artifacts/p3modelhttpc1/final/trx-app/app.trx`.
  - `infra` (`Infrastructure.Tests`): pass, 5140 passed / 0 failed / 0 skipped, 63.12s, exit 0 (concurrent wall 63.11s). TRX: `.artifacts/p3modelhttpc1/final/trx-infra/infra.trx`.
  - Summary: `.artifacts/p3modelhttpc1/final/summary.json` (`all_passed=true`, `tests_final_candidate=true`).

## Cleanup, limitations & unselected checks

- Retained `.artifacts/p3modelhttpc1/{red,final}` and prior `.artifacts/p3modelhttp/` evidence untouched.
- No extra artifacts, commits, pushes, package changes, or external/live network/DB calls.
- Pre-commit formatting hook (`csharpier`/IDE0009) not executed in task gates.
- All task writes and commands have stopped.
