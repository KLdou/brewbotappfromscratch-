# P3-TELEGRAM-PG Antigravity Report

- **Task**: `P3-TELEGRAM-PG` — disposable PostgreSQL proof for Telegram Inbox and access
- **Plan**: `docs/superpowers/plans/2026-12-30-phase3-telegram-pg.md`
- **Branch**: `feat/telegram-ai`
- **Outcome**: `completed`
- **tests_final**: `true`

## Files Created (In Scope Only)
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramInboxTestHarness.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramInboxDatabaseTests.cs`
- `docs/superpowers/reports/2026-12-30-phase3-telegram-pg-antigravity.md`

No production code, schema, shared test harness/support files, or git staging/commits were modified.

## Verified Proofs
1. **Unique delivery race & multi-bot isolation** (`Competing_same_bot_and_update_inserts_hit_uq_telegram_inbox_delivery_while_other_bot_same_update_succeeds`):
   - Two isolated `BrewBotDbContext` inserts racing the same `(BotKey, UpdateId)` with distinct IDs and JSON payloads via bounded `Barrier(2)` (`10s` timeout, cancellation-guarded): exactly one succeeds, one fails with `DbUpdateException` wrapping `PostgresException` SQLSTATE `23505` on `uq_telegram_inbox_delivery`. Fresh `AsNoTracking()` read confirms single row with unchanged winner payload. A second insert for a different `BotKey` with the same `UpdateId` succeeds independently.
2. **Competing claim, bind, expiry takeover, stale fence & live revocation reject** (`Competing_claims_bind_expiry_takeover_stale_worker_fence_and_revocation_reject_work_in_postgres`):
   - Two isolated contexts independently load the `Received` row, synchronize at bounded `Barrier(2)` after load and before save, both call `TelegramInboxLeaseTransitions.TryClaim`: exactly one wins, one fails with `DbUpdateConcurrencyException`, persisted `Attempts == 1` and `ConcurrencyVersion == 2`.
   - Real `TelegramIdentityReadRepository` resolves the active allowed sender; `TryBind` with the winning fence persists `VerifiedUserId` (`ConcurrencyVersion == 3`).
   - At exact expiry (`takeoverTime == firstLeaseUntil`), a second worker takes over via `TryClaim` (`Attempts == 2`, `ConcurrencyVersion == 4`), preserving `VerifiedUserId`. Old worker is blocked both in-memory against fresh state and via `DbUpdateConcurrencyException` when saving its stale tracked copy.
   - Revoking `TelegramAccessRow.Allowed = false` in a separate scope causes the **same** `TelegramIdentityReadRepository` instance to deny (`null`). `TryReject` with the current fence persists terminal `Rejected` (`ErrorCode == "access_denied"`, `LeaseOwner == null`, `LeaseUntil == null`, `ConcurrencyVersion == 5`), and subsequent `TryClaim` returns `false`.
3. **Unlinked & archived sender denial** (`Unlinked_and_archived_senders_are_denied_by_resolver_and_rejected_terminally`):
   - Real `TelegramIdentityReadRepository` denies unlinked allowed sender, linked sender without allowlist, archived `UserIdentityRow`, archived `AppUserRow`, and unknown sender; claimed inbox rows fail `TryBind` with `null` link, transition via `TryReject` to terminal `Rejected` (`access_denied`, `VerifiedUserId == null`), and reject subsequent `TryClaim`.

## Final Verification Evidence
- **Run ID**: `5e726e0a723d44869dbe3000ea3b196c`
- **Attempt directory**: `.artifacts/p3tgpg/5e726e0a723d44869dbe3000ea3b196c/`
- **Ownership directory**: `.artifacts/owned-test-databases/` (no leftover run-owned markers)
- **CPU / Concurrency**: 16 logical CPUs; `dotnet build -c Release -m`; `dotnet test -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Commands, Exits & Timings**:
  - `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0` (`11.212s`), `build.exit.txt`, `build.elapsed.txt`, `build.log`
  - `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj --filter FullyQualifiedName~TelegramInbox --framework net10.0 -c Release --no-build --no-restore --logger trx;LogFileName=telegram-inbox.trx --results-directory ... -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> exit `0` (`15.996s`, `3/3` passed, `0` failed, `0` skipped, `Completed`), `test.exit.txt`, `test.elapsed.txt`, `trx/telegram-inbox.trx`, `test.log`
  - `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll cleanup --report ...` (in `finally`, exact run only, no global pool cleanup) -> exit `0` (`0.156s`, `HasFailures: false`, `Findings: []`), `cleanup.exit.txt`, `cleanup.elapsed.txt`, `cleanup-report.json`, `cleanup.log`
- **Total elapsed**: `28.021s`

## Prior Attempts, Skipped Gates & Limitations
- Prior attempt `050b173f224049068c299fd703b2400e` failed at build (`CS9007` raw string brace count in `TelegramInboxDatabaseTests.cs`, no tests or DB leases created; cleanup exit `0`, `HasFailures: false`, `Findings: []`); evidence retained under `.artifacts/p3tgpg/050b173f224049068c299fd703b2400e/`.
- Skipped/unselected gates per plan scope: unfiltered `Postgres.IntegrationTests`, `RoundTrip.IntegrationTests`, `Get.IntegrationTests`, `Application.Tests`, `Infrastructure.Tests`, `BrewingCalculations.Tests`, persistent GET DB, live Telegram, and pre-commit style formatting (`scripts/check-code-style.ps1`).
- Scope proves PostgreSQL persistence, unique/concurrency constraints, `TelegramInboxLeaseTransitions`, and `TelegramIdentityReadRepository` only; makes no claims about end-to-end Telegram transport.
- All task writes and commands have stopped prior to publishing `RESULT`.
