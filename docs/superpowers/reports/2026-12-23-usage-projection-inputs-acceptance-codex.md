# Phase 2 | Usage projection inputs — independent acceptance
Base 78e7474; reviewed usage-projection-inputs plans, stopped reports and actual
new repository and test partials at #524, #528, #532. Internal only: not yet
routed. Caller must validate ledger, line and package intent, lock, and pass
the exact net signed delta (including correction, possibly zero).
7B ed4d309aa452 #1–6 remain open pending application and confirmation.

C1 corrected silently lost active demand on plan/revision mismatch, missing
or archived other plan, stale canonical expansion on pins, invalid deltas.
Pinned supply uses current nonarchived physical package, not historical pool;
unrelated archived pins cannot fund other requests. Required missing pins fail.
C2 restored overuse and association cases lost during C1 rewrite and exercised
foreign/void/stale rows. A fresh current revision contributes once. Only a
unique own positive fulfillment operation recovers a null rev1 line. Do not
resurrect cleared later links; preserve recovered line when correcting without
an explicit patch. No legacy backfill. Test fake is not SQL proof.

16 logical CPUs; independent tool restore / style format / CSharpier / style check /
Release build -m times in seconds, all exit 0. Single changed layer, no-build
RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0, TRX passed/failed/skipped.
#524: 0.37 / 33.67 / 1.59 / 41.49 / 2.62
Infrastructure PASS 3030/0/0 152.94s exit=0
#528: 0.38 / 32.21 / 1.12 / 39.89 / 2.70
Infrastructure PASS 3032/0/0 158.29s exit=0
#532: 0.36 / 32.69 / 1.13 / 39.19 / 2.57
Infrastructure PASS 3035/0/0 154.60s exit=0
No GET or schema change, no live integration selected. Removed all six owned
usage-521/525/529 and codex-usage-524/528/532 evidence directories (logs/TRX).
No cleanup failures.
