# P3-TELEGRAM-MESSAGE-MATCH — Antigravity report

- Task: `P3-TELEGRAM-MESSAGE-MATCH` (`feat/telegram-ai`, base `ae9aad4`)
- Outcome: `completed`
- `tests_final`: `true`
- `commands_stopped`: `true`
- Environment: 16 logical CPUs, `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, PS `5.1.26100.9168`, step timeout `900s`, poll `200ms`.

## Deliverables (new files only)

- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramConversationMatchOutcome.cs` — internal enum: `NoMatch`, `SameInbox`, `DuplicateUpdate`, `Conflict`.
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramConversationMatchCandidate.cs` — immutable internal record matching the compact `brew.conversation_message` projection; overrides `ToString()` to redact `Text` (`[redacted]`) and emit `HasBotKey` instead of raw `BotKey`.
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramConversationMatchClassifier.cs` — pure internal static classifier (no DB, DI, or public API; no caller target conversation so replays attach to original even after rotation). Validates trusted `botKey` (nonblank, trimmed, NUL-free), receipt fence/IDs/UTC lease offset, bound message correlation/owner/private `sender == chat`/positive `TelegramMessageId`/optional `VerifiedBotKey` ordinal match/nonblank NUL-free text, and non-null candidate list. Returns `NoMatch` only for valid input with 0 rows; `Conflict` for any invalid input, null element, >1 rows (split collision/ambiguity), missing/empty IDs, owner or identity mismatch/remap, non-`User`/`Text`, incomplete/mismatched tuple (ordinal `botKey`), or non-exact ordinal `Text`; `SameInbox` or `DuplicateUpdate` otherwise. Returns only the enum (never candidate content); doc remarks note no authorization inference and `NoMatch` after insert conflict cannot authorize a second insert.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TelegramConversationMatchTests.cs` — 89 test cases covering enum surface, `NoMatch` (with `VerifiedBotKey` null and matching), `SameInbox`/`DuplicateUpdate` (incl. rotated conversation and preserved whitespace/unicode), split collision and duplicate rows, null list/element, all invalid inputs with 0 and 1 candidate, candidate mismatches/remaps/malformed tuples/altered body/whitespace/identical body with different message id, and `ToString()` redaction.

## Verification

- Initial RED attempt (superseded compile error `CS0051` on public `[Theory]` parameter taking internal enum, fixed to `string` + `Enum.Parse`):
  - `powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramConversationMatch' -Phase baseline -OutDir .artifacts/p3match/red -SkipFull` → exit `1`, build `31.87s` (0w/1e, `.artifacts/p3match/red/build.log`).
- Behavioral RED (`-OutDir .artifacts/p3match/red-2`, unimplemented stub returning `(TelegramConversationMatchOutcome)(-1)` and default record `ToString()`):
  - `powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramConversationMatch' -Phase baseline -OutDir .artifacts/p3match/red-2 -SkipFull` → exit `1`, build `23.04s` (0w/0e).
  - focused (`TelegramConversationMatch`): Failed, 1/88/0 (passed/failed/skipped), `4.1s`, exit `1`. Sample: `DuplicateUpdate` expected, `-1` actual (`.artifacts/p3match/red-2/focused.log`, `.artifacts/p3match/red-2/trx-focused/focused.trx`).
- Final GREEN (`-OutDir .artifacts/p3match/final`, no subsequent edits to code/tests/build inputs):
  - `powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramConversationMatch' -Phase final -OutDir .artifacts/p3match/final` → exit `0`, `ALL_PASSED=True`, `CONCURRENT_WALL=65.27s`.
  - diff-check / diff-check-staged / git-status: exit `0` (`0.25s` / `0.21s` / `0.22s`).
  - build (`Release`): exit `0`, `34.96s`, warnings `0`, errors `0`.
  - focused (`infra`, `FullyQualifiedName~TelegramConversationMatch`): Passed, 89/0/0, `3.52s`, exit `0` (`.artifacts/p3match/final/trx-focused/focused.trx`).
  - `BrewBotApp.Application.Tests` (concurrent): Passed, 1961/0/0, `5.97s`, exit `0` (`.artifacts/p3match/final/trx-app/app.trx`).
  - `BrewBotApp.Infrastructure.Tests` (concurrent): Passed, 4123/0/0, `65.28s`, exit `0` (`.artifacts/p3match/final/trx-infra/infra.trx`).
  - Summary/env/logs: `.artifacts/p3match/final/summary.json`, `.artifacts/p3match/final/env.txt`.

## Limitations, unselected checks, cleanup

- No DB, SQL query projection, integration tests, DI wiring, or external calls were in scope or executed.
- CSharpier/formatter check was not run (runs in pre-commit per repo rules).
- Retained ignored evidence directories for Codex review: `.artifacts/p3match/red`, `.artifacts/p3match/red-2`, `.artifacts/p3match/final`. No temp files or DB resources created outside `.artifacts/`.
- Confirmed no active task commands or writes remain; no commits created; `STOP` absent.
