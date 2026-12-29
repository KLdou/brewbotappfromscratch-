# P2-NTF-READ — Antigravity Report

- **Task:** `P2-NTF-READ` (Read session reminders without writes)
- **Branch:** `feat/application`
- **Outcome:** `completed`
- **tests_final:** `true`
- **commands_stopped:** `true`

## Scope Delivered
- **Application (`server/src/BrewBotApp.Application/Notifications/`):**
  - `ReminderReadModels.cs`: `SessionRemindersQuery`, `SessionReminderItem`, `SessionRemindersPage` (no internal deduplication keys, actor IDs, delivery bodies, or transport details; nullable `NotificationId` and `ConcurrencyVersion` with no fake IDs for projected inserts).
  - `ISessionReminderReadQueries.cs` & `SessionReminderReadQueries.cs`: checks `IQueryAccessService.CheckAccess` first (trusted actor only), validates `query`, `BrewSessionId`, `Offset >= 0`, `Limit` `1..200` via `IQueryRequestValidator`.
  - `ISessionReminderReadRepository.cs` & `ReminderReadProjection.cs`: pure offline projection composing `ReminderReconciliation.Reconcile`, suppressing `Custom`, obsolete, acknowledged, and no-longer-eligible rows; stable ordering by `NextDueAtUtc`, `Kind` (ordinal), `StepId`, and deterministic tie-breakers.
- **Infrastructure (`server/src/BrewBotApp.Infrastructure/`):**
  - `Repositories/ReminderReadRepository.cs`: rejects active transactions and pending `ChangeTracker` changes; opens a local `IsolationLevel.RepeatableRead` read-only snapshot on the scoped `BrewBotDbContext` with async disposal and no `SaveChanges`/writes; captures one `TimeProvider` UTC microsecond instant; hides unknown/foreign/archived sessions as indistinguishable `NotFound` (`BrewSessionId`); verifies frozen `BrewPlanRevisionRow`; composes `ReminderStore.LoadReconciliationInputAsync` + `ReminderReadProjection.Project`.
  - `DependencyInjection.cs`: scoped registrations for `ISessionReminderReadQueries` and `ISessionReminderReadRepository`.
- **Tests & Docs:**
  - `server/tests/BrewBotApp.Application.Tests/Notifications/ReminderReadTests.cs` (4 tests) and `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ReminderReadRepositoryTests.cs` (5 tests).
  - Test provider DI in `PersistentGetFixture.cs` and `PostgresCommandTestServiceCollectionExtensions.cs`.
  - Russian query card `docs/agent-tools/sessions/reminder-read.md` and index entry in `docs/agent-tools/README.md`.

## Verification Evidence
- **Behavioral RED:** `scripts/run-task-gates.ps1 -Phase red -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderRead' -OutDir .artifacts/ntfread/red -SkipFull`
  - `build`: EXIT=0 (6.56s, 0 warnings, 0 errors); `focused-app`: EXIT=1 (3.05s, 4/4 failed on behavioral assertions).
  - Summary: `.artifacts/ntfread/red/summary.json`; TRX: `.artifacts/ntfread/red/trx-focused-app/focused-app.trx`.
- **Formatting:** `dotnet csharpier format` on all 11 modified/created C# files (EXIT=0) prior to final run.
- **FINAL Gate:** `scripts/run-task-gates.ps1 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~ReminderRead' -OutDir .artifacts/ntfread/final`
  - `diff-check` EXIT=0 (0.24s), `diff-check-staged` EXIT=0 (0.21s), `git-status` EXIT=0 (0.21s), `build` EXIT=0 (6.87s, 0 warnings, 0 errors).
  - `focused-app`: EXIT=0 (2.47s, 4/4 passed) — `.artifacts/ntfread/final/trx-focused-app/focused-app.trx`
  - `focused-infra`: EXIT=0 (8.66s, 5/5 passed) — `.artifacts/ntfread/final/trx-focused-infra/focused-infra.trx`
  - `app`: EXIT=0 (3.94s, 1407/1407 passed) — `.artifacts/ntfread/final/trx-app/app.trx`
  - `infra`: EXIT=0 (61s, 3659/3659 passed) — `.artifacts/ntfread/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=60.99s`; `ALL_PASSED=True`; summary: `.artifacts/ntfread/final/summary.json`.

## Limitations & Cleanup
- Live PostgreSQL GET integration tests were not run (offline verification only per assignment; persistent GET preflight/fixture compatibility is separate).
- No staging, commits, or live DB access performed. All task writes and commands have stopped.
