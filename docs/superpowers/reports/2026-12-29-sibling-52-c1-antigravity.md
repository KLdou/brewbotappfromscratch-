# P2-SIBLING-52-C1 — Two-Pool and Recursive Sibling Clarification Tests

- **Task:** `P2-SIBLING-52-C1` (correction round 1) on `feat/application` (base `6eba777`, preserving prior `P2-SIBLING-52` changes).
- **Scope:** Test-only correction (`BrewSessionUsageProjectionTests.cs` + this report). No product edits, DB runs, staging, or commits.
- **`tests_final`:** `true` (assigned final Release build + focused test run passed on unchanged final inputs).

## Changed Files (in C1)

- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageProjectionTests.cs`
- `docs/superpowers/reports/2026-12-29-sibling-52-c1-antigravity.md`

## Tests Added

1. `Two_ambiguous_sibling_canonical_pools_preserve_prefix_reject_reversed_order_and_apply_exact_cuts`:
   - Two distinct active canonical pools (`canonical1`: `40 -> 30g`, shortage `10g` across `25g`/`15g`; `canonical2`: `50 -> 38g`, shortage `12g` across `30g`/`20g`).
   - Verifies initial clarification for pool 1 (`IsSiblingPool = true`, empty prefix, both candidates); resuming with `[pool1/sib1B]` yields pool 2 clarification carrying exact `ResolvedSiblingChoicePrefix = [pool1/sib1B]`; submitting `[..prefix, pool2/sib2A]` commits exact line cuts (`sib1B: -10g -> 5g`, `sib2A: -12g -> 18g`); reversed `[pool2, pool1]` fails with `Invalid` / `OutOfOrderExplicitSiblingChoice` on `ExplicitSiblingLineChoices`.
2. `Three_donor_sibling_pool_asks_again_excluding_exhausted_first_donor_and_commits_with_prefix`:
   - Single canonical pool with 3 current-plan donors (`10g`/`20g`/`15g`, shortage `25g`).
   - Initial clarification offers all 3 donors; selecting `donor1 (10g)` exhausts it and asks again for remaining `15g` with `ResolvedSiblingChoicePrefix = [pool/donor1]` and only `donor2 (20g)` / `donor3 (15g)` (excluding exhausted `donor1`); submitting `[..prefix, donor3]` produces exact cuts (`donor1: -10 -> 0`, `donor3: -15 -> 0`, `donor2` untouched).

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `PS 5.1`.

- **Formatting:** `dotnet csharpier check server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageProjectionTests.cs` — exit `0`.
- **C1 Final (`c1-final`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/sibling52/c1-final -Phase final -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionUsageProjectionTests'` — `ALL_PASSED=True`, exit `0`:
  - `diff-check`: passed, `0.10s`, exit `0`
  - `build` (Release `-m`): `0 warnings / 0 errors`, `12.07s`, exit `0`
  - `focused` (`BrewBotApp.Application.Tests`, `BrewSessionUsageProjectionTests`): passed `25/25` (`0` failed, `0` skipped), `2.65s`, exit `0`, TRX `.artifacts/sibling52/c1-final/trx-focused/focused.trx`
  - Summary: `.artifacts/sibling52/c1-final/summary.json`.

## Cleanup, Limitations & Stop Confirmation

- **Cleanup:** None needed; ignored evidence retained under `.artifacts/sibling52/c1-final`.
- **Limitations / Pending:** Full suites skipped per test-only correction assignment (`-SkipFull`); no product code changed since `final4` (`1353/1353` app, `3598/3598` infra). No DB/GET runs required.
- **Stop confirmation:** All task writes and commands have stopped.

## Codex acceptance — 2026-12-29
Reviewed the application, repository, tests and contract deltas and both stopped Gemini results.
Verified final4 and c1-final Release evidence (runner settings, exit files, logs, TRX and times
as above and in the parent report); red2 failed the three new behavior tests as intended.
C1 covers actual two-pool order, prefix reuse and exhausted donor exclusion. No duplicate
Codex runs or database work. The intervening c77da92 changed instructions only.
Cleanup blocked by command policy: ignored .artifacts/sibling52 runner evidence retained pending permitted cleanup.
