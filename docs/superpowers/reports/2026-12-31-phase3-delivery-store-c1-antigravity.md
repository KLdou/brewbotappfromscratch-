# P3-DELIVERY-STORE-C1 — Antigravity report

- Task: `P3-DELIVERY-STORE-C1` (correction round `1`, branch `feat/telegram-ai`, base `202bc61`, session `29b5821d-9313-4875-adf2-2350d67b964f`)
- Plan: [2026-12-31-phase3-delivery-store.md](../plans/2026-12-31-phase3-delivery-store.md)
- Prior report preserved: [2026-12-31-phase3-delivery-store-antigravity.md](2026-12-31-phase3-delivery-store-antigravity.md)
- Outcome: `completed`
- `tests_final`: `true` (all assigned offline gates passed on unchanged final inputs; PG integration tests compiled cleanly with 0w/0e, live mutating runs deferred)

## Summary of C1 changes

- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReplySourceValidation.cs`:
  - `IsValidDeliveryFence` now rejects non-microsecond-aligned UTC timestamps (`fence.LeaseUntil.UtcTicks % TelegramInboxLockedRow.PostgresMicrosecondTicks == 0L`).
  - `ClassifyDeliveryAccess` now guards missing/mismatched/ambiguous owner rows (`users.Count != 1 || users[0].UserId != expectedOwnerUserId`), ambiguous identity/access rows, malformed single identity rows (`IdentityId == Guid.Empty || UserId == Guid.Empty`), and malformed single access rows (`AccessId == Guid.Empty`) before any `PermanentDenial` or `Allowed` branch. Well-formed explicit revocation, reassignment, and owner archival remain `PermanentDenial`; missing/null resolver stays distinct (`Unavailable`).
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReplyDeliveryStore.cs`:
  - Boundary `IsValidDeliveryFence` check on `ReadForSendAsync`, `TrySuppressAsync`, `TryMarkSentAsync`, and `TryReleaseForRetryAsync` now rejects `+1` / `+9` tick non-aligned fences before opening any transaction or returning a snapshot.
  - `TrySuppressAsync`, `TryMarkSentAsync`, and `TryReleaseForRetryAsync` now guard `currentState.LeaseUntil is { } verifiedLeaseUntil` and pass `verifiedLeaseUntil` (persisted microsecond-aligned deadline, never untrusted `fence.LeaseUntil`) to `TryCommitBeforeAsync`.
  - Removed redundant `TruncateToPostgresMicroseconds(fence.LeaseUntil)` calls in `ReadForSendAsync`, `HasLiveClaimedFence`, and `IsFenceLiveNow`; pure transition contracts were left unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramReplyDeliveryStoreTests.cs`:
  - Added offline tests for `+1L` and `+9L` tick fences (all store ops reject with `BeginCalls == 0`, no snapshot, empty change tracker; `IsValidDeliveryFence` returns `false`).
  - Added offline `ClassifyDeliveryAccess` assertions for malformed `Guid.Empty` `AccessId` (revoked and allowed with reassignment/archival), missing/mismatched/ambiguous owner rows with denial, and malformed identity rows with revocation/archival. Existing tests preserved unchanged.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramReplyDeliveryStoreDatabaseTests.cs`:
  - First test now uses a separate `seedProvider` for `StageSampleReplyAsync` and attaches `OpenedBackendPidInterceptor` strictly to the delivery attempt `provider` so pooling cannot include seeding-only PIDs; asserts `Assert.NotEmpty(trackedPids)`, positive PIDs, `observedPidCount > 0`, and `heldLocksDuringSend == 0L`.
  - Added `fence.LeaseUntil.AddTicks(1L)` and `fence.LeaseUntil.AddTicks(9L)` to `Forged_fences_wrong_bot_and_non_positive_ids_are_refused_without_body_or_mutation`.

## Verification

- Env: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `STEP_TIMEOUT_SECONDS=900`, `skip_style=true`.
- RED (`./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3deliveryc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReplyDeliveryStore' -SkipFull`):
  - `diff-check` / `diff-check-staged` / `git-status`: exit 0 (`0.25s` / `0.21s` / `0.22s`).
  - `build`: pass, 0 warnings / 0 errors, `29.72s`, exit 0.
  - `focused`: behavioral FAIL, `total=19`, `executed=19`, `passed=15`, `failed=4`, `skipped=0`, `9.82s`, exit 1, TRX `.artifacts/p3deliveryc1/red/trx-focused/focused.trx`, log `.artifacts/p3deliveryc1/red/focused.log`:
    - `Store_rejects_non_microsecond_aligned_fences_without_transaction_snapshot_or_effects(extraTicks: 1)` & `(extraTicks: 9)`: threw `InvalidOperationException: Transaction must not be opened.`
    - `IsValidDeliveryFence_enforces_message_version_token_and_utc_offset`: expected `False`, actual `True`.
    - `ClassifyDeliveryAccess_distinguishes_allowed_permanent_denial_and_unavailable_ambiguity`: expected `Unavailable`, actual `PermanentDenial`.
  - Summary: `.artifacts/p3deliveryc1/red/summary.json` (`all_passed=false`, `tests_final_candidate=false`).
- Final (`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3deliveryc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`):
  - `diff-check` / `diff-check-staged` / `git-status`: exit 0 (`0.26s` / `0.21s` / `0.22s`).
  - `build` (`server/BrewBotApp.slnx`, incl. `Postgres.IntegrationTests`): pass, 0 warnings / 0 errors, `19.43s`, exit 0.
  - `focused` (`FullyQualifiedName~Telegram`): pass, 805/0/0 (executed 805), `12.13s`, exit 0, TRX `.artifacts/p3deliveryc1/final/trx-focused/focused.trx`.
  - `app` (`Application.Tests`): pass, 1965/0/0 (executed 1965), `5.17s`, exit 0, TRX `.artifacts/p3deliveryc1/final/trx-app/app.trx`.
  - `infra` (`Infrastructure.Tests`): pass, 4614/0/0 (executed 4614), `69.25s`, exit 0, TRX `.artifacts/p3deliveryc1/final/trx-infra/infra.trx`.
  - `CONCURRENT_WALL=69.24s`; summary `.artifacts/p3deliveryc1/final/summary.json` (`all_passed=true`, `tests_final_candidate=true`).

## Limitations, deferred checks, and cleanup

- `Postgres.IntegrationTests` changes are compile-only verified; live mutating PG execution remains deferred per assignment.
- Direct offline verification of post-SQL `TryCommitBeforeAsync(verifiedLeaseUntil, ...)` argument passing is not executed offline because `TelegramReplyDeliveryStore` queries raw SQL against `BrewBotDbContext`; covered by code review and boundary alignment rejection.
- `worker_processor_count` is `not recorded` by VSTest TRX in this environment.
- Retained prior evidence (`.artifacts/p3delivery/*`) and C1 evidence (`.artifacts/p3deliveryc1/{red,final}`). Only allowlisted files touched; no commits or external calls made.
- All task writes and background commands have stopped.
