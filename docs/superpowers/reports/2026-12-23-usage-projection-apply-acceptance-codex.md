# P2-USAGE-PROJECTION-APPLY | Codex acceptance
Base f808d52; stopped RESULT 535. Reviewed plan, executor report, new helper and all test hunks.
Accepted internal staging only; ed4d309aa452 #1–6 still require live routes and proof.
Verified projection ordering, ownership and original values, whole-batch validation before writes,
signed events, final grouped deficits, no changes on clarification or stale inputs, and 30/70 g outcomes.
Normal EF session uses tracked Set; dirty entries rejected. One batch on clean context; mixed
identity map justifies a second bounded load to track missing rows after fresh validation.
Synthetic repeated transitions test aggregation, not reachability. Caller supplies trusted projector output.
RED recorded in executor report. Independent Release, 16 CPUs, restore/style format/CSharpier/style
check/build -m exit 0 (0.38/31.88/1.15/39.80/2.67 s); --no-build MaxCpuCount=0 MaxParallelThreads=0.
Infrastructure PASS 3038/0/0 passed/failed/skipped 156.82 s exit 0.
No GET or schema changes; no integration per policy, no PostgreSQL claim.
Removed usage-533 and codex-usage-536 logs/TRX after verification. No cleanup failures.
