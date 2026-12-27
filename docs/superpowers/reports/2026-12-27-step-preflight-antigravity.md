# P2-STEP-PREFLIGHT — Antigravity Report

- **Task:** `P2-STEP-PREFLIGHT` (d306c3c6a929 P3-4 — Slice 7A preflight step cascade and auto-start versions before tracked mutation)
- **Session / Branch / Base:** `cc8ffed1-c995-4960-a96a-1085f478f736` / `feat/application` / `599a19c`
- **Mailbox:** Claimed `625 -> 626` (`RUNNING`); publishing `626 -> 627` (`RESULT`).
- **Environment:** Windows (16 logical CPUs), .NET SDK `10.0.401`, Release, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

## Changed Files (Allowlisted)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionWriteRepository.Steps.cs` — introduced local `StepMutation` / `PlannedCascadeUpdate`, pure `ComputeActivatedEstimates` (replacing mutating `ApplyStepActivatedEstimates`), and pure `BuildStepTransitionPlan` (calling `BrewSessionStepScheduler.RecalculateDependentEstimates` directly, no duplicated scheduler logic). All 4 entry points (`StartStepAsync`, `CompleteStepAsync`, `ReportTemperatureReachedAsync` including auto-start sibling, `CorrectStepTimingAsync`) now stage prospective step values without mutating tracked rows and share `CommitStepTransitionAsync`. Overflow preflight (`ConcurrencyVersion == long.MaxValue`) runs on all and only changed steps before any tracked mutation or `unitOfWork.Add(...)`, returning via `RollbackCleanAndFailAsync` (`ExpectedStepConcurrencyVersion` for target, `ExpectedSessionConcurrencyVersion` for auto-start sibling or changed dependent) while `finally` still disposes `ev.Metadata`. Only after preflight passes are mutations applied and versions advanced once per changed row, keeping existing event order, atomic saves, selected boil recalc, replay, terminal correction (`runCascade: IsActiveSessionStatus(sessionRow.Status)`), and owner scoping.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs` — added `StepCommands_preflight_max_version_cascade_and_auto_start_without_mutating_or_poisoning_uow` covering all 4 entry points (changing pending cascade at `long.MaxValue` and `ReportTemperatureReachedAsync` auto-start sibling at `long.MaxValue`), verifying `Conflict/ExpectedSessionConcurrencyVersion`, `ChangeTracker.HasChanges() == false`, all row fields/timestamps/status/notes/versions untouched, zero additions, zero flush/recalc/commit, exact clean rollback count, and reusable same-UoW retry succeeding with unchanged max-version dependent/sibling.

## Verification
- **Behavioral RED** (before production edits; logs/TRX under `.artifacts/step-preflight-625/red/`):
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `13.83s`, exit `0`.
  - Filtered Application (`BrewSessionStepsAutoRecalculationTests|BrewSessionStepCommandsTests`) — pass, `7/7` (`0` failed, `0` skipped), `1.47s`, exit `0`.
  - Filtered Infrastructure (`BrewSessionStepsAutoRecalculationTests|BrewSessionStepCommandsTests`) — fail (expected behavioral RED), `8/9` (`1` failed, `0` skipped), `8.22s`, exit `1`; `StepCommands_preflight_max_version_cascade_and_auto_start_without_mutating_or_poisoning_uow` failed on `Assert.False(db.ChangeTracker.HasChanges())` (`Actual: True`), proving tracked rows were mutated before returning conflict.
- **Intermediate test adjustments (no production edits):**
  1. Replaced `db.Entry(step1).State = EntityState.Unchanged` with `db.ChangeTracker.DetectChanges(); db.ChangeTracker.AcceptAllChanges();` before same-UoW retry so EF did not revert `step1`'s test-updated estimates back to `OriginalValues` or leave pending changes before `BeginCleanTransactionAsync`.
  2. Asserted retry version numbers from `retry.Value.UpdatedStep.ConcurrencyVersion` and `retry.Value.Steps` because `AdvanceStepRowVersion` intentionally returns `nextVersion` without writing `row.ConcurrencyVersion` on attached EF rows.
- **Final Gates** (logs/TRX under `.artifacts/step-preflight-625/final/`, CPU=`16`, concurrent test runs):
  - `dotnet tool restore` + `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` + `dotnet csharpier format ...` + `./scripts/check-code-style.ps1` — pass (`1700` files checked), `41.92s`, exit `0`.
  - `git diff --check` — pass, exit `0`.
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `5.84s`, exit `0`.
  - Application unit tests (`--no-build -c Release`) — pass, `1269/1269` (`0` failed, `0` skipped), `2.18s`, exit `0`.
  - Infrastructure unit tests (`--no-build -c Release`) — pass, `3159/3159` (`0` failed, `0` skipped), `186.03s`, exit `0`.

## Notes, Scope & Cleanup
- Unselected checks: GET / Postgres / RoundTrip integration tests were intentionally skipped per offline task plan; no stale-tracking fix, other writers, public contracts, GET, DB, or integration files touched; no commits created.
- Limitation: verified offline with attached EF `DbContext` change tracking and `EfUnitOfWork` stub session rather than live Postgres.
- Retained evidence: `.artifacts/step-preflight-625/`.
- All task writes and commands have stopped.

## Codex acceptance 628
Reviewed four command paths and scheduler projections including auto-start,
terminal correction, event metadata disposal and the clean retry checks.
Verified RED 7/0/0 + 8/1/0 and final TRX. Independent offline gates:
16 logical CPUs, parallel options 0, restore/style/format/Release -m build
0.47/34.03/1.56/2.40s, 0 warnings/errors, script and diff checks passed.
Concurrent Application 1269/0/0 in 4.00s and Infrastructure 3159/0/0 in
195.02s; all exits 0. No live DB.
Removed scoped step-preflight-625 and step-preflight-628 evidence after review.
