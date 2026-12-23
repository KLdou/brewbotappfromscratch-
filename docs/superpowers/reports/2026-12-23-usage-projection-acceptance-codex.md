# P2-USAGE-PROJECTION / C1 — independent acceptance

Base 01b8c0b, file handoffs 507/511 stopped. Reviewed the full new calculator, ordering
and tests plus C1 delta against both usage-projection plans, the usage-accounting audit
and 2026-12-23-phase2-usage-and-reminders.md. See the two Antigravity reports for RED.
External inbox: no unregistered submission. This is the pure portion of ed4d309aa452
1–6 only. No live write path changed; leave the findings open for integration.

Verified capped effective totals, protected pre-existing deficits, sum after package pins,
own release before mandatory cuts, separate sibling impact after other eligible plans,
and reversal only from remaining supply. Rechecked current package pool after remapping:
20 g pooled demand with 20/23 g available permits restoration of 0/3 g, not 10.
Scoped prefix plus chosen key preserves the automatic 10 g cut before resolving a tie
for the remaining 5 g. No derived UTC day or executable changes for unresolved choices.
Caller must supply complete package snapshots for every pin, including Fulfilled pins;
a missing package must not be interpreted as zero stock. Codex extended C1's validation
test (25→15 with absent package) and removed the positive-reserve-only condition.

16 logical CPUs, independent plan gates, Release build -m and Application --no-build,
MaxCpuCount=0, MaxParallelThreads=0; current TRX, passed/failed/skipped:
- Initial Application PASS 1214/0/0 3.55 s exit 0
- C1 Application PASS 1218/0/0 3.47 s exit 0
- C1_strict_validation RED 0/1/0 5.38 s exit 1 (expected Invalid, got Valid)
- Final Application PASS 1218/0/0 3.52 s exit 0

Final restore 0.37 s, style format 32.00 s, CSharpier 1.33 s, style check 39.13 s,
build 4.01 s, all exit 0.

No GET or schema effects, no integration runs per 2026-10-11 policy.
Removed verified step logs/TRX (usage-505/509 and codex-usage-508/512/pin-red/pin).
Preserved both reports. No cleanup errors. Next: resolve plan lines, then bind
preview and approvals to locked projections and audit before closing 7B.
