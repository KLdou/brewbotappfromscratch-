# P2-RECALC-SCOPE-30 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` (`f36d879`), primary checkout `D:\Projects\brewbotappfromscratch`
- **Plan:** `docs/superpowers/plans/2026-12-28-recalculation-scope.md`
- **Finding validated:** `#30.2` (`ExternalReview/brewbot-review-9c6e117ab6d2.md:13`) at reviewed SHA `9c6e117ab6d2` and `HEAD` `f36d879` (no P3, no production edits, no staging/commit, no schema/live DB)

## Validation & Trace

- **Code trace:** `ChangeSelectionAsync` (`BrewMeasurementWriteRepository.Selections.cs:530` -> `CommitMeasurementMutationAsync`, `Corrections.cs:509-552`), `CorrectAsync` (`Corrections.cs:204` -> `CommitMeasurementMutationAsync`), `ReviseAsync` (`Revisions.cs:557` -> `CommitTwoPhaseMeasurementRevisionAsync`, `BrewMeasurementWriteRepository.cs:978-1045`), and `ChangeBoilStepAsync` (`BrewSessionBoilStepWriteRepository.cs:453` -> `CommitMutationAsync`, `583-617`) all flush domain changes before calling `BrewActualResultAutoRecalculator.ApplyAfterDomainFlushAsync`.
- **Rollback & guard:** On a normal post-flush domain refusal (e.g., `InvalidData("BrewPlanId")`), all four paths dispose the uncommitted transaction (`transaction.DisposeAsync()` -> `EfUnitOfWork.DisposeTransactionAsync` -> `RollbackTransactionBestEffortAsync`), which rolls back and sets `this.poisoned = true`. Any subsequent call on that `EfUnitOfWork` hits `ThrowIfUnavailable()` (`EfUnitOfWork.cs:856-869`) and throws `InvalidOperationException("The Unit of Work has failed and cannot be reused.")` before any mutation.
- **Disposition:** Confirmed intentional EF/UoW protection (not a bug, no partial persistence, no unsafe write). Clean no-write exits (replays, confirmation previews, pre-flush validation refusals) use `RollbackCleanAsync` (`EfUnitOfWork.cs:537-617`) and keep the UoW usable; dirty/flushed rollbacks must poison the UoW.

## Edited Files (Allowlist Only)

- `docs/architecture/2026-10-08-unit-of-work.md`: Added `Scope boundary per independent command` clarifying that any future command host owns a fresh DI scope per independent write/tool invocation (including after expected post-flush domain refusals), must dispose the old scope and resolve dependencies anew, must never reset a poisoned UoW or treat scope replacement as automatic retry, and distinguishing clean no-write exits (`RollbackCleanAsync`) without weakening rollback rules.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteAutoRecalculationTests.cs`: Extended the three existing `StageAsync` failure cases (`ChangeSelection`, `Revise`, `Correct`) to verify same-scope rejection before mutation (`InvalidOperationException` exact message, unchanged flush/commit/rollback/spy/row counts and durable snapshot, live undisposed fixture), explicit disposal of old UoW/DbContext, and a real committed `RecordAsync` in a fresh `EfUnitOfWork`/`BrewBotDbContext` seeded from an equivalent durable baseline (not mutated tracked state).
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepAutoRecalculationTests.cs`: Extended `StageAsync_failure_inside_ChangeBoilStepAsync_rolls_back_entire_transaction` with the same-scope rejection-before-mutation check, explicit disposal, and a real committed `ChangeBoilStepAsync` (including recalculation) in a fresh `EfUnitOfWork`/`BrewBotDbContext` from an exact equivalent durable baseline.

## Verification Evidence

- **RED (reuse hypothesis):**
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/scope30/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWriteAutoRecalculationTests|FullyQualifiedName~BrewSessionBoilStepAutoRecalculationTests'`
  - Exit `1` (`build`: 0W/0E, `37.91s`; `focused`: `6/8` passed, `2` failed, `9.92s`).
  - Both failures hit the exact guard in `EfUnitOfWork.ThrowIfUnavailable()` (`EfUnitOfWork.cs:865` via `BeginTransactionAsync`): `System.InvalidOperationException : The Unit of Work has failed and cannot be reused.`.
  - Retained: `.artifacts/scope30/red/summary.json`, `focused.log`, `trx-focused/focused.trx`.
- **FINAL (offline gates, no subsequent edits):**
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/scope30/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWriteAutoRecalculationTests|FullyQualifiedName~BrewSessionBoilStepAutoRecalculationTests|FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'`
  - `ALL_PASSED=True`, `tests_final_candidate=True`, `tests_final=true`
  - Environment: CPU=16, `Configuration=Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `skip_style=true` (style at Codex pre-commit only)
  - Steps: `diff-check` `0.1s` (exit 0), `git-status` `0.09s` (exit 0), `build` `18.9s` (0W/0E, exit 0), `focused` `9.77s` (`22/22` passed, exit 0), `app` `4.37s` (`1304/1304` passed, exit 0), `infra` `50.55s` (`3343/3343` passed, exit 0), `CONCURRENT_WALL=52.6s`.
  - Retained: `.artifacts/scope30/final/summary.json`, logs, and TRX files under `.artifacts/scope30/final/trx-{focused,app,infra}/`.

## Cleanup, Limits & Handoff

- **Simulated vs real DI/DB limits:** Tests exercise the real `EfUnitOfWork`, real `BrewBotDbContext`, real `BrewActualResultAutoRecalculator`, and real `BrewActualResultWriter` (for fresh-scope commits) over in-memory `IUnitOfWorkSession` test doubles (`MeasurementAutoRecalcTestSession`, `BrewActualResultCommandTestSession`) with no live PostgreSQL execution and no real ASP.NET/DI host container (no host exists yet in Phase 2).
- **Pending/unselected checks:** Code style/formatting (Codex pre-commit), live PostgreSQL integration tests (out of scope / requires authorization).
- **Cleanup & stop confirmation:** No untracked temp files left outside `.artifacts/scope30/`; no staging or commits performed. All task writes and commands stopped prior to `RESULT` publication.
