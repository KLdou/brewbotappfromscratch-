# P2-RUNNER-EVIDENCE-C1
Follow docs/superpowers/plans/2026-12-23-runner-evidence.md; preserve all existing changes.
Edit only scripts/TestRunEvidence.ps1, scripts/tests/test-run-evidence.ps1 and
docs/superpowers/reports/2026-12-23-runner-evidence-c1-antigravity.md. No live runner/DB.
Codex repro #488: Completed total=0 executed=1 passed=0 failed=0 accepted as valid.
Unknown outcome SENSITIVE_SENTINEL echoed in both Outcome and failure message.
RED then GREEN: reject impossible counters (executed > total, passed + failed > executed,
zero or incomplete passes on supposedly successful executions), avoid echoing unknown outcome
values in summary or reasons; allow known Failed/Aborted diagnostics. Count legitimate skips by
total-executed (some VSTest versions leave notExecuted zero), reject notExecuted exceeding remainder.
Use safe arithmetic. Test variants incl successful mixed result notExecuted=0. Verify synthetic
directory under intended root before recursive cleanup, do not suppress cleanup failures.
Same synthetic-only verification as initial; retain logs in .artifacts/runner-489, no commit.
Do not touch previous evidence. Stop commands and writes before RESULT then scripted wait.
Base 32b2e8fd15b99e44bc2ae02cd2ed104ee2c26d74. Follow AGENTS.md and GEMINI.md.
