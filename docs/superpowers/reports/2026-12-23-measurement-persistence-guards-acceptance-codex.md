# P2-PERSISTENCE-GUARDS | independent acceptance

Reviewed every changed hunk and new factory against 65feff4 and the reviewed commits.
a8c535b52942 #1–2: [history guards](2026-12-22-brew-actual-results-history-guards-acceptance-codex.md).
#3 inspected RED TRX: original guard did not reject the final column. Both projections
now check comma, AS and end of list including quotes/newlines. Derived predicates
are allowed. This protects generated query shapes, not general SQL parsing.
#4 reject merging constructors: history uses a narrow joined projection with nullable
measurement kind checked separately; revision uses entity plus kind. A common
19-parameter adapter would duplicate the same fragile argument order. Keep narrow
sources and UTC normalization. Verified all 19 scalar fields of the sealed observation
record match former equality (ordinal strings, nullable values, instant equality).
c7b7fcad30d3 #1–3: [writer hardening](2026-12-21-brew-actual-results-harden-acceptance-codex.md).
#4 factory preserves all 13 fields. Writer checks both input and outcome revision
against the selected revision before mapping. Explicit caller time, IDs and ownership;
tests cover unavailable reasons, corrected values, OG inputs and formula identity.
No Application contract, database GET or schema changes. Integration not selected.

Independent Release, 16 logical CPUs, tool restore/style format/root CSharpier/style
check/build -m exit 0 (0.42/34.71/1.37/41.98/2.82 s). Diff check passed.
Infrastructure --no-build MaxCpuCount=0 MaxParallelThreads=0 PASS 2988/0/0 165.74 s exit 0.
Removed guards-477 and codex-guards-480 log/TRX roots.
[Executor report](2026-12-23-measurement-persistence-guards-antigravity.md).
