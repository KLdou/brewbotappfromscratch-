# P2-RUNNER-EVIDENCE | independent acceptance
Base 32b2e8f; reviewed stopped #487 and #491. See [initial](2026-12-23-runner-evidence-antigravity.md)
and [correction](2026-12-23-runner-evidence-c1-antigravity.md).

c44b30db2eeb #1 confirmed at c44b30d and 65feff4: child exits and totals alone do not prove execution.
Reviewed persistence, inventory and GET call sites, shared helper and synthetic cases.
Fresh GUID directory + named TRX per expected child, matching native exits, positive executed
and consistent passing counters now required. GET scenario and round-trip table proofs remain separate.
Codex reproduced impossible counters passing and unknown outcome reflected before C1;
C1 rejects both, normalizes diagnostics and handles notExecuted=0 with skipped cases.
#2 workflow clarified at 1f63346 including per-batch reporting. No open findings.

Independent PowerShell parser clean for all five scripts. 16 CPUs, serial synthetic suite:
powershell -NoProfile -File scripts/tests/test-run-evidence.ps1 PASS 20/0/0 2.52s exit=0.
git diff --check clean. No application, schema or GET path changes; no live runners, DB or build.
Removed runner-485 and runner-489 including logs and Codex synthetic repro.
