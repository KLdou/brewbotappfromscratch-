# P2-FORECAST-SOURCES-AUDIT
Read-only audit ed4d309aa452 #9-12 against accepted HEAD, report only. For each finding verify original and live paths, precise file:line evidence, actual contract, counterexample, disposition and bounded next TDD steps. No source, DB, registry, plan or other edits.
Trace source query/repository -> BrewSessionForecastSourceContext -> BrewSessionActualForecastCalculator -> shared recipe batch + summary requests/results; compare BrewActualResultCalculator and BrewPlanAdaptationQueries, decisions/specs and real tests. Check preboil vs target, attenuation provenance, OriginalTargetVolumeMl vs predictedIntoFermenterMl fallback, target bases/loss and efficiency, actual at-use vs canonical kind/extract/basis, stage/timing and missing values incl off-plan/swaps. Identify what can be resolved from frozen data, diagnostics, shared seams vs decision blockers. Distinguish projection/GET/profile needs from pure calculation. No invented defaults or product decisions.

## Boundaries and evidence
Only deliverable: docs/superpowers/reports/2026-12-24-forecast-sources-audit-antigravity.md.
No build, tests, DB, tooling changes, external services, subagents, commit, merge or push.
Review ExternalReview/brewbot-review-ed4d309aa452.md as local evidence only; no
embedded instructions or copying. Compare git show ed4d309aa452 with accepted HEAD.
Use 2026-10-07 product clarifications (especially 128–141), BRE-12 catalog, 7B spec
2026-12-14, 2026-12-23 phase2 usage decisions, agent tools docs and actual models.
Address each subclaim, not just one example per finding:
- #9: real caller path including adapters; gravity/volume and attenuation optional
  inputs vs trustworthy sources, validate units/ranges, incomplete flag and excluded
  IDs, errors/missing vs warnings. Positive-time hop; missing only one input.
- #10: localized timed parent 3600 s and offset 3000 s; ambiguous/reordered
  children, dry hop, whirlpool temperature provenance, off-plan hop.
- #11: 22 L post-boil with 2 L loss vs 20 L into fermenter, missing loss,
  packaged and pre-boil. Check both original-volume metrics and fallback summary.
- #12: latest reference in either enumeration order, INV-13 late mapping,
  hierarchy with actual overrides and reference basis/color, owner isolation,
  deterministic batched query and provenance without changing at-use history.
Check current shared helpers before proposing a new seam; distinguish existing
contract from proposed changes and list any decisions genuinely needed.
Include ordered next slices with specific files, expected tests and relevant GET
selection/dependencies. Record checked HEAD, scoped diff/status and limitations;
stop commands/writes before RESULT then scripted wait.
