# Report: P2-NTF-EVENTS (Antigravity)

- **Task:** `P2-NTF-EVENTS` (`sequence = 1089`, base `HEAD = 7007308a8714f73263931bcb4a30220d8c5d6c23`, branch `feat/application`)
- **Outcome:** `completed`
- **tests_final:** `true`

## Changes
- `server/src/BrewBotApp.Application/Notifications/ReminderSchedule.cs`: Added explicit checkpoint inputs (`BoilStepId`, `GravityCheckStepId`, `MashOutStepId` validated against `Guid.Empty`) and schedule emission for `WaterSalts` (always emitted at `StartedAt` for enabled active sessions, including zero-step sessions), `BoilGravity` (`BoilStepId` in `Active`/`Completed` with `ActualStartAt`), `FinalWortGravity` (`GravityCheckStepId` in `Completed` with `ActualEndAt`), and `IodineTest` (`MashOutStepId` in `Pending` without actual timestamps, at `EstimatedStartAt - 600s` via `BrewSessionValidation.AddSecondsOrNull`), preserving `MashPh`, `StepDue`, and deterministic ordering `(PlannedAtUtc, DeduplicationKey Ordinal)`.
- `server/src/BrewBotApp.Application/Notifications/PlanReminderSchedule.cs`: Added pure `PlanReminderSchedule.Build` for `PlanOverdue` (`PlanOverdue:{planId:D}`), validating caller inputs (`UserId`, `BrewPlanId`, `RepeatSeconds >= 1` when enabled), enforcing eligibility (`GlobalRemindersEnabled && !IsArchived && !IsFrozen && !HasStartedSession && PlanStatus == "Planned"`), and resolving both `Instant` (`ScheduledAt` UTC) and `Date` (`ScheduledOn` + `ScheduleTimeZone` -> next local day `00:00` with DST spring-forward invalid-time advance, fall-back earliest UTC offset, and overflow guards).
- `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderScheduleTests.cs`: Updated existing assertions for always-present `WaterSalts` while preserving all `MashPh`, `StepDue`, Example D, and validation tests.
- `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderCheckpointTests.cs`: Added tests for `WaterSalts`, `BoilGravity`, `FinalWortGravity`, `IodineTest`, and coinciding-event deterministic ordering.
- `server/tests/BrewBotApp.Application.Tests/Notifications/PlanReminderScheduleTests.cs`: Added tests for `Date` (Minsk, NY spring-forward 23h, NY fall-back 25h, reschedule key stability, `ReminderRecovery.GroupDue`), `Instant`, eligibility guards, disabled zero repeat, and caller errors.

## Verification
- **Behavioral RED:**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase red -OutDir .artifacts/ntfevents/red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~Notifications'`
  - Result: `build EXIT=0 (warnings=0 errors=0, 13.51s)`, `focused EXIT=1 (2.89s)`, TRX `total=12 executed=12 passedCount=4 failed=8 skipped=0` (`.artifacts/ntfevents/red/trx-focused/focused.trx`, `.artifacts/ntfevents/red/summary.json`).
- **CSharpier (on all 5 modified/created C# files):**
  - `dotnet csharpier format` (`EXIT=0`, `961ms`) and `dotnet csharpier check` (`EXIT=0`, `920ms`).
- **Final Offline Gates (`Release`, `cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/ntfevents/final2 -FocusedProject app -FocusedFilter 'FullyQualifiedName~Notifications'`
  - `diff-check`: `EXIT=0` (`0.25s`), `diff-check-staged`: `EXIT=0` (`0.21s`), `git-status`: `EXIT=0` (`0.21s`)
  - `build`: `EXIT=0` (`3.71s`, `warnings=0`, `errors=0`)
  - `focused`: `EXIT=0` (`2.69s`), TRX `total=13 executed=13 passedCount=13 failed=0 skipped=0` (`.artifacts/ntfevents/final2/trx-focused/focused.trx`)
  - `app`: `EXIT=0` (`4.12s`), TRX `total=1380 executed=1380 passedCount=1380 failed=0 skipped=0` (`.artifacts/ntfevents/final2/trx-app/app.trx`)
  - `infra`: `EXIT=0` (`60.91s`), TRX `total=3604 executed=3604 passedCount=3604 failed=0 skipped=0` (`.artifacts/ntfevents/final2/trx-infra/infra.trx`)
  - Concurrent wall time: `60.9s`; `ALL_PASSED=True`; summary: `.artifacts/ntfevents/final2/summary.json`.

## Cleanup, Hygiene & Limitations
- `git status -sb` shows only the 5 allowlisted C# files plus this report (and pre-existing unrelated untracked workspace files). No files staged or committed.
- An earlier final run (`.artifacts/ntfevents/final`) failed to compile due to local variable/helper mismatches in `ReminderCheckpointTests.cs`; fixed, re-formatted, and verified cleanly in `.artifacts/ntfevents/final2`.
- No database, integration, or Docker checks were selected or run (pure offline Application logic scope).
- **Stop confirmation:** All task writes and background/verification commands have stopped.

## Codex acceptance
Verified behavioral RED, final2 build and per-child exits and TRX, calculation
branches and assertions including DST, corrected timers, separate gravity events
and iodine timing. Delivery still requires storage and worker integration.
Ignored ntfevents evidence retained under the session cleanup restriction.
