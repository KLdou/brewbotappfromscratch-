# P2-NTF-DISPATCH-C1 — Antigravity Implementation Report

- **Task ID:** `P2-NTF-DISPATCH-C1` (correction round 1)
- **Branch:** `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-29-ntf-dispatch.md` (`## C1 — recipient and reclaim boundaries`)
- **Outcome:** `completed`
- **`tests_final`:** `true`
- **`commands_stopped`:** `true`

## Changes Implemented (Allowlist Only)
1. **Recipient private chat binding** (`server/src/BrewBotApp.Infrastructure/Repositories/ReminderDispatchRecipientStore.cs`):
   - Required `candidate.TelegramChatId.Value == telegramUserId` (exact allowed numeric `ExternalUserId`) in addition to positive `TelegramChatId`, exact numeric `ExternalUserId`, non-archived user/identity, and `TelegramAccess.Allowed`.
2. **Sub-microsecond lease rejection** (`server/src/BrewBotApp.Infrastructure/Repositories/ReminderDispatchRepository.cs`):
   - Rejected `leaseDuration.Ticks < TimeSpan.TicksPerMicrosecond` (1–9 ticks as well as <= 0) in `ValidateInputs` before opening a transaction; 10 ticks reaches the next microsecond.
3. **Reclaim effective due membership & malformed envelope checks** (`server/src/BrewBotApp.Infrastructure/Repositories/ReminderDispatchRepository.cs`):
   - Validated every candidate delivery's items before any mutation: contiguous zero-based positions (`item.Position == index`), membership in `dueIds`, no duplicate `NotificationId` within a delivery, and no overlapping `NotificationId` across candidate deliveries. Any violation returns `InvalidData("DeliveryItems")` and rolls back cleanly with zero partial writes.
4. **Tests** (`server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderDispatchRepositoryTests.cs`):
   - Added 5 behavioral tests covering mismatched positive chat / denied / archived / invalid external ID, sub-microsecond lease rejection before transaction + 10-tick claim, reclaim rejection for non-due `Sent` / future `Custom` members, malformed duplicate IDs / noncontiguous positions / overlapping candidate envelopes without mutation, and multi-member session claim + expiry reclaim + staged cancellation keeping remaining due member eligible.

## Verification Evidence
- **Behavioral RED (`infra` focused):**
  - Command: `.\scripts\run-task-gates.ps1 -Phase red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReminderDispatch' -OutDir .artifacts/ntfdispatch/c1red -SkipFull`
  - Result: `build` exit 0 (0 warnings, 0 errors, 6.57s); `focused` exit 1 (12 passed, 5 failed, 10.05s).
  - Artifacts: `.artifacts/ntfdispatch/c1red/summary.json`, `.artifacts/ntfdispatch/c1red/trx-focused/focused.trx`.
- **Formatting:**
  - `dotnet csharpier format` on the 3 modified C# files (exit 0).
- **Final Gates (`both` focused + full concurrent `Application.Tests` and `Infrastructure.Tests`):**
  - Command: `.\scripts\run-task-gates.ps1 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderDispatch' -OutDir .artifacts/ntfdispatch/c1final`
  - Result: `ALL_PASSED=True`, exit 0.
    - `diff-check`: exit 0 (0.26s); `diff-check-staged`: exit 0 (0.21s); `git-status`: exit 0 (0.22s)
    - `build`: exit 0, 0 warnings, 0 errors (6.4s)
    - `focused-app`: exit 0, 4/4 passed (2.48s) — `.artifacts/ntfdispatch/c1final/trx-focused-app/focused-app.trx`
    - `focused-infra`: exit 0, 17/17 passed (9.49s) — `.artifacts/ntfdispatch/c1final/trx-focused-infra/focused-infra.trx`
    - `app`: exit 0, 1412/1412 passed (3.94s) — `.artifacts/ntfdispatch/c1final/trx-app/app.trx`
    - `infra`: exit 0, 3679/3679 passed (62.25s, `CONCURRENT_WALL=62.24s`) — `.artifacts/ntfdispatch/c1final/trx-infra/infra.trx`
  - Summary: `.artifacts/ntfdispatch/c1final/summary.json` (no source/test edits after this run).

## Limitations & Pending Checks
- Offline `EfUnitOfWork` + `ReminderDispatchRepositoryTestSession` list tracking mutates in-memory row objects directly and does not execute real PostgreSQL advisory locks, unique constraints, or live multi-connection concurrency. Live DB integration tests remain outside this offline assignment.

## Cleanup & Stop Confirmation
- Prior uncommitted implementation and `.artifacts/ntfdispatch/*` evidence preserved. No live DB access, staging, or commits performed. All task writes and commands have stopped.

## Codex acceptance
After handoff corrected the multi-item fixture to Started/Timed and asserted
the surviving reminder is WaterSalts, not a pending step. Release build 6.63s
zero warnings/errors, focused ReminderDispatchRepositoryTests 17/17, 9.47s
exit 0 (.artifacts/ntfdispatch/accept). No production change since C1.
