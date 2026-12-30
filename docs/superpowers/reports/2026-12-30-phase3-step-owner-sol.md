# ER-STEP-OWNER — Durable step recalculation scope

S2-136.01 · `feat/telegram-ai` · Native Sol assignment · Session `a7e5822d-91dc-4684-b531-8eb37a34b70b`

## Changes

- `StepRecalculationTestStore.cs`: capture persisted user and session IDs on the
  calculation, measurement inputs, usage inputs, and measurement corrections. Also
  capture the calculation's brew plan and plan revision IDs. Check all ten fields
  against frozen fixture IDs rather than IDs from the calculation or linked rows.
- `BrewSessionStepsAutoRecalculationTests.cs`: freeze fixture IDs before step completion;
  reject a copy of the committed snapshot with only one measurement input's user changed.
- `BrewSessionPostBrewAutoRecalculationTests.cs`: freeze fixture IDs before stage
  transition; reject a copy with only one measurement correction's session changed.
  Both existing dropped-correction-link controls are preserved.

## Verification

```powershell
./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erstepowner/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests' -SkipFull
./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erstepowner/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests' -SkipFull
```

- RED: 26 passed / 2 failed / 0 skipped, 11.69 s, exit 1. Both `StageAsync_failure_*`
  tests reached the new controls without throwing the expected equality failure;
  `.artifacts/erstepowner/red/focused.log`. Baseline build: 15.76 s, exit 0.
- Final: 28 passed / 0 failed / 0 skipped, 10.20 s, exit 0. Solution build passed
  in 7.59 s, exit 0, no warnings or errors. Both gates used Release, 16 logical
  CPUs, and unrestricted runner CPU/xUnit thread settings (`0`).
- Both evidence directories retain `summary.json`, `env.txt`, `git-status.txt`, step
  logs/codes/timings, and `trx-focused/focused.trx`. No stop or timeout. CSharpier
  and staged/unstaged whitespace checks passed.

## Scope and handoff

The focused filters cover both consumers of the shared test store. The tests use
the existing transactional fixture; no live PostgreSQL or full suites were run.
No database resources required cleanup. Evidence is retained in ignored
`.artifacts/erstepowner/` for acceptance. No production files, dependencies, staging,
or commits changed. Commands and writes stopped.
