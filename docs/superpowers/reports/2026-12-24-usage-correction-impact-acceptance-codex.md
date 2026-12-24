# P2-USAGE-CORRECTION-IMPACT — independent acceptance

Base 24c5858, Antigravity RESULT 543 stopped, Codex REVIEWING 544.
Scope and commands: [plan](../plans/2026-12-24-usage-correction-impact.md),
[implementation evidence](2026-12-24-usage-correction-impact-antigravity.md).
Compared the correction plan with the earlier draft, BRE-04 acceptance, usage
accounting, projection and line reports, 2026-12-23 decision, original ed4d309
and current command, write, event, audit and replay paths. No adapter/schema edit.
Codex additionally changed CorrectionImpact.cs and CorrectionImpactTests.cs,
this report and the register. No merge or push.

## ed4d309aa452, correction path

1. Fixed. One proposed state before effects: swap old +net physical, new -full
   target, even when old +0. The replacement must fund itself. No incremental
   re-fulfillment of partially filled lines: current usage replaced in the sum.
   Same pool A=0/B=80 becomes 20/60, future 80 unchanged; pinned B and distinct
   pool require 20. Added swap of associated usage: only replacement debited,
   original transaction/allocation referenced, old stock/version unchanged.
2. Fixed for record and correction. Shared gate rejects irrelevant legacy target,
   preserves ordered choices and clarification before approval. Fresh proof binds
   allocation plan, intent and projected facts. Expiry rechecked on all commit paths.
3. Correction fixed; check association creation in BRE-06. Legacy fallback requires
   unambiguous own positive first-revision evidence at revision 1. Explicit detach
   on later revisions needs no extra marker. Pure associate 20→15→void reverses
   5 then 15 without refund, restore capped at 5. Mixed physical first.
4. Fixed. Remaining current usages determine fulfillment, capped at requirement;
   30→25→15 yields 20→20→15. Removing the extra addition leaves 20.
5. Fixed. DTO uses merged line before the deferred pointer update. Audit v2
   captures this result; replay reads it, not current data. Verified stored line,
   both reservations and replay on A→B, added B→A with 2 returned and detach.
   No transaction on unchanged amount. Historical swaps retain original usage.
6. Record and correction verified. 100 g / 20+40+40, increase to 70:
   future 40 and sibling 10 need separate flags and proof, neither alone writes.
   Committed grouped impacts and primary balance/delta agree on replay after expiry.
   Check zero-delta association separately. Review remains PARTIAL; #9–13,15 open.

## Independent gates

AssumedAvailable 30→10 incorrectly tried to unwind 20 of nonexistent allocations.
After balance validation and swap/void dispatch, plain untracked corrections now
have empty stock and reversal plans. Test checks version, package state and replay.
Release Infrastructure dotnet test --filter FullyQualifiedName~Correction_assumed_decrease
RED 0/1/0 P/F/S, 24.30s exit 1 InvalidData UsageLedgerAllocation (usage-544/red.log).
Initial full gates passed before extra swap and line assertions. A separate focused
build overlapped the first runner and hit locked xunit.abstractions.dll (MSB3027,
24.70s exit 1, usage-544/extra.log); no tests counted. Retried after runner stopped
with OR filter also matching Correction_swap_of_associated and Correction_handles_line_reassignment.
Focused Infrastructure PASS 3/0/0, 12.98s exit 0.
Final 16 CPUs, plan commands with project directories, style script via powershell
-NoProfile -File, Release -m; restore/style/CSharpier/check/diff/build exit 0
(0.45/32.97/1.63/40.92/0.06/6.29 seconds). Concurrent --no-build, unique TRX,
RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0.
Application PASS 1221/0/0, 3.94s exit 0.
Infrastructure PASS 3048/0/0, 158.69s exit 0.
No affected GET/schema: no integration or PostgreSQL claim. Removed verified
usage-541 and usage-544 temporary logs/TRX after checks, no cleanup failure.
Next draft kept for reconciliation. All acceptance runners stopped.
