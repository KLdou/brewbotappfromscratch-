# P2-NTF-ACK-C1 — Antigravity Report

- **Task ID:** `P2-NTF-ACK-C1` (correction round 1, sequence 1136 -> 1137)
- **Plan:** [2026-12-29-ntf-ack.md](../plans/2026-12-29-ntf-ack.md)
- **Prior report & evidence:** preserved (`docs/superpowers/reports/2026-12-29-ntf-ack-antigravity.md`, `.artifacts/ntfack/red`, `.artifacts/ntfack/final`).
- **Outcome:** `completed` | **`tests_final`:** `true` | **`commands_stopped`:** `true`

## Changes
- [ReminderAcknowledgementWriteRepository.cs](../../../server/src/BrewBotApp.Infrastructure/Repositories/ReminderAcknowledgementWriteRepository.cs):
  - Switched `BuildExistingOperationQueryable` and `BuildOperationAuditsQueryable` to `.AsNoTracking()`.
  - Added `DetachUnchangedOwnerRows(ownerId)` after `AcquireCanonicalScopeLocksAsync` to avoid stale tracked `NotificationRow`/`NotificationDeliveryRow` reads under lock.
  - Added `IsValidManagedShape(...)` and write-time guards rejecting invalid managed shapes (`PlanOverdue` with session/step, session-step kinds without session/step) and `Sent` rows with existing `AcknowledgedAt`, while preserving valid `WaterSalts` without `StepId` and `PlanOverdue` without `BrewSessionId`.
- [ReminderAcknowledgementWriteRepository.Replay.cs](../../../server/src/BrewBotApp.Infrastructure/Repositories/ReminderAcknowledgementWriteRepository.Replay.cs):
  - Guarded `row.Details?.Dispose()` in `LoadAndVerifyReplayAsync` to dispose only detached (query-owned) rows, never tracked instances.
  - Strengthened `TryParseAcknowledgementAudit` to verify `acknowledgedAtUtc == committedUtc`, `before.StepId == after.StepId`, `IsValidManagedShape(...)`, and `TryValidateInvalidatedDeliveryIds(root)` (required array, valid non-empty `"D"` GUIDs, no duplicates).
- [ReminderAcknowledgementTestSession.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderAcknowledgementTestSession.cs) & [ReminderAcknowledgementWriteRepositoryTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderAcknowledgementWriteRepositoryTests.cs):
  - Added real `EfUnitOfWork` + offline `IUnitOfWorkSession` test covering conflict rollback (1 flush, 1 rollback, 0 commits, no durable notification/delivery/lease/operation/audit changes), success commit (`WaterSalts` without step), actual `ReminderReconciliation.Reconcile` excluding acknowledged while keeping mixed-summary sibling eligible, and repeated identical replay on the same scope without replacing evidence (0 extra flushes/commits).
  - Added 6 isolated replay-corruption theory cases and write-time shape / `Sent`-with-`AcknowledgedAt` rejection tests.

## Verification
- **C1 Behavioral RED** (`.\scripts\run-task-gates.ps1 -Phase red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReminderAcknowledgement' -OutDir .artifacts/ntfack/c1red -SkipFull`):
  - `build` EXIT=0 (0 warnings, 0 errors, 6.4s); `focused` EXIT=1 (9.57s) — `total=15 executed=15 passed=7 failed=8 skipped=0`.
  - Evidence: `.artifacts/ntfack/c1red/summary.json`, `.artifacts/ntfack/c1red/trx-focused/focused.trx`.
- **CSharpier:** `dotnet csharpier format` EXIT=0 on all 4 touched C# files.
- **C1 Final Gates** (`.\scripts\run-task-gates.ps1 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderAcknowledgement' -OutDir .artifacts/ntfack/c1final`):
  - `diff-check` EXIT=0 (0.25s), `diff-check-staged` EXIT=0 (0.22s), `git-status` EXIT=0 (0.22s)
  - `build` EXIT=0 (0 warnings, 0 errors, 6.42s)
  - `focused-app` EXIT=0 (2.47s): `5/5` passed — `.artifacts/ntfack/c1final/trx-focused-app/focused-app.trx`
  - `focused-infra` EXIT=0 (9.07s): `15/15` passed — `.artifacts/ntfack/c1final/trx-focused-infra/focused-infra.trx`
  - `app` EXIT=0 (3.95s): `1403/1403` passed — `.artifacts/ntfack/c1final/trx-app/app.trx`
  - `infra` EXIT=0 (57.68s, concurrent wall 57.67s): `3654/3654` passed — `.artifacts/ntfack/c1final/trx-infra/infra.trx`
  - Summary: `.artifacts/ntfack/c1final/summary.json` (`ALL_PASSED=True`).

## Limitations, Cleanup & Stop Confirmation
- No live PostgreSQL integration tests run (offline-only per plan; no DB, staging, or commit performed).
- No temporary files left outside `.artifacts/ntfack/c1red` and `.artifacts/ntfack/c1final`.
- All task writes and commands have completely stopped before publishing `RESULT`.

## Codex acceptance
Reviewed scoped changes, DI, card, tests and fresh Release/TRX evidence. Initial
RED reached Application only. C1 RED: seven validation assertions failed, and
one test wrongly reused a poisoned UoW (not proof of the disposed document
bug). Final uses a fresh UoW after fault and two replays in the successful
scope. Verified AsNoTracking and disposal guard by inspection; offline session
clones audit documents. Include repeated replay with actual EF tracking in the
integrated PostgreSQL test. Final 5+15 focused and 1403+3654 full, no skips.
Removed reviewed .artifacts/ntfack/{red,final,c1red,c1final} logs, counters,
exits and TRX, plus .artifacts/ntf-ack-next.md.
