# P3-TELEGRAM-PRIVATE Antigravity Report

- **Task**: `P3-TELEGRAM-PRIVATE` — open or reuse private Telegram conversation atomically
- **Plan**: [2026-12-30-phase3-telegram-private.md](../plans/2026-12-30-phase3-telegram-private.md)
- **Branch**: `feat/telegram-ai`
- **Outcome**: `completed`
- **tests_final**: `true`

## Files Created / Modified (In Scope Only)
- [ITelegramConversationAppendRepository.cs](../../../server/src/BrewBotApp.Infrastructure/Repositories/ITelegramConversationAppendRepository.cs) (modified: added `TryAppendPrivateAsync`)
- [TelegramConversationAppendRepository.cs](../../../server/src/BrewBotApp.Infrastructure/Repositories/TelegramConversationAppendRepository.cs) (modified: shared `TryAppendCoreAsync`, private identity lock, selection, minimal conversation insert)
- [TelegramConversationPrivateSelection.cs](../../../server/src/BrewBotApp.Infrastructure/Repositories/TelegramConversationPrivateSelection.cs) (new: pure selector classifier for up to two active candidates)
- [TelegramConversationPrivateTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TelegramConversationPrivateTests.cs) (new: offline validation and selection classifier tests)
- [TelegramConversationPrivateTestSupport.cs](../../../server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramConversationPrivateTestSupport.cs) (new: shared PG fixture setup extracted from `TelegramConversationAppendDatabaseTests.cs`)
- [TelegramConversationAppendDatabaseTests.cs](../../../server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramConversationAppendDatabaseTests.cs) (modified: reused shared test support; all 6 tests preserved)
- [TelegramConversationPrivateDatabaseTests.cs](../../../server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramConversationPrivateDatabaseTests.cs) (new: 7 real PG tests)
- [2026-12-30-phase3-telegram-private-antigravity.md](2026-12-30-phase3-telegram-private-antigravity.md) (new)

No DI registrations, schema changes, activation, rotation/retention, external calls, dispatch, credentials, or git commits were made.

## Implemented Behavior
- Added internal `TryAppendPrivateAsync(string botKey, TelegramInboxBindReceipt receipt, CancellationToken)` with identical nullable result and input/scope validation as `TryAppendAsync` minus `conversationId`, sharing `TryAppendCoreAsync` while preserving explicit destination behavior and `GetUtcNow()` cadence.
- After `TelegramInboxLockedRow.LoadForUpdateAsync` and `TelegramInboxBoundVerification.TryVerifyLockedAsync` in the same transaction, locks `brew.user_identity` with parameterized `SELECT id AS "Value" ... WHERE id = ... AND user_id = ... AND archived_at IS NULL FOR NO KEY UPDATE` (fails closed returning `null` after rollback if missing/owner mismatch/archived).
- Executes a separate fresh parameterized `LIMIT 2` selection query (`c.id`, `HasOtherUserHistory` boolean; no content loaded) for active conversations owned by `(owner, identity)` containing a `User` message matching exact `(botKey, privateChatId)`. Uses `IS DISTINCT FROM` so `NULL`/unknown or different bot/chat `User` rows mark `HasOtherUserHistory = true`. Non-`User` rows do not block reuse.
- Ambiguity (`Count > 1`) or `HasOtherUserHistory` rolls back cleanly and returns `null`. No match checks live fence with microsecond-truncated UTC `insertAtUtc` and inserts a minimal conversation (`id`, `user_id`, `identity_id`, `created_at = updated_at = insertAtUtc`, `concurrency_version = 1`, optional fields `NULL`) in the same transaction — never reusing empty, unattributed, or archived conversations. Single match reuses `ConversationId` without modifying conversation metadata.
- Preserves the shared `INSERT INTO brew.conversation_message ... FOR SHARE ON CONFLICT DO NOTHING`, `TelegramConversationMatchClassifier`, post-wait `TryReverifyIdentityAndFenceAsync`, `TryCommitBeforeAsync(verified.DeadlineUtc, ...)`, and `RollbackCleanAsync` on conflict/replay/expiry/revocation so no newly created conversation survives rollback.

