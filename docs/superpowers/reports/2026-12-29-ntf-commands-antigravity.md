# Report: P2-NTF-COMMANDS (Antigravity)

- **Task:** `P2-NTF-COMMANDS` (`sequence = 1105`, base `HEAD = 136c01e884138f13f47f2b970242da0b1889a581`, branch `feat/application`)
- **Outcome:** `completed`
- **tests_final:** `true`

## Changes
- **Application (`server/src/BrewBotApp.Application/Notifications/`):**
  - `SessionReminderCommandModels.cs`: Added `SessionReminderStepRole` (`MashIn=1`, `MashOut=2`, `GravityCheck=3`), `SessionReminderStepAction` (`Set=1`, `Clear=2`), `SetSessionRemindersCommand` (nullable `bool? RemindersEnabled` so omitted boolean fails closed), `ChangeSessionReminderStepCommand`, prepared commands, and immutable `SessionReminderSettingsResult` (resulting `RemindersEnabled`, all 4 step pointers including preserved `BoilStepId`, `SessionConcurrencyVersion`, `WasReplayed`, `OperationId`, `CommittedAt`).
  - `ISessionReminderCommands.cs`, `SessionReminderValidation.cs`, `SessionReminderCommands.cs`: Enforced cancellation and `ICommandAccessService.CheckMutationAccess` before validation/replay, strict ID/version/enum/key validation, normalized payload hashes (`session-reminders-toggle:v1`, `session-reminder-step-change:v1`), and delegation to `ISessionReminderWriteRepository`.
- **Infrastructure (`server/src/BrewBotApp.Infrastructure/`):**
  - `Repositories/SessionReminderWriteRepository.cs`, `.Projections.cs`, `.Replay.cs`: Implemented canonical lock order (`idempotency -> OwnerSession`), writable status guard (`Brewing`/`Fermenting`/`Packaging` only; rejects archived/`Completed`/`Cancelled`), redundant-write conflicts, independent toggling, `Set` (`Pending`/`Active`/`Completed`, no kind/name inference) and `Clear` (matching ID+version even on `Skipped`/`Cancelled`), single-flush atomic persistence (`DomainOperation`, `DomainAudit` `schemaVersion=1` before/after, `BrewEvent`), stable replay from validated audit evidence after subsequent mutations, and fail-closed handling for mismatches, corrupted audits, and concurrency/idempotency conflicts.
  - `DependencyInjection.cs`: Registered scoped `ISessionReminderCommands` and `ISessionReminderWriteRepository`.
- **Tests & Tool Cards:**
  - `server/tests/BrewBotApp.Application.Tests/Notifications/SessionReminderCommandsTests.cs`: Access, cancellation, validation (including omitted boolean/enums), and hash coverage.
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/SessionReminderWriteRepositoryTests.cs`: DI `ValidateOnBuild`/`ValidateScopes`, toggle/set/replace/clear all roles preserving `BoilStepId`, owner/step isolation, SQL translation without joins, replay stability, corrupted audit fail-closed, archived rejection, and concurrency conflict rollback.
  - `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/PostgresCommandTestServiceCollectionExtensions.cs`: Mirrored scoped `ISessionReminderWriteRepository` registration.
  - `docs/agent-tools/sessions/reminders.md` & `docs/agent-tools/README.md`: Added Russian tool cards for `brew_session_set_reminders` and `brew_session_change_reminder_step` without delivery claims.

## Verification Evidence
- **Behavioral RED:** `scripts/run-task-gates.ps1 -Phase red -OutDir .artifacts/ntfcommands/red3 -FocusedProject both -FocusedFilter 'FullyQualifiedName~SessionReminder' -SkipFull` -> `build EXIT=0 (0w/0e, 21.55s)`, `focused-app EXIT=1 (4.5s)`, TRX `3/3` failed (`.artifacts/ntfcommands/red3/summary.json`, `.artifacts/ntfcommands/red3/trx-focused-app/focused-app.trx`).
- **CSharpier:** `dotnet csharpier check` `EXIT=0` on all 11 touched C# files.
- **Final Offline Gates (`final3`, `Release`, `cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`):**
  - Command: `scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/ntfcommands/final3 -FocusedProject both -FocusedFilter 'FullyQualifiedName~SessionReminder'`
  - `diff-check` `EXIT=0` (`0.25s`), `diff-check-staged` `EXIT=0` (`0.22s`), `git-status` `EXIT=0` (`0.21s`), `build` `EXIT=0` (`32.97s`, `0w/0e`)
  - `focused-app`: `EXIT=0` (`2.45s`), TRX `3/3` passed (`.artifacts/ntfcommands/final3/trx-focused-app/focused-app.trx`)
  - `focused-infra`: `EXIT=0` (`9.44s`), TRX `10/10` passed (`.artifacts/ntfcommands/final3/trx-focused-infra/focused-infra.trx`)
  - `app`: `EXIT=0` (`3.91s`), TRX `1383/1383` passed (`.artifacts/ntfcommands/final3/trx-app/app.trx`)
  - `infra`: `EXIT=0` (`69.59s`), TRX `3617/3617` passed (`.artifacts/ntfcommands/final3/trx-infra/infra.trx`)
  - Concurrent wall: `69.58s`; `ALL_PASSED=True`; summary: `.artifacts/ntfcommands/final3/summary.json`.

## Limitations, Hygiene & Stop Confirmation
- Offline-only verification per plan; no PostgreSQL write/GET/provisioning commands executed; no git stage/commit.
- `git status -sb` contains only allowlisted files plus this report (and pre-existing unrelated untracked workspace files).
- **Stop confirmation:** All task writes and commands have stopped. User requested stopping after this task, so no mailbox watcher was restarted.
