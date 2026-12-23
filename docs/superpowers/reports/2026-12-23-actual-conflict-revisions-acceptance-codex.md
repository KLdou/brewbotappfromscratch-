# P2-CONFLICT-REVISIONS | acceptance

e3ca4901bcef vs dccdffa: conflict previously asserted usage reason and count only.
Reviewed all hunks: sorted tuple arrays retain multiplicity and derive revision identity
from the two source hops, not calculator output. Inspected reverted negative-control
TRX: same IDs and count, different revision detected. Both 29-line builders identical
at both baselines and now shared without moving expected answers. Item 2 already addressed
in 2026-12-22-brew-measurement-preview-consistency-acceptance-codex.md.
No production changes or GET/schema impact; no integration selected.
Independent Release, 16 logical processors. Tool restore/style format/root CSharpier/
style check/build -m exit 0 (0.38/31.94/1.26/40.11/2.78 s); diff check passed.
Application --no-build MaxCpuCount=0 MaxParallelThreads=0 PASS 1173/0/0 3.49 s exit 0.
Removed verified log/TRX roots conflict-473 and codex-conflict-476.
[Executor report](2026-12-23-actual-conflict-revisions-antigravity.md).

## Related evidence correction: 50fb8b27a199

Items 1–2: [history acceptance](2026-12-22-brew-actual-results-history-guards-acceptance-codex.md).
Item 3: retract the claim in the Dec 21 roles acceptance that all five Application
failures proved missing behavior. The executor corrected Boil to Timed between runs.
The parent already checks PreBoilGravity and rejects non-timed steps in
BrewActualResultCalculator.Bitterness.cs. The fifth case is fixture repair, not RED
for a new role. No retrospective numeric gate claimed.
Item 4: original test reset a pointer without row storage. Current
BrewMeasurementWritePreBoilGravityTests.Replace_clear_and_Revise_PreBoilGravity_require_confirmation_replace_calculation_preserving_history_and_replay_cleanly
uses actual captured rows. AssertActualResultPreserved compares saved calculation fields,
input revision and correction pointers plus correction identity, state, value and unit
after Revise and Clear. The new result replaces the pointer, not the historical rows.
Covered by the preceding Infrastructure acceptance at dccdffa. Not live PostgreSQL proof.
