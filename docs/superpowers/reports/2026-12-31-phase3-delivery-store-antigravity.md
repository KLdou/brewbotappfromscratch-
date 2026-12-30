# P3-DELIVERY-STORE — Antigravity report

- Task: `P3-DELIVERY-STORE` (branch `feat/telegram-ai`, base `202bc61`, session `29b5821d-9313-4875-adf2-2350d67b964f`)
- Plan: [2026-12-31-phase3-delivery-store.md](../plans/2026-12-31-phase3-delivery-store.md)
- Outcome: `completed`
- `tests_final`: `true` (all assigned offline gates passed on unchanged final inputs; PG integration tests compiled cleanly, live mutating execution deferred)

## Summary of changes

- Added `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReplyDeliveryStore.cs` implementing `ITelegramReplyDeliveryStore`:
  - Resolves original `Processed` inbox strictly via `(botKey, messageId)` through unlocked `conversation_message` snapshot before acquiring canonical row locks in staging order (`inbox FOR SHARE`, optional `app_user`/`user_identity`/`telegram_access FOR SHARE`, `conversation FOR SHARE`, `conversation_message FOR SHARE`, `telegram_reply_outbox FOR SHARE`/`FOR UPDATE`). No second inbox lock; never locks outbox before inbox; no DB locks held across transport.
  - Uses `TelegramReplyDeliveryTransitions`, fresh `Guid.NewGuid()` lease token, checked UTC microsecond lease duration (fails closed on overflow/non-UTC), `SuppressConcurrencyVersionAdvance()`, and `TryCommitBeforeAsync` before deadline (including `TryClaimAsync`). Rejects dirty contexts and already-tracked rows; detaches all tracked entities in `finally`; honors cancellation and rolls back on all refusals.
  - `ReadForSendAsync` returns `Ready` only for verified immutable private source + active matching link + allowed access + resolver match + coherent live `Claimed` row; returns `AccessLost` without body only for proven permanent denial (explicitly revoked allowance, definitive identity reassignment, or archived owner) after verifying source/fence; returns `Unavailable` without body for stale, missing, ambiguous, corrupt, or null/mismatched resolver results.
  - `TrySuppressAsync` rechecks confirmed denial under the same live fence. `TryMarkSentAsync` acknowledges positive Telegram ids without rechecking mutable access/archive state, atomically inserting one `Assistant`/`Text` `conversation_message` (fresh `Guid`, same owner/conversation, exact reply, `bot_key`/`chat_id`/acknowledged id, truncated UTC now, no `inbox_id`/transcript).
- Extended `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReplySourceValidation.cs` with shared helpers (`TryParseOutboxStatus`, `TryMapOutboxState`, `IsValidDeliveryFence`, `IsValidSourceInboxRow`, `IsMatchingDeliverySourceMessage`, `ClassifyDeliveryAccess`) eliminating duplicate outbox/inbox/source validation logic with staging.
- Registered `ITelegramReplyDeliveryStore` via `TryAddScoped` inside opt-in `AddTelegramSlashReads` only in `server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashServiceCollectionExtensions.cs` (no sender/worker/default DI registration).
- Updated only the old opt-in no-delivery-store assertion in `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSlashReplyStagingStoreTests.cs`.
- Added offline tests in `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramReplyDeliveryStoreTests.cs` (DI lifetime/override/defaults, argument/cancellation/overflow/dirty-scope/invalid-fence checks, validation & access classification) and PostgreSQL integration tests in `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramReplyDeliveryStoreDatabaseTests.cs` (real worker + store + fake sender lock check, claim contention, boundary reclaim, deterministic `pg_blocking_pids` expiry-while-waiting, forged fences/wrong bot/non-positive id, revoked/reassigned/missing/null-resolver access, suppress race, post-revocation sent ack, retry release, concurrent/repeated ack, redaction, cancellation/rollback; shared `TimeProvider`).

## Verification

- Env (`final2`): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`, `STEP_TIMEOUT_SECONDS=900`.
- RED (`./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3delivery/red2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReplyDeliveryStore' -SkipFull`): `build` pass (0w/0e, 24.58s, exit 0); `focused` behavioral FAIL 5/11/0 executed 16 (10.22s, exit 1) — DI missing, validation/mapping stubs returned false/Unavailable, store guards absent. (First attempt `.artifacts/p3delivery/red` failed compile due to test helper `FailingUnitOfWork`/accessibility typos, fixed in `red2`.)
- Initial `final` attempt (`.artifacts/p3delivery/final`): `build` failed with 1 CS8604 nullable warning/error in `TelegramReplySourceValidation.cs:162`; fixed with `message.Text is null` guard.
- Final (`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3delivery/final2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`):
  - `diff-check` / `diff-check-staged` / `git-status`: exit 0 (`0.24s` / `0.22s` / `0.22s`)
  - `build` (`server/BrewBotApp.slnx`, incl. `Postgres.IntegrationTests`): pass, 0 warnings / 0 errors, `40.55s`, exit 0
  - `focused` (`FullyQualifiedName~Telegram`): pass, 803/0/0 (executed 803), `11.88s`, exit 0, TRX `.artifacts/p3delivery/final2/trx-focused/focused.trx`
  - `app` (`Application.Tests`): pass, 1965/0/0 (executed 1965), `6.19s`, exit 0, TRX `.artifacts/p3delivery/final2/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): pass, 4612/0/0 (executed 4612), `73.3s`, exit 0, TRX `.artifacts/p3delivery/final2/trx-infra/infra.trx`
  - `CONCURRENT_WALL=73.29s`, `summary.json`: `.artifacts/p3delivery/final2/summary.json`, `all_passed=true`, `tests_final_candidate=true`.

## Limitations, deferred checks, and cleanup

- Live mutating PostgreSQL tests in `TelegramReplyDeliveryStoreDatabaseTests.cs` are compiled cleanly but **deferred** pending explicit permission per assignment/policy. No GET paths changed; no migrations, external calls, or commits.
- Ambiguous multi-row `telegram_access` / `user_identity` cases are exercised offline via `ClassifyDeliveryAccess` because schema unique constraints (`uq_telegram_access_external`, `uq_user_identity_provider_external`) prevent duplicate rows in PostgreSQL.
- `worker_processor_count` not recorded by VSTest TRX in this environment.
- Retained gate evidence under ignored `.artifacts/p3delivery/{red,red2,final,final2}`. No stray files outside allowlist; no commits made.
- All task writes and background commands have stopped.
