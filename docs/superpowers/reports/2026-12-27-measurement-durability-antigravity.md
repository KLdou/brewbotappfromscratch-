# P2-MEASUREMENT-DURABILITY — Antigravity report

- **Task:** `P2-MEASUREMENT-DURABILITY` (9c6e117ab6d2 P2 #3 — measurement selection, revision, and correction rollback durability)
- **Session:** `cc8ffed1-c995-4960-a96a-1085f478f736` (`seq 653 -> 654 -> 655`)
- **Branch / Base:** `feat/application` at `07fb388` (no commits, no pushes, no production edits)
- **Allowlist files changed:**
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteAutoRecalculationTests.cs` (+569 / -42)
  - `docs/superpowers/reports/2026-12-27-measurement-durability-antigravity.md` (this report)
- **Plan:** `docs/superpowers/plans/2026-12-27-measurement-durability.md`

## Changes

- Upgraded `StageAsync_failure_inside_ChangeSelection_Revise_and_Correct_rolls_back_entire_transaction` to share the repository's real `EfUnitOfWork`, disposed `BrewBotDbContext`, and real `BrewActualResultAutoRecalculator` across all three commands (`ChangeSelection` `Set`, `Revise`, `Correct`), injecting only `MeasurementSpyWriter` to fail stage.
- Added `AssertRolledBackDurably<T>` checking unchanged `CommandError`, `spy.CallCount == 1`, `flushAtEntry > flushesBefore`, `session.FlushCount == flushAtEntry`, zero new commits, one rollback, cleared `TentativeSnapshot`, tentative domain changes at writer entry (version, operations, audits, events, plus OG selection / revision pointer / correction delta), and full durable baseline equality via `ReadDurableSnapshot()`.
- Preserved real non-null `CurrentCalculationId` for `Revise`, seeded explicit `CurrentCalculationId = null` baseline for `Correct`, and avoided reusing poisoned UoW instances.
- Added `Final_pointer_flush_failure_rolls_back_calculation_and_input_link_while_success_publishes_durably`: real writer flushes new calculation and OG measurement input link, then `session.OnFlush` throws `InvalidOperationException` on the pointer flush before storing `TentativeSnapshot`; verifies exact exception, one rollback, zero new commits, preceding tentative snapshot had calculation + input link with `null` pointer, and full durable rollback. Includes durable success control verifying published version `3`, `CurrentCalculationId`, `ActualResult` calculation, OG selection, and input revision.
- Upgraded `MeasurementAutoRecalcTestSession` with independent scalar snapshot copies (`MeasurementDurableSnapshot`), `SeedDurableBaseline()`, `ReadDurableSnapshot()`, `OnFlush` firing before `TentativeSnapshot` update, `CommitAsync` promoting only `TentativeSnapshot` (never recapturing live CLR rows), and `RollbackAsync` clearing `TentativeSnapshot`. Removed unused `CreateFailingRecalculator` and `FailingWriter`.
- Compile fixes after initial edit: made `AssertRolledBackDurably<T>` generic with `where T : class` and fixed CS8602 on `rec.Value!.RevisionId!.Value` in the pointer-flush test.

## Evidence (CPU=16, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`)

- **Behavioral RED** (`.artifacts/measurement-durability-653/red/infra-trx/results.trx`): `total=1 passed=0 failed=1 skipped=0` — original unsplit fake leaked tentative `DomainOperationRow` after rollback (`Expected: 1 Actual: 2`).
- **Focused build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=6.0s`.
- **Focused concurrent tests** (`--filter "FullyQualifiedName~BrewMeasurementWriteAutoRecalculationTests|FullyQualifiedName~BrewMeasurementCommandsTests"`, `.artifacts/measurement-durability-653/focused/{app-trx-3,infra-trx-3}`): `elapsed=9.0s` — Application `8/8` (`failed=0 skipped=0`), Infrastructure `5/5` (`failed=0 skipped=0`). (`Start-Process` script did not capture child `ExitCode`; TRX verified clean.)
- **Style & diff gates** (`dotnet tool restore`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check`): all `exit=0` (`elapsed=76.0s`).
- **Final build** (`dotnet build server/BrewBotApp.slnx -c Release -m`): `exit=0 elapsed=5.7s`.
- **Final concurrent unit tests** (wall `189.3s`, `.artifacts/measurement-durability-653/final/`):
  - Application.Tests: `exit=0 elapsed=3.9s total=1269 passed=1269 failed=0 skipped=0`
  - Infrastructure.Tests: `exit=0 elapsed=187.4s total=3166 passed=3166 failed=0 skipped=0`
- **`git status --short`:** only `BrewMeasurementWriteAutoRecalculationTests.cs` modified (+ pre-existing untracked docs/assets and plan).

## Limitations & Unselected Checks

- Offline scalar snapshot copies emulate flush/commit/rollback semantics in memory; they do not test live PostgreSQL MVCC, WAL, foreign keys, or SQL constraints.
- Arrays inside snapshot records are fresh scalar copies (not immutable collections).
- No integration/GET/PostgreSQL/RoundTrip tests run (out of scope per plan).
- Retained evidence: `.artifacts/measurement-durability-653/` (`red`, `focused`, `final`). Did not touch `.artifacts/phase2-653-prep/`.
- Cleanup: none needed (no temp DBs or leftover processes). All task writes and commands have stopped.

## Codex acceptance 656
Reviewed all changes during verification (+573/-42 in the test file).
Verified RED 1 vs 2 operations. Checked three rollbacks, final pointer fault,
successful commit, exact input and common UoW. No production/DB/GET changes.
Independent restore, style (34.57s), format (1.30s), script, diff and Release
-m (4.17s, zero warnings/errors) exit 0. Concurrent --no-build TRX, CPU 16,
MaxCpuCount=0 xUnit.MaxParallelThreads=0:
Application 1269/0/0 (4.49s), Infrastructure 3166/0/0 (194.96s), exits 0.
Repeated focused filter from plan to capture missing child exit codes:
Application 8/0/0 (2.61s), Infrastructure 5/0/0 (9.06s), exits 0.
Removed scoped measurement-durability-653 and measurement-durability-656 evidence after review.
