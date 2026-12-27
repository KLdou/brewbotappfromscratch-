# P2-FORECAST-REFERENCE — BRE-12 #12, new forecasts only.
Authority: product-clarifications 116–123, 203–221 and database-design 252–255,
BRE-12 in command catalog, usage-and-analysis.md. Compare the accepted ordering in
BrewPlanAdaptationReadRepository.BuildLatestReferenceQueryable. Read docs/agent-rules/{handoff,test-first,architecture,csharp,database,verification,review-and-cleanup}.md, AGENTS, GEMINI,
collaboration and targeted integration rules. No commits. Context7 first if needed.
Allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastSourceContext.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs
docs/agent-tools/sessions/usage-and-analysis.md
docs/superpowers/reports/2026-12-27-forecast-reference-antigravity.md
- Project current usage canonical separately from frozen CanonicalAtUseId. For a
  new forecast use current mapping B before historical A (or null at use), never
  overwrite historical A. Verify original-only records and unmapped cases explicitly.
  No stale properties from reference A when mapping B lacks data. No package lookup.
  Previous forecast values remain unchanged after simulated remap; actual result
  history/write-side is out of scope and separately reviewed. No changes outside
  forecast, no mutations, schema, seed, grants, settings or other GET cases.
- Nonvoid owned current usages only; a single bounded batched reference projection
  for missing applicable Malt/Adjunct fields. Select latest per canonical by
  RevisionNumber DESC, EffectiveFrom DESC then Id ASC. No N+1 or all-table load.
  Test shuffled order, ties, multiple canonicals/duplicate usages, no match.
- Observed lot extract+basis are a pair, never mix basis from another source.
  Prefer each known lot property incl zero. Unknown basis is not AsIs. DryBasis
  needs moisture: use known lot moisture first, then applicable reference value
  with explicit provenance when needed; never assume zero moisture. Check 80%
  dry at 5% => 76% as-is, vs 0% => 80%. Color handled independently (0 known).
  Do not infer AA. Existing unknown/incomplete diagnostics preserved.
- For every applied reference field include invariant usage-specific assumption,
  source CanonicalReference, actual value/unit/basis and exact canonical and
  reference revision identity. No assumption for unused fallback. Update tool card.
- Verify sessions.forecast SELECT only with child B profile; assert exact seeded
  late-mapped values, origin, zero color, owner and archive denial, no tracking
  or writes. Also verify OwnerC selected preboil if valid. Do not weaken existing
  assertions. B: OwnerA UsageNullCanonical rev2 50g Malt, lot color 0,
  Pilsner rev2 81.25% dry at 4.5% gives 77.59375% AsIs, not rev1 78.5%.
  OwnerC ActualResultFixtureIds.MainSession MeasPreBoilGravity RevPreBoil1
  1.050 SG at 20/20 C: verify selection, formula and provenance. Keep A-compatible
  baseline tests, new B checks separate trait GetScenario=sessions.forecast.analysis,
  run both on B. No skips. Set BREWBOT_TEST_READ_ENV_FILE only for GET child
  to absolute .artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local
  without exposing secrets. Do not change any file in the database directories.
Behavioral TDD: add tests, run RED and record actual expected failures before
implementation (not compilation/setup); then GREEN. Follow repository style.
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently (separate unique results paths):
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One build after final edit. In parallel with both unit projects run only this affected GET:
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --no-build --filter "GetScenario=sessions.forecast|GetScenario=sessions.forecast.analysis" --logger trx --results-directory <unique-get> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Existing SELECT-only profile; no admin, provisioning or writes, no other integration.
Report gaps in fixture coverage. For RED build Release -m, then same unit commands with
--filter "FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests|FullyQualifiedName~BrewSessionActualForecastCalculatorTests" and unique directories.
Capture stdout/stderr under .artifacts/forecast-reference-601/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
Codex owns only ignored .artifacts/phase2-601-prep/ for parallel planning from committed HEAD.
