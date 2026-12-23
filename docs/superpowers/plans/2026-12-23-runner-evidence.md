# Phase 2 | verifiable per-child test results
Review c44b30db2eeb item 1. Follow AGENTS.md test evidence and targeted integration policy.
At c44b30d and 2ae1790 persistence checks child count/exit but not executions;
inventory uses total (includes skipped); GET also mislabels total as executed.
Edit only scripts/verify-persistence.ps1, artifacts/reusable/verify-inventory-queries.ps1,
artifacts/reusable/verify-get-queries.ps1, scripts/TestRunEvidence.ps1 (new shared functions),
scripts/tests/test-run-evidence.ps1 (new synthetic tests) and
docs/superpowers/reports/2026-12-23-runner-evidence-antigravity.md.
PowerShell 5.1 compatible. Preserve public switches, filter/selection, concurrency, cleanup,
coverage checks (round-trip and GET names separately mandatory), capture of child native exits,
credential safety. No change to database access or authorization. No new dependencies.
Require one result and current expected named TRX in the fresh run directory for each
expected child, no substitution by siblings. Reject missing/duplicate/unexpected children,
missing/null/nonzero exit, malformed or missing counters, executed <= 0, failed > 0,
failed/aborted run outcome. Do not mistake total for executed. Retain legitimate skipped
counts with positive execution; actual summaries per project, GET TotalExecuted accurate.
Keep failed diagnostics; malformed TRX should not dump secrets. Short usage in helper header.
Test via synthetic temporary files only under .artifacts/runner-485. Exercise actual gate
logic incl three successful children, absent result, duplicate masking missing, missing TRX,
sibling TRX, invalid XML, skipped-only (total positive), failed/zero exit, nonzero exit with
good TRX, success with skips. Demonstrate expected behavioral RED (e.g. extracted original
counter checks) then GREEN; no fake RED for missing function. No calling live verification
runners, DB, dotnet, formatting unrelated files, or commits. Gates: powershell -NoProfile
-File scripts/tests/test-run-evidence.ps1 with exit code and case counts, PowerShell parser
on every changed .ps1, git diff --check, git status --short. Capture logs; document exact
commands, timings, CPU, counts, unresolved limitations and cleanup, stop writes/commands
before RESULT then scripted wait.
Base 32b2e8fd15b99e44bc2ae02cd2ed104ee2c26d74. Follow AGENTS.md and GEMINI.md.
