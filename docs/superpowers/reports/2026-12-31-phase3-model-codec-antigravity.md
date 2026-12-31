# P3-MODEL-CODEC Report (Antigravity)

- Task: `P3-MODEL-CODEC` (base `d3e60e7`, branch `feat/telegram-ai`, session `29b5821d-9313-4875-adf2-2350d67b964f`)
- Claimed sequence: `1572` (`READY` 1571 -> `RUNNING` 1572); no commits, HTTP calls, secrets, registrations, package changes, activation, or persistence.
- `tests_final`: `true` (all assigned final checks passed on unchanged final inputs; no subsequent edits to code, tests, build inputs, configuration, or fixtures).

## Changes (Allowlist Only)
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionResponseException.cs` — internal sanitized exception deriving from `Exception` with no inner-exception constructor.
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionResponseReader.cs` — internal `ReadDiscoveryAsync` and `ReadStepAsync` over caller-owned nonseekable `Stream`:
  - Async partial reads up to 128 KiB UTF-8 + 1 sentinel byte (whitespace included), no `Length`/seek/dispose, no logs, no retries, caller `CancellationToken` checked before/during reads and before return.
  - Rejects unreadable/empty/oversized streams, invalid UTF-8/BOM, unpaired surrogates, comments, trailing commas/documents, non-object root, depth > 32, and duplicate decoded property names (ordinal per object including nested unknown fields).
  - Case-sensitive known keys; additive metadata tolerated; non-null `error`, invalid `object` (if present), non-array/missing `choices`, or invalid/overflowing `usage` throw static sanitized messages without provider data, IDs, or inner exceptions.
  - `usage`: `prompt_tokens` > 0 (Int32), `completion_tokens` >= 0 (Int32), `total_tokens` equal to Int64 sum; returns `InventoryTokenUsageKind.Actual` unchanged (even over budget).
  - Unusable choice on intact envelope with valid usage returns both payloads `null` with `Usage` intact so metered turns settle before `ModelFailed`.
  - Requires exactly 1 choice, `index == 0`, `role == "assistant"`, no non-null `refusal`/`audio`/`function_call`; `stop` requires nonblank string `content` unchanged and absent/null/`[]` `tool_calls`; `tool_calls` requires absent/null/`""` `content` and exactly 1 `function` call with nonblank `id`, `function.name`, and `function.arguments`.
  - Step returns proposal verbatim without reserializing; discovery accepts only `select_domain` with strict `{"domain":"<nonblank>"}` (no extra/duplicate keys) and never turns invalid calls into text.
- `server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionResponseReaderTests.cs` — synthetic deterministic unit tests for both paths, Unicode/surrogates, unusable choices with intact usage, additive metadata, case sensitivity, escaped duplicate keys, usage/overflow boundaries, bad UTF-8/BOM, depth 32/33, and redaction.
- `server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionResponseReaderStreamTests.cs` — null/unreadable streams, chunked nonseekable async reads, exact 128 KiB and +1 sentinel bounds, endless streams, pre/mid/pre-return cancellation, sanitized I/O and non-caller cancellation without retry.

## Verification Evidence
Environment: Release, 16 logical CPUs, `MaxCpuCount=0`, `MaxParallelThreads=0`, PS `5.1.26100.9168`, `StepTimeoutSeconds=900`, `skip_style=true` (formatting runs in pre-commit).

- Attempt 1 (compile error before RED): `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelcodec/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion' -SkipFull` -> exit 1 (`build` CS0509: `InvalidDataException` is sealed; switched base to `Exception`). Log: `.artifacts/p3modelcodec/red/build.log`.
- Behavioral RED: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelcodec/red2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion' -SkipFull`
  - `diff-check` exit 0 (0.25s), `diff-check-staged` exit 0 (0.22s), `git-status` exit 0 (0.22s), `build` exit 0 warnings=0 errors=0 (38.83s).
  - `focused` (infra, `FullyQualifiedName~ChatCompletion`): failed as expected, 2/126 passed, 124 failed (`NotImplementedException`), 0 skipped, 4.52s, exit 1; first failure: `ReadDiscoveryAsync_decodes_stop_text_reply_unchanged_with_absent_tool_calls` (`System.NotImplementedException`). Log/TRX: `.artifacts/p3modelcodec/red2/focused.log`, `.artifacts/p3modelcodec/red2/trx-focused/focused.trx`.
- Final GREEN: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelcodec/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'`
  - `diff-check` exit 0 (0.24s), `diff-check-staged` exit 0 (0.22s), `git-status` exit 0 (0.21s), `build` exit 0 warnings=0 errors=0 (38.35s).
  - `focused` (infra, `FullyQualifiedName~ChatCompletion`): passed, 126/126 passed, 0 failed, 0 skipped, 4.09s, exit 0. TRX: `.artifacts/p3modelcodec/final/trx-focused/focused.trx`.
  - `app` (concurrent): passed, 2041/2041 passed, 0 failed, 0 skipped, 5.53s, exit 0. TRX: `.artifacts/p3modelcodec/final/trx-app/app.trx`.
  - `infra` (concurrent): passed, 5007/5007 passed, 0 failed, 0 skipped, 65.31s, exit 0. TRX: `.artifacts/p3modelcodec/final/trx-infra/infra.trx`.
  - Concurrent wall: `65.3s`; `workerCpu`: `not recorded`; summary: `.artifacts/p3modelcodec/final/summary.json` (`all_passed=true`, `tests_final_candidate=true`).

## Retained Artifacts, Limitations, and Stop Confirmation
- Retained: `.artifacts/p3modelcodec/red`, `.artifacts/p3modelcodec/red2`, `.artifacts/p3modelcodec/final` (logs, `.exit`, `.elapsed`, TRX, `summary.json`, `env.txt`, `git-status.txt`).
- Cleanup: none performed; no temporary DBs or external resources created.
- Limitations / unselected checks: no live HTTP/provider calls, no DI registrations, no persistence/integration tests (none affected; codec is offline); CSharpier style check deferred to pre-commit hook.
- All task writes and background commands have stopped.
