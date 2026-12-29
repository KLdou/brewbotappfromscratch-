# P2-NTF-SEND-C1 Report (Antigravity)

- **Task ID:** `P2-NTF-SEND-C1` (sequence 1164 -> 1165 -> 1166, correction_round 1)
- **Plan:** `docs/superpowers/plans/2026-12-29-ntf-send.md` (C1 addendum)
- **tests_final:** `true`
- **commands_stopped:** `true`

## Changes Implemented
1. **Preflight tracking & reconciliation reload (`ReminderSendRepository.cs`):**
   - Materialized `ChangeTracker.Entries<NotificationDeliveryRow>()` and `Entries<NotificationRow>()` snapshots before detaching unchanged owner rows in both `PrepareAsync` and `FinalizeAsync`.
   - Added `ReloadTrackedDeliveryAfterReconciliationAsync` to re-acquire the tracked `NotificationDeliveryRow` after `ReconcileInActiveTransactionAsync` (preserving locally modified/staged-cancelled state or re-querying if detached), revalidating post-reconciliation, and reporting the actual committed `ConcurrencyVersion` after `CommitAsync`.
2. **Scope, claim, permit, and overflow fencing (`ReminderSendRepository.cs`):**
   - Verified persisted delivery-item scope (`ValidatePersistedScopeMembership`) before calling reconciliation so a forged same-owner wrong-plan/session claim rejects as `StaleClaim` without mutating or cancelling the valid delivery.
   - Enforced exact `LeaseUntilUtc`, `IdentityId`, `TelegramChatId`, and non-empty DB `Body` checks on claim; reserved version room (`< long.MaxValue - 1`) for prepare+finalize and guarded member `NotificationRow.ConcurrencyVersion` overflow before I/O.
   - Updated `FinalizeAsync` to re-read ordered persisted delivery items by delivery and owner, verify exact scope/order/IDs against `permit.NotificationIds` plus `IdentityId` and `LeaseUntilUtc`, reject tampered/partial lists as `StaleClaim` without mutating unrelated notifications, and guard member version overflow.
3. **Repeat failure, ambiguous nonce rotation, and error-code allowlist (`ReminderSendRepository.cs`, `ReminderSendPolicy.cs`):**
   - Updated `MarkFailed` to transition both `Pending` and `Sent` member notifications to `Failed`, preventing repeat hot loops after permanent or exhausted transient failures.
   - Updated `Ambiguous` finalization to rotate `LeaseOwner` to a fresh distinct nonce (retaining `LeaseUntil` and `DeliveryKey`), ensuring a tracked write and version increment even with identical error code and fixed clock.
   - Replaced pattern-based `NormalizeErrorCode` with a finite `AllowedErrorCodes` allowlist in `ReminderSendPolicy.cs`, falling back for arbitrary or token-shaped strings.
4. **DI registration (`DependencyInjection.cs`):**
   - Moved `IReminderSendService` -> `ReminderSendService` registration from `AddBrewBotApplication` to `AddBrewBotPersistence` alongside `IReminderSendRepository`.

## Verification Evidence
- **RED (app):** `scripts/run-task-gates.ps1 -Phase red -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderSend' -SkipFull -OutDir .artifacts/ntfsend/c1red` -> `build` EXIT=0 (6.84s, 0w/0e), `focused-app` EXIT=1 (2.9s, 5/6 passed, 1 failed).
  - TRX: `.artifacts/ntfsend/c1red/trx-focused-app/focused-app.trx`
- **RED (infra):** `scripts/run-task-gates.ps1 -Phase red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReminderSend' -SkipFull -OutDir .artifacts/ntfsend/c1red-infra` -> `build` EXIT=0 (2.69s, 0w/0e), `focused` EXIT=1 (9.9s, 11/18 passed, 7 failed).
  - TRX: `.artifacts/ntfsend/c1red-infra/trx-focused/focused.trx`
- **Formatting:** `dotnet csharpier format` on all 5 modified C# files -> EXIT=0.
- **Final full gate:** `scripts/run-task-gates.ps1 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderSend|FullyQualifiedName~ReminderDispatch' -OutDir .artifacts/ntfsend/c1final` -> `ALL_PASSED=True` (`CONCURRENT_WALL=58.42s`, `workerCpu=not recorded`).
  - `diff-check` EXIT=0 (0.25s), `diff-check-staged` EXIT=0 (0.21s), `git-status` EXIT=0 (0.21s), `build` EXIT=0 (6.77s, 0w/0e).
  - `focused-app` EXIT=0 (2.47s, 10/10): `.artifacts/ntfsend/c1final/trx-focused-app/focused-app.trx`
  - `focused-infra` EXIT=0 (9.66s, 37/37): `.artifacts/ntfsend/c1final/trx-focused-infra/focused-infra.trx`
  - `app` EXIT=0 (3.94s, 1418/1418): `.artifacts/ntfsend/c1final/trx-app/app.trx`
  - `infra` EXIT=0 (58.43s, 3699/3699): `.artifacts/ntfsend/c1final/trx-infra/infra.trx`
  - Summary: `.artifacts/ntfsend/c1final/summary.json`

## Limitations & Handoff
- Offline list-backed harness tests exercise reconciliation mutations and tracking paths without a live PostgreSQL database; live EF Core / PostgreSQL tracking proof remains separate per plan.
- No files were staged or committed; prior uncommitted implementation and evidence were preserved.
- All task writes and commands have stopped prior to publishing `RESULT`.

## Codex acceptance
Corrected private field casing in ReminderSendPolicy and both test classes
after hook IDE1006. Final Release verification (.artifacts/ntfsend/accept):
build exit 0 (8.70s, 0 warnings/errors); ReminderSend OR ReminderDispatch
focus app 10/10 (2.85s), infra 37/37 (10.07s); full app 1418/1418 (3.90s)
and infra 3699/3699 (63.51s), all exit 0, zero skipped. Live PostgreSQL
tracking/concurrency and real transport remain outside this offline slice.
