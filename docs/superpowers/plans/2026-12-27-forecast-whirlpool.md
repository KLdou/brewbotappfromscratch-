# P2-FORECAST-WHIRLPOOL — BRE-12 29710d5dc2d7 P2 #1 and P3 #1
Authority: BRE-12 forecast incomplete-bitterness semantics, shared
BrewRecipeAndBatchCalculator (legal whirlpool interval [0,100] Celsius,
40 C isomerization threshold), existing forecast assumptions and diagnostics.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, verification,
review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs
docs/superpowers/reports/2026-12-27-forecast-whirlpool-antigravity.md

- RED first: valid malt and explicit valid inputs yielding known independent
  color, FG and ABV; add actual Whirlpool usage with valid mass/AA/timing but
  resolved planned temperature 101 C (also exercise <0). Assert independent
  metrics stay equal to known non-null control, real delegating spy sees no
  invalid hop, IBU null and incomplete, OutOfRangeTemperature present and
  excluded IDs exactly that real usage once. Cover a valid hot hop alongside
  invalid without exposing partial IBU. Preserve missing-temperature path,
  valid endpoints 0 and 100 (forward unchanged), ordinary valid timing.
- RED for invariant HopTiming at 39.9999999 C (non-dot culture, restore in
  finally): exact decimal in assumption, not 40, real forwarded value unchanged.
- GREEN: isolate out-of-range Whirlpool temperatures before forwarding to
  summary, no guessed temperature or clamping. Reuse DiagnosticCodes and
  exclusion semantics. Keep invariant lossless planned Celsius text (up to
  full decimal scale, no unnecessary trailing zeros). Do not change shared
  math, forecast volume logic, cold hops, usage resolution, DB, DTO shape
  or dependencies. Offline only, no DB read path changes.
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
Capture stdout/stderr under .artifacts/forecast-whirlpool-677/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-677-prep/ for planning from committed HEAD while running.
