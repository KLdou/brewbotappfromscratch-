# ER-REMINDER-EDGES — Antigravity Report

- **Task:** `ER-REMINDER-EDGES` (S2-079.02 / S2-080.01 / S2-107.02)
- **Branch:** `feat/telegram-ai` (HEAD `e71da33`, reconciled against `345d91ead17d`)
- **`tests_final`:** `true` (all final gates passed on unchanged final code/tests/build inputs)

## Changed files

- `server/src/BrewBotApp.Application/Notifications/PlanReminderSchedule.cs` — enforce inclusive `RepeatSeconds` range `1..86400` when `GlobalRemindersEnabled` is true (same `ArgumentOutOfRangeException` path); preserve disabled precedence without clamping.
- `server/src/BrewBotApp.Application/Notifications/ReminderSchedule.cs` — enforce inclusive `RepeatSeconds` range `1..86400` when `GlobalRemindersEnabled && SessionRemindersEnabled` (preserving global and session-override disabled precedence); emit `StepDue` from `EstimatedEndAt` (when `PlannedDurationSeconds` is absent) only if normalized `EstimatedEndAt >=` normalized `ActualStartAt`.
- `server/src/BrewBotApp.Application/Notifications/ReminderDispatchMessageBuilder.cs` — update `KindBoilGravity` private Russian label to `«Измерить плотность в начале кипячения»`.
- `server/tests/BrewBotApp.Application.Tests/Notifications/PlanReminderScheduleTests.cs` — added boundary (`0`, `1`, `86400`, `86401`) and disabled precedence tests.
- `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderScheduleTests.cs` — added boundary/disabled/session-override `RepeatSeconds` tests; added `EstimatedEndAt` before/prev-microsecond/same-microsecond/equal/after tests, independent `WaterSalts`/`MashPh`/`BoilGravity` emission (pinning `BoilGravity` timing at designated boil start), and explicit duration precedence tests.
- `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderDispatchMessageBuilderTests.cs` — updated `BoilGravity` assertion and pinned exact Russian labels for all reminder kinds.

## Behavioral RED verification

- Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erremedges/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~ReminderScheduleTests|FullyQualifiedName~ReminderDispatchMessageBuilderTests' -SkipFull`
- `build` (Release, `-m`): `PASS`, 0 warnings / 0 errors, `44.46s`, exit `0`
- `focused` (`app`, filter above): `FAIL` (expected behavioral RED), `15 passed / 5 failed / 0 skipped` (20 executed), `3.28s`, exit `1`
  - Failures covered all three items: `PlanReminderScheduleTests.RepeatSeconds_...` (`86401` did not throw), `ReminderScheduleTests.RepeatSeconds_...` (`86401` did not throw), `ReminderScheduleTests.EstimatedEndAt_fallback_...` (stale `EstimatedEndAt < ActualStartAt` emitted `StepDue`), and both `ReminderDispatchMessageBuilderTests` `BoilGravity` label tests (old wording).
- Evidence: `.artifacts/erremedges/red/summary.json`, `.artifacts/erremedges/red/focused.log`, `.artifacts/erremedges/red/trx-focused/focused.trx`

## Final verification (`tests_final=true`)

- Command: `powershell -NoProfile -NonInteractive -File scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erremedges/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~ReminderScheduleTests|FullyQualifiedName~ReminderDispatchMessageBuilderTests'`
- Environment: `CPU_COUNT=16`, `Config=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `CONCURRENT_WALL=72.53s`
- `diff-check` / `diff-check-staged` / `git-status`: `PASS`, `0.26s` / `0.21s` / `0.22s`, exit `0`
- `build` (Release, `-m`): `PASS`, 0 warnings / 0 errors, `36.26s`, exit `0`
- `focused` (`app`, filter above): `PASS`, `20 passed / 0 failed / 0 skipped`, `3.07s`, exit `0`
- `app` (`BrewBotApp.Application.Tests`, `--no-build`): `PASS`, `1945 passed / 0 failed / 0 skipped`, `4.93s`, exit `0`
- `infra` (`BrewBotApp.Infrastructure.Tests`, `--no-build`): `PASS`, `3892 passed / 0 failed / 0 skipped`, `72.54s`, exit `0`
- Evidence: `.artifacts/erremedges/final/summary.json`, `.artifacts/erremedges/final/env.txt`, `.artifacts/erremedges/final/trx-focused/focused.trx`, `.artifacts/erremedges/final/trx-app/app.trx`, `.artifacts/erremedges/final/trx-infra/infra.trx`, plus per-step `.log` and `.exit` files.

## Cleanup, limitations, and stop confirmation

- **Retained evidence:** `.artifacts/erremedges/red/` and `.artifacts/erremedges/final/` kept under ignored `.artifacts/` for Codex verification. No extra files created outside the allowlist.
- **Unselected/pending checks:** No database or external calls executed per plan; CSharpier formatting runs at pre-commit (`-SkipStyle` default in `run-task-gates.ps1`).
- **Stop confirmation:** All task writes and commands have stopped prior to publishing `RESULT`.
