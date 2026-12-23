# P2-PREVIEW-INVARIANTS | independent acceptance

Accepted against 2ae1790 after stopped handoff #483. See [executor evidence](2026-12-23-measurement-preview-invariants-antigravity.md).
Reviewed three callers and shared exact decimal fit check, culture and numeric edge tests,
ordered decision collectors, formatters and characterization tests. No observable contract change.
Selection keeps the additional HistoricalCorrectionsPreserved code.

- 62a89d5f612b #1–3: conditional OG/FG outcomes, stored role precedence and time-shift tests verified in
  [preview consistency](2026-12-22-brew-measurement-preview-consistency-acceptance-codex.md). #4 fixed here:
  one branch tree per operation drives both outputs.
- 89258e4f9282 #1 rejected by 2026-12-21 user decision to preserve unknown kind uncertainty.
  #2 active/incomplete boil hop retained with missing OccurredAt per [hardening](2026-12-21-brew-actual-results-harden-acceptance-codex.md).
  #3 shared numeric validation fixed here. #4 confirmed: lines 40–48 of
  2026-12-19-brew-actual-results-calculation-acceptance-antigravity.md have unknown exit codes.
  Logs gone; withdraw both historical PASS claims as gate evidence, not reconstructable.
  Use fresh child exits per AGENTS.md instead.
  Infrastructure at 2ae1790 PASS 2988/0/0 165.74s exit=0.

16 logical CPUs. Independent tool restore/style format/CSharpier/style check/Release build (-m)
exit 0 each in 0.39/34.84/1.24/41.07/2.58s. No database path or schema changes, no integrations.
Application Release --no-build MaxCpuCount=0 MaxParallelThreads=0 PASS 1199/0/0 3.62s exit=0.
Temporary net10 differential harness PASS 3840/0/0 3.76s exit=0.
Compared the four ordered outputs with renamed HEAD class across all flags, calculation presence,
known and unknown roles, empty/multi-role inputs, selected/missing/null dependencies and clear/replace semantics.
First harness compile hit IDE0011; suppressed only for the throwaway harness, not product gates.
Diff check clean. Removed preview-compare-484, preview-481 and codex-preview-484 after verification.
