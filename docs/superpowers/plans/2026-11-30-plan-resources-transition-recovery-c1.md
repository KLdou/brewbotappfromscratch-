# PREP-PLAN-RESOURCES-01E-C1 — preserve settings encoding during recovery

Antigravity in the primary checkout on `feat/application`. This is correction round 1 for
`01E` and uses the second of three correction rounds in the fixture family.
[Original plan](2026-10-15-plan-resources-transition-recovery.md)

The separate code review found that the resource profile replacement decodes every settings
file as UTF-8. The established settings reader detects BOM-marked UTF-16 and UTF-32. Such a
file can load successfully as `brew-plan-v1` and then fail during resource recovery preparation.
[Reproduction and frozen tests](../reports/2026-11-30-plan-resources-transition-recovery-c1-red-codex.md)

## Required behavior

Preserve the behavior of the accepted settings reader for UTF-8 with and without BOM, UTF-16
LE/BE with BOM, and UTF-32 LE/BE with BOM. Rewrite only the selected Resources profile value
in its original encoding. Preserve the exact BOM bytes, line endings, spelling and spacing of
the key, quotes, comments, credentials, and other bytes. Compare UTF-32 BOMs before the
shorter overlapping BOMs. Preserve the legacy append behavior, exact validated image check,
marker format, scope and ownership conditions from the original plan.

## Scope and gates

Change only `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs`,
`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesRecovery.md`, and the
new report `docs/superpowers/reports/2026-11-30-plan-resources-transition-recovery-c1-antigravity.md`.
All three Infrastructure test suites are frozen for this correction. The four new cases in
`BrewPlanResourcesRecoveryAdditionalTests.cs` cover loading the source settings, preparing and
validating immutable images, publishing the candidate and rolling back to exact preimage bytes.
Report any test or scope conflict to Codex.

Run the original plan's exact style, build, and full focused Infrastructure gates. Use the
same Release/net10.0, bare `-m`, `RunConfiguration.MaxCpuCount=0` and
`xUnit.MaxParallelThreads=0`. Record actual commands, durations, counts, and exit codes.
Use a new ignored directory under `.artifacts/plan-resources-transition-recovery-c1-antigravity/`,
clean unneeded task evidence and retain the acceptance evidence. The original integration
selection still applies. Pause before any unrelated file edit. Publish `RESULT` only after
the report is written and all task commands and writes have stopped.
