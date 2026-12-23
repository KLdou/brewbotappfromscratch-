# ER-USAGE-HISTORY — usage event projection regression
Baseline c26831f feat/application. Review b198a9161271 P3 #1 only.
Read AGENTS.md, GEMINI.md, docs/decisions/2026-10-07-fresh-start.md,
docs/requirements/ai_first_homebrewing_architecture_spec.md (actual result and usage),
BrewActualResultWriter.Usages.cs and .Projections.cs, existing writer input and SQL tests.
Only modify server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
- BrewActualResultWriterInputsTests.cs
- BrewActualResultWriterTestData.cs (CountingUnitOfWork test observer as needed)
and docs/superpowers/reports/2026-12-23-usage-history-filter-antigravity.md.
No production, schema, common test providers, registry or other edits.

Exercise actual writer with two current nonvoid revisions U1/A, U2/B and two old
revisions U1/B, U2/A with distinct revision IDs, same owner/session, appropriate
revision numbers, four matching events with distinct nonempty IDs. Observe the actual
UsageEventProjection enumeration before activePairs, using instance-local test data
instrumentation, no additional query. Assert exactly both current IDs including
multiplicity, no history; retain writer behavior, corrupt cross-pair and bad active
event coverage, query counts and SQL translation tests. No SQL text-only proxy.
Demonstrate sensitivity: test-only negative control with all four revision IDs
through real BuildUsageEventsBatchQueryable yields all four IDs vs two. Current
production already correct: no artificial RED or production mutations. Report
the control and actual results. No unrelated changes.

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
Capture stdout/stderr under .artifacts/er-usage-460/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, control evidence, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
