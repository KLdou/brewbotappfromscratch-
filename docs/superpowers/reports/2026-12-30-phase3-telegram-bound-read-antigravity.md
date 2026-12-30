# P3-TELEGRAM-BOUND-READ Antigravity Report

- **Task**: `P3-TELEGRAM-BOUND-READ` — load private text only for a verified current claim
- **Plan**: `docs/superpowers/plans/2026-12-30-phase3-telegram-bound-read.md`
- **Branch**: `feat/telegram-ai`
- **Outcome**: `completed`
- **tests_final**: `true`

## Files Created (In Scope Only)
- `server/src/BrewBotApp.Infrastructure/Repositories/ITelegramInboxBoundReader.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramInboxBoundMessage.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramInboxBoundPayloadCodec.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramInboxBoundReader.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TelegramInboxBoundTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramInboxBoundDatabaseTests.cs`
- `docs/superpowers/reports/2026-12-30-phase3-telegram-bound-read-antigravity.md`

No existing tracked files, DI registrations, logging, dispatch, schema, writes, lease transitions, credentials, or git staging/commits were modified.

## Implemented Behavior
- Internal scoped `ITelegramInboxBoundReader` / `TelegramInboxBoundReader` taking `IUnitOfWork`, `BrewBotDbContext`, `TimeProvider`, and `ITelegramIdentityResolver`. `TryReadAsync(string botKey, TelegramInboxBindReceipt receipt, CancellationToken)` returns `TelegramInboxBoundMessage(TelegramSlashMessage Message, long TelegramMessageId)?` with no raw JSON exposure and never accepts caller text or chat IDs.
- Validates `botKey` via `TelegramInboxLockedRow.ValidateBotKey`, checks cancellation, and returns `null` for malformed receipts (`null`, null fence, empty GUIDs, non-positive `ConcurrencyVersion`, non-UTC `LeaseUntil`) before any DB/tracker/resolver I/O.
- Uses clean-scope guard, dedicated `IUnitOfWork` transaction, `TelegramInboxLockedRow.LoadForUpdateAsync`, and `RollbackCleanAsync` on every read and denial path (never writes or commits).
- After lock, verifies exact `BotKey`, `HasLiveMatchingFence`, exact stored `VerifiedUserId`, and positive private `TelegramUserId == ChatId`; calls `ITelegramIdentityResolver` with the stored sender ID only; rechecks `HasLiveMatchingFence` after async resolution and requires exact match on both `VerifiedOwnerUserId` and `IdentityId`.
- Only after identity verification decodes `row.RawUpdate` via pure `TelegramInboxBoundPayloadCodec.TryDecode`: exact case-sensitive object with only `message_id` (positive Int64 JSON number, rejects floats/exponents/overflow/wrong kinds/duplicates) and `text` (non-blank string without NUL, preserves exact whitespace/newlines/Unicode).
- Releases lock with `RollbackCleanAsync` and rechecks `HasLiveMatchingFence` and cancellation before returning; errors and cancellation propagate cleanly with row detached and owned `RawUpdate` disposed.