## Behavioral RED Evidence (Stub Returning `null`)
- Offline RED (`scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3priv/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramConversationPrivate' -SkipFull`): `build` exit `0` (`44.86s`, `0` warnings/`0` errors); `focused` (`Infrastructure.Tests`): `Failed`, `8/17` passed (`8` malformed-receipt no-ops), `9` failed (`6` invalid `botKey`, `1` pre-canceled, `1` pending/pretracked, `1` UoW without active tx), `0` skipped, `9.65s`, exit `1` ([focused.trx](../../../.artifacts/p3priv/red/trx-focused/focused.trx), [summary.json](../../../.artifacts/p3priv/red/summary.json)).
- Owned PG RED (`FullyQualifiedName~TelegramConversationPrivate`, `--no-build --no-restore`, `BREWBOT_TEST_ENV_FILE` set to repo `.env`, redacted): `Failed`, `1/7` passed (fail-closed test on stub `null`), `6` failed (`Assert.NotNull`/`Assert.All`/`TimeoutException` on stub), `0` skipped, `26.112s`, exit `1` ([telegram-conversation-private-red.trx](../../../.artifacts/p3privpg/red-5327c74d5b25468f9be7517bcad6f258/trx/telegram-conversation-private-red.trx), [test.exit.txt](../../../.artifacts/p3privpg/red-5327c74d5b25468f9be7517bcad6f258/test.exit.txt)); cleanup exit `0` (`HasFailures: false`, `Findings: []`).

## Final Verification Evidence (`tests_final=true`, No Edits After Final Build)
- **CPU / Concurrency**: `16` logical CPUs; single Release solution build (`-m`, `0` warnings/`0` errors); `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; concurrent `Application.Tests` + `Infrastructure.Tests` wall `60.57s`.
- Offline final gate (`scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3priv/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`): `diff-check` (`0.25s`), `diff-check-staged` (`0.21s`), `git-status` (`0.22s`) exit `0`; `build` exit `0` (`34.87s`, `0` warnings/`0` errors); `all_passed=True`, `tests_final_candidate=True` ([summary.json](../../../.artifacts/p3priv/final/summary.json)).
  - `focused` (`Infrastructure.Tests`, `FullyQualifiedName~Telegram`): `Completed`, `369/369` passed, `0` failed, `0` skipped, `10.03s`, exit `0` ([focused.trx](../../../.artifacts/p3priv/final/trx-focused/focused.trx)).
  - `app` (`BrewBotApp.Application.Tests`): `Completed`, `1961/1961` passed, `0` failed, `0` skipped, `5.52s`, exit `0` ([app.trx](../../../.artifacts/p3priv/final/trx-app/app.trx)).
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Completed`, `4160/4160` passed, `0` failed, `0` skipped, `60.58s`, exit `0` ([infra.trx](../../../.artifacts/p3priv/final/trx-infra/infra.trx)).
- Owned PG final (`--no-build --no-restore`, `BREWBOT_TEST_ENV_FILE` set to repo `.env`, redacted; no rebuild after gates):
  - `pg-final` (`Postgres.IntegrationTests`, `FullyQualifiedName~TelegramConversation|FullyQualifiedName~TelegramInboxBound`): `Completed`, `17/17` passed, `0` failed, `0` skipped, `40.933s`, exit `0` ([telegram-conversation-private-final.trx](../../../.artifacts/p3privpg/final-bd6fd1f1e0cb463fbc81fde360ae5619/trx/telegram-conversation-private-final.trx), [test.exit.txt](../../../.artifacts/p3privpg/final-bd6fd1f1e0cb463fbc81fde360ae5619/test.exit.txt)).
  - `cleanup`: exit `0` (`0.159s`, `HasFailures: false`, `Findings: []`, [cleanup-report.json](../../../.artifacts/p3privpg/final-bd6fd1f1e0cb463fbc81fde360ae5619/cleanup-report.json)), `0` leftover run-owned markers in `.artifacts/owned-test-databases/` (only pre-existing `resource-gates/` directory dated `12/29/2026`).

## Skipped Gates, Limitations & Confirmation
- Skipped/unselected per plan: unfiltered `Postgres.IntegrationTests`, `RoundTrip.IntegrationTests`, `Get.IntegrationTests`, `BrewingCalculations.Tests`, persistent GET DB, live Telegram, and pre-commit style formatting (`scripts/check-code-style.ps1`).
- No task-owned files or commands remain active; all writes and commands stopped prior to publishing `RESULT`.
