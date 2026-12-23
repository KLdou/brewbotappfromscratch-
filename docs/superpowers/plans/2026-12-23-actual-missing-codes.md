# ER-ACTUAL-CODES — writer/replay consistency
Follow-up to b198a9161271 inherited boundary note, separate from two P3s.
Read AGENTS.md, GEMINI.md, docs/decisions/2026-10-07-fresh-start.md,
docs/requirements/ai_first_homebrewing_architecture_spec.md (ActualResult),
docs/agent-tools/measurements/actual-results.md and BrewActualResultAuditSnapshots.TryReadStringArray,
BrewActualResultWriteRepository.Replay.cs, BrewActualResultWriter.Inputs.cs.
Allowlist:
- server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Inputs.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterMissingCodesTests.cs (new)
- docs/agent-tools/measurements/actual-results.md (only relevant write notes)
- docs/superpowers/reports/2026-12-23-actual-missing-codes-antigravity.md

A successful calculation must not stage codes that its own audit parser rejects.
Use real StageAsync with otherwise valid calculator output (substitute calculator),
assert InvalidData(CalculationSnapshot) before first Add for null collection, null
element, empty or whitespace-only element, nonadjacent exact duplicate.
Positive controls: empty collection, distinct ordinal codes including case variants
and non-sorted order; preserve contents and order in row and receipt. No normalization,
new vocabulary, silent deduplication, sorting, new queries, or relaxed parser.
Keep all historical formats and Application interfaces intact. No schema/GET change.
Record behavioral RED before production, then GREEN.
## Verification
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewActualResultWriter" --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/er-codes-464/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
