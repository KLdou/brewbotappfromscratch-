# P2-USAGE-RECORD-IMPACT | independent acceptance, 2026-12-24

Base 4f05b70, stopped RESULT #539, REVIEWING #540. Compared the planned record
slice, executor report, changed hunks and new files against the Dec 23 decision,
projection and plan-line acceptances, and ed4d309aa452. Scope: BRE-04 only.
At ed4d309 W:200/214/309 computed impact with a Boolean gate and saved the
supplied rather than resolved line. X:307/354/564/981/1102/1136 still requires
separate correction work (see BRE-05 plan). No finding closed here.

- #2: ambiguous pool returns candidates and prefix, no hash/cuts. Stale binding
  rejects or refreshes, changed demand cannot consume prior consent. Selection
  is distinct from permission. Expiry is checked again after recalculation.
- #3: record passes one resolved line and one signed package delta. Cannot
  infer a historical usage-to-line association from package identity alone.
- #6: 100 g with 20/40/40, record 30: other -10. Record 70: other -40 and
  sibling -10; either single flag insufficient. Explicit outside 30: other -30.
  Grouped impacts and v2 audit replay checked including both categories.
- Legacy v1/v2 idempotency branches retained; v3 choices ordered, proof not
  part of identity. Scoped context unavailable by default. No runtime adapter.
- Codex change: reject a User message with absent session (not just a different
  session); the boil precedent allowed null but this plan requires equality.
  Invariant calendar formatting; strengthened changed amount/version, digest
  copy and post-expiry replay checks. Card distinguishes absent hash from
  invalid/missing trusted context when submitting a fully flagged hash.

Executor pre-resume RED not recoverable; not claimed. Codex added unbound
message case to Record_impact_rejects and saw success instead of denial before fix.
Initial redirected RED runner interrupted by PowerShell treating stderr as
terminating; repeated on same build with captured runner exit and fresh TRX.
RED Infrastructure filtered Record_impact_rejects: 0/1/0 passed/failed/skipped, 8.14s exit 1.
Independent 16 CPUs, exact plan gates (style check via PowerShell), Release -m.
Restore/style/CSharpier/style check/diff/build exit 0, seconds 0.44/47.78/1.70/41.06/0.06/24.93.
Concurrent dotnet test project directories -c Release --no-build --logger trx,
unique results, RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0.
Application PASS 1220/0/0 passed/failed/skipped, 6.37s exit 0.
Infrastructure PASS 3041/0/0 passed/failed/skipped, 174.50s exit 0.
No affected GET/schema; integration not selected. No PostgreSQL claim.
After verification removed step logs and TRX (usage-537, usage-540), including
resolved RED evidence. Original draft retained separately for reconciliation.
No cleanup failure. No external review closed; #1–6 need remaining write paths.
