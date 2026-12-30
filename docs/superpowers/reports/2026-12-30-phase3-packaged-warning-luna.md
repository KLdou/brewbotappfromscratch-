# Phase 3 packaged-volume warning — Luna

## Scope

Updated the completion warning literal for `MissingPackagedVolume` to “Session completed without a selected packaged volume measurement.” The existing predicate was not changed. The focused replay test now asserts exactly one warning with that message on fresh completion and on normal replay, and confirms an older stored warning message is returned verbatim from replay data adapted in memory.

## Verification

Commands run from the repository root:

- RED: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erpackwarn/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrewWriteReplayTests' -SkipFull`
- Initial final attempt: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erpackwarn/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrewWriteReplayTests'`
- Final rerun: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erpackwarn/final2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrewWriteReplayTests'`

| Batch | Result | Passed / failed / skipped | Elapsed | Exit |
| --- | --- | ---: | ---: | ---: |
| RED focused replay | Expected failure on old warning text | 53 / 1 / 0 (54 total) | 11.05 s | 1 |
| Initial final focused replay | Test fixture attempted to read a disposed captured `JsonDocument` while preparing legacy replay data | 53 / 1 / 0 (54 total) | 11.67 s | 1 |
| Final focused replay | Passed | 54 / 0 / 0 | 10.18 s | 0 |
| Final App suite | Passed | 1,961 / 0 / 0 | 6.41 s | 0 |
| Final Infrastructure suite | Passed | 4,384 / 0 / 0 | 74.69 s | 0 |

Final build passed with 0 warnings and 0 errors (7.58 s); final concurrent gate wall time was 74.68 s. `git diff --check` passed. The gate uses Release configuration and its saved logs record the exact runner commands/environment.

## Evidence and cleanup

Evidence is retained in ignored paths:

- `.artifacts/erpackwarn/red/` — baseline build, focused log and TRX.
- `.artifacts/erpackwarn/final/` — initial failed final attempt and its focused TRX.
- `.artifacts/erpackwarn/final2/` — successful final logs, summary, exit/elapsed records and focused/App/Infrastructure TRX files.

No database, network, or external service was used. No cleanup was required or performed; all gate evidence was preserved. No staging or commit was performed. The only source edits are the warning literal and the scoped replay test; this report is the only documentation edit for this assignment.
