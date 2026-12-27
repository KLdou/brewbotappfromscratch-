# P2-BOIL-DURABILITY — Antigravity report

- **Task:** `P2-BOIL-DURABILITY` (9c6e117ab6d2 P2 #3 — boil step selection rollback through final calculation pointer flush)
- **Session:** `cc8ffed1-c995-4960-a96a-1085f478f736` (`seq 657 -> 658 -> 659`)
- **Branch / Base:** `feat/application` at `1d57ed4` (no commits, no pushes, no production edits)
- **Allowlist files changed:**
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandTestSession.cs` (+8)
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepAutoRecalculationTests.cs` (+524 / -13)
  - `docs/superpowers/reports/2026-12-27-boil-durability-antigravity.md` (this report)
- **Plan:** `docs/superpowers/plans/2026-12-27-boil-durability.md`

## Changes

- Added minimal opt-in lifecycle hooks (`OnBegin`, `OnFlushSucceeded`, `OnCommit`, `OnRollback`) to `BrewActualResultCommandTestSession`, keeping existing `OnFlush`/`FlushFailureAt`/`FlushFailure` and all other suites intact. `OnFlush` fires strictly before `OnFlushSucceeded`, so throwing inside `OnFlush` or via `FlushFailure` prevents updating tentative state.
- Added opt-in `BoilDurableStore` in `BrewSessionBoilStepAutoRecalculationTests` using independent scalar snapshot records detached from tracked rows and `JsonDocument` (`MissingInputCodes` copied and compared element-wise). `SeedDurableBaseline()` captures durable state; only `OnFlushSucceeded` updates `TentativeSnapshot`; `OnCommit` publishes only `TentativeSnapshot` (never recapturing live CLR rows); `OnRollback` clears `TentativeSnapshot`.
- Strengthened `StageAsync_failure_inside_ChangeBoilStepAsync_rolls_back_entire_transaction` (first `Set`) to share one real `EfUnitOfWork`, disposed `BrewBotDbContext`, and real `BrewActualResultAutoRecalculator`, failing only via `BoilSpyWriter`. Asserts exact error, 1 writer call after 1 domain flush, 1 flush total, 0 commits, 1 rollback, cleared `TentativeSnapshot`, tentative domain changes at writer entry (version 5, `BoilStepId = StepAId`, null `CurrentCalculationId`, operation, audit, event), disposed working-row audit, empty durable audits, and full durable baseline equality (session version, `BoilStepId`, `CurrentCalculationId`, `UpdatedAt`, operations, audits, events, corrections, calculations, measurement and usage inputs).
- Added `Final_pointer_flush_failure_on_confirmed_replace_rolls_back_to_previous_boil_selection` with real writer, shared UoW, and disposed context: commits `Set A`, runs `Replace A -> B` preview, then throws a distinct `InvalidOperationException` in `session.OnFlush` on the final pointer flush (`flushesAfterPreview + 3`). Verifies exact A durable commit (version 5, `BoilStepId = StepAId`, `CurrentCalculationId`, 41.52 IBU, 5.32 ABV, 4 measurement inputs, 1 usage input), exact exception instance, 0 additional commits, 1 rollback relative to preview, cleared `TentativeSnapshot`, preceding tentative snapshot holding B calculation + 4 measurement inputs + 1 usage input with still-A pointer and version 6, disposed working-row audit for B, and full preservation of durable baseline A with no leaked B rows.
- Set Step B's boil window (`[baseNow - 3h, baseNow - 2h30m]`) in the new test so the seeded hop usage (`OccurredAt = baseNow - 3h`) falls inside Step B's window per `BrewActualResultCalculator.Bitterness.cs`, ensuring calc B also writes a `CalculationUsageInputRow` for rollback coverage.

## Evidence (CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)

- **Behavioral RED** (`.artifacts/boil-durability-657/red/`): build `exit=0 elapsed=40.38s`; test `StageAsync_failure_inside_ChangeBoilStepAsync_rolls_back_entire_transaction` `exit=1 elapsed=9.34s`, TRX `total=1 executed=1 passed=0 failed=1 skipped=0` — unsplit fake leaked `ConcurrencyVersion = 5, BoilStepId = StepAId, UpdatedAt = 12:00Z` instead of baseline `4, null, 11:00Z`.
- **Focused run #1** (`.artifacts/boil-durability-657/focused/`, `build.log`, `app-trx`, `infra-trx`): build `exit=0 elapsed=10.56s`; App `90/0/0` (`3.37s`), Infra `104/1/0` (`10.43s`) — caught calc B omitting usage input because original Step B window excluded `usage.OccurredAt`. (PowerShell `Start-Process` without `-Wait` left child `ExitCode` blank; fixed in run #2 via parallel `run_command`.)
- **Focused build #2** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=6.60s`.
- **Focused concurrent tests #2** (`--filter "FullyQualifiedName~BrewSessionBoilStepAutoRecalculationTests|FullyQualifiedName~BrewActualResult|FullyQualifiedName~BrewSessionBoilStepCommandsTests"`, `.artifacts/boil-durability-657/focused/{app-trx-2,infra-trx-2}`):
  - Application.Tests: `exit=0 elapsed=2.78s total=90 executed=90 passed=90 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=10.01s total=105 executed=105 passed=105 failed=0 skipped=0`
- **Style & diff gates** (`.artifacts/boil-durability-657/style/`, wall `78.23s`): `dotnet tool restore` `exit=0 (0.46s)`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` `exit=0 (33.80s)`, `dotnet csharpier format .` `exit=0 (1.55s)`, `./scripts/check-code-style.ps1` `exit=0 (42.28s)`, `git diff --check` `exit=0`.
- **Final build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=6.27s`, `0 Warning(s)`, `0 Error(s)`.
- **Final concurrent unit tests** (`.artifacts/boil-durability-657/final/`):
  - Application.Tests: `exit=0 elapsed=3.88s total=1269 executed=1269 passed=1269 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=199.56s total=3167 executed=3167 passed=3167 failed=0 skipped=0`
- **`git status --short`:** only the two allowlisted test files modified (+ pre-existing untracked docs/assets and plan).

## Limitations & Unselected Checks

- Offline scalar snapshots emulate flush/commit/rollback semantics in memory; they do not verify live PostgreSQL MVCC, WAL, foreign keys, or SQL constraints.
- Snapshot arrays are fresh scalar copies (not immutable collections).
- No integration/GET/PostgreSQL/RoundTrip tests run (out of scope per plan).
- Retained evidence: `.artifacts/boil-durability-657/` (`red`, `focused`, `style`, `final`). Did not touch `.artifacts/phase2-657-prep/`.
- Cleanup: none needed (no temp DBs or background processes). All task writes and commands have stopped.

## Codex acceptance 660
Reviewed the diff during independent gates. Verified writer rejection after
domain flush and replacement failure on pointer flush: successful-flush
snapshots retain the prior pointer and linked calculation inputs, rollback
discards tentative data, and audit disposal does not invalidate scalar copies.
Offline transaction simulation, not database evidence. Verified RED and final
focused TRX. Independent restore/style/CSharpier/style script/diff check and
Release -m build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1269/0/0 (4.07s), Infrastructure 3167/0/0 (198.94s).
Removed scoped boil-durability-657 and boil-durability-660 evidence after review.
