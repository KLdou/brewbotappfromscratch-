# P2-CALCULATION-AUTODETECT — Antigravity report

- **Task:** `P2-CALCULATION-AUTODETECT` (9b865c6daab3 P2 #1 sibling paths — guard boil selection and manual recalculation against disabled `AutoDetectChangesEnabled`)
- **Session:** `cc8ffed1-c995-4960-a96a-1085f478f736` (`seq 665 -> 666 -> 667`)
- **Branch / Base:** `feat/application` at `b025f4d` (no commits, no pushes, no measurement/API/UoW/DB changes)
- **Allowlist files changed:**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionTransactionGuard.cs` (+11 / -3)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.cs` (+5)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.cs` (+5)
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestSession.cs` (+2)
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTransactionTests.cs` (+127)
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandTransactionTests.cs` (+95)
  - `docs/superpowers/reports/2026-12-27-calculation-autodetect-antigravity.md` (this report)
- **Plan:** `docs/superpowers/plans/2026-12-27-calculation-autodetect.md`

## Changes

- Extracted `internal static void EnsureAutoDetectChangesEnabled(BrewBotDbContext dbContext, string operationDescription)` in `BrewSessionTransactionGuard` and reused it in all three gates (`BrewSessionTransactionGuard.BeginCleanTransactionAsync`, `BrewSessionBoilStepWriteRepository.BeginCleanTransactionAsync`, `BrewActualResultWriteRepository.BeginCleanTransactionAsync`) strictly **after** existing `DetectChanges()` and pending-change rejection and **before** `BeginTransactionAsync`. All existing pending-change error messages, cancellation checks, caller flags, and tracker entries remain intact.
- Added `BeginCount` counter to `BrewSessionBoilStepTestSession` (incremented in `BeginAsync`).
- Added `ChangeBoilStepAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable` in `BrewSessionBoilStepTransactionTests` (valid `Set` without confirmation, real `EfUnitOfWork`, unrelated `Unchanged` entity, asserts `InvalidOperationException` identifying `AutoDetectChangesEnabled`, caller flag still `false`, zero `Begin`/`Flush`/`Commit`/`Rollback`, unchanged working + `DurableState`, intact clean tracker, then successful retry after explicit re-enable with updated version/pointer/calc history/durable state).
- Added `RecalculateAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable` in `BrewActualResultCommandTransactionTests` (valid prior facts + forecast calculation, `OnBegin` counter, unrelated `Unchanged` entity, asserts `InvalidOperationException` identifying `AutoDetectChangesEnabled`, caller flag still `false`, zero `Begin`/`Flush`/`Commit`/`Rollback`, unchanged session/pointer/ops/audits/events/calcs/inputs, intact clean tracker, then successful retry after explicit re-enable with updated version/pointer/calc history and 1 `BrewCalculation` audit).
- Measurement write paths were explicitly left untouched per plan.

## Evidence (CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)

- **Behavioral RED** (`.artifacts/calculation-autodetect-665/red/`): build `exit=0 elapsed=40.06s`; tests `exit=1 elapsed=9.54s`, TRX `total=2 executed=2 passed=0 failed=2 skipped=0` — both `ChangeBoilStepAsync` and `RecalculateAsync` threw no exception with disabled `AutoDetectChangesEnabled` on a clean tracker.
- **Focused run #1** (`.artifacts/calculation-autodetect-665/focused/`): build `exit=0 elapsed=16.09s`; App `21/0/0` (`exit=0`, `3.18s`), Infra `70/1/0` (`exit=1`, `10.61s`) — first fail was `Assert.Single(session.Audits)` in the new `RecalculateAsync` test because `RecalculateAsync` creates 1 `BrewCalculation` audit + 4 `MeasurementCorrection` `Created` audits; narrowed to `a => a.EntityKind == "BrewCalculation"`.
- **Focused run #2** (`.artifacts/calculation-autodetect-665/focused/{app-trx-2,infra-trx-2}`): build `exit=0 elapsed=6.68s`; filter `FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionBoilStep|FullyQualifiedName~BrewActualResultCommand`:
  - Application.Tests: `exit=0 elapsed=2.67s total=21 executed=21 passed=21 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=9.82s total=71 executed=71 passed=71 failed=0 skipped=0`
- **Style & diff gates** (`.artifacts/calculation-autodetect-665/style/`, wall `77.87s`): `dotnet tool restore` `exit=0 (0.44s)`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` `exit=0 (34.37s)`, `dotnet csharpier format .` `exit=0 (1.66s)`, `./scripts/check-code-style.ps1` `exit=0 (41.26s)`, `git diff --check` `exit=0`.
- **Final build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=6.25s`, `0 Warning(s)`, `0 Error(s)`.
- **Final concurrent unit tests** (`.artifacts/calculation-autodetect-665/final/`):
  - Application.Tests: `exit=0 elapsed=3.88s total=1269 executed=1269 passed=1269 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=194.05s total=3171 executed=3171 passed=3171 failed=0 skipped=0`
- **`git status --short`:** only the six allowlisted source/test files modified (+ pre-existing untracked docs/assets and plan).

## Limitations & Unselected Checks

- Measurement repository paths were explicitly excluded per plan (separate treatment needed).
- Offline tests do not cover live PostgreSQL/integration/GET/RoundTrip suites (out of scope per plan).
- Retained evidence: `.artifacts/calculation-autodetect-665/` (`red`, `focused`, `style`, `final`). Did not touch `.artifacts/phase2-665-prep/`.
- Cleanup: none needed (no temp DBs or leftover processes). All task writes and commands have stopped.

## Codex acceptance 668
Reviewed during independent verification. The shared check (public method
on an internal type) runs after pending-change rejection, before begin.
Verified both RED failures, correction of the overly broad audit assertion
and 21 + 71 focused passes. Both commands leave clean tracked state intact
and succeed with a new result and preserved forecast on same-scope retry.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1269/0/0 (3.98s), Infrastructure 3171/0/0 (202.01s).
Removed scoped calculation-autodetect-665 and calculation-autodetect-668 evidence after review.
