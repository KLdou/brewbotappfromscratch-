# P2-NTF-SCHEDULE Implementation Report (Antigravity / Gemini)

- **Task:** `P2-NTF-SCHEDULE` (deterministic brew reminder projection & missed reminder grouping)
- **Branch / Base:** `feat/application` @ `750b7cf`
- **Plan:** `docs/superpowers/plans/2026-12-29-ntf-schedule.md`
- **Outcome:** `completed` (`tests_final=true`)

## Changes (strictly within allowlist)
1. `server/src/BrewBotApp.Application/Notifications/ReminderSchedule.cs`
   - Pure static `ReminderSchedule.ForSession(SessionInput)` reusing `BrewSessionStepScheduler.StepScheduleNode`, `BrewSessionValidation.NormalizeUtcToMicroseconds`, and `BrewSessionValidation.AddSecondsOrNull` (no local clock, EF, or mutable state).
   - Validates caller errors upfront (null input/steps, empty required IDs, empty `MashInStepId`, duplicate `StepId`, non-positive `RepeatSeconds` when enabled).
   - Returns empty for globally/session disabled, archived, terminal (`Completed`/`Cancelled`), or unknown session statuses; active states `Brewing`/`Fermenting`/`Packaging` only; skips `Cancelled`/`Skipped` steps.
   - Emits `MashPh` (`actualStart + 900 s`, key `MashPh:{sessionId:D}:{stepId:D}`) ONLY on the explicitly selected `MashInStepId` with `ActualStartAt` in `Active` or `Completed` status (independent of `StepDue`; no phantom events on absent selection, estimates, or overflow).
   - Emits `StepDue` (`StepDue:{sessionId:D}:{stepId:D}`) for `Active` steps with `ActualStartAt` and no `ActualEndAt`, using `actualStart + plannedDuration` when known (0 s valid, overflow skipped) and falling back to `EstimatedEndAt` only when duration is unavailable; deterministic sort by `(PlannedAtUtc, DeduplicationKey Ordinal)`.
2. `server/src/BrewBotApp.Application/Notifications/ReminderRecovery.cs`
   - Pure static `ReminderRecovery.GroupDue(now, items)` normalizing instants to UTC microseconds, rejecting null/empty IDs and conflicting duplicates for the same `(UserId, NotificationId)`, collapsing identical duplicates, including exact deadline (`dueUtc <= nowUtc`, `Lateness = TimeSpan.Zero`), excluding future items, grouping strictly by `(UserId, BrewPlanId, BrewSessionId)` (never merging a session with its standalone plan or different sessions/owners), sorting items by `(DueAtUtc, NotificationId Ordinal)` and groups deterministically by `(EarliestDueAtUtc, UserId, BrewPlanId, BrewSessionId)`.
3. `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderScheduleTests.cs`
   - Covers disabled/archived/terminal/unknown vs active session states, caller error validation, `MashPh` (`09:59+03 -> 07:14Z`, Active & Completed, +2 min shift preserving key, independent `StepDue`, absent/cancelled/skipped guards), Example D (5 min heat, target reached 1 min earlier, 20 min rest ends 19 min after report over stale estimate), fallback estimate, zero duration vs overflow.
4. `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderRecoveryTests.cs`
   - Covers empty/future-only/exact deadline with offset, shuffled multi-owner / two-session / standalone-plan grouping and deterministic order + exact lateness, identical duplicate collapsing, and conflicting duplicate / empty ID rejection.

## Verification Evidence
- **Behavioral RED (`.artifacts/ntfschedule/red`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/ntfschedule/red -Phase red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~Notifications'`
  - Results: `diff-check` exit 0 (`0.24s`), `diff-check-staged` exit 0 (`0.21s`), `git-status` exit 0 (`0.22s`), `build` exit 0 `0/0` (`19.05s`), `focused` exit 1 (`3.09s`, `0/7` passed, `7` failed). TRX: `.artifacts/ntfschedule/red/trx-focused/focused.trx`; log: `.artifacts/ntfschedule/red/focused.log`.
- **CSharpier (final):** `dotnet csharpier format` (`1018ms`) + `dotnet csharpier check` (`856ms`) on all 4 new C# files -> exit 0.
- **Final Offline Gates (`.artifacts/ntfschedule/final`, `ALL_PASSED=True`):**
  - Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -OutDir .artifacts/ntfschedule/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Notifications'`
  - Results: `diff-check` exit 0 (`0.26s`), `diff-check-staged` exit 0 (`0.22s`), `git-status` exit 0 (`0.21s`), `build` exit 0 `0/0` (`14.02s`), `focused` `7/7` (`2.67s`), `Application.Tests` `1374/1374` (`3.95s`), `Infrastructure.Tests` `3604/3604` (`61.91s`), `CONCURRENT_WALL=61.9s` (`workerCpu=not recorded` in TRX).
  - Artifacts: `.artifacts/ntfschedule/final/summary.json`, `.artifacts/ntfschedule/final/trx-focused/focused.trx`, `.artifacts/ntfschedule/final/trx-app/app.trx`, `.artifacts/ntfschedule/final/trx-infra/infra.trx`.

## Cleanup, Limitations & Handoff
- No existing contracts, config, DI, DB, schema, or packages touched; `.artifacts/ntf-schema-next.md` and `.agent-exchange/session.json` untouched.
- No staging/commit/push performed; all task writes and commands stopped prior to publishing `RESULT`.

## Codex acceptance
Reviewed the four sources and Gemini build, RED scaffold failures, final child exits
and TRX. Covers calculations only; no worker, client surface or storage claimed.
Ignored ntfschedule logs retained under the session cleanup restriction.
