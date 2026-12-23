# Phase 2 | conflict snapshot regression
Review e3ca4901bcef #1,3 confirmed against reviewed revision and 502beb8.
Authority docs/superpowers/plans/2026-12-21-brew-actual-result-inputs.md lines 37-42
and docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md.
Edit only server/tests/BrewBotApp.Application.Tests/BrewMeasurements/
BrewActualResultInputBoundaryTests.cs, BrewActualResultBoilInputTests.cs, BrewActualResultTestData.cs
and docs/superpowers/reports/2026-12-23-actual-conflict-revisions-antigravity.md.
For active known Hop within boil time but attached to another step, assert exact unordered
multiset of two (UsageId,UsageRevisionId) pairs from hop1 and hopInsideOtherStep.
Keep reason, no Tinseth, outside step exclusion and current positive assertions.
Show sensitivity to wrong revision with same usage and count via temporary negative
control in test only, revert it. Report honestly: coverage-only, not a production RED.
Move identical CreateRecordingCalculator and BaseFactsWithUsages to shared
BrewActualResultTestData; keep expected values and scenario-specific fixtures local.
No production, DB, integration, register, plan or unrelated changes. No commit.
Base dccdffa401bd83a653df79af7f87903ff4f7d561. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/conflict-473/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
