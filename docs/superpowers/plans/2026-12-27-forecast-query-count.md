# P2-FORECAST-QUERY-COUNT — BRE-12 e05ba21cddac P3 #2
Authority: current projection contract and offline query test harness.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, database,
verification and cleanup. No production changes or commits. Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TestAsyncQuery.cs
docs/superpowers/reports/2026-12-27-forecast-query-count-antigravity.md

- RED first: prove current measurement count reflects GetTable rather
  than executions. Obtaining and composing a measurement query does
  not count. Enumerate the same projected query twice via ToListAsync
  and expect two. Additional independent async scalar and list queries
  rooted at BrewMeasurementRow and MeasurementRevisionRow must count.
- GREEN: test-only opt-in per-instance observer of top-level EF-style
  async materialization, not table access. Count selection, measurement,
  revision in aggregate with same counter; verify one execution with
  both roles populated (not one per joined input) and zero for foreign.
  Preserve separate SQL generation tests; require both LEFT JOINs on
  the generated measurement SQL. No claim of live SQL execution.
- Prefer minimal optional observer propagated through TestAsyncEnumerable
  and its provider including projected queries, non-generic CreateQuery
  and ExecuteAsync scalar path; avoid double counting. No global mutable
  state. Default unobserved behavior and existing constructors/callers
  stay compatible. Keep unrelated reference counter out of scope.
  Test rejection of vacuous counts, preserve cancellation; state limits.
Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently after final build:
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-infra> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
For focused coverage build Release -m first, then same test commands with
--filter "FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead" and unique directories.
Capture stdout/stderr under .artifacts/forecast-query-count-729/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-729-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
