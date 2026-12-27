# P2-MEASUREMENT-AUTODETECT — Antigravity report

- **Task:** `P2-MEASUREMENT-AUTODETECT` (9b865c6daab3 P2 #1 measurement sibling path — detect measurement and actual result changes at flush when `AutoDetectChangesEnabled` is off)
- **Session:** `cc8ffed1-c995-4960-a96a-1085f478f736` (`seq 669 -> 670 -> 671`)
- **Branch / Base:** `feat/application` at `fe32470` (no commits, no pushes, no global EF/UoW/session-gate/API/DB changes)
- **Allowlist files changed:**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementFlush.cs` (new, 21 lines)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.cs` (+15 / -3)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Corrections.cs` (+5 / -1)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAutoRecalculator.cs` (+15 / -3)
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs` (+305 / -4)
  - `docs/superpowers/reports/2026-12-27-measurement-autodetect-antigravity.md` (this report)
- **Plan:** `docs/superpowers/plans/2026-12-27-measurement-autodetect.md`

## Changes

- Added `internal static class BrewMeasurementFlush` with `SaveChangesAsync(BrewBotDbContext dbContext, IUnitOfWork unitOfWork, CancellationToken cancellationToken)`: checks `cancellationToken.ThrowIfCancellationRequested()`, calls `dbContext.ChangeTracker.DetectChanges()` **only** when `!dbContext.ChangeTracker.AutoDetectChangesEnabled`, and delegates to `unitOfWork.SaveChangesAsync(cancellationToken)`. No direct `DbContext.SaveChangesAsync`, no flag mutation, preserves all phases, version suppression scopes, rollback, and guard ordering.
- Routed all 7 flush sites through `BrewMeasurementFlush.SaveChangesAsync`:
  - `BrewMeasurementWriteRepository.CommitTwoPhaseMeasurementRevisionAsync`: domain flush, suppressed pointer flush, advancing pointer flush (covers `RecordAsync`, `ReviseAsync`).
  - `BrewMeasurementWriteRepository.Corrections.cs`: correction/selection domain flush (`CommitMeasurementMutationAsync`, covers `CorrectAsync`, `ChangeSelectionAsync`).
  - `BrewActualResultAutoRecalculator.ApplyAfterDomainFlushAsync`: `Cancelled` pointer clear (suppressed), Phase 2 calculation/inputs/corrections flush, Phase 3 `CurrentCalculationId` pointer flush (suppressed).
- Extended `IdentityMapUnitOfWorkSession` in `BrewMeasurementWriteScopeTests` with opt-in `TrackAddedMeasurements` (tracks new `BrewMeasurementRow` as `Added` until `AcceptAllChanges` on domain flush) and `OnBeforeFlushDetect` (fires strictly **before** fake `DetectChanges`/`AcceptAllChanges`), plus backing `CurrentCalculationId` sync gated on `CurrentCalculationId.IsModified`.
- Added two behavioral tests with `AutoDetectChangesEnabled = false`, real `EfUnitOfWork`, dummy `BrewBotDbContext`, real `BrewActualResultAutoRecalculator`, and unrelated clean `EquipmentRow` (`probeDetectEvents == 0` via `DetectingAllChanges` confirming the probe itself never triggers detection):
  - `RecordAsync_with_disabled_AutoDetectChanges_marks_CurrentRevisionId_modified_at_pointer_flush_before_fake_detection`: verifies 3 flushes (domain `Added`/`null`, suppressed pointer `Modified`/`IsModified=true`/`null -> newRevisionId`, commit-phase `Unchanged`), version `5`, commit `1`, flag still `false`, unrelated clean entity untouched.
  - `ChangeSelectionAsync_with_disabled_AutoDetectChanges_marks_CurrentCalculationId_modified_at_pointer_flush_before_fake_detection`: first OG `Set` producing an `ActualResult`; verifies 4 flushes (domain `UpdatedAt` modified & `CurrentCalculationId=null`, Phase 2 calc created & `CurrentCalculationId=null`, Phase 3 suppressed pointer `Modified`/`IsModified=true`/`null -> newCalcId` with version `5`, commit-phase `Unchanged`), persisted version `5` & `CurrentCalculationId == newCalcId`, commit `1`, flag still `false`, unrelated clean entity untouched.
- Existing enabled, dirty/single-pass, and retry tests remain intact.

## Evidence (CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)

- **Behavioral RED** (`.artifacts/measurement-autodetect-669/red/`):
  - Attempt 1 (`build.log`): compile fix for exact return type names (`BrewMeasurementWriteResult`, `BrewMeasurementSelectionResult`).
  - Attempt 2 (`infra-trx-2`): `observations.Count` was `3` (not `2`) and `4` (not `3`) due to `EfUnitOfWork.CommitAsync`'s final commit-phase `FlushAsync`.
  - Attempt 3 (`build-3.log`, `infra-trx-3`): build `exit=0 elapsed=6.29s`; tests `exit=1 elapsed=8.66s`, TRX `total=2 executed=2 passed=0 failed=2 skipped=0` — both `RecordAsync` and `ChangeSelectionAsync` reported `Expected: Modified, Actual: Unchanged` at pointer flush before fake `DetectChanges` (missed detection).
- **Focused build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=11.32s` (verified all 7 sites call `BrewMeasurementFlush.SaveChangesAsync`, zero raw `unitOfWork.SaveChangesAsync` left).
- **Focused concurrent tests** (`--filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewActualResult"`, `.artifacts/measurement-autodetect-669/focused/`):
  - Application.Tests: `exit=0 elapsed=3.22s total=288 executed=288 passed=288 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=15.28s total=457 executed=457 passed=457 failed=0 skipped=0`
- **Style & diff gates** (`.artifacts/measurement-autodetect-669/style/`, wall `78.41s`): `dotnet tool restore` `exit=0 (0.45s)`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` `exit=0 (35.18s)`, `dotnet csharpier format .` `exit=0 (1.52s)`, `./scripts/check-code-style.ps1` `exit=0 (41.12s)`, `git diff --check` `exit=0`.
- **Final build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=7.02s`, `0 Warning(s)`, `0 Error(s)`.
- **Final concurrent unit tests** (`.artifacts/measurement-autodetect-669/final/`):
  - Application.Tests: `exit=0 elapsed=3.86s total=1269 executed=1269 passed=1269 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=193.81s total=3173 executed=3173 passed=3173 failed=0 skipped=0`
- **`git status --short`:** only the 5 allowlisted source/test files modified/added (+ pre-existing untracked docs/assets and plan).

## Limitations & Unselected Checks

- Offline identity-map/dummy-context tests do not execute live PostgreSQL SQL generation, constraints, or MVCC; no integration/GET/RoundTrip tests run (out of scope per plan).
- `BrewMeasurementFlush` covers measurement write paths and the shared `BrewActualResultAutoRecalculator`; session/boil/manual-recalc paths reject disabled detection upfront via `BrewSessionTransactionGuard.EnsureAutoDetectChangesEnabled`.
- Retained evidence: `.artifacts/measurement-autodetect-669/` (`red`, `focused`, `style`, `final`). Did not touch `.artifacts/phase2-669-prep/`.
- Cleanup: none needed (no temp DBs or leftover processes). All task writes and commands have stopped.

## Codex acceptance 672
Reviewed all seven flush boundaries and both EF probes during independent
verification. Confirmed RED attempt 3 shows Unchanged instead of Modified
before fake detection for both pointers, 288 + 457 focused passes, and
unmodified version suppression and UoW save order. Enabled callers do not
incur a new detection pass. No database behavior inferred from fake commits.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1269/0/0 (4.00s), Infrastructure 3173/0/0 (196.43s).
Removed scoped measurement-autodetect-669 and measurement-autodetect-672 evidence after review.