## Behavioral RED Evidence (Stubs Returning `false` / `null`)
- Initial offline RED attempt (`.artifacts/p3bound/red`): compile failed (`CS0050`/`CS0051`, `2` errors, `0` warnings, `32.31s`, exit `1`) because `MalformedReceipts()` exposed `internal TelegramInboxBindReceipt` in a `public` method signature; fixed by using case-name `[InlineData]`.
- Offline RED (`.artifacts/p3bound/red-2`, `scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3bound/red-2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramInboxBound' -SkipFull`): `build` exit `0` (`21.87s`, `0` warnings/`0` errors); `focused` (`Infrastructure.Tests`): `Failed`, `44/57` passed (no-op invalid-payload/malformed-receipt denials), `13` failed (`4` valid codec + `6` invalid `botKey` + `1` pre-canceled + `1` dirty/pretracked + `1` active-tx/UoW error), `0` skipped, `9.82s`, exit `1` (`.artifacts/p3bound/red-2/trx-focused/focused.trx`, `.artifacts/p3bound/red-2/summary.json`).
- Owned PG RED (`.artifacts/p3boundpg/red-fd2a4776f1b94562a77f331d592de149`, `FullyQualifiedName~TelegramInboxBound`, `--no-build --no-restore`): `Failed`, `1/4` passed (no-op stale/wrong-bot/expired denials), `3` failed (`Assert.NotNull`, `Assert.Throws`, and `ConcurrencyVersion` `3` vs `5` in test setup), `0` skipped, `16.785s`, exit `-1` (`.artifacts/p3boundpg/red-fd2a4776f1b94562a77f331d592de149/trx/telegram-inbox-bound-red.trx`). Fixed the test setup to mutate `raw_update`/`chat_id` via `ExecuteSqlInterpolatedAsync` (preserving `concurrency_version = 3` so payload/chat checks actually execute with live fence) and assert `badPayloadSpy.ResolveCalls == 1` and `badChatSpy.ResolveCalls == 0`. Cleanup exit `0` (`0.157s`, `HasFailures: false`, `Findings: []`).

## Final Verification Evidence (`tests_final=true`, No Edits After Final Build)
- **CPU / Concurrency**: `16` logical CPUs; single Release solution build (`-m`, `0` warnings/`0` errors); `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; concurrent `Application.Tests` + `Infrastructure.Tests` wall `61.53s`.
- Offline final gate (`.artifacts/p3bound/final`, `scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3bound/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramInbox'`): `diff-check` (`0.24s`), `diff-check-staged` (`0.21s`), and `git-status` (`0.22s`) exit `0`; `build` exit `0` (`34.39s`, `0` warnings/`0` errors).
  - `focused` (`Infrastructure.Tests`, `FullyQualifiedName~TelegramInbox`): `Completed`, `184/184` passed, `0` failed, `0` skipped, `8.98s`, exit `0` (`.artifacts/p3bound/final/trx-focused/focused.trx`).
  - `app` (`BrewBotApp.Application.Tests`): `Completed`, `1945/1945` passed, `0` failed, `0` skipped, `5.76s`, exit `0` (`.artifacts/p3bound/final/trx-app/app.trx`).
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Completed`, `4009/4009` passed, `0` failed, `0` skipped, `61.54s`, exit `0` (`.artifacts/p3bound/final/trx-infra/infra.trx`).
- Owned PG final (`.artifacts/p3boundpg/final-79cd1808170d41e1859913d2e06f48fe`, `--no-build --no-restore`, `BREWBOT_TEST_ENV_FILE` set to repo `.env`, redacted):
  - `pg-final` (`Postgres.IntegrationTests`, `FullyQualifiedName~TelegramInboxBound`): `Completed`, `4/4` passed, `0` failed, `0` skipped, `16.082s`, exit `0` (`.artifacts/p3boundpg/final-79cd1808170d41e1859913d2e06f48fe/trx/telegram-inbox-bound-final.trx`).
  - `cleanup`: exit `0` (`0.159s`, `HasFailures: false`, `Findings: []`), `0` leftover ownership markers in `.artifacts/owned-test-databases/` (`.artifacts/p3boundpg/final-79cd1808170d41e1859913d2e06f48fe/cleanup-report.json`).

## Skipped Gates, Retained Artifacts & Confirmation
- Skipped/unselected per plan: unfiltered `Postgres.IntegrationTests`, `RoundTrip.IntegrationTests`, `Get.IntegrationTests`, `BrewingCalculations.Tests`, persistent GET DB, live Telegram, and pre-commit style formatting.
- Retained all `.artifacts/p3bound/*` and `.artifacts/p3boundpg/*` logs, TRX, exit/elapsed, and cleanup reports for Codex review. All task writes and commands have stopped prior to publishing `RESULT`.
