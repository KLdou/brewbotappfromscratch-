# P3-DISPATCH — Antigravity report

- Branch: `feat/telegram-ai`, base `4b61de2`. No commits, schema changes, live DB runs, or external calls.
- `tests_final`: `true` (all final offline gates passed on unchanged final inputs).

## Delivered files (all `internal`)

- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramDispatchModels.cs`: bounded metadata-only `TelegramDispatchCandidate` (`QueueId`, `WorkId`, `CreatedAtUtc`), `TelegramDispatchCursor`, `TelegramDispatchPassRequest`, sanitized per-lane counts, and `TelegramDispatchPassResult`.
- `server/src/BrewBotApp.Infrastructure/Telegram/ITelegramDispatchCandidateReader.cs`: scoped read-only discovery port.
- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramDispatchPassRunner.cs`: single explicit async recovery pass for one bot; validates request, UTC clock, bounds (`1..32`), positive leases fitting UTC bounds, cursors, and cancellation before discovery; disposes each discovery scope before claims/work; runs inbox via `TelegramPrivateSlashProcessor.TryProcessAndStageAsync` (`target: null`, `inventoryGroupEnabled: true`) then reply discovery with fresh UTC cutoff and `TelegramReplyDeliveryWorker.TryDeliverAsync` passing original `MessageId` (`WorkId`); isolates item and discovery failures, preserves cursors on discovery failure, resets cursor on short page, advances on full page, deduplicates `WorkId`, bounds excess rows, and preserves cancellation. No background loop, timer, or sensitive logging.
- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramDispatchServiceCollectionExtensions.cs`: opt-in `AddTelegramDispatch()` requiring slash scopes (`AddTelegramSlashReads()`) and a non-scoped caller-provided `ITelegramPlainTextSender`; registers scoped `ITelegramDispatchCandidateReader`, singleton `TelegramReplyDeliveryWorker`, and singleton `TelegramDispatchPassRunner`; registers no real transport, `HttpClient`, model, or hosted service.
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramDispatchCandidateReader.cs`: parameterized EF `SqlQuery` read-only queries (no tracking, locks, or active transactions); exact bot; inbox `Received` or expired `Claimed` (`lease_until <= cutoffUtc`) with `jsonb_typeof` string `text` and `starts_with(ltrim(raw_update ->> 'text', DotNetWhitespaceChars), '/')` matching all 25 BMP `char.IsWhiteSpace` codepoints; reply `Pending` or expired `Claimed` joined to owned `User`/`Text` message and original `Processed` inbox; returns `o.message_id` as `WorkId`; `ORDER BY created_at ASC, id ASC LIMIT limit` with stable row-value seek when cursor supplied.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramDispatchPassRunnerTests.cs`: offline tests for contracts, whitespace constant, pre-discovery validation, ordering/fresh cutoff, scope disposal order, `MessageId` routing, independent capacity/cursor wrap, failure isolation, dedup/bounding, all reply outcomes, cancellation, and DI opt-in.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramDispatchDatabaseTests.cs`: compiled owned-PG tests covering inbox/reply filters, tied timestamps, expired vs live/terminal states, whitespace/unsupported slash vs ordinary text, stable pages, retry/duplicate handling, single `Assistant` reply, and composed update JSON -> receiver -> pass -> fake sender -> `Sent`.

## Verification

Environment (`.artifacts/p3dispatch/final2/env.txt`): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`, `CONCURRENT_WALL=64.94s`.

- RED `baseline` (`.artifacts/p3dispatch/red3`): `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3dispatch/red3 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramDispatch' -SkipFull` — build `0` warnings / `0` errors (23.67s); focused `2` passed / `8` failed / `0` skipped (4.3s, exit 1; intended `NotImplementedException`). Prior `red`/`red2` failed at compile on fake interface/record signatures (fixed before `red3`).
- Earlier `final` (`.artifacts/p3dispatch/final`): build `0` warnings / `0` errors (37.58s); focused `813` passed / `2` failed / `0` skipped (11.03s, exit 1; test fake registered `IBrewDaySlashRouter` instead of `ITelegramSlashDispatcher`, caught cleanly by runner failure isolation and fixed in test fake).
- Final `final2` (`.artifacts/p3dispatch/final2`): `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3dispatch/final2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'` — exit 0, `ALL_PASSED=True`:
  - `diff-check` / `diff-check-staged` / `git-status`: passed, 0.25s / 0.22s / 0.21s, exit 0.
  - `build` (Release, full solution incl. `Postgres.IntegrationTests`): passed, 0 warnings / 0 errors, 24.41s, exit 0.
  - `focused` (`Infrastructure.Tests`, `FullyQualifiedName~Telegram`): passed, 815/815 (0 failed, 0 skipped), 11.04s, exit 0, `.artifacts/p3dispatch/final2/trx-focused/focused.trx`.
  - `app` (`Application.Tests`): passed, 1965/1965 (0 failed, 0 skipped), 5.56s, exit 0, `.artifacts/p3dispatch/final2/trx-app/app.trx`.
  - `infra` (`Infrastructure.Tests`): passed, 4624/4624 (0 failed, 0 skipped), 64.95s, exit 0, `.artifacts/p3dispatch/final2/trx-infra/infra.trx`.

## Pending / limitations / cleanup

- Owned PostgreSQL integration tests in `TelegramDispatchDatabaseTests.cs` were compiled only; live mutating DB execution was intentionally skipped pending explicit authorization.
- No background loop, timer, real Telegram transport, or host wiring was added (out of scope).
- Cleanup: none required; no temporary repo files or DB resources created; retained `.artifacts/p3dispatch/{red,red2,red3,final,final2}`.
- All task commands and writes have stopped before publishing `RESULT`.
