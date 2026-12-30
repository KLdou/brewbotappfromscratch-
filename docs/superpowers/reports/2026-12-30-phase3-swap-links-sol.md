# ER-SWAP-LINKS — PackageSwap durable lineage proof

S2-138.01 · `feat/telegram-ai` · Native Sol assignment · Session `a7e5822d-91dc-4684-b531-8eb37a34b70b`

## Changes

- `BrewSessionUsageProofTests.cs`: after the existing swap event/usage/revision/void
  checks, compare both `inventoryItemId` and `planIngredientId` on each side with the
  corresponding usage in the durable snapshot taken at the swap. Require an explicit
  JSON null for absent links and a nonempty D-form GUID otherwise. Correct, Void, and
  the existing malformed-lineage assertion order are unchanged.
- `BrewSessionUsageCorrectionEventTests.cs`: validate the committed swap before the
  next revision and the earlier committed swap after plan detachment. Independently
  mutate only `after.inventoryItemId` or only `after.planIngredientId` in fresh copies
  of the committed JSON; retain all other metadata and the snapshot. Require failure
  at the mutated field's durable-link comparison, not at general lineage parsing.

## Verification

```powershell
./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erswap/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests' -SkipFull
./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erswap/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests' -SkipFull
```

- RED focused: expected failure; 90 passed / 1 failed / 0 skipped, 25.38 s, exit 1.
  The committed-swap control reported two `ThrowsAny` no-exception failures in
  `.artifacts/erswap/red/focused.log`; baseline build passed in 15.34 s (exit 0).
- Final focused: passed; 91 passed / 0 failed / 0 skipped, 25.82 s, exit 0.
  Final solution build passed in 7.47 s (exit 0, no warnings or errors).
- Both gates ran in Release on 16 logical CPUs, max CPU and xUnit threads set to 0.
  Both summaries show no interruption or timeout. Each directory retains its
  summary, environment, status, step logs, codes, timings, and `trx-focused/focused.trx`.
- CSharpier check on both test files and staged/unstaged whitespace checks passed.

## Scope and handoff

Test-only, scoped to an existing test class and its transactional test fixture. Full
suites and live PostgreSQL were not run; no database resources required cleanup.
Evidence is retained under ignored `.artifacts/erswap/` for Codex acceptance. No
production files, dependencies, staging or commits changed. Commands and writes stopped.
