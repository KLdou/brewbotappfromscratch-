# ER-R1-STOCK / C1–C3 · Codex · 2026-12-23

Reviewed R1 items 3–4 against 1b01f23 and base 7cb835d. Confirmed inconsistent sibling
deficit and missing plan/line context. Accepted the user decision over the review proposal:
150 physical minus 100 pinned gives 50, minus another 30 unbound gives 20. No transfer of
pins. Verified owner/unit, actual package mapping, zero vs archived, expiry in matching,
sequential draft allocation, substitution 0/100, 15/85, 15/65 and 60/40. Own other
lines still compete but are never attributed to another plan. No schema change.
Reviewed repository queries and both test layers, tool cards and three GET registrations.
Checked RED TRX from four handoffs; C1 snapshot fixture failure is not behavioral RED.
Codex changed two fixture statuses to Planned and asserted confirmed amounts by line ID,
not by sorting with an expected result. See plan and four Antigravity reports for commands.

Final verification on 16 logical CPUs, Release. Plan commands: tool restore, format style,
CSharpier, check-code-style, diff check all exit 0. Solution build -m 15.84s exit 0,
0 warnings/errors. Concurrent --no-build, MaxCpuCount=0 MaxParallelThreads=0 (P/F/S):
- Application PASS 1169/0/0 4.31s exit 0
- Infrastructure PASS 2968/0/0 158.90s exit 0
- PostgreSQL GET inventory.matching + plans.substitution + plans.adaptation + plans.coverage PASS 8/0/0 14.26s exit 0

GET run 3b43ffe50fff4d45b8a7f7b3b14cc924. No mutating integration tests per policy;
confirmation verified by repository tests, not live writes. Removed the four executor and
two Codex evidence directories and their six GET run folders. No cleanup failures.
Result #433 stopped; acceptance hash recorded in local exchange archive after commit.
