# P3-TELEGRAM-REPLIES — Antigravity report

Branch: `feat/telegram-ai` (base `353736e`), no commits, no DB/external calls, no DI/host/package changes.

## Deliverables

- [TelegramSlashReplyFormatter.cs](../../../server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashReplyFormatter.cs) — internal static `TryFormat(Guid expectedInboxId, BrewDaySlashRouteResult? result)` with `MaxMessageUtf16Length = 4096`; validates outer/inner correlation and variant/pagination consistency; suppresses `NotACommand`, auth/denied, unsupported update, and non-reply turn outcomes; formats `/status`, `/timers`, `/stock`, `SessionSelectionRequired`, unsupported slash (`/status, /timers, /stock`), and generic unavailable replies without leaking `ReplyText`, errors, stack/traces, or internal IDs.
- [TelegramSlashReplyTextNormalizer.cs](../../../server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashReplyTextNormalizer.cs) — single-line plain-text normalization collapsing line/tab/space separators to ASCII space, dropping `Control`/`Format` (including bidi overrides/isolates, ZWSP/BOM, supplementary `Cf`), replacing lone UTF-16 surrogates with `U+FFFD`, and preserving valid emoji surrogate pairs.
- [TelegramSlashReplyFormatterTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSlashReplyFormatterTests.cs) — 26 tests covering contract reflection, correlation/suppression/inconsistent variants, failures, stage/step/kind localization and neutral unknowns, UTC formatting without sent-notification claims, exact Russian decimal formatting across 6 cultures, empty vs partial/past-the-end pages, anti-forging/Unicode normalization, 4096 UTF-16 truncation (including single oversized emoji row and exact 4096/+1 boundary), and offline `TelegramPrivateSlashProcessor -> TelegramSlashReplyFormatter` flow.

## Gates and evidence

`tests_final`: `true` (all final tests passed on unchanged final inputs; no code/test edits after `final`).
Environment (`.artifacts/p3reply/final/env.txt`): CPU=16, Release, `MaxCpuCount=0`, `MaxParallelThreads=0`, PowerShell 5.1.26100.9168, `StepTimeoutSeconds=900`.

- RED attempt 1 (`scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3reply/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramSlashReply' -SkipFull`): build failed (4 compile errors in test fakes), exit 1. Log: `.artifacts/p3reply/red/build.log`.
- RED attempt 2 (`scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3reply/red-2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramSlashReply' -SkipFull`): build failed (9 compile errors in test record/enum constructors), exit 1. Log: `.artifacts/p3reply/red-2/build.log`.
- Behavioral RED (`scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3reply/red-3 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramSlashReply' -SkipFull`): build passed (warnings=0, errors=0, 24.28s); focused failed 1/25/0 (executed 26, 4.9s, exit 1). First failure: `TryFormat_bounds_large_output_to_4096_...` — `Assert.NotNull() Failure: Value is null`. Log: `.artifacts/p3reply/red-3/focused.log`; TRX: `.artifacts/p3reply/red-3/trx-focused/focused.trx`. (3 of 25 failures hit `Assert.Single` in test helper `CreateRouteResult` due to record copy constructor; fixed alongside implementation before final run.)
- Final (`scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3reply/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`): exit 0, `ALL_PASSED=True`, `CONCURRENT_WALL=73.31s`. Summary: `.artifacts/p3reply/final/summary.json`.
  - `diff-check` / `diff-check-staged` / `git-status`: passed, 0.25s / 0.21s / 0.21s, exit 0.
  - `build`: passed, warnings=0, errors=0, 39.27s, exit 0. Log: `.artifacts/p3reply/final/build.log`.
  - `focused` (`FullyQualifiedName~Telegram`, infra): passed, 517/0/0 (executed 517), 11.27s, exit 0. TRX: `.artifacts/p3reply/final/trx-focused/focused.trx`.
  - `app` (`Application.Tests`): passed, 1961/0/0 (executed 1961), 8.09s, exit 0. TRX: `.artifacts/p3reply/final/trx-app/app.trx`.
  - `infra` (`Infrastructure.Tests`): passed, 4310/0/0 (executed 4310), 73.32s, exit 0. TRX: `.artifacts/p3reply/final/trx-infra/infra.trx`.

## Limitations, deferred checks, and cleanup

- Formatting runs in pre-commit (not run in task gates per `csharp.md`); `skip_style=true` in `summary.json`.
- No DB/integration/PostgreSQL tests selected (pure offline formatter; no read/write DB path changed).
- Delivery, parse mode selection, splitting across multiple messages, DI registration, and host wiring are out of scope.
- Single rows exceeding 4096 UTF-16 units are omitted in full with an explicit truncation notice (never sliced); `Status` omits `"Следующие шаги: нет"` if earlier steps already truncated.
- Retained evidence: `.artifacts/p3reply/` (`red`, `red-2`, `red-3`, `final`). Cleanup failures: none. No background resources created.
- Confirmation: all task writes and commands have stopped before publishing `RESULT`.
