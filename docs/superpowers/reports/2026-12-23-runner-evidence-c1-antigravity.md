# Report: P2-RUNNER-EVIDENCE-C1 (READY #489)

## Assignment

- **Task ID:** `P2-RUNNER-EVIDENCE-C1` (correction round 1)
- **Mailbox:** `READY #489` -> `RUNNING #490` (session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Base commit / branch:** `32b2e8fd15b99e44bc2ae02cd2ed104ee2c26d74` on `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-23-runner-evidence-c1.md`
- **Report:** `docs/superpowers/reports/2026-12-23-runner-evidence-c1-antigravity.md`

## Changed Files (Correction Round 1)

Only files inside the C1 allowlist were edited in this round (all prior runner changes from `P2-RUNNER-EVIDENCE` were preserved untouched):

1. `scripts/TestRunEvidence.ps1`
2. `scripts/tests/test-run-evidence.ps1`
3. `docs/superpowers/reports/2026-12-23-runner-evidence-c1-antigravity.md`

## Summary of Fixes

1. **Consistent counter validation with safe `[long]` arithmetic (`scripts/TestRunEvidence.ps1`):**
   - Rejects `executed > total` (including Codex repro #488: `Completed total=0 executed=1 passed=0 failed=0`).
   - Rejects `passed + failed > executed` using 64-bit integer arithmetic (`[long]`).
   - Rejects zero or incomplete passes on supposedly successful zero-failure executions (`failed == 0 && executed > 0 && passed != executed`).
   - Computes legitimate skipped count from `total - executed` (handling VSTest versions that leave `notExecuted="0"` when tests are skipped) and rejects `notExecuted > (total - executed)`.
2. **Outcome allowlisting without echoing unknown values (`scripts/TestRunEvidence.ps1`):**
   - Normalizes `ResultSummary.outcome` against explicit allowlists: passing (`Completed`, `Passed`) and known diagnostic non-passing outcomes (`Failed`, `Aborted`, `Error`, `Timeout`, `Inconclusive`, `NotExecuted`, `NotRunnable`, `Pending`, `InProgress`, `Disconnected`, `Warning`).
   - Missing outcome maps to `Outcome = 'Missing'` (`"TRX run outcome is missing."`).
   - Unrecognized outcome (e.g., `SENSITIVE_SENTINEL`) maps to `Outcome = 'Unknown'` (`"TRX run outcome is unrecognized."`) and is never echoed in `Outcome` or `FailureReasons`.
3. **Safe synthetic cleanup & C1 tests (`scripts/tests/test-run-evidence.ps1`):**
   - Added 6 new synthetic test cases (total 20 cases): `executed > total`, `passed + failed > executed`, incomplete passes with `failed == 0`, unknown outcome sentinel not echoed, legitimate skips with `notExecuted=0`, and `notExecuted > total - executed`.
   - Verified `$syntheticRoot` is strictly under the resolved `.artifacts/runner-489/synthetic\` root before `Remove-Item -Recurse -Force -ErrorAction Stop` (no suppressed cleanup errors).

## TDD Evidence (RED -> GREEN)

- **Environment:** `16` logical processors (`[Environment]::ProcessorCount = 16`).
- **Behavioral RED (after adding 6 new cases to `scripts/tests/test-run-evidence.ps1`, before editing `scripts/TestRunEvidence.ps1`):**
  - Command: `powershell -NoProfile -File scripts/tests/test-run-evidence.ps1`
  - Result: `RED | exit=1 | elapsed=2.60s | SUMMARY | total=20 passed=14 failed=6`
  - Actual RED failures: all 6 new cases failed (`executed > total`, `passed + failed > executed`, incomplete passes, unknown outcome echoed `SENSITIVE_SENTINEL`, `notExecuted=0` skips counted as 0 instead of 2, and `notExecuted > total - executed`).
  - Evidence: `.artifacts/runner-489/red/red-tests.log`
- **GREEN (after updating `scripts/TestRunEvidence.ps1`):**
  - Command: `powershell -NoProfile -File scripts/tests/test-run-evidence.ps1`
  - Result: `TESTS | SUMMARY | total=20 passed=20 failed=0 | exit=0 | elapsed=2.29s`
  - Evidence: `.artifacts/runner-489/final/01-test-run-evidence.log`

## Final Verification Gates

| Gate | Command | Exit | Elapsed | Result / Evidence |
| --- | --- | ---: | ---: | --- |
| Synthetic tests | `powershell -NoProfile -File scripts/tests/test-run-evidence.ps1` | 0 | 2.29s | `total=20 passed=20 failed=0`; `.artifacts/runner-489/final/01-test-run-evidence.log` |
| PowerShell parser | `[System.Management.Automation.Language.Parser]::ParseFile` on all 5 `.ps1` files | 0 | 0.08s | `files=5 errors=0`; `.artifacts/runner-489/final/02-ps-parser.log` |
| Diff check | `git diff --check` | 0 | 0.05s | Clean; `.artifacts/runner-489/final/03-git-diff-check.log` |
| Git status | `git status --short` | 0 | <0.1s | Only allowlisted files modified/added |

## Limitations & Policy

- Per the C1 plan and targeted integration policy, no live verification runners, `dotnet` builds/tests, or database connections were executed.
- Previous evidence under `.artifacts/runner-485/` was left untouched.
- No commits, merges, or pushes were performed.

## Cleanup & Retained Evidence

- **Cleanup:** `scripts/tests/test-run-evidence.ps1` verified and removed its per-run temporary synthetic directory under `.artifacts/runner-489/synthetic/` with `-ErrorAction Stop`; empty `.artifacts/runner-489/synthetic/` container removed afterward.
- **Retained under ignored `.artifacts/runner-489/` for Codex acceptance:**
  - `red/red-tests.log` (6 behavioral RED failures)
  - `final/01-test-run-evidence.log`, `final/02-ps-parser.log`, `final/03-git-diff-check.log`

## Handoff Confirmation

All task commands and file writes have stopped. No background task commands remain running.
