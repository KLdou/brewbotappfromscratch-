# Report: P2-RUNNER-EVIDENCE (READY #485)

## Assignment

- **Task ID:** `P2-RUNNER-EVIDENCE`
- **Mailbox:** `READY #485` -> `RUNNING #486` (session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Base commit / branch:** `32b2e8fd15b99e44bc2ae02cd2ed104ee2c26d74` on `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-23-runner-evidence.md`
- **Report:** `docs/superpowers/reports/2026-12-23-runner-evidence-antigravity.md`

## Changed Files

Only files inside the task allowlist were created or edited:

1. `scripts/TestRunEvidence.ps1` (new shared PowerShell 5.1+ evidence-validation helper)
2. `scripts/tests/test-run-evidence.ps1` (new synthetic test suite)
3. `scripts/verify-persistence.ps1`
4. `artifacts/reusable/verify-inventory-queries.ps1`
5. `artifacts/reusable/verify-get-queries.ps1`
6. `docs/superpowers/reports/2026-12-23-runner-evidence-antigravity.md`

## Summary of Changes

1. **Shared fail-closed evidence helper (`scripts/TestRunEvidence.ps1`):**
   - PowerShell 5.1+ compatible with short usage header.
   - `Read-TestRunTrxEvidence -TrxPath <exact-path>`:
     - Requires the exact expected named TRX file (`Test-Path -PathType Leaf`); never substitutes sibling `.trx` files.
     - Parses XML safely via `XmlReaderSettings` (`DtdProcessing = Prohibit`, `XmlResolver = $null`) and returns a fixed non-secret error message on malformed XML without dumping file contents or credentials.
     - Validates `TestRun/ResultSummary`, `outcome` (must be `'Completed'` or `'Passed'`), required non-negative integer counters (`total`, `executed`, `passed`, `failed`), and optional counters (`notExecuted`, `error`, `timeout`, `aborted`, `inconclusive`, `passedButRunAborted`).
     - Fails closed on `executed <= 0`, `failed > 0`, any non-zero `error`/`timeout`/`aborted`/`inconclusive`/`passedButRunAborted`, or non-passing `outcome`. Preserves legitimate `skipped` (`notExecuted`) counts when `executed > 0`.
   - `Test-ExpectedChildTestRuns -ExpectedChildren <array> -ActualResults <array>`:
     - Rejects empty/duplicate expected child definitions, missing/empty result names, unexpected children, duplicate child results (including duplicates masking a missing child), missing/null/non-numeric/nonzero exit codes, and any invalid per-child TRX evidence while still surfacing TRX counters and failure reasons for diagnostics.
2. **Runner updates (`scripts/verify-persistence.ps1`, `artifacts/reusable/verify-inventory-queries.ps1`, `artifacts/reusable/verify-get-queries.ps1`):**
   - Preserved all public switches, parameter aliases, filter/selection logic, concurrency settings, owned-resource cleanup, credential redaction, and database access/authorization boundaries.
   - Wired all three runners to dot-source `scripts/TestRunEvidence.ps1` and evaluate `Test-ExpectedChildTestRuns` for every expected child run (`unit`/`postgres`/`roundtrip`, `application`/`infrastructure`/`postgres`, and `get` with `get-tests.trx`).
   - Updated `scripts/verify-persistence.ps1` round-trip 74-table coverage check to consume `PassedTestNames` from the validated `roundtrip` child's exact `roundtrip.trx` (no sibling `Get-ChildItem -Filter '*.trx'`).
   - Updated `artifacts/reusable/verify-get-queries.ps1` so `TotalExecuted` reflects actual `executed` (not `total`), added `Total`, `FailedCount`, `SkippedCount`, `Outcome`, and `EvidenceFailures` to `summary.json`, and preserved per-scenario method coverage checks.
3. **Synthetic test suite (`scripts/tests/test-run-evidence.ps1`):**
   - Creates temporary synthetic TRX files exclusively under `.artifacts/runner-485/synthetic/<guid>/` and removes them in `finally`.
   - Covers 14 cases: three successful children, absent result, duplicate masking missing, unexpected child, null exit code, missing expected TRX, sibling TRX, malformed XML containing a synthetic secret (verifying no secret leak), missing `executed` counter, skipped-only (`total=5, executed=0`), failed tests with exit 0, `Aborted` outcome with `failed=0`, nonzero exit with good TRX (confirming counters still surfaced), and legitimate success with skips (`total=5, executed=3, skipped=2`).

## TDD Evidence (RED -> GREEN)

- **Environment:** `16` logical processors (`[Environment]::ProcessorCount = 16`).
- **Behavioral RED (against extracted original weak counter/child logic before fixing `scripts/TestRunEvidence.ps1`):**
  - Command: `powershell -NoProfile -File scripts/tests/test-run-evidence.ps1`
  - Result: `RED | exit=1 | elapsed=2.60s | SUMMARY | total=14 passed=5 failed=9`
  - Actual RED failures (9 cases): duplicate masking missing, unexpected child, sibling TRX substitution, malformed XML leaking secret, missing `executed` counter, skipped-only with positive `total`, failed tests with exit 0, `Aborted` outcome with `failed=0`, and `total` mislabeled as `executed` on skips.
  - Evidence: `.artifacts/runner-485/red/red-tests.log`
- **GREEN (after implementing fail-closed `scripts/TestRunEvidence.ps1` and wiring all three runners):**
  - Command: `powershell -NoProfile -File scripts/tests/test-run-evidence.ps1`
  - Result: `TESTS | SUMMARY | total=14 passed=14 failed=0 | exit=0 | elapsed=2.24s`
  - Evidence: `.artifacts/runner-485/final/01-test-run-evidence.log`

## Final Verification Gates

| Gate | Command | Exit | Elapsed | Result / Evidence |
| --- | --- | ---: | ---: | --- |
| Synthetic tests | `powershell -NoProfile -File scripts/tests/test-run-evidence.ps1` | 0 | 2.24s | `total=14 passed=14 failed=0`; `.artifacts/runner-485/final/01-test-run-evidence.log` |
| PowerShell parser | `[System.Management.Automation.Language.Parser]::ParseFile` on all 5 `.ps1` files | 0 | 0.07s | `files=5 errors=0`; `.artifacts/runner-485/final/02-ps-parser.log` |
| Diff check | `git diff --check` | 0 | 0.06s | Clean; `.artifacts/runner-485/final/03-git-diff-check.log` |
| Git status | `git status --short` | 0 | <0.1s | Only the 5 allowlisted `.ps1` files + report |

## Limitations & Policy

- Per the task plan and targeted integration policy, no live verification runners, `dotnet` builds/tests, or database connections were executed.
- No commits, merges, or pushes were performed.

## Cleanup & Retained Evidence

- **Cleanup:** `scripts/tests/test-run-evidence.ps1` removed its temporary `.artifacts/runner-485/synthetic/<guid>/` directory in `finally`.
- **Retained under ignored `.artifacts/runner-485/` for Codex acceptance:**
  - `red/red-tests.log` (9 behavioral RED failures against extracted original logic)
  - `final/01-test-run-evidence.log`, `final/02-ps-parser.log`, `final/03-git-diff-check.log`

## Handoff Confirmation

All task commands and file writes have stopped. No background task commands remain running.
