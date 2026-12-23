# P2-USAGE-REPLAY-INTEGRITY — accepted with a guard added in review

Reviewed [stopped report](2026-12-23-usage-replay-integrity-antigravity.md), both repository
hunks, card, fake counters, audit mutations and all roundtrip tests. ed4d309aa452 #14:
v2 persists all nine fields, action determines required preview vs null. After 60 then 20 of
100, first replay preserves 0 allocated and 100 available without another save or calculation.
V1 has no historical preview; no reconstruction. Exact Committed and JSON kinds required.
Reviewed RED: missing v2 and numeric status exception. No GET/schema change or DB tests.

Additional Codex check: v2 association incorrectly allowed a null usage. Added three mutations
(null, zero, amount above initial availability) in BrewSessionUsageAuditSnapshotsTests and
required a matching positive usage within that bound in the snapshot parser and card.
16 CPUs; Release, MaxCpuCount=0 MaxParallelThreads=0; counts passed/failed/skipped.
Infrastructure original --no-build PASS 3021/0/0 162.27s exit 0.
Infrastructure V2_associate_with_wrong_nested RED 0/1/0 9.84s exit 1.
Corrupt null usage accepted; .artifacts/codex-usage-red-504/infra.log (resolved).
Final tool restore 0.37s, style format 30.80s, CSharpier 1.38s, style 40.28s, build -m 5.23s exit 0.
Infrastructure final --no-build PASS 3021/0/0 150.97s exit 0.
Removed usage-501 and all three codex usage-504 log/TRX sets after resolution.
