# P2-MEASUREMENT-SCOPE | independent acceptance

Compared 2ea129b38c04 and 502beb8. Item 1: see
[dependent role coverage](2026-12-22-brew-measurement-preview-consistency-acceptance-codex.md).
Item 2: Slice8B now checks one owned OG after B and after A in separate no-tracking
contexts, m2 then m3, version delta one and final session version seven. Existing
stale-scope assertions retained. Compiled, not run: write suite deferred by targeted
policy. No GET or schema change. Not evidence of a live write.
Item 3: inspected RED TRX (expected one detection, got two). Four commands now
detect once on entry in either mode, refuse prior unsaved CLR changes before begin,
preserve state and support recovery. No need to merge typed detach predicates;
their keys differ and they do not cause the redundant guard scan.
No Application contract change. All source hunks reviewed.

Independent Release, 16 logical CPUs, tool restore/style format/root CSharpier/style
check/build -m exit 0 (0.38/32.63/1.12/39.64/39.92 s); diff check passed.
Infrastructure --no-build MaxCpuCount=0 MaxParallelThreads=0 PASS 2987/0/0 158.41 s exit 0.
Removed verified log/TRX roots measurement-scope-469 and codex-scope-472.
[Executor report](2026-12-23-measurement-final-commit-guard-antigravity.md).
