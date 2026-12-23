# Phase 2 | measurement previews and numeric precision consistency
Reviews 62a89d5f612b #4 and 89258e4f9282 #3. Authority: accepted Slice 8 design
docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md,
current tool cards and persisted formats. Internal refactor only. No observable changes.
Allowed under server/src/BrewBotApp.Application/BrewMeasurements/:
BrewMeasurementRoleRules.cs, BrewActualResultCalculator.cs,
BrewMeasurementCorrectionService.cs, BrewMeasurementWriteValidation.cs,
BrewMeasurementNumeric.cs (internal static helper).
Under server/tests/BrewBotApp.Application.Tests/BrewMeasurements/:
BrewMeasurementPreviewConsequencesTests.cs, BrewMeasurementNumericTests.cs,
BrewMeasurementCorrectionServiceTests.cs, BrewMeasurementValidationTests.cs.
Report docs/superpowers/reports/2026-12-23-measurement-preview-invariants-antigravity.md.
Before edits characterize public behavior with explicit independent expected ordered
code and description pairs, not zipped outputs as oracle. Retain method signatures,
exception behavior, all literal strings, ordering, role-specific formatting and revision IDs.
Share one ordered set of branch decisions per operation for revision and selection
(codes-only revision has no revision ID; never output a fabricated ID).
Cover OG affecting dependent vs independent FG, FG enters/leaves dependence, missing OG,
Set vs Clear, current calculation present vs absent, PreBoilGravity, PostBoilVolume,
multi-role and other supported volume cases. Preserve persisted operation compatibility.
Deduplicate invariant decimal fit logic into one pure helper shared by calculator, correction
and write validation. Preserve wrappers if needed. No rounding. Assert trailing zeros
12.0000000 vs excess precision 12.0000001 for (18,6); (28,12) scale 12 vs 13,
max integral digits vs overflow both scales, negatives and zero, no culture dependence.
Use public behavior or existing internal access without changing assembly visibility.
Record baseline and characterization GREEN then refactor and rerun. No fake RED for
equivalent refactors. If real discrepancy stop and report. No production behavior
changes, adapters, schema, unrelated files, registry, commits, GET or DB.
Base 2ae179007e863b62fcb3beb2b7a970e753e0d5f2. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/preview-481/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
