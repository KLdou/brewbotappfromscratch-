# P2-USAGE-CORRECTION-EVENTS — independent acceptance

Base a8e5118, RESULT 551 stopped → REVIEWING 552. Reviewed [plan](../plans/2026-12-24-usage-correction-events.md)
and [implementation](2026-12-24-usage-correction-events-antigravity.md) against
ed4d309 #15, 7B, accepted correction path and event schema. Writer only.
Three existing event kinds keep their operation IDs and direct usage IDs.
Scoped JSON documents survive both flushes; the test fixture snapshots the
payload before disposal. AA 12→14 at 20 g changes AA only, not physical
stock. Before/after include actual revision references, effective legacy
line and explicit detach. Notes are marked, not copied. Null reason stays null.
Void is a lifecycle event, swap links original, void and new active revisions.
Reviewed invariant dates/decimals and nulls, preview failure, unchanged replay
event counts and existing rollback assertions for failed recalculation. No
actual database rollback proof. No schema/GET change; integration not selected.

Independent plan commands (test project directories, style check through
powershell -NoProfile -File), 16 CPUs. Restore/style/CSharpier/check/diff/
Release -m exit 0 (0.45/33.56/1.15/41.71/0.05/2.54s). Concurrent --no-build,
unique TRX, RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0:
Application PASS 1221/0/0, 3.86s exit 0.
Infrastructure PASS 3054/0/0, 157.11s exit 0.
Removed verified usage-549 and usage-552 temporary evidence. No cleanup failure.

## Separate read preparation, not a passing timeline check
#15 remains open: typed history and old usage filter not yet fixed.
SELECT-only preflight via ReadTestDatabase.ValidateAsync (14 checks) validated
actual-results-v1. has_table_privilege(current_user,oid,SELECT) on brew:
brew_ingredient_usage and brew_usage_revision allowed; brew_event and
usage_ledger_allocation denied. No changes to permissions, profiles or data.
Retain ignored phase2-549-prep reader evidence for this unresolved dependency.
#9–13 remain open; no external review closed.
