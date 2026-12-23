# BRE-04/06 plan line selection — Codex acceptance
Base c813b8c. Reviewed plans usage-plan-lines and C1, both stopped Antigravity reports,
actual Application command / prepared models, hashes, results, Infrastructure write
paths and resolver, tests and tool card against the 2026-12-23 decision.
7B ed4d309aa452 #3/6 partial: owner + frozen revision + unit and pin/canonical
matching independent of reservation existence. Ambiguous selection precedes
confirmation and all writes. Explicit outside skips own fulfillment and changes
fingerprint; default preserves v1. Retry/replay returns committed line.
C1 strengthens rollback, selected line, no fallback and association checks.
Synthetic session state switch in tests exercises separate gates, not reopening.
Clarified preview and remaining preconditions in tool examples after gates.
Projected demand and confirmation binding still pending; register remains PARTIAL.

Independent Release runs, 16 logical CPUs, parallel no-build projects,
RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0. All commands exit 0.
#516 restore tools / style format / CSharpier / style check / build -m:
0.42 / 33.99 / 1.37 / 43.01 / 2.77 s.
Application PASS 1219/0/0 3.61s exit=0
Infrastructure PASS 3024/0/0 162.72s exit=0
#520 after C1 same sequence: 0.37 / 31.26 / 1.47 / 39.70 / 2.74 s.
Application PASS 1219/0/0 3.75s exit=0
Infrastructure PASS 3026/0/0 153.49s exit=0
No GET or schema change. No live integration selected under targeted policy.
Removed owned logs/TRX and empty stderr files from usage-513, usage-517,
codex-usage-516 and codex-usage-520. No cleanup failures.
